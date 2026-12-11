using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace TextStudio
{
    /// <summary>Editable clip-relative timing for lines and optional spans within them.</summary>
    [CreateAssetMenu(fileName = "Karaoke Track", menuName = "Text Studio/Karaoke Track", order = 109)]
    public sealed class TextStudioKaraokeTrack : ScriptableObject
    {
        [SerializeField] AudioClip _audioClip;
        [SerializeField] float _offsetSeconds;
        [SerializeField] List<TextStudioKaraokeLine> _lines = new List<TextStudioKaraokeLine>();

        public AudioClip AudioClip => _audioClip;
        /// <summary>Positive values delay the lyrics relative to playback.</summary>
        public float OffsetSeconds => _offsetSeconds;
        public IReadOnlyList<TextStudioKaraokeLine> Lines => _lines;
        internal uint Revision { get; private set; }

        /// <summary>Replaces the track without changing the asset reference.</summary>
        public void Configure(AudioClip audioClip, IEnumerable<TextStudioKaraokeLine> lines, float offsetSeconds = 0f)
        {
            List<TextStudioKaraokeLine> copy = lines == null
                ? new List<TextStudioKaraokeLine>()
                : new List<TextStudioKaraokeLine>(lines);
            _audioClip = audioClip;
            _offsetSeconds = offsetSeconds;
            _lines = copy;
            Revision++;
        }

        /// <summary>Checks line timing, cue spans, and whether the final lyric fits the assigned audio clip.</summary>
        /// <param name="error">The first validation error, or an empty string when the track is valid.</param>
        /// <returns><c>true</c> when the track is valid and <c>false</c> otherwise.</returns>
        public bool TryValidate(out string error)
        {
            if (!IsFinite(_offsetSeconds))
            {
                error = "The song offset must be a finite number.";
                return false;
            }

            if (_lines == null || _lines.Count == 0)
            {
                error = "Add at least one timed lyric line.";
                return false;
            }

            float previousLineEnd = 0f;
            for (int i = 0; i < _lines.Count; i++)
            {
                TextStudioKaraokeLine line = _lines[i];
                if (line == null || !IsOrderedInterval(line.StartTime, line.EndTime, previousLineEnd))
                {
                    error = $"Line {i + 1} has an invalid or overlapping interval.";
                    return false;
                }
                if (!ValidateCues(line, i, out error))
                    return false;
                previousLineEnd = line.EndTime;
            }

            if (_audioClip != null && previousLineEnd + _offsetSeconds > _audioClip.length + 0.02f)
            {
                error = "The last lyric extends beyond the audio clip.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        static bool ValidateCues(TextStudioKaraokeLine line, int lineIndex, out string error)
        {
            error = string.Empty;
            IReadOnlyList<TextStudioKaraokeCue> cues = line.Cues;
            if (cues == null || cues.Count == 0)
                return true;

            string text = line.Text;
            int[] boundaries = StringInfo.ParseCombiningCharacters(text);
            int previousTextEnd = 0;
            float previousTimeEnd = line.StartTime;
            for (int i = 0; i < cues.Count; i++)
            {
                TextStudioKaraokeCue cue = cues[i];
                if (cue.TextStart < previousTextEnd || cue.TextStart >= text.Length ||
                    cue.TextLength <= 0 || cue.TextLength > text.Length - cue.TextStart ||
                    Array.BinarySearch(boundaries, cue.TextStart) < 0 ||
                    (cue.TextEnd != text.Length && Array.BinarySearch(boundaries, cue.TextEnd) < 0))
                {
                    error = $"Line {lineIndex + 1}, cue {i + 1} has an invalid or overlapping text span.";
                    return false;
                }
                if (!IsOrderedInterval(cue.StartTime, cue.EndTime, previousTimeEnd) ||
                    cue.EndTime > line.EndTime)
                {
                    error = $"Line {lineIndex + 1}, cue {i + 1} has an invalid or overlapping interval.";
                    return false;
                }
                previousTextEnd = cue.TextEnd;
                previousTimeEnd = cue.EndTime;
            }
            return true;
        }

        static bool IsOrderedInterval(float start, float end, float earliestStart) =>
            IsFinite(start) && IsFinite(end) && start >= earliestStart && end > start;

        static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        void OnValidate() => Revision++;
    }

    /// <summary>A lyric line with its clip-relative display interval and optional cues for individual text spans.</summary>
    [Serializable]
    public sealed class TextStudioKaraokeLine
    {
        [SerializeField, TextArea] string _text;
        [SerializeField, Min(0f)] float _startTime;
        [SerializeField, Min(0f)] float _endTime;
        [SerializeField] List<TextStudioKaraokeCue> _cues;

        public string Text => _text ?? string.Empty;
        public float StartTime => _startTime;
        public float EndTime => _endTime;
        public IReadOnlyList<TextStudioKaraokeCue> Cues =>
            (IReadOnlyList<TextStudioKaraokeCue>)_cues ?? Array.Empty<TextStudioKaraokeCue>();

        /// <summary>Creates a lyric line for the supplied interval and copies any supplied cues.</summary>
        /// <param name="text">The lyric text for this line.</param>
        /// <param name="startTime">Start in clip-relative seconds before applying the track offset.</param>
        /// <param name="endTime">End in clip-relative seconds before applying the track offset.</param>
        /// <param name="cues">Optional cues in text and time order. Cue text offsets are relative to <paramref name="text"/>.</param>
        public TextStudioKaraokeLine(string text, float startTime, float endTime,
            IEnumerable<TextStudioKaraokeCue> cues = null)
        {
            _text = text ?? string.Empty;
            _startTime = startTime;
            _endTime = endTime;
            _cues = cues == null ? new List<TextStudioKaraokeCue>() : new List<TextStudioKaraokeCue>(cues);
        }
    }

    /// <summary>A timed word, syllable, or other contiguous span of the lyric line.</summary>
    [Serializable]
    public struct TextStudioKaraokeCue
    {
        [SerializeField, Min(0)] int _textStart;
        [SerializeField, Min(1)] int _textLength;
        [SerializeField, Min(0f)] float _startTime;
        [SerializeField, Min(0f)] float _endTime;

        public int TextStart => _textStart;
        public int TextLength => _textLength;
        public float StartTime => _startTime;
        public float EndTime => _endTime;
        internal int TextEnd => _textStart + _textLength;

        /// <summary>Creates the highlight cue for one contiguous span of the lyric line.</summary>
        /// <param name="textStart">Starting UTF-16 index within the lyric line.</param>
        /// <param name="textLength">Length of the span in UTF-16 code units.</param>
        /// <param name="startTime">Start in clip-relative seconds before applying the track offset.</param>
        /// <param name="endTime">End in clip-relative seconds before applying the track offset.</param>
        public TextStudioKaraokeCue(int textStart, int textLength, float startTime, float endTime)
        {
            _textStart = textStart;
            _textLength = textLength;
            _startTime = startTime;
            _endTime = endTime;
        }
    }
}
