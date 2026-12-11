using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TextStudio.Editor
{
    /// <summary>Parses line-timed LRC and angle-bracket Enhanced LRC into editable karaoke data.</summary>
    public static class TextStudioKaraokeLrcImporter
    {
        readonly struct SourceCue
        {
            public readonly int TextStart;
            public readonly int TextLength;
            public readonly long Start;
            public readonly long? End;

            public SourceCue(int textStart, int textLength, long start, long? end)
            {
                TextStart = textStart;
                TextLength = textLength;
                Start = start;
                End = end;
            }
        }

        readonly struct SourceLine
        {
            public readonly int Number;
            public readonly long Start;
            public readonly long RepeatShift;
            public readonly string Text;
            public readonly long? ExplicitEnd;
            public readonly List<SourceCue> Cues;

            public SourceLine(int number, long start, long repeatShift, string text, long? explicitEnd, List<SourceCue> cues)
            {
                Number = number;
                Start = start;
                RepeatShift = repeatShift;
                Text = text;
                ExplicitEnd = explicitEnd;
                Cues = cues;
            }
        }

        /// <summary>Parses lyric timings without changing assets. Zero duration requires a final end marker.</summary>
        public static bool TryParse(string text, float clipDuration, out List<TextStudioKaraokeLine> lines, out string error)
        {
            lines = null;
            error = null;
            if (float.IsNaN(clipDuration) || float.IsInfinity(clipDuration) || clipDuration < 0f)
            {
                error = "The audio duration must be zero or a positive number of seconds.";
                return false;
            }

            List<SourceLine> sourceLines = new List<SourceLine>();
            int? offset = null;
            using (StringReader reader = new StringReader(text ?? string.Empty))
            {
                int lineNumber = 0;
                string row;
                while ((row = reader.ReadLine()) != null)
                {
                    lineNumber++;
                    if (lineNumber == 1 && row.Length > 0 && row[0] == '\uFEFF')
                        row = row.Substring(1);
                    if (!TryReadLine(row.TrimStart(), lineNumber, sourceLines, ref offset, out error)) return false;
                }
            }

            sourceLines.Sort((left, right) =>
            {
                int order = left.Start.CompareTo(right.Start);
                return order != 0 ? order : left.Number.CompareTo(right.Number);
            });
            return TryBuildLines(sourceLines, offset.GetValueOrDefault(), clipDuration, out lines, out error);
        }

        static bool TryReadLine(string row, int lineNumber, List<SourceLine> sourceLines, ref int? offset, out string error)
        {
            error = null;
            int cursor = 0;
            List<long> starts = new List<long>();
            while (cursor < row.Length && row[cursor] == '[' &&
                   (starts.Count == 0 || LooksLikeTimestamp(row, cursor + 1)))
            {
                int end = row.IndexOf(']', cursor + 1);
                if (end < 0) return Fail(lineNumber, "has an unclosed LRC tag.", out error);

                ReadOnlySpan<char> tag = row.AsSpan(cursor + 1, end - cursor - 1).Trim();
                if (TryReadTimestamp(tag, out long timestamp))
                    starts.Add(timestamp);
                else
                {
                    if (starts.Count > 0) return Fail(lineNumber, "has an invalid line timestamp.", out error);
                    if (!TryReadMetadata(tag, lineNumber, ref offset, out error)) return false;
                }

                cursor = end + 1;
                if (starts.Count == 0)
                    while (cursor < row.Length && char.IsWhiteSpace(row[cursor])) cursor++;
            }

            if (starts.Count == 0)
            {
                if (row.AsSpan(cursor).Trim().IsEmpty) return true;
                return Fail(lineNumber, "needs an LRC line timestamp.", out error);
            }

            long firstStart = starts[0];
            if (!TryReadInlineCues(row.Substring(cursor), firstStart, lineNumber, out string lyric,
                    out List<SourceCue> cues, out long? explicitEnd, out error))
                return false;

            foreach (long start in starts)
                sourceLines.Add(new SourceLine(lineNumber, start, start - firstStart, lyric, explicitEnd, cues));
            return true;
        }

        static bool TryReadMetadata(ReadOnlySpan<char> tag, int lineNumber, ref int? offset, out string error)
        {
            error = null;
            int colon = tag.IndexOf(':');
            if (colon < 1 || !char.IsLetter(tag[0]))
                return Fail(lineNumber, "has an invalid line timestamp or metadata tag.", out error);
            if (!tag.Slice(0, colon).Trim().Equals("offset".AsSpan(), StringComparison.OrdinalIgnoreCase)) return true;
            if (offset.HasValue) return Fail(lineNumber, "repeats the LRC offset tag.", out error);
            if (!int.TryParse(tag.Slice(colon + 1).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int milliseconds))
                return Fail(lineNumber, "has a non-integer LRC offset. Use milliseconds.", out error);
            offset = milliseconds;
            return true;
        }

        static bool TryReadInlineCues(string lyric, long lineStart, int lineNumber, out string text,
            out List<SourceCue> cues, out long? explicitEnd, out string error)
        {
            text = lyric;
            cues = null;
            explicitEnd = null;
            error = null;

            StringBuilder display = null;
            int cursor = 0;
            long cueStart = lineStart;
            for (int i = 0; i < lyric.Length; i++)
            {
                if (lyric[i] == '[' && LooksLikeTimestamp(lyric, i + 1))
                    return Fail(lineNumber, "uses inline square-bracket timestamps. Use angle brackets for Enhanced LRC.", out error);
                if (lyric[i] != '<' || !LooksLikeTimestamp(lyric, i + 1)) continue;
                int end = lyric.IndexOf('>', i + 1);
                if (end < 0 || !TryReadTimestamp(lyric.AsSpan(i + 1, end - i - 1), out long timestamp))
                    return Fail(lineNumber, "has an invalid Enhanced LRC timestamp.", out error);

                bool hasText = !lyric.AsSpan(cursor, i - cursor).Trim().IsEmpty;
                if (timestamp < cueStart || (timestamp == cueStart && (display != null || hasText)))
                    return Fail(lineNumber, "has an Enhanced LRC timestamp outside the line or out of order.", out error);

                display ??= new StringBuilder(lyric.Length);
                cues ??= new List<SourceCue>();
                if (hasText) cues.Add(new SourceCue(display.Length, i - cursor, cueStart, timestamp));
                display.Append(lyric, cursor, i - cursor);
                cueStart = timestamp;
                cursor = end + 1;
                i = end;
            }

            if (display == null) return true;

            int remaining = lyric.Length - cursor;
            if (lyric.AsSpan(cursor).Trim().IsEmpty)
                explicitEnd = cueStart;
            else
                cues.Add(new SourceCue(display.Length, remaining, cueStart, null));
            display.Append(lyric, cursor, remaining);
            text = display.ToString();
            return true;
        }

        static bool TryBuildLines(List<SourceLine> sourceLines, int offset, float clipDuration,
            out List<TextStudioKaraokeLine> lines, out string error)
        {
            lines = null;
            error = null;
            List<TextStudioKaraokeLine> result = new List<TextStudioKaraokeLine>(sourceLines.Count);
            for (int i = 0; i < sourceLines.Count; i++)
            {
                SourceLine line = sourceLines[i];
                float start = ToSeconds(line.Start - offset);
                bool hasNext = i + 1 < sourceLines.Count;
                float boundary = clipDuration;
                if (hasNext)
                {
                    SourceLine next = sourceLines[i + 1];
                    if (next.Start == line.Start)
                        return Fail(next.Number, $"shares a start time with line {line.Number}.", out error);
                    boundary = ToSeconds(next.Start - offset);
                }

                if (clipDuration > 0f && start > clipDuration)
                    return Fail(line.Number, "starts after the audio clip ends.", out error);
                if (string.IsNullOrWhiteSpace(line.Text)) continue;
                if (!line.ExplicitEnd.HasValue && !hasNext && clipDuration <= 0f)
                    return Fail(line.Number, "has no end time. Assign an audio clip or provide a final timestamp.", out error);

                // A positive LRC offset advances the lyrics, and repeated lines carry their relative cue timings.
                long shift = line.RepeatShift - offset;
                float end = line.ExplicitEnd.HasValue ? ToSeconds(line.ExplicitEnd.Value + shift) : boundary;
                if (end <= start) return Fail(line.Number, "has an end time at or before its start.", out error);
                if (hasNext && end > boundary)
                    return Fail(line.Number, $"ends after line {sourceLines[i + 1].Number} starts.", out error);
                if (clipDuration > 0f && end > clipDuration)
                    return Fail(line.Number, "ends after the audio clip ends.", out error);
                if (end <= 0f) continue;

                List<TextStudioKaraokeCue> cues = null;
                if (line.Cues != null)
                {
                    cues = new List<TextStudioKaraokeCue>(line.Cues.Count);
                    foreach (SourceCue cue in line.Cues)
                    {
                        float cueStart = ToSeconds(cue.Start + shift);
                        float cueEnd = cue.End.HasValue ? ToSeconds(cue.End.Value + shift) : end;
                        if (cueEnd <= cueStart || cueStart < start || cueEnd > end)
                            return Fail(line.Number, "has an Enhanced LRC cue outside its line timing.", out error);
                        if (cueEnd <= 0f) continue;
                        cues.Add(new TextStudioKaraokeCue(cue.TextStart, cue.TextLength, Math.Max(0f, cueStart), cueEnd));
                    }
                    if (cues.Count == 0) continue;
                }

                result.Add(new TextStudioKaraokeLine(line.Text, Math.Max(0f, start), end, cues));
            }

            if (result.Count == 0)
            {
                error = "No timed lyric lines remain in the playback range.";
                return false;
            }

            lines = result;
            return true;
        }

        static bool TryReadTimestamp(ReadOnlySpan<char> tag, out long milliseconds)
        {
            milliseconds = 0;
            int colon = tag.IndexOf(':');
            if (colon < 1 || !int.TryParse(tag.Slice(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out int minutes))
                return false;

            ReadOnlySpan<char> remainder = tag.Slice(colon + 1);
            int dot = remainder.IndexOf('.');
            ReadOnlySpan<char> secondsText = dot < 0 ? remainder : remainder.Slice(0, dot);
            if (secondsText.Length > 2 ||
                !int.TryParse(secondsText, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) || seconds > 59)
                return false;

            int fraction = 0;
            if (dot >= 0)
            {
                ReadOnlySpan<char> fractionText = remainder.Slice(dot + 1);
                if (fractionText.Length > 3 || !int.TryParse(fractionText, NumberStyles.None, CultureInfo.InvariantCulture, out fraction))
                    return false;
                if (fractionText.Length == 1) fraction *= 100;
                if (fractionText.Length == 2) fraction *= 10;
            }

            milliseconds = minutes * 60000L + seconds * 1000L + fraction;
            return true;
        }

        static bool LooksLikeTimestamp(string text, int start)
        {
            int cursor = start;
            while (cursor < text.Length && text[cursor] >= '0' && text[cursor] <= '9') cursor++;
            return cursor > start && cursor < text.Length && text[cursor] == ':';
        }

        static float ToSeconds(long milliseconds) => (float)(milliseconds / 1000.0);

        static bool Fail(int lineNumber, string message, out string error)
        {
            error = $"LRC line {lineNumber} {message}";
            return false;
        }
    }
}
