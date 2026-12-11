using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    internal sealed partial class TextStudioKaraokeEditorWindow
    {
        const float NudgeSeconds = 0.05f;

        readonly struct TimedSpan
        {
            internal readonly int Start;
            internal readonly int Length;

            internal TimedSpan(int start, int length)
            {
                Start = start;
                Length = length;
            }
        }

        readonly struct TimingMark
        {
            internal readonly float Time;
            internal readonly bool IsEnd;

            internal TimingMark(float time, bool isEnd)
            {
                Time = time;
                IsEnd = isEnd;
            }
        }

        sealed class TimingTake
        {
            internal readonly int FirstLine;
            internal readonly int Limit;
            internal readonly List<TimedSpan> Spans;
            internal readonly List<TimingMark> Marks = new List<TimingMark>();
            internal int Onsets;
            internal float LatestAudioPosition = -1f;

            internal TimingTake(int firstLine, int limit, List<TimedSpan> spans)
            {
                FirstLine = firstLine;
                Limit = limit;
                Spans = spans;
            }

            internal bool IsWordTake => Spans != null;
            internal bool HasOpenCue => Marks.Count > 0 && !Marks[Marks.Count - 1].IsEnd;
        }

        TimingTake _take;
        Label _takeStatus;
        Button _recordLines;
        Button _recordWords;
        VisualElement _recordControls;
        Button _mark;
        Button _end;
        Button _undoMark;
        Button _applyTake;

        VisualElement BuildRecordPane()
        {
            VisualElement setup = MakeRow();
            _recordLines = TextStudioInspectorElements.CreateButton("Record Lines",
                "Tap Space at the start of each line from the selected line onward.", () => BeginTake(false));
            setup.Add(_recordLines);
            _recordWords = TextStudioInspectorElements.CreateButton("Record Words",
                "Tap Space at each word or existing cue within the selected line.", () => BeginTake(true));
            setup.Add(_recordWords);
            _takeStatus = TextStudioInspectorElements.CreateMutedText(string.Empty, "karaoke-record-status");
            _recordControls = MakeRow();
            _mark = TextStudioInspectorElements.CreateButton("Mark (Space)", "Mark the next lyric onset at the audio playhead.", () => Mark(false));
            _recordControls.Add(_mark);
            _end = TextStudioInspectorElements.CreateButton("End Cue", "End the current lyric cue and leave a gap before the next onset.", () => Mark(true));
            _recordControls.Add(_end);
            _undoMark = TextStudioInspectorElements.CreateButton("Undo Mark", "Remove the last timing mark in this take.", UndoMark);
            _recordControls.Add(_undoMark);
            _applyTake = TextStudioInspectorElements.CreateButton("Apply Take", "Use the recorded timings in the draft.", ApplyTake);
            _recordControls.Add(_applyTake);
            _recordControls.Add(TextStudioInspectorElements.CreateButton("Cancel Take", "Discard this recording pass.", CancelTake));
            return TextStudioInspectorElements.CreateSection("Record Timing", "karaoke-record", setup, _takeStatus, _recordControls);
        }

        void BuildLineDetails()
        {
            _details.Clear();
            if (_selection < 0 || _selection >= _lines.Count)
                return;

            int lineIndex = _selection;
            TextStudioKaraokeLine line = _lines[lineIndex];
            TextField lyric = new TextField("Lyric Line")
            {
                value = line.Text,
                isDelayed = true,
                tooltip = "Edit the selected lyric. Timed cue spans keep their text positions."
            };
            lyric.RegisterValueChangedCallback(evt =>
            {
                TextStudioKaraokeLine current = _lines[lineIndex];
                if (current.Cues.Count != 0 && evt.newValue.Length != current.Text.Length)
                {
                    lyric.SetValueWithoutNotify(current.Text);
                    ShowError("Clear word timing before changing the length of a timed lyric line.");
                    return;
                }
                EditLine(lineIndex, new TextStudioKaraokeLine(evt.newValue, current.StartTime, current.EndTime, current.Cues));
            });
            _details.Add(lyric);
            _details.Add(MakeSecondsField("Line Start", "Start time in seconds before applying the track offset.", line.StartTime, value =>
            {
                TextStudioKaraokeLine current = _lines[lineIndex];
                EditLine(lineIndex, new TextStudioKaraokeLine(current.Text, value, current.EndTime, current.Cues));
            }));
            _details.Add(MakeSecondsField("Line End", "End time in seconds before applying the track offset.", line.EndTime, value =>
            {
                TextStudioKaraokeLine current = _lines[lineIndex];
                EditLine(lineIndex, new TextStudioKaraokeLine(current.Text, current.StartTime, value, current.Cues));
            }));

            VisualElement lineActions = MakeRow();
            lineActions.Add(TextStudioInspectorElements.CreateButton("Seek to Line", "Move the preview playhead to this lyric.",
                () => Seek(_lines[lineIndex].StartTime + _offset)));
            lineActions.Add(TextStudioInspectorElements.CreateButton("Earlier", "Move the line and its cues earlier by 50 milliseconds.",
                () => NudgeLine(lineIndex, -NudgeSeconds)));
            lineActions.Add(TextStudioInspectorElements.CreateButton("Later", "Move the line and its cues later by 50 milliseconds.",
                () => NudgeLine(lineIndex, NudgeSeconds)));
            _details.Add(lineActions);
            if (line.Cues.Count == 0)
                return;

            Foldout spans = new Foldout { text = "Timed Words and Syllables", value = false };
            for (int i = 0; i < line.Cues.Count; i++)
                spans.Add(BuildCueRow(lineIndex, i));
            spans.Add(TextStudioInspectorElements.CreateButton("Clear Word Timing",
                "Remove the selected line's word cues. Its line timing stays editable.", () =>
                {
                    TextStudioKaraokeLine current = _lines[lineIndex];
                    EditLine(lineIndex, new TextStudioKaraokeLine(current.Text, current.StartTime, current.EndTime), true);
                }));
            _details.Add(spans);
        }

        VisualElement BuildCueRow(int lineIndex, int cueIndex)
        {
            TextStudioKaraokeLine line = _lines[lineIndex];
            TextStudioKaraokeCue cue = line.Cues[cueIndex];
            string text = SpanText(line.Text, cue.TextStart, cue.TextLength);
            VisualElement row = new VisualElement();
            row.Add(TextStudioInspectorElements.CreateMutedText(text));
            row.Add(MakeSecondsField("Start", "Cue start time in seconds.", cue.StartTime, value =>
                ChangeCue(lineIndex, cueIndex, value, null)));
            row.Add(MakeSecondsField("End", "Cue end time in seconds.", cue.EndTime, value =>
                ChangeCue(lineIndex, cueIndex, null, value)));

            int[] boundaries = StringInfo.ParseCombiningCharacters(text);
            if (boundaries.Length > 1)
            {
                Button split = TextStudioInspectorElements.CreateButton("Split Cue",
                    "Split this cue after the chosen text boundary. Uses the playhead if it is inside the cue.", null);
                split.clicked += () =>
                {
                    GenericDropdownMenu menu = new GenericDropdownMenu();
                    for (int i = 1; i < boundaries.Length; i++)
                    {
                        int boundary = boundaries[i];
                        string choice = text.Substring(0, boundary) + " | " + text.Substring(boundary);
                        menu.AddItem(choice, false, () => SplitCue(lineIndex, cueIndex, boundary));
                    }
#if UNITY_6000_3_OR_NEWER
                    menu.DropDown(split.worldBound, split, DropdownMenuSizeMode.Content);
#else
                    menu.DropDown(split.worldBound, split, false);
#endif
                };
                row.Add(split);
            }
            return row;
        }

        static string SpanText(string text, int start, int length) =>
            start >= 0 && length > 0 && start <= text.Length && length <= text.Length - start
                ? text.Substring(start, length) : "Invalid text span";

        void EditLine(int index, TextStudioKaraokeLine line, bool structureChanged = false)
        {
            BeginDraftEdit("Edit Karaoke Timing");
            _lines[index] = line;
            RefreshDraft(true);
            if (structureChanged)
                BuildLineDetails();
        }

        void NudgeLine(int index, float delta)
        {
            TextStudioKaraokeLine line = _lines[index];
            float start = line.StartTime + delta;
            float end = line.EndTime + delta;
            if (!CanFitLine(index, start, end))
            {
                ShowError("The line cannot move past a neighboring line or the clip boundary.");
                return;
            }
            List<TextStudioKaraokeCue> cues = new List<TextStudioKaraokeCue>(line.Cues.Count);
            foreach (TextStudioKaraokeCue cue in line.Cues)
                cues.Add(new TextStudioKaraokeCue(cue.TextStart, cue.TextLength, cue.StartTime + delta, cue.EndTime + delta));
            EditLine(index, new TextStudioKaraokeLine(line.Text, start, end, cues), true);
        }

        void ChangeCue(int lineIndex, int cueIndex, float? start, float? end)
        {
            TextStudioKaraokeLine line = _lines[lineIndex];
            List<TextStudioKaraokeCue> cues = new List<TextStudioKaraokeCue>(line.Cues);
            TextStudioKaraokeCue cue = cues[cueIndex];
            cues[cueIndex] = new TextStudioKaraokeCue(cue.TextStart, cue.TextLength, start ?? cue.StartTime, end ?? cue.EndTime);
            EditLine(lineIndex, new TextStudioKaraokeLine(line.Text, line.StartTime, line.EndTime, cues));
        }

        void SplitCue(int lineIndex, int cueIndex, int boundary)
        {
            TextStudioKaraokeLine line = _lines[lineIndex];
            List<TextStudioKaraokeCue> cues = new List<TextStudioKaraokeCue>(line.Cues);
            TextStudioKaraokeCue cue = cues[cueIndex];
            float time = _position - _offset;
            if (time <= cue.StartTime || time >= cue.EndTime)
                time = Mathf.Lerp(cue.StartTime, cue.EndTime, boundary / (float)cue.TextLength);
            cues[cueIndex] = new TextStudioKaraokeCue(cue.TextStart, boundary, cue.StartTime, time);
            cues.Insert(cueIndex + 1, new TextStudioKaraokeCue(cue.TextStart + boundary, cue.TextLength - boundary, time, cue.EndTime));
            EditLine(lineIndex, new TextStudioKaraokeLine(line.Text, line.StartTime, line.EndTime, cues), true);
        }

        void BeginTake(bool words)
        {
            if (!EditorApplication.isPlaying || PreviewClip == null || _selection < 0 || _selection >= _lines.Count || _take != null)
                return;

            int limit = 0;
            List<TimedSpan> spans = words ? CollectSpans(_lines[_selection]) : null;
            if (spans != null)
                limit = spans.Count;
            else
                for (int i = _selection; i < _lines.Count && _lines[i].Cues.Count == 0; i++)
                    limit++;
            if (limit == 0 || !StartAudio())
                return;

            _take = new TimingTake(_selection, limit, spans);
            SetRecordingControls(true);
            _mark.Focus();
        }

        static List<TimedSpan> CollectSpans(TextStudioKaraokeLine line)
        {
            List<TimedSpan> spans = new List<TimedSpan>();
            if (line.Cues.Count > 0)
            {
                foreach (TextStudioKaraokeCue cue in line.Cues)
                    spans.Add(new TimedSpan(cue.TextStart, cue.TextLength));
                return spans;
            }

            string text = line.Text;
            int start = -1;
            for (int i = 0; i <= text.Length; i++)
            {
                bool separator = i == text.Length || char.IsWhiteSpace(text[i]);
                if (separator && start >= 0)
                {
                    spans.Add(new TimedSpan(start, i - start));
                    start = -1;
                }
                else if (!separator && start < 0)
                    start = i;
            }
            return spans;
        }

        void OnRecordKey(KeyDownEvent evt)
        {
            if (_take == null || evt.keyCode != KeyCode.Space)
                return;
            Mark(false);
            evt.StopImmediatePropagation();
        }

        void Mark(bool end)
        {
            if (_take == null || _audio == null || (end ? !_take.HasOpenCue : _take.Onsets >= _take.Limit))
                return;

            bool clockAdvancing = _audio.CanRecord;
            if (!clockAdvancing && (!end || _take.LatestAudioPosition < 0f))
                return;
            if (clockAdvancing)
                _take.LatestAudioPosition = _audio.Position;
            float time = _take.LatestAudioPosition - _offset;
            if (!IsFinite(time) || time < 0f || _take.LatestAudioPosition > Duration ||
                _take.Marks.Count > 0 && time <= _take.Marks[_take.Marks.Count - 1].Time)
                return;

            _take.Marks.Add(new TimingMark(time, end));
            if (!end)
                _take.Onsets++;
            RefreshRecordButtons();
        }

        void UndoMark()
        {
            if (_take == null || _take.Marks.Count == 0)
                return;
            int index = _take.Marks.Count - 1;
            if (!_take.Marks[index].IsEnd)
                _take.Onsets--;
            _take.Marks.RemoveAt(index);
            RefreshRecordButtons();
        }

        void ApplyTake()
        {
            if (_take == null || _take.Onsets == 0 || _take.HasOpenCue ||
                _take.IsWordTake && _take.Onsets != _take.Limit)
                return;

            List<TextStudioKaraokeLine> updated = new List<TextStudioKaraokeLine>(_lines);
            int index = _take.FirstLine;
            List<TextStudioKaraokeCue> wordCues = _take.IsWordTake
                ? new List<TextStudioKaraokeCue>(_take.Onsets) : null;
            for (int i = 0; i + 1 < _take.Marks.Count; i++)
            {
                TimingMark mark = _take.Marks[i];
                if (mark.IsEnd)
                    continue;
                float end = _take.Marks[i + 1].Time;
                if (wordCues != null)
                {
                    TimedSpan span = _take.Spans[wordCues.Count];
                    wordCues.Add(new TextStudioKaraokeCue(span.Start, span.Length, mark.Time, end));
                }
                else
                {
                    updated[index] = new TextStudioKaraokeLine(_lines[index].Text, mark.Time, end);
                    index++;
                }
            }

            if (wordCues != null)
            {
                TextStudioKaraokeLine line = _lines[index];
                float start = line.EndTime > line.StartTime ? Mathf.Min(line.StartTime, wordCues[0].StartTime) : wordCues[0].StartTime;
                float end = Mathf.Max(line.EndTime, wordCues[wordCues.Count - 1].EndTime);
                updated[index] = new TextStudioKaraokeLine(line.Text, start, end, wordCues);
                index++;
            }
            for (int i = _take.FirstLine; i < index; i++)
            {
                if (CanFitLine(i, updated[i].StartTime, updated[i].EndTime, updated))
                    continue;
                ShowError("The take overlaps an existing lyric line or extends beyond the audio clip.");
                return;
            }

            BeginDraftEdit("Record Karaoke Timing");
            _lines = updated;
            FinishTake();
            SynchronizeWindow();
        }

        bool CanFitLine(int index, float start, float end, List<TextStudioKaraokeLine> lines = null)
        {
            lines ??= _lines;
            float earliest = index == 0 ? 0f : lines[index - 1].EndTime;
            float latest = _clip != null ? _clip.length - _offset : float.MaxValue;
            if (index + 1 < lines.Count && lines[index + 1].EndTime > lines[index + 1].StartTime)
                latest = Mathf.Min(latest, lines[index + 1].StartTime);
            return earliest <= start && start < end && end <= latest;
        }

        void CancelTake()
        {
            FinishTake();
            ShowError(null);
        }

        void FinishTake()
        {
            _take = null;
            _audio?.Pause();
            _wasPlaying = false;
            SetRecordingControls(false);
        }

        void SetRecordingControls(bool recording)
        {
            _authoring?.SetEnabled(!recording);
            _clipField?.SetEnabled(!recording);
            _offsetField?.SetEnabled(!recording);
            RefreshTransport();
            RefreshRecordButtons();
            RefreshStatus();
        }

        void RefreshRecordButtons()
        {
            if (_recordLines == null)
                return;
            bool playMode = EditorApplication.isPlaying;
            _recordPane.style.display = playMode ? DisplayStyle.Flex : DisplayStyle.None;
            if (!playMode)
                return;
            bool selected = _selection >= 0 && _selection < _lines.Count;
            bool canStart = selected && PreviewClip != null && _take == null && (_audio == null || _audio.CanPlay);
            _recordLines.SetEnabled(canStart && _lines[_selection].Cues.Count == 0);
            _recordWords.SetEnabled(canStart && !string.IsNullOrWhiteSpace(_lines[_selection].Text));
            _recordControls.style.display = _take == null ? DisplayStyle.None : DisplayStyle.Flex;

            if (_take == null)
            {
                _takeStatus.text = PreviewClip == null ? "Choose an audio clip to record timing." :
                    !selected ? "Select a lyric line to start recording." :
                    "Start at the playhead. Tap Space for each onset and use End Cue before a pause or after the last lyric.";
                return;
            }

            bool ready = _audio != null && _audio.CanRecord;
            if (ready)
                _take.LatestAudioPosition = _audio.Position;
            _mark.SetEnabled(ready && _take.Onsets < _take.Limit);
            bool canEnd = _take.HasOpenCue && _take.LatestAudioPosition - _offset > _take.Marks[_take.Marks.Count - 1].Time;
            _end.SetEnabled(canEnd);
            _undoMark.SetEnabled(_take.Marks.Count > 0);
            _applyTake.SetEnabled(_take.Onsets > 0 && !_take.HasOpenCue && (!_take.IsWordTake || _take.Onsets == _take.Limit));
            _takeStatus.text = ready ? GetNextMarkLabel() : _audio?.UnavailableReason ?? (_take.LatestAudioPosition < 0f
                ? "Waiting for the audio clock."
                : canEnd ? "Playback stopped. End Cue uses the last verified audio position." : "Apply or cancel the take.");
        }

        string GetNextMarkLabel()
        {
            if (_take.Onsets >= _take.Limit)
                return _take.HasOpenCue ? "End the final cue, then apply the take." : "Apply the take to use these timings.";
            if (!_take.IsWordTake)
                return $"Next line  {_lines[_take.FirstLine + _take.Onsets].Text}";
            TimedSpan span = _take.Spans[_take.Onsets];
            return $"Next word  {SpanText(_lines[_take.FirstLine].Text, span.Start, span.Length)}";
        }
    }
}
