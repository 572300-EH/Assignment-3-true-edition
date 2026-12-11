using System;
using System.Collections.Generic;
using TextStudio.BuiltIns;
using UnityEngine;

namespace TextStudio
{
    /// <summary>Chooses whether to color the active lyric span, keep completed spans colored, or sweep through each span.</summary>
    public enum TextStudioKaraokeHighlightStyle
    {
        CurrentWord,
        ProgressiveHighlight,
        PaintOnSweep
    }

    /// <summary>Follows an AudioSource or a supplied clip position and presents its timed lyrics.</summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TextStudioText))]
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("Text Studio/Animation/Karaoke Player")]
    [HelpURL("https://www.wetzold.com/tools/text-studio/use-cases/karaoke-lyrics/")]
    public sealed class TextStudioKaraokePlayer : MonoBehaviour, ITextStudioExternalEffectSource
    {
        [SerializeField, Tooltip("Lyrics and timings for this song.")]
        TextStudioKaraokeTrack _track;
        [SerializeField, Tooltip("The AudioSource to follow. Karaoke reads its position and leaves its transport settings intact.")]
        AudioSource _audioSource;
        [SerializeField, Tooltip("Show the current word, keep sung words colored, or sweep color across each timed segment.")]
        TextStudioKaraokeHighlightStyle _style;
        [SerializeField, Tooltip("Optional visual that hops to the next timed segment.")]
        TextStudioKaraokeMarker _marker;

        readonly ColorSweepEffect _currentColor = new ColorSweepEffect
        {
            color = new Color32(94, 255, 219, 255),
            softness = 0.21f
        };
        readonly ColorSweepEffect _playedColor = new ColorSweepEffect
        {
            color = new Color32(125, 202, 222, 255)
        };

        TextStudioText _target;
        TextStudioText _presentingTarget;
        TextStudioKaraokeTrack _validatedTrack;
        uint _validatedRevision;
        bool _trackIsValid;
        bool _manualClock;
        float _trackTime;
        IReadOnlyList<TextStudioKaraokeCue> _cues;
        TextStudioTextRange[] _ranges = Array.Empty<TextStudioTextRange>();
        uint _resolvedPlanVersion;
        bool _hasResolvedRanges;
        int _completedCueCount;

        public TextStudioKaraokeTrack Track => _track;
        public AudioSource AudioSource => _audioSource;
        public TextStudioText Target
        {
            get
            {
                if (_target == null) _target = GetComponent<TextStudioText>();
                return _target;
            }
        }
        public TextStudioKaraokeHighlightStyle Style => _style;
        public TextStudioKaraokeMarker Marker
        {
            get => _marker;
            set
            {
                if (_marker == value) return;
                if (_marker != null) _marker.Hide();
                _marker = value;
            }
        }
        public float PlaybackTime { get; private set; }
        public int ActiveLineIndex { get; private set; } = -1;
        public int ActiveCueIndex { get; private set; } = -1;

        bool ITextStudioExternalEffectSource.IsActive =>
            isActiveAndEnabled && _presentingTarget != null && ActiveLineIndex >= 0;

        /// <summary>Sets the lyric track, the playback clock source, and the lyric highlight style.</summary>
        /// <param name="track">Track containing the lyric text and clip-relative timing.</param>
        /// <param name="audioSource">Source to follow when no explicit playback time is supplied.</param>
        /// <param name="style">How to highlight each timed lyric span.</param>
        public void Configure(TextStudioKaraokeTrack track, AudioSource audioSource,
            TextStudioKaraokeHighlightStyle style = TextStudioKaraokeHighlightStyle.CurrentWord)
        {
            if (_track != track || _audioSource != audioSource)
                ReleasePresentation();
            _track = track;
            _audioSource = audioSource;
            _style = style;
            _validatedTrack = null;
            if (_presentingTarget != null) _presentingTarget.ScheduleVisualStateUpdate();
        }

        /// <summary>Supplies an absolute clip position. Use an isolated text object for editor previews.</summary>
        public void SetPlaybackTime(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || !isActiveAndEnabled)
                return;
            _manualClock = true;
            Evaluate(Mathf.Max(0f, seconds));
        }

        /// <summary>Releases a supplied clock and resumes following the configured AudioSource.</summary>
        public void ClearPlaybackTime()
        {
            _manualClock = false;
            ReleasePresentation();
        }

        /// <summary>Reports whether the current primary renderer exposes per-glyph color.</summary>
        public bool SupportsHighlight
        {
            get
            {
                TextStudioText target = Target;
                if (target == null)
                    return false;
                IReadOnlyList<ITextStudioRenderer> renderers = target.Renderers;
                for (int i = 0; i < renderers.Count; i++)
                {
                    ITextStudioRenderer renderer = renderers[i];
                    if (renderer is Behaviour behaviour && (behaviour == null || !behaviour.isActiveAndEnabled))
                        continue;
                    if (renderer is ITextStudioPrimaryOutputOwner owner &&
                        owner.PrimaryOutputOwnership != TextStudioPrimaryOutputOwnership.None &&
                        (renderer.Capabilities & RendererCapabilities.SupportsPerGlyphColor) == 0)
                        return false;
                }
                return true;
            }
        }

        void Update()
        {
            if (_manualClock || !Application.IsPlaying(gameObject))
                return;

            AudioClip clip = _audioSource != null ? _audioSource.clip : null;
            if (clip == null || (_track != null && _track.AudioClip != null && _track.AudioClip != clip))
            {
                ReleasePresentation();
                return;
            }

            int sample = _audioSource.timeSamples;
            if (_audioSource.isPlaying || sample > 0)
                Evaluate(sample / (float)clip.frequency);
            else
                ReleasePresentation();
        }

        void LateUpdate() => RefreshMarker();

        void OnDisable()
        {
            _manualClock = false;
            ReleasePresentation();
        }

        void Evaluate(float seconds)
        {
            float previousTime = PlaybackTime;
            PlaybackTime = seconds;
            TextStudioText target = Target;
            if (target == null || !target.isActiveAndEnabled || _track == null)
            {
                ReleasePresentation();
                return;
            }

            bool changedTrack = _validatedTrack != _track || _validatedRevision != _track.Revision;
            if (changedTrack)
            {
                _validatedTrack = _track;
                _validatedRevision = _track.Revision;
                _trackIsValid = _track.TryValidate(out _);
            }
            if (!_trackIsValid)
            {
                ReleasePresentation();
                return;
            }

            bool targetChanged = _presentingTarget != target;
            if (targetChanged)
            {
                ReleasePresentation();
                PlaybackTime = seconds;
                _presentingTarget = target;
                target.RegisterExternalEffectSource(this);
            }

            _trackTime = seconds - _track.OffsetSeconds;
            int lineIndex = FindLine(_track.Lines, _trackTime);
            TextStudioKaraokeLine line = lineIndex >= 0 ? _track.Lines[lineIndex] : null;
            bool lineChanged = targetChanged || changedTrack || lineIndex != ActiveLineIndex;
            if (lineChanged)
            {
                ActiveLineIndex = lineIndex;
                _cues = line?.Cues;
                _hasResolvedRanges = false;
                target.PresentKaraokeText(this, line?.Text ?? string.Empty);
            }

            int previousCue = ActiveCueIndex;
            int previousCompleted = _completedCueCount;
            _completedCueCount = FindCompletedCues(_cues, _trackTime);
            ActiveCueIndex = _cues != null && _completedCueCount < _cues.Count &&
                _cues[_completedCueCount].StartTime <= _trackTime ? _completedCueCount : -1;

            if (lineChanged || previousCue != ActiveCueIndex || previousCompleted != _completedCueCount ||
                (_style == TextStudioKaraokeHighlightStyle.PaintOnSweep && previousTime != seconds))
                target.ScheduleVisualStateUpdate();
        }

        void ReleasePresentation()
        {
            if (_presentingTarget != null)
            {
                TextStudioText target = _presentingTarget;
                _presentingTarget = null;
                target.UnregisterExternalEffectSource(this);
                target.ReleaseKaraokeText(this);
            }
            if (_marker != null) _marker.Hide();
            PlaybackTime = 0f;
            ActiveLineIndex = -1;
            ActiveCueIndex = -1;
            _completedCueCount = 0;
            _cues = null;
            _hasResolvedRanges = false;
        }

        void ITextStudioExternalEffectSource.Submit(in TextStudioExternalEffectSubmissionContext context)
        {
            if (_presentingTarget == null || _track == null || _validatedTrack != _track ||
                _validatedRevision != _track.Revision || !_presentingTarget.IsPresentingKaraokeText(this) ||
                !context.Plan.IsCreated || ActiveLineIndex < 0 ||
                (uint)ActiveLineIndex >= (uint)_track.Lines.Count)
                return;

            TextStudioKaraokeLine line = _track.Lines[ActiveLineIndex];
            if (context.Plan.TextUnitCount == 0 || !string.Equals(context.Plan.ResolvedText, line.Text, StringComparison.Ordinal))
                return;

            bool paint = _style == TextStudioKaraokeHighlightStyle.PaintOnSweep &&
                TextStudioMotionSettings.Resolve(_presentingTarget.MotionPolicy) != TextStudioMotionPolicy.None;
            if (_cues == null || _cues.Count == 0)
            {
                context.Submit(_currentColor, paint ? Mathf.InverseLerp(line.StartTime, line.EndTime, _trackTime) : 1f);
                return;
            }

            ResolveRanges(in context);
            if (_style != TextStudioKaraokeHighlightStyle.CurrentWord)
            {
                ColorSweepEffect completedColor = _style == TextStudioKaraokeHighlightStyle.PaintOnSweep
                    ? _currentColor
                    : _playedColor;
                for (int i = 0; i < _completedCueCount; i++)
                    if (_ranges[i].HasStart)
                        context.Submit(completedColor, 1f, range: _ranges[i]);
            }

            if (ActiveCueIndex >= 0 && _ranges[ActiveCueIndex].HasStart)
            {
                TextStudioKaraokeCue cue = _cues[ActiveCueIndex];
                float progress = paint ? Mathf.InverseLerp(cue.StartTime, cue.EndTime, _trackTime) : 1f;
                context.Submit(_currentColor, progress, range: _ranges[ActiveCueIndex]);
            }
        }

        /// <summary>Updates the optional marker after the current text layout has been presented.</summary>
        public void RefreshMarker()
        {
            if (_marker == null)
                return;
            TextStudioMotionPolicy motion = _presentingTarget != null
                ? TextStudioMotionSettings.Resolve(_presentingTarget.MotionPolicy)
                : TextStudioMotionPolicy.None;
            if (_presentingTarget == null || !_presentingTarget.IsPresentingKaraokeText(this) ||
                ActiveCueIndex < 0 || !_hasResolvedRanges || !_ranges[ActiveCueIndex].HasStart ||
                motion == TextStudioMotionPolicy.None)
            {
                _marker.Hide();
                return;
            }

            TextStudioTextRange current = _ranges[ActiveCueIndex];
            TextStudioTextRange next = current;
            float travel = 0f;
            int nextIndex = ActiveCueIndex + 1;
            if (nextIndex < _cues.Count && _ranges[nextIndex].HasStart && motion == TextStudioMotionPolicy.Full)
            {
                TextStudioKaraokeCue cue = _cues[ActiveCueIndex];
                float nextStart = _cues[nextIndex].StartTime;
                if (nextStart - cue.EndTime <= 0.025f)
                {
                    float launch = Mathf.Max(cue.StartTime, nextStart - 0.26f);
                    next = _ranges[nextIndex];
                    travel = Mathf.InverseLerp(launch, nextStart, _trackTime);
                }
            }
            _marker.Present(_presentingTarget, in current, in next, travel);
        }

        void ResolveRanges(in TextStudioExternalEffectSubmissionContext context)
        {
            TextStudioPlanView plan = context.Plan;
            if (_hasResolvedRanges && _resolvedPlanVersion == plan.SourceVersion)
                return;
            if (_ranges.Length < _cues.Count)
                Array.Resize(ref _ranges, _cues.Count);
            for (int i = 0; i < _cues.Count; i++)
            {
                TextStudioKaraokeCue cue = _cues[i];
                int start = plan.GetUnitBoundaryForResolvedChar(cue.TextStart);
                int end = plan.GetUnitBoundaryForResolvedChar(cue.TextEnd);
                _ranges[i] = start >= 0 && end > start ? new TextStudioTextRange(start, end) : default;
            }
            _resolvedPlanVersion = plan.SourceVersion;
            _hasResolvedRanges = true;
        }

        static int FindLine(IReadOnlyList<TextStudioKaraokeLine> lines, float time)
        {
            int low = 0;
            int high = lines.Count - 1;
            while (low <= high)
            {
                int middle = low + (high - low) / 2;
                TextStudioKaraokeLine line = lines[middle];
                if (time < line.StartTime)
                    high = middle - 1;
                else if (time >= line.EndTime)
                    low = middle + 1;
                else
                    return middle;
            }
            return -1;
        }

        static int FindCompletedCues(IReadOnlyList<TextStudioKaraokeCue> cues, float time)
        {
            if (cues == null)
                return 0;
            int low = 0;
            int high = cues.Count;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (cues[middle].EndTime <= time)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }
    }
}
