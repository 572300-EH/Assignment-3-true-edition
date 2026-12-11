using System;
using System.Collections.Generic;
using System.Text;
using TextStudio.BuiltIns;
using UnityEditor;
using UnityEngine;

namespace TextStudio.Editor
{
    /// <summary>Editor-owned playback of qualified reaction commands against an isolated text schedule.</summary>
#if UNITY_6000_7_OR_NEWER
    // Preview resources are disposed explicitly before entering Play Mode and on editor shutdown.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal sealed class TextStudioReactionPreviewSession : IDisposable
    {
        static readonly HashSet<TextStudioReactionPreviewSession> s_active =
            new HashSet<TextStudioReactionPreviewSession>();

        static TextStudioReactionPreviewSession()
        {
            AssemblyReloadEvents.beforeAssemblyReload += DisposeAll;
            EditorApplication.quitting += DisposeAll;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode) DisposeAll();
            };
        }

        static void DisposeAll()
        {
            if (s_active.Count == 0) return;
            TextStudioReactionPreviewSession[] sessions = new TextStudioReactionPreviewSession[s_active.Count];
            s_active.CopyTo(sessions);
            for (int i = 0; i < sessions.Length; i++)
                try { sessions[i].Dispose(); }
                catch (Exception exception) { Debug.LogException(exception); }
        }

        sealed class OutputLedger : ITextStudioReactionCaptureProvider,
            ITextStudioReactionVisualOutputProvider
        {
            readonly bool[] _active;
            readonly uint[] _versions;
            readonly int[] _units;
            readonly bool[] _geometry;
            readonly TextStudioReactionAnchor?[] _anchors;
            readonly TextStudioReactionVisualSample[] _samples;

            internal OutputLedger(int capacity, TextStudioReactionAnchor?[] anchors)
            {
                _active = new bool[capacity];
                _versions = new uint[capacity];
                _units = new int[capacity];
                _geometry = new bool[capacity];
                _samples = new TextStudioReactionVisualSample[capacity];
                _anchors = anchors;
            }

            internal int ActiveCount { get; private set; }
            internal int Capacity => _active.Length;

            public TextStudioReactionCaptureCapability QuerySupport(
                in TextStudioReactionCaptureRequest request) =>
                request.Intent == TextStudioReactionCaptureIntent.Copy &&
                (request.Resources & ~(TextStudioReactionResourceClass.GlyphGeometry |
                    TextStudioReactionResourceClass.MaterialState)) == 0
                    ? new TextStudioReactionCaptureCapability(TextStudioReactionCaptureSupport.Exact)
                    : TextStudioReactionCaptureCapability.Unsupported(
                        "This preview only owns copied glyph geometry and material state.");

            public bool TryCapture(in TextStudioReactionCaptureRequest request,
                out TextStudioReactionLease lease)
            {
                lease = default;
                if (!QuerySupport(in request).IsSupported) return false;
                for (int slot = 0; slot < _active.Length; slot++)
                {
                    if (_active[slot]) continue;
                    _active[slot] = true;
                    unchecked { _versions[slot]++; }
                    if (_versions[slot] == 0) _versions[slot] = 1;
                    _units[slot] = request.Context.UnitIndex;
                    _geometry[slot] = request.Resources != TextStudioReactionResourceClass.None;
                    _samples[slot] = default;
                    ActiveCount++;
                    lease = new TextStudioReactionLease(this, slot, _versions[slot]);
                    return true;
                }
                return false;
            }

            public bool TryGetAnchor(int slot, uint version, out TextStudioReactionAnchor anchor)
            {
                anchor = default;
                if (!IsCurrent(slot, version)) return false;
                if (_geometry[slot]) return true;
                return TryResolveAnchor(_units[slot], out anchor);
            }

            internal bool TryResolveAnchor(int unit, out TextStudioReactionAnchor anchor)
            {
                anchor = default;
                if (_anchors == null || (uint)unit >= (uint)_anchors.Length ||
                    !_anchors[unit].HasValue) return false;
                anchor = _anchors[unit].Value;
                return true;
            }

            public bool TrySubmit(int slot, uint version,
                in TextStudioReactionVisualSample sample)
            {
                if (!IsCurrent(slot, version)) return false;
                _samples[slot] = sample;
                return true;
            }

            public void Release(int slot, uint version)
            {
                if (!IsCurrent(slot, version)) return;
                _active[slot] = false;
                _samples[slot] = default;
                ActiveCount--;
            }

            internal bool TryGet(int slot, out int unit,
                out TextStudioReactionVisualSample sample)
            {
                if (slot >= 0 && slot < _active.Length && _active[slot] && _geometry[slot])
                {
                    unit = _units[slot];
                    sample = _samples[slot];
                    return true;
                }
                unit = -1;
                sample = default;
                return false;
            }

            internal void Clear()
            {
                for (int i = 0; i < _active.Length; i++)
                {
                    _active[i] = false;
                    _samples[i] = default;
                    unchecked { _versions[i]++; }
                    if (_versions[i] == 0) _versions[i] = 1;
                }
                ActiveCount = 0;
            }

            bool IsCurrent(int slot, uint version) =>
                slot >= 0 && slot < _active.Length && _active[slot] &&
                _versions[slot] == version;
        }

        sealed class PreviewHost : ITextStudioReactionActionHost, ITextStudioReactionUIParticleHost
        {
            readonly OutputLedger _outputs;
            readonly TextStudioReactionPreviewParticles _particles;
            internal PreviewHost(OutputLedger outputs, TextStudioMotionPolicy motionPolicy,
                TextStudioReactionPreviewParticles particles)
            {
                _outputs = outputs;
                _particles = particles;
                MotionPolicy = motionPolicy;
            }

            public TextStudioReactionActionRequirements Capabilities =>
                TextStudioReactionActionRequirements.RetainedGeometry |
                (_particles == null ? TextStudioReactionActionRequirements.None :
                    TextStudioReactionActionRequirements.RetainedAnchor |
                    TextStudioReactionActionRequirements.LiveAnchor |
                    TextStudioReactionActionRequirements.UISpriteParticles);
            public TextStudioMotionPolicy MotionPolicy { get; }
            public bool TryGetReactionAnchor(in TextStudioReactionContext context,
                out TextStudioReactionAnchor anchor) =>
                _outputs.TryResolveAnchor(context.UnitIndex, out anchor);
            public int ResolveReactionTargetSlot(string key) => -1;
            public bool TryGetReactionTarget(int slot, out TextStudioReactionAnchor anchor)
            {
                anchor = default;
                return false;
            }
            public bool TryGetReactionTarget(string key, out TextStudioReactionAnchor anchor)
            {
                anchor = default;
                return false;
            }
            public bool TryCaptureReactionOutput(in TextStudioReactionCaptureRequest request,
                out TextStudioReactionLease lease) => _outputs.TryCapture(in request, out lease);
            public bool CanAcquireReactionUIParticles(int count) =>
                _particles != null && _particles.CanAcquire(count);
            public bool TryAcquireReactionUIParticles(in TextStudioReactionAnchor anchor,
                int count, out TextStudioReactionUIParticleLease lease)
            {
                lease = default;
                return _particles != null && _particles.TryAcquire(in anchor, count, out lease);
            }
        }

        internal const int TimedSamplesPerSecond = 120;
        const int MaximumTimedUnits = 64;
        const int MaximumTimedSourceLength = 1024;
        const int InputAdvanceTicks = TimedSamplesPerSecond / 2;
        static readonly ITextStudioAction[] s_safeWaitActions =
        {
            BuiltInActions.Wait,
            BuiltInActions.WaitForInput
        };
        static readonly char[] s_cueNameDelimiters = { '=', ' ', '\t', '\r', '\n', '/', '>' };
        const float MaximumTimedSeconds = 8f;
        readonly RevealMode _timedMode;
        readonly TextStudioSequenceOrder _timedOrder;
        int _timedTick;
        int _timedEndTick;
        int _inputAdvanceTick = -1;
        TextStudioEditModeActionRunner _waitRunner;
        internal bool IsTimedReveal { get; }
        internal float TimedDuration => _timedEndTick / (float)TimedSamplesPerSecond;

        readonly TextStudioReactionLayer[] _layers;
        readonly TextStudioReactionActionAsset[] _ownedActions;
        readonly string _beforeText;
        readonly string _afterText;
        readonly int _capacity;
        readonly uint _seed;
        readonly TextStudioMotionPolicy _motionPolicy;
        TextStudioReactionAnchor?[] _particleAnchors;
        GlyphPlacement[] _timedPlacements;
        TextStudioReactionPreviewParticles _particles;
        Texture2D _ownedAnimationTexture;
        TextStudioRuntimeCore _core;
        OutputLedger _outputs;
        TextStudioCompiledPlan _beforePlan;
        TextStudioCompiledPlan _afterPlan;
        bool[] _outgoingChanged;
        float _time;
        bool _disposed;

        TextStudioReactionPreviewSession(TextStudioReactionLayer[] layers,
            TextStudioReactionActionAsset[] ownedActions, int capacity, uint seed,
            string beforeText, string afterText, TextStudioMotionPolicy motionPolicy,
            bool timedReveal, RevealMode timedMode, TextStudioSequenceOrder timedOrder)
        {
            IsTimedReveal = timedReveal;
            _timedMode = timedMode;
            _timedOrder = timedOrder;
            _layers = layers;
            _ownedActions = ownedActions;
            _capacity = capacity;
            _seed = seed;
            _beforeText = beforeText;
            _afterText = afterText;
            _motionPolicy = motionPolicy;
            try { Rebuild(); }
            catch
            {
                ReleaseRuntime();
                throw;
            }
            s_active.Add(this);
        }

        internal static bool TryCreate(IReadOnlyList<TextStudioReactionLayer> source,
            int capacity, uint seed, string beforeText, string afterText,
            TextStudioMotionPolicy motionPolicy, string soloLayerId,
            out TextStudioReactionPreviewSession session, out string reason)
        {
            return TryCreate(source, capacity, seed, beforeText, afterText,
                motionPolicy, soloLayerId, 1f, out session, out reason);
        }

        internal static bool TryCreate(IReadOnlyList<TextStudioReactionLayer> source,
            int capacity, uint seed, string beforeText, string afterText,
            TextStudioMotionPolicy motionPolicy, string soloLayerId,
            float intensityScale,
            out TextStudioReactionPreviewSession session, out string reason,
            RevealMode timedMode = RevealMode.ByLetter,
            TextStudioSequenceOrder timedOrder = TextStudioSequenceOrder.Forward)
        {
            session = null;
            reason = null;
            if (Application.isPlaying)
            {
                reason = "The isolated editor preview is available only in Edit Mode.";
                return false;
            }
            if (!CanPreview(source, soloLayerId, out reason, out bool timedReveal)) return false;
            if (capacity < 1 || capacity > 4096 || string.IsNullOrEmpty(afterText) ||
                (!timedReveal && (string.IsNullOrEmpty(beforeText) ||
                    string.Equals(beforeText, afterText, StringComparison.Ordinal))) ||
                float.IsNaN(intensityScale) || float.IsInfinity(intensityScale) ||
                intensityScale < 0f || intensityScale > 1f)
            {
                reason = timedReveal ? "Enter text to reveal." :
                    "Choose a valid reaction stack and two different text samples.";
                return false;
            }

            if (timedReveal && (timedMode != RevealMode.ByLetter && timedMode != RevealMode.ByWord ||
                !Enum.IsDefined(typeof(TextStudioSequenceOrder), timedOrder)))
            {
                reason = "Choose letter or word reveal and a supported sequence order.";
                return false;
            }
            bool soloExists = HasEnabledSolo(source, soloLayerId);
            TextStudioReactionLayer[] layers = TextStudioReactionLayer.CloneStack(source);
            List<TextStudioReactionActionAsset> owned = new List<TextStudioReactionActionAsset>();
            int eligible = 0;
            try
            {
                for (int i = 0; i < layers.Length; i++)
                {
                    TextStudioReactionLayer layer = layers[i];
                    if (layer == null) continue;
                    if (!layer.Enabled || soloExists && source[i].Id != soloLayerId)
                    {
                        layer.Enabled = false;
                        continue;
                    }
                    TextStudioReactionActionAsset action = layer.CustomAction;
                    if (!action.TryCompile(out ITextStudioReactionCommand command,
                            out string error) || command == null ||
                        command.PreviewCapability != TextStudioReactionPreviewCapability.DeterministicSeek &&
                        !IsQualifiedSpriteCommand(action, command))
                    {
                        reason = "Layer '" + layer.Name + "' cannot seek safely: " + error;
                        return false;
                    }
                    // Recipe seeds include the layer ID. Duplication creates new IDs, but a
                    // preview or export snapshot must preserve the authored random sequence.
                    layer.Id = source[i].Id;
                    TextStudioReactionActionAsset copy = UnityEngine.Object.Instantiate(action);
                    copy.hideFlags = HideFlags.HideAndDontSave;
                    owned.Add(copy);
                    layer.CustomAction = copy;
                    layer.Intensity *= intensityScale;
                    eligible++;
                }
                if (eligible == 0)
                {
                    reason = "No enabled retained-motion reaction is available to preview.";
                    return false;
                }
                session = new TextStudioReactionPreviewSession(layers, owned.ToArray(),
                    capacity, seed == 0 ? 1u : seed, beforeText, afterText, motionPolicy,
                    timedReveal, timedMode, timedOrder);
                return true;
            }
            catch (Exception exception)
            {
                reason = "The isolated reaction preview could not start: " + exception.Message;
                return false;
            }
            finally
            {
                if (session == null)
                    for (int i = 0; i < owned.Count; i++)
                        if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
            }
        }

        internal static bool CanPreview(IReadOnlyList<TextStudioReactionLayer> source,
            string soloLayerId, out string reason) =>
            CanPreview(source, soloLayerId, out reason, out _);

        internal static bool CanPreview(IReadOnlyList<TextStudioReactionLayer> source,
            string soloLayerId, out string reason, out bool timedReveal)
        {
            timedReveal = false;
            reason = null;
            if (source == null || source.Count == 0)
            {
                reason = "Add a reaction to preview.";
                return false;
            }
            bool soloExists = HasEnabledSolo(source, soloLayerId);
            int eligible = 0;
            int spriteLayers = 0;
            for (int i = 0; i < source.Count; i++)
            {
                TextStudioReactionLayer layer = source[i];
                if (layer == null || !layer.Enabled || soloExists && layer.Id != soloLayerId)
                    continue;
                TextStudioReactionActionAsset action = layer.CustomAction;
                bool sprite = action is TextStudioReactionSpriteParticlesActionAsset;
                bool outgoing = layer.When == TextStudioReactionTrigger.TextChanged &&
                                layer.Which == TextStudioReactionTarget.ChangedOutgoingUnits;
                bool reveal = sprite && layer.When == TextStudioReactionTrigger.UnitRevealed &&
                              layer.Which == TextStudioReactionTarget.EventUnit;
                if (layer.Action != TextStudioReactionAction.Custom ||
                    (!outgoing && !reveal) ||
                    !string.IsNullOrEmpty(layer.DependsOnId) ||
                    action == null ||
                    action.GetType() != typeof(TextStudioReactionMotionActionAsset) &&
                    action.GetType() != typeof(TextStudioReactionBallisticMotionActionAsset) &&
                    !CanPreviewSprite(action))
                {
                    reason = "Layer '" + layer.Name +
                        "' is Play Mode-only for this isolated preview.";
                    return false;
                }
                if (sprite && (!string.IsNullOrEmpty(layer.EnabledInputKey) ||
                               !string.IsNullOrEmpty(layer.TriggerName)))
                {
                    reason = "Sprite particle preview needs an unconditional trigger.";
                    return false;
                }
                if (sprite && ++spriteLayers > 1)
                {
                    reason = "Solo one Sprite Particles layer to preview its captured anchors.";
                    return false;
                }
                timedReveal |= reveal;
                eligible++;
            }
            if (timedReveal && eligible != 1)
            {
                reason = "Solo the Unit Revealed sprite layer to preview its timed sequence.";
                return false;
            }
            if (eligible > 0) return true;
            reason = "Enable a captured outgoing or Unit Revealed sprite reaction to preview.";
            return false;
        }

        static bool HasEnabledSolo(IReadOnlyList<TextStudioReactionLayer> source,
            string soloLayerId)
        {
            if (string.IsNullOrEmpty(soloLayerId)) return false;
            for (int i = 0; i < source.Count; i++)
                if (source[i] != null && source[i].Enabled && source[i].Id == soloLayerId)
                    return true;
            return false;
        }

        static bool CanPreviewSprite(TextStudioReactionActionAsset action) =>
            action is TextStudioReactionSpriteParticlesActionAsset &&
            action.TryCompile(out ITextStudioReactionCommand command, out _) &&
            IsQualifiedSpriteCommand(action, command);

        static bool IsQualifiedSpriteCommand(TextStudioReactionActionAsset action,
            ITextStudioReactionCommand command) =>
            action is TextStudioReactionSpriteParticlesActionAsset &&
            command is ITextStudioReactionTriggerAnchorCommand anchors &&
            anchors.CaptureTriggerAnchor;

        internal bool HasParticleActions
        {
            get
            {
                for (int i = 0; i < _ownedActions.Length; i++)
                    if (_ownedActions[i] is TextStudioReactionSpriteParticlesActionAsset) return true;
                return false;
            }
        }

        internal GlyphPlacement[] CopyTimedPlacements() =>
            _timedPlacements == null ? null : (GlyphPlacement[])_timedPlacements.Clone();

        internal bool SupportsStaticPlacement => IsTimedReveal &&
            _ownedActions.Length == 1 &&
            _ownedActions[0] is TextStudioReactionSpriteParticlesActionAsset particles &&
            particles.SpawnShape == TextStudioReactionSpriteSpawnShape.ReactionAnchor &&
            particles.SimulationSpace == TextStudioReactionSpriteSimulationSpace.Local;

        internal void SetTimedPlacements(GlyphPlacement[] placements)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TextStudioReactionPreviewSession));
            if (!SupportsStaticPlacement || placements.Length != _afterPlan.VisibleGlyphCount)
                throw new InvalidOperationException("Static spline preview requires local particles at the captured reaction anchor.");
            _timedPlacements = (GlyphPlacement[])placements.Clone();
        }

        internal void SetParticleAnchors(TextStudioReactionAnchor?[] anchors)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TextStudioReactionPreviewSession));
            if (!HasParticleActions) return;
            if (!IsTimedReveal &&
                (!string.Equals(_beforePlan.DisplayText, _beforeText, StringComparison.Ordinal) ||
                 !string.Equals(_afterPlan.DisplayText, _afterText, StringComparison.Ordinal)))
                throw new InvalidOperationException(
                    "Sprite particle preview currently supports plain replacement text with captured native anchors.");
            if (anchors == null || anchors.Length !=
                (IsTimedReveal ? _afterPlan.VisibleGlyphCount : _outgoingChanged.Length))
                throw new ArgumentException("A particle preview needs its own native source layout.", nameof(anchors));
            for (int unit = 0; unit < anchors.Length; unit++)
                if ((IsTimedReveal || _outgoingChanged[unit]) && !anchors[unit].HasValue)
                    throw new InvalidOperationException(
                        "Particle preview needs a native anchor for each unit that can emit.");
            _particleAnchors = (TextStudioReactionAnchor?[])anchors.Clone();
            Rebuild();
        }

        internal TextStudioReactionPreviewParticles.Frame GetParticleOutput(int slot) =>
            _particles?.GetActive(slot);

        internal int ActiveOutputCount => _outputs?.ActiveCount ?? 0;
        internal int OutputCapacity => _outputs?.Capacity ?? 0;
        internal float Time => _time;
        internal TextStudioCompiledPlan BeforePlan => _beforePlan;
        internal TextStudioCompiledPlan AfterPlan => _afterPlan;
        internal bool IsRevealed(int unit) => _core != null && _core.Reveal.IsGlyphRevealed(unit);
        internal bool IsOutgoingChanged(int unit) =>
            _outgoingChanged != null && unit >= 0 && unit < _outgoingChanged.Length &&
            _outgoingChanged[unit];

        internal bool TryGetOutput(int slot, out int unit,
            out TextStudioReactionVisualSample sample)
        {
            if (_disposed || _outputs == null)
            {
                unit = -1;
                sample = default;
                return false;
            }
            return _outputs.TryGet(slot, out unit, out sample);
        }

        internal TextStudioReactionPreviewSession CreateAnimationSnapshot()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TextStudioReactionPreviewSession));
            if (!HasParticleActions)
                throw new InvalidOperationException("Animation export requires a qualified sprite particle preview.");
            // The visible session already owns the edited recipe, seed, solo choice and intensity.
            // Copy that snapshot so the export can outlive its inspector and reset independently.
            if (!TryCreate(_layers, _capacity, _seed, _beforeText, _afterText, _motionPolicy,
                    null, 1f, out TextStudioReactionPreviewSession snapshot, out string reason,
                    _timedMode, _timedOrder))
                throw new InvalidOperationException(reason);
            try
            {
                snapshot._timedPlacements = CopyTimedPlacements();
                foreach (TextStudioReactionActionAsset action in snapshot._ownedActions)
                {
                    if (!(action is TextStudioReactionSpriteParticlesActionAsset particles)) continue;
                    snapshot._ownedAnimationTexture = UnityEngine.Object.Instantiate(particles.Texture);
                    snapshot._ownedAnimationTexture.hideFlags = HideFlags.HideAndDontSave;
                    particles.SetOwnedPreviewTexture(snapshot._ownedAnimationTexture);
                    break;
                }
                return snapshot;
            }
            catch
            {
                snapshot.Dispose();
                throw;
            }
        }

        internal void ResetEvaluation()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TextStudioReactionPreviewSession));
            Rebuild();
        }

        internal void Seek(float seconds)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TextStudioReactionPreviewSession));
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            try
            {
                if (IsTimedReveal)
                {
                    SeekTimedReveal(seconds);
                    return;
                }
                if (seconds < _time) Rebuild();
                if (seconds == _time) return;
                _core.TickReveal(seconds - _time, false);
                _time = seconds;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void Rebuild()
        {
            ReleaseRuntime();
            TextStudioRegistry.EnsureInitialized();
            _outputs = new OutputLedger(_capacity, _particleAnchors);
            _particles = _particleAnchors == null ? null : new TextStudioReactionPreviewParticles();
            if (IsTimedReveal)
            {
                RebuildTimedReveal();
                return;
            }
            TextStudioPipeline sourcePipeline = new TextStudioPipeline();
            sourcePipeline.Process(new StringTextSource(_beforeText));
            _beforePlan = sourcePipeline.Plan;
            _core = new TextStudioRuntimeCore();
            _core.Configure(RevealMode.Instant, null, RevealTimingsPreset.Uniform,
                true, 1f, .3f, .3f, false, .75f);
            _core.SetText(_beforeText);
            _core.ProcessPipeline(false);
            _core.SetReactionActionHost(new PreviewHost(_outputs, _motionPolicy, _particles));
            _core.ConfigureReactions(TextStudioReactionRecipe.Inline(_layers, _capacity, _seed));
            TextStudioCompiledPlan incoming = _core.CompileTextChangeUnits(_afterText,
                false, null);
            TextStudioGlyphChangeSet changes = TextStudioGlyphChangeSetBuilder.Build(
                _core.Plan, incoming, TextStudioTextChangeScope.ChangedGlyphs,
                _core.NumericDecimalSeparator);
            _outgoingChanged = new bool[changes.OutgoingGlyphCount];
            for (int unit = 0; unit < _outgoingChanged.Length; unit++)
                _outgoingChanged[unit] = changes.IsOutgoingGlyphChanged(unit);
            _core.CaptureOutgoingReactions(in changes, false);
            _core.SetText(_afterText);
            _core.ProcessPipeline(false);
            _afterPlan = _core.Plan;
            _core.TickReveal(0f, false);
            _time = 0f;
        }

        void RebuildTimedReveal()
        {
            string display = GetQualifiedTimedDisplay(_afterText, out int waitCount);
            _core = new TextStudioRuntimeCore();
            if (waitCount > 0) _core.SetLocalActions(s_safeWaitActions);
            TextStudioSequenceSettings sequence = TextStudioSequenceSettings.Default;
            sequence.Order = _timedOrder;
            sequence.Seed = (int)Math.Min(_seed, (uint)int.MaxValue);
            _core.Configure(_timedMode, null, RevealTimingsPreset.Uniform, false, 1f,
                .01f, .01f, false, 0f, revealSequence: sequence);
            _core.SetText(_afterText);
            _core.ProcessPipeline(false);
            _afterPlan = _core.Plan;

            if (_afterPlan == null || _afterPlan.VisibleGlyphCount < 1 ||
                _afterPlan.VisibleGlyphCount > MaximumTimedUnits)
                throw new InvalidOperationException("Enter up to 64 text units for timed particle preview.");

            if (_afterPlan.ActionMarkerCount != waitCount || _afterPlan.ExtensionTagCount != 0 ||
                _afterPlan.PageBreakCount != 0 ||
                !string.Equals(_afterPlan.DisplayText, display, StringComparison.Ordinal))
                throw UnsupportedCue();

            float inputWaitDuration = 0f;
            for (int i = 0; i < waitCount; i++)
            {
                ActionMarker marker = _afterPlan.ActionMarkers[i];
                if (string.Equals(marker.actionId, BuiltInActions.Wait.Id, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.Equals(marker.actionId, BuiltInActions.WaitForInput.Id, StringComparison.OrdinalIgnoreCase))
                    throw UnsupportedCue();

                float timeout = marker.GetFloat("timeout", 1, 0f);
                if (!float.IsFinite(timeout)) throw UnsupportedCue();
                inputWaitDuration += timeout > 0f ? timeout : InputAdvanceTicks / (float)TimedSamplesPerSecond;
            }

            if (waitCount > 0)
            {
                _waitRunner = new TextStudioEditModeActionRunner();
                _core.SetActionRunner(_waitRunner);
                _core.WaitStarted += OnTimedWaitStarted;
            }

            if (_particles != null)
            {
                _core.SetReactionActionHost(new PreviewHost(_outputs, _motionPolicy, _particles));
                _core.ConfigureReactions(TextStudioReactionRecipe.Inline(_layers, _capacity, _seed));
            }
            _timedTick = 0;
            _inputAdvanceTick = -1;
            _core.StartReveal();
            float end = _core.GetApproximateVisualShowDuration() + inputWaitDuration +
                waitCount / (float)TimedSamplesPerSecond + .25f;
            foreach (TextStudioReactionLayer layer in _layers)
                if (layer != null && layer.Enabled)
                    end += layer.Delay + layer.Duration;
            if (!float.IsFinite(end) || end > MaximumTimedSeconds)
                throw new InvalidOperationException("Use a timed particle preview shorter than eight seconds.");

            _timedEndTick = Mathf.CeilToInt(end * TimedSamplesPerSecond);
            _core.TickReveal(0f, true);
            _time = 0f;
        }

        void SeekTimedReveal(float seconds)
        {
            // Only advance along the same grid, even when the caller scrubs or changes frame rate.
            int target = (int)Math.Min(_timedEndTick, Math.Floor((double)seconds * TimedSamplesPerSecond + .0001d));
            if (target < _timedTick) Rebuild();
            while (_timedTick < target)
            {
                _timedTick++;
                if (_inputAdvanceTick == _timedTick)
                {
                    _inputAdvanceTick = -1;
                    _core.SkipCurrentWait();
                }
                const float delta = 1f / TimedSamplesPerSecond;
                _waitRunner?.Tick(delta);
                _core.TickReveal(delta, true);
            }
            _time = _timedTick / (float)TimedSamplesPerSecond;
        }

        static string GetQualifiedTimedDisplay(string source, out int waitCount)
        {
            waitCount = 0;
            if (source.Length > MaximumTimedSourceLength)
                throw new InvalidOperationException("Shorten the timed preview sample to 1,024 characters.");

            int start = source.IndexOf('<');
            if (start < 0) return source;

            // Qualify the source before compilation. The isolated action runner only sees built-in waits.
            var display = new StringBuilder(source.Length);
            int cursor = 0;
            while (start >= 0)
            {
                int end = source.IndexOf('>', start + 1);
                if (end < 0 || source.IndexOf('<', start + 1, end - start - 1) >= 0)
                    throw UnsupportedCue();

                int nameEnd = source.IndexOfAny(s_cueNameDelimiters, start + 1, end - start);
                string name = source.Substring(start + 1, nameEnd - start - 1);
                if (!BuiltInActions.TryGetCanonicalActionId(name, out string actionId) ||
                    (actionId != BuiltInActions.Wait.Id && actionId != BuiltInActions.WaitForInput.Id))
                    throw UnsupportedCue();

                display.Append(source, cursor, start - cursor);
                waitCount++;
                cursor = end + 1;
                start = source.IndexOf('<', cursor);
            }
            display.Append(source, cursor, source.Length - cursor);
            return display.ToString();
        }

        static InvalidOperationException UnsupportedCue() => new InvalidOperationException(
            "Timed particle preview supports plain text and built-in waits. Page breaks and other action tags require a live scene.");

        void OnTimedWaitStarted(TextStudioTypewriterWaitInfo wait)
        {
            if (wait.Kind == TextStudioTypewriterWaitKind.Input && wait.Duration <= 0f)
                _inputAdvanceTick = _timedTick + InputAdvanceTicks;
        }

        void ReleaseRuntime()
        {
            try
            {
                if (_core != null) _core.WaitStarted -= OnTimedWaitStarted;
                _waitRunner?.Clear();
                _core?.ConfigureReactions(TextStudioReactionRecipe.None);
            }
            finally
            {
                _core = null;
                _waitRunner = null;
                _outputs?.Clear();
                _outputs = null;
                _particles = null;
                _beforePlan = null;
                _afterPlan = null;
                _outgoingChanged = null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            s_active.Remove(this);
            try { ReleaseRuntime(); }
            finally
            {
                for (int i = 0; i < _ownedActions.Length; i++)
                    if (_ownedActions[i] != null)
                        UnityEngine.Object.DestroyImmediate(_ownedActions[i]);
                if (_ownedAnimationTexture != null)
                    UnityEngine.Object.DestroyImmediate(_ownedAnimationTexture);
            }
        }
    }
}
