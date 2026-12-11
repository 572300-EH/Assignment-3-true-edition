using TMPro;
using UnityEngine;
using UnityEngine.Splines;

namespace TextStudio.Splines
{
    /// <summary>Controls how units move after the canonical reveal schedule starts them.</summary>
    public enum SplineTravelTiming
    {
        /// <summary>Travel a relative distance across each unit's reveal transition.</summary>
        FollowTransition = 0,
        /// <summary>Travel from an authored path point and allow short routes to arrive early.</summary>
        MinimumPathSpeed = 1,
        /// <summary>Allow the reveal schedule to extend a unit's transition to finish travel at the authored speed.</summary>
        ExtendRevealForPathSpeed = 2
    }

    /// <summary>Composes spline travel and window opacity from the current canonical text frame.</summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SplinePlacementProvider))]
    [AddComponentMenu("Text Studio/Placement/Spline Travel Presentation")]
    public sealed class SplineTravelPresentation : MonoBehaviour, ITextStudioFrameComposer, ITextStudioPathRevealSource
    {
        [SerializeField, Tooltip("Choose a relative travel distance or an authored starting point with a minimum speed.")]
        SplineTravelTiming _timing;

        [SerializeField, Range(0f, 1f), Tooltip("Shared starting point measured in the text's reading direction. Zero is the beginning. Units already behind this point on an open path stay at their resting positions.")]
        float _entryPoint;

        [SerializeField, Range(.01f, 100f), Tooltip("Minimum spline lengths per second of the reveal clock. Units can arrive early, and travel speeds up if needed to reach the resting position before the reveal transition ends.")]
        float _minimumSpeed = 1f;

        [SerializeField, Range(0f, 1f), Tooltip("Distance along the spline used to enter and return during the existing reveal and hide transitions.")]
        float _entryDistance = .2f;

        [SerializeField, Range(-1f, 1f), Tooltip("Shift the specimen along its reading direction without changing reveal, waits or events.")]
        float _pathOffset;

        [SerializeField, Tooltip("Fade text at the edges of a visible interval along the spline.")]
        bool _windowEnabled;

        [SerializeField, Range(0f, 1f), Tooltip("Start of the visible interval in the spline's authored direction.")]
        float _windowStart;

        [SerializeField, Range(0f, 1f), Tooltip("End of the visible interval. Closed splines can wrap across the seam.")]
        float _windowEnd = 1f;

        [SerializeField, Range(0f, .5f), Tooltip("Distance inside each edge used for the fade, measured as a fraction of the spline.")]
        float _windowFeather = .05f;

        SplinePlacementProvider _placement;
        TextStudioText _hub;
        TextStudioExtensionRegistry _registry;
        TextStudioFrameComposerRegistration _registration;
        TextStudioGlyphAuthorityChannels _registeredChannels;
        bool _authorityConflict;

        /// <summary>Chooses phase-bounded travel or opts in to extending the reveal for path arrivals.</summary>
        public SplineTravelTiming Timing
        {
            get => _timing;
            set
            {
                SplineTravelTiming timing = value == SplineTravelTiming.MinimumPathSpeed ||
                    value == SplineTravelTiming.ExtendRevealForPathSpeed
                    ? value : SplineTravelTiming.FollowTransition;
                if (_timing == timing) return;
                _timing = timing;
                Refresh();
            }
        }

        /// <summary>Shared entry point as a normalized parameter in the text's reading direction.</summary>
        public float EntryPoint
        {
            get => _entryPoint;
            set => SetValue(ref _entryPoint, ClampFinite(value, 0f, 1f));
        }

        /// <summary>Minimum normalized spline lengths traveled per second of the canonical reveal clock.</summary>
        public float MinimumSpeed
        {
            get => _minimumSpeed;
            set => SetValue(ref _minimumSpeed, ClampFinite(value, .01f, 100f, 1f));
        }

        public float EntryDistance
        {
            get => _entryDistance;
            set => SetValue(ref _entryDistance, ClampFinite(value, 0f, 1f));
        }

        public float PathOffset
        {
            get => _pathOffset;
            set => SetValue(ref _pathOffset, ClampFinite(value, -1f, 1f));
        }

        public bool WindowEnabled
        {
            get => _windowEnabled;
            set
            {
                if (_windowEnabled == value) return;
                _windowEnabled = value;
                Refresh();
            }
        }

        public float WindowStart
        {
            get => _windowStart;
            set => SetValue(ref _windowStart, ClampFinite(value, 0f, 1f));
        }

        public float WindowEnd
        {
            get => _windowEnd;
            set => SetValue(ref _windowEnd, ClampFinite(value, 0f, 1f, 1f));
        }

        public float WindowFeather
        {
            get => _windowFeather;
            set => SetValue(ref _windowFeather, ClampFinite(value, 0f, .5f));
        }

        /// <summary>Returns the reason the optional presentation cannot run on the current target.</summary>
        public string ReadinessMessage => GetRouteIssue() ??
            (_authorityConflict ? "Another presentation owns the required glyph channels." : string.Empty);

        bool ITextStudioFrameComposer.IsActive => isActiveAndEnabled && HasPresentation && GetRouteIssue() == null;
        int ITextStudioFrameComposer.Order => 0;

        bool ExtendsReveal => _timing == SplineTravelTiming.ExtendRevealForPathSpeed;
        bool UsesPathSpeed => _timing == SplineTravelTiming.MinimumPathSpeed || ExtendsReveal;

        bool ITextStudioPathRevealSource.TryGetPathRevealRevision(out uint revision)
        {
            revision = 0;
            if (!ExtendsReveal || !_placement.TryGetSpline(out Spline spline))
                return false;

            unchecked
            {
                revision = (uint)_entryPoint.GetHashCode();
                revision = revision * 31u + (uint)_minimumSpeed.GetHashCode();
                revision = revision * 31u + (uint)_placement.Fill.GetHashCode();
                revision = revision * 31u + (uint)_placement.StartOffset.GetHashCode();
                revision = revision * 31u + (uint)_placement.Spacing;
                revision = revision * 31u + (_placement.Reverse ? 1u : 0u);
                revision = revision * 31u + (spline.Closed ? 1u : 0u);
                revision = revision * 31u + (spline.GetLength() > 0f ? 1u : 0u);
            }
            return true;
        }

        float ITextStudioPathRevealSource.GetMinimumAppearanceDuration(int unitIndex, in GlyphPlacement placement)
        {
            if (!_placement.TryGetSpline(out Spline spline))
                return 0f;
            float direction = _placement.Reverse ? -1f : 1f;
            float rest = _placement.ResolveSplineParameter(placement.pathProgress, spline.Closed);
            return GetTravelDistance(rest, direction, spline.Closed) / _minimumSpeed;
        }
        bool HasTravel => UsesPathSpeed || _entryDistance > 0f || _pathOffset != 0f;
        bool HasPresentation => HasTravel || _windowEnabled;

        void OnEnable()
        {
            _hub = GetComponent<TextStudioText>();
            _placement = GetComponent<SplinePlacementProvider>();
            Refresh();
        }

        void Update() => SyncRegistration();

        void OnDisable()
        {
            ReleaseRegistration();
            if (_hub != null)
                _hub.SchedulePlacementRefresh();
        }

        void OnValidate()
        {
            _entryPoint = ClampFinite(_entryPoint, 0f, 1f);
            _minimumSpeed = ClampFinite(_minimumSpeed, .01f, 100f, 1f);
            _entryDistance = ClampFinite(_entryDistance, 0f, 1f);
            _pathOffset = ClampFinite(_pathOffset, -1f, 1f);
            _windowStart = ClampFinite(_windowStart, 0f, 1f);
            _windowEnd = ClampFinite(_windowEnd, 0f, 1f, 1f);
            _windowFeather = ClampFinite(_windowFeather, 0f, .5f);
            // Registration is a main-thread lifecycle operation, handled by Update.
            if (_hub != null)
                _hub.SchedulePlacementRefresh();
        }

        void SetValue(ref float field, float value)
        {
            if (field == value) return;
            field = value;
            Refresh();
        }

        void Refresh()
        {
            SyncRegistration();
            if (_hub != null)
                _hub.SchedulePlacementRefresh();
        }

        void SyncRegistration()
        {
            if (!isActiveAndEnabled || !HasPresentation || GetRouteIssue() != null)
            {
                ReleaseRegistration();
                return;
            }

            TextStudioGlyphAuthorityChannels channels = TextStudioGlyphAuthorityChannels.None;
            if (HasTravel) channels |= TextStudioGlyphAuthorityChannels.Transform;
            if (_windowEnabled) channels |= TextStudioGlyphAuthorityChannels.VisualResponse;
            if (_registry != null && _registeredChannels == channels &&
                _registry.IsFrameComposerRegistrationCurrent(_registration))
                return;

            ReleaseRegistration();
            _registry = _hub.Extensions;
            TextStudioFrameTarget target = _hub.TextBackendFrameTarget;
            TextStudioGlyphAuthorityRequest authority = TextStudioGlyphAuthorityRequest.WholeTarget(channels);
            _authorityConflict = !_registry.TryRegisterFrameComposer(in target, this, in authority, out _registration, out _);
            if (_registration.IsValid)
            {
                _registeredChannels = channels;
                _hub.SchedulePlacementRefresh();
            }
        }

        void ReleaseRegistration()
        {
            if (_registry != null && _registration.IsValid)
            {
                _registry.UnregisterFrameComposer(_registration);
                if (_hub != null)
                    _hub.SchedulePlacementRefresh();
            }
            _registration = default;
            _registeredChannels = TextStudioGlyphAuthorityChannels.None;
            _registry = null;
            _authorityConflict = false;
        }

        string GetRouteIssue()
        {
            if (_hub == null || _placement == null || !_placement.isActiveAndEnabled ||
                !_hub.isActiveAndEnabled || _hub.PlacementMode != PlacementMode.Spline ||
                !_placement.TryGetSpline(out _))
                return "Select Spline placement and assign a valid spline to this text.";
            IPlacementStrategy selected = null;
            for (int index = 0; index < _hub.PlacementStrategies.Count; index++)
            {
                IPlacementStrategy strategy = _hub.PlacementStrategies[index];
                if (strategy == null || strategy is UnityEngine.Object unityObject && unityObject == null ||
                    strategy.Mode != PlacementMode.Spline || strategy is Behaviour behaviour && !behaviour.isActiveAndEnabled)
                    continue;
                selected = strategy;
                break;
            }
            if (!ReferenceEquals(selected, _placement))
                return "Use the Unity Splines placement provider on this text.";
            if (_hub.UsesCustomTextBackend || _hub.TMPText == null || _hub.Renderers.Count > 0)
                return "Travel and visibility are available on native TextMeshPro output without an external renderer.";
            if (TextStudioWritingRenderer.RequiresWritingMaterial(_hub.CompiledPlan, _hub.CompiledWritingStyle))
                return "Travel and visibility are unavailable while Writing owns the glyph geometry.";
            switch (_hub.ActiveAppearancePoseLimit)
            {
                case TextStudioAppearancePoseLimit.WorldBatch:
                    return "Travel and visibility are unavailable on 2D Appearance drawn by a World Batch Group.";
                case TextStudioAppearancePoseLimit.ExactLens:
                    return "Travel and visibility are unavailable on 2D Appearance composited with the exact Lens Magnifier.";
                case TextStudioAppearancePoseLimit.ConnectedDecorations:
                case TextStudioAppearancePoseLimit.SkipInkLine:
                    return "Travel and visibility are unavailable while the Appearance draws lines, plates or borders that span several glyphs.";
            }
            const FontStyles unsupported = FontStyles.Underline | FontStyles.Strikethrough | FontStyles.Highlight;
            if ((_hub.TMPText.fontStyle & unsupported) != 0 || _hub.CompiledPlan?.CharDecorations != null)
                return "Travel and visibility are unavailable while the text uses connected decorations.";
            return null;
        }

        void ITextStudioFrameComposer.Compose(in TextStudioFrameCompositionContext context,
            in TextStudioGlyphStateWriter glyphs, in TextStudioRenderDirectiveWriter renderProperties)
        {
            TextStudioFrame frame = context.Frame;
            if (frame.PlacementMode != PlacementMode.Spline || !_placement.TryGetSpline(out Spline spline))
                return;

            bool closed = spline.Closed;
            bool moving = HasTravel && frame.MotionPolicy != TextStudioMotionPolicy.Reduced &&
                frame.MotionPolicy != TextStudioMotionPolicy.None;
            Matrix4x4 toText = moving
                ? transform.worldToLocalMatrix * _placement.SplineContainer.transform.localToWorldMatrix
                : Matrix4x4.identity;
            float direction = _placement.Reverse ? -1f : 1f;
            bool useSpeed = moving && UsesPathSpeed;
            float minimumTravelPerPhase = useSpeed ? _minimumSpeed * _hub.RevealAppearanceDuration : 0f;
            int count = Mathf.Min(glyphs.Count, frame.PlacementCount);
            for (int index = 0; index < count; index++)
            {
                float rest = _placement.ResolveSplineParameter(frame.Placements[index].pathProgress, closed);
                float requested = rest;
                if (moving)
                {
                    TextStudioGlyphTransition transition = frame.Transitions.GetGlyph(index);
                    if (useSpeed)
                    {
                        float travelPerPhase = ExtendsReveal
                            ? _minimumSpeed * transition.AppearanceDuration
                            : minimumTravelPerPhase;
                        requested = ResolveSpeedPosition(rest, direction, closed, in transition, travelPerPhase)
                            + direction * _pathOffset;
                    }
                    else
                    {
                        float coverage = transition.Visible ? transition.RevealProgress * (1f - transition.HideProgress) : 0f;
                        requested += direction * (_pathOffset - _entryDistance * (1f - coverage));
                    }
                    float sample = closed ? Mathf.Repeat(requested, 1f) : Mathf.Clamp01(requested);
                    if (sample != rest && glyphs.TryGetState(index, out TextStudioGlyphInstanceState glyph))
                    {
                        Vector3 delta = (Vector3)(SplineUtility.EvaluatePosition(spline, sample) -
                            SplineUtility.EvaluatePosition(spline, rest));
                        TextStudioGlyphPose pose = new TextStudioGlyphPose(glyph.position + toText.MultiplyVector(delta),
                            glyph.rotation, glyph.scale);
                        glyphs.ApplyPose(index, in pose);
                    }
                }
                if (_windowEnabled)
                {
                    float alpha = EvaluateWindow(requested, closed);
                    if (alpha < 1f)
                    {
                        TextStudioGlyphVisualResponse response = new TextStudioGlyphVisualResponse(
                            TextStudioGlyphVisualResponseChannels.Alpha, default, alpha, Vector3.one);
                        glyphs.ApplyVisualResponse(index, in response);
                    }
                }
            }
        }

        float ResolveSpeedPosition(float rest, float direction, bool closed, in TextStudioGlyphTransition transition,
            float minimumTravelPerPhase)
        {
            float distance = GetTravelDistance(rest, direction, closed);
            float entry = rest - direction * distance;
            if (!transition.Visible || distance <= 0f)
                return entry;

            // RevealProgress freezes at hide start. Reusing that value starts the return from the
            // same path pose even when a unit arrived early or was interrupted while traveling.
            float speedDistance = minimumTravelPerPhase * transition.RevealProgress;
            float scheduledDistance = distance * transition.RevealProgress;
            float traveled = Mathf.Min(distance, Mathf.Max(speedDistance, scheduledDistance));
            return entry + direction * (traveled * (1f - transition.HideProgress));
        }

        float GetTravelDistance(float rest, float direction, bool closed)
        {
            float anchor = direction < 0f ? 1f - _entryPoint : _entryPoint;
            float distance = (rest - anchor) * direction;
            return closed ? Mathf.Repeat(distance, 1f) : Mathf.Max(0f, distance);
        }

        float EvaluateWindow(float position, bool closed)
        {
            if (closed && _windowStart == 0f && _windowEnd == 1f)
                return 1f;
            float length = _windowEnd - _windowStart;
            float progress = position - _windowStart;
            if (closed)
            {
                length = Mathf.Repeat(length, 1f);
                progress = Mathf.Repeat(progress, 1f);
            }
            if (length <= 0f || progress < 0f || progress > length)
                return 0f;
            float feather = Mathf.Min(_windowFeather, length * .5f);
            return feather > 0f
                ? Mathf.SmoothStep(0f, 1f, Mathf.Min(progress, length - progress) / feather)
                : 1f;
        }

        static float ClampFinite(float value, float min, float max, float fallback = 0f) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);
    }
}
