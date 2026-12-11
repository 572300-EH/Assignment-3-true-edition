using System;
using UnityEngine;

namespace TextStudio
{
    internal interface ITextStudioReactionSpriteEmitterCommand
    {
        bool CanStartContinuous(in TextStudioReactionContext context, ITextStudioReactionActionHost host);
    }

    internal interface ITextStudioReactionSpriteEmitterState
    {
        void StopEmission();
        TextStudioReactionActionSample SampleContinuous(in TextStudioReactionContext context,
            double elapsed, double hostTime);
    }

    /// <summary>Emits bounded sprite particles in a Canvas or UI Toolkit reaction.</summary>
    [CreateAssetMenu(menuName = "Text Studio/Reactions/Sprite Particles", fileName = "Sprite Particles", order = 109)]
    public sealed class TextStudioReactionSpriteParticlesActionAsset : TextStudioReactionActionAsset
    {
        [SerializeField, Tooltip("Single sprite texture or a uniformly spaced sheet. Cell order starts at the top left.")]
        Texture2D _texture;
        [SerializeField, Range(1, 16), Tooltip("Columns in the sprite sheet.")]
        int _columns = 1;
        [SerializeField, Range(1, 16), Tooltip("Rows in the sprite sheet.")]
        int _rows = 1;
        [SerializeField, Range(0f, 60f), Tooltip("Sheet frames per second. Zero shows only the first frame.")]
        float _framesPerSecond;
        [SerializeField, Range(0, 32), Tooltip("Particles emitted immediately when the reaction begins.")]
        int _burstCount = 3;
        [SerializeField, Range(0f, 128f), Tooltip("Continuous particles emitted per second after the opening burst.")]
        float _rate = 12f;
        [SerializeField, Range(0f, 10f), Tooltip("Seconds to keep emitting. The response reserves the remaining time for live particles to fade.")]
        float _emissionSeconds = .55f;
        [SerializeField, Range(.01f, 10f), Tooltip("Lifetime per particle in seconds, limited by the response duration.")]
        float _lifetime = .45f;
        [SerializeField, Range(0, 8), Tooltip("Secondary particles at each scheduled parent death. They share the sheet and the live limit, and never emit further particles.")]
        int _deathBurstCount;
        [SerializeField, Range(.01f, 10f), Tooltip("Lifetime of secondary particles. The response reserves time for both generations to finish.")]
        float _deathLifetime = .2f;
        [SerializeField, Range(1, 32), Tooltip("Maximum live particles in one response. The oldest disappear first when the limit is reached.")]
        int _capacity = 24;
        [SerializeField, Range(1, 32), Tooltip("Maximum simultaneous responses using this action.")]
        int _maxConcurrent = 4;
        [SerializeField, Range(0f, 10000f), Tooltip("Initial speed in local UI units per second.")]
        float _speed = 38f;
        [SerializeField, Range(-180f, 180f), Tooltip("Launch direction in degrees. Zero points right and 90 points up.")]
        float _direction = 90f;
        [SerializeField, Range(0f, 360f), Tooltip("Angular spread around the launch direction in degrees.")]
        float _spread = 65f;
        [SerializeField, Range(-10000f, 10000f), Tooltip("Vertical acceleration in local UI units per second squared. Negative pulls downward.")]
        float _verticalAcceleration = -24f;
        [SerializeField, Range(-10000f, 10000f), Tooltip("Horizontal acceleration in local UI units per second squared. Positive pushes right.")]
        float _horizontalAcceleration;
        [SerializeField, Range(-1440f, 1440f), Tooltip("Sprite rotation in degrees per second.")]
        float _spin = 65f;
        [SerializeField, Range(0f, 4096f), Tooltip("Square sprite size at birth in local UI units.")]
        float _startSize = 9f;
        [SerializeField, Range(0f, 4096f), Tooltip("Square sprite size at the end of its lifetime.")]
        float _endSize = 3f;
        [SerializeField, Tooltip("Sprite tint at birth.")]
        Color _startColor = Color.white;
        [SerializeField, Tooltip("Sprite tint at the end of its lifetime.")]
        Color _endColor = new Color(1f, 1f, 1f, 0f);
        [SerializeField, Tooltip("Use the event's original glyph position even when the reaction starts after a delay.")]
        bool _captureEventAnchor = true;
        [SerializeField, Tooltip("Local follows the text. Canvas or Panel and World pin the response to its starting pose. World requires a world-space Canvas and is unavailable in UI Toolkit.")]
        TextStudioReactionSpriteSimulationSpace _simulationSpace;
        [SerializeField, Tooltip("Choose a seeded origin from presented glyph quad bounds. Box and edge modes require an event anchor snapshot. Their bounds are not glyph contours.")]
        TextStudioReactionSpriteSpawnShape _spawnShape;

        [Header("Lifetime Curves")]
        [SerializeField, Tooltip("Maps age from 0 to 1 to the blend from Start Size to End Size. An empty curve uses linear progression.")]
        AnimationCurve _sizeProgress;
        [SerializeField, Tooltip("Maps age from 0 to 1 to the blend from Start Color to End Color. An empty curve uses linear progression.")]
        AnimationCurve _tintProgress;
        [SerializeField, Tooltip("Scales accumulated spin from 0 to 1 across each particle's lifetime. An empty curve keeps the authored spin speed.")]
        AnimationCurve _spinMultiplier;

        /// <summary>Sprite sheet shared by all particles in the response.</summary>
        public Texture2D Texture { get => _texture; set { _texture = value; NotifyChanged(); } }

#if UNITY_EDITOR
        internal void SetOwnedPreviewTexture(Texture2D texture)
        {
            if ((hideFlags & HideFlags.HideAndDontSave) != HideFlags.HideAndDontSave)
                throw new System.InvalidOperationException("Only a transient preview action may replace its snapshot texture.");
            _texture = texture;
        }
#endif

        /// <summary>Coordinate frame retained for the response's starting pose.</summary>
        public TextStudioReactionSpriteSimulationSpace SimulationSpace
        {
            get => _simulationSpace;
            set { _simulationSpace = value; NotifyChanged(); }
        }

        /// <summary>Geometry used to choose a captured event origin for the response.</summary>
        public TextStudioReactionSpriteSpawnShape SpawnShape
        {
            get => _spawnShape;
            set { _spawnShape = value; NotifyChanged(); }
        }

        public override bool TryCompile(out ITextStudioReactionCommand command, out string error)
        {
            command = null;
            if ((uint)_spawnShape > (uint)TextStudioReactionSpriteSpawnShape.GlyphBoxBottom ||
                (_spawnShape != TextStudioReactionSpriteSpawnShape.ReactionAnchor && !_captureEventAnchor))
            {
                error = "Select a valid spawn shape and capture the event anchor for glyph box origins.";
                return false;
            }
            if ((uint)_simulationSpace > (uint)TextStudioReactionSpriteSimulationSpace.World)
            {
                error = "Select a supported particle simulation space.";
                return false;
            }
            if (_texture == null)
            {
                error = "Assign a sprite texture to use this particle action.";
                return false;
            }
            if (_columns < 1 || _columns > 16 || _rows < 1 || _rows > 16 ||
                _texture.width % _columns != 0 || _texture.height % _rows != 0)
            {
                error = "Use 1 to 16 rows and columns that divide the sprite sheet evenly.";
                return false;
            }
            if (_burstCount < 0 || _burstCount > 32 || _capacity < 1 || _capacity > 32 ||
                _maxConcurrent < 1 || _maxConcurrent > 32 || !InRange(_rate, 0f, 128f) ||
                !InRange(_emissionSeconds, 0f, 10f) || !InRange(_lifetime, .01f, 10f) ||
                (_burstCount == 0 && (_rate <= 0f || _emissionSeconds * _rate < 1f)))
            {
                error = "Set an opening burst or a continuous rate and duration that can emit at least one particle. Capacity and concurrent responses each support 1 to 32.";
                return false;
            }
            if (_deathBurstCount < 0 || _deathBurstCount > 8 ||
                (_deathBurstCount > 0 && !InRange(_deathLifetime, .01f, 10f)))
            {
                error = "Use 0 to 8 particles per death burst and a finite secondary lifetime between 0.01 and 10 seconds.";
                return false;
            }
            if (!InRange(_framesPerSecond, 0f, 60f) || !InRange(_speed, 0f, 10000f) ||
                !InRange(_direction, -180f, 180f) || !InRange(_spread, 0f, 360f) ||
                !InRange(_verticalAcceleration, -10000f, 10000f) ||
                !InRange(_horizontalAcceleration, -10000f, 10000f) || !InRange(_spin, -1440f, 1440f) ||
                !InRange(_startSize, 0f, 4096f) || !InRange(_endSize, 0f, 4096f) ||
                !ValidColor(_startColor) || !ValidColor(_endColor))
            {
                error = "Sprite motion, size, frame rate and colors must be finite and within the displayed ranges.";
                return false;
            }

            if (!TrySnapshotCurve(_sizeProgress, out AnimationCurve sizeProgress) ||
                !TrySnapshotCurve(_tintProgress, out AnimationCurve tintProgress) ||
                !TrySnapshotCurve(_spinMultiplier, out AnimationCurve spinMultiplier))
            {
                error = "Lifetime curves need up to 16 keys with ordered times and values between 0 and 1.";
                return false;
            }

            command = new Command(this, sizeProgress, tintProgress, spinMultiplier);
            error = null;
            return true;
        }

        static bool TrySnapshotCurve(AnimationCurve source, out AnimationCurve snapshot)
        {
            snapshot = null;
            if (source == null || source.length == 0) return true;
            if (source.length > 16) return false;

            Keyframe[] keys = source.keys;
            float previous = -1f;
            foreach (Keyframe key in keys)
            {
                if (!InRange(key.time, 0f, 1f) || key.time <= previous ||
                    !InRange(key.value, 0f, 1f) || float.IsNaN(key.inTangent) ||
                    float.IsNaN(key.outTangent) || !InRange(key.inWeight, 0f, 1f) ||
                    !InRange(key.outWeight, 0f, 1f))
                    return false;
                previous = key.time;
            }
            snapshot = new AnimationCurve(keys)
            {
                preWrapMode = WrapMode.ClampForever,
                postWrapMode = WrapMode.ClampForever
            };
            return true;
        }

        static bool InRange(float value, float min, float max) => value >= min && value <= max;

        static bool ValidColor(Color color) =>
            InRange(color.r, 0f, 1f) && InRange(color.g, 0f, 1f) &&
            InRange(color.b, 0f, 1f) && InRange(color.a, 0f, 1f);

        sealed class Command : ITextStudioReactionCommand, ITextStudioReactionStartPolicy,
            ITextStudioReactionTriggerAnchorCommand, ITextStudioReactionConcurrencyCommand,
            ITextStudioReactionSpriteShapeCommand, ITextStudioReactionSpriteEmitterCommand
        {
            internal readonly Texture2D Texture;
            internal readonly TextStudioReactionSpriteSimulationSpace Space;
            internal readonly int Columns, Rows, Burst, Capacity, DeathBurst;
            internal readonly float FrameRate, Rate, Emission, Lifetime, Speed, Direction, Spread,
                Acceleration, HorizontalAcceleration, Spin, StartSize, EndSize, DeathLifetime;
            internal readonly Color StartColor, EndColor;
            internal readonly AnimationCurve SizeProgress, TintProgress, SpinMultiplier;

            internal Command(TextStudioReactionSpriteParticlesActionAsset asset,
                AnimationCurve sizeProgress, AnimationCurve tintProgress, AnimationCurve spinMultiplier)
            {
                Texture = asset._texture;
                Space = asset._simulationSpace;
                SpawnShape = asset._spawnShape;
                Columns = asset._columns;
                Rows = asset._rows;
                FrameRate = asset._framesPerSecond;
                Burst = asset._burstCount;
                Rate = asset._rate;
                Emission = asset._emissionSeconds;
                Lifetime = asset._lifetime;
                DeathBurst = asset._deathBurstCount;
                DeathLifetime = asset._deathLifetime;
                Capacity = asset._capacity;
                MaxConcurrent = asset._maxConcurrent;
                Speed = asset._speed;
                Direction = asset._direction;
                Spread = asset._spread;
                Acceleration = asset._verticalAcceleration;
                HorizontalAcceleration = asset._horizontalAcceleration;
                Spin = asset._spin;
                StartSize = asset._startSize;
                EndSize = asset._endSize;
                StartColor = asset._startColor;
                EndColor = asset._endColor;
                CaptureTriggerAnchor = asset._captureEventAnchor;
                SizeProgress = sizeProgress;
                TintProgress = tintProgress;
                SpinMultiplier = spinMultiplier;
            }

            public TextStudioReactionActionRequirements Requirements =>
                TextStudioReactionActionRequirements.LiveAnchor |
                TextStudioReactionActionRequirements.UISpriteParticles |
                (Space == TextStudioReactionSpriteSimulationSpace.Local
                    ? TextStudioReactionActionRequirements.None
                    : TextStudioReactionActionRequirements.UIDetachedSpriteParticles) |
                (SpawnShape == TextStudioReactionSpriteSpawnShape.ReactionAnchor
                    ? TextStudioReactionActionRequirements.None
                    : TextStudioReactionActionRequirements.UISpriteGlyphBounds);
            public TextStudioReactionActionEvents SupportedEvents => TextStudioReactionActionEvents.Completed;
            public TextStudioReactionPreviewCapability PreviewCapability => TextStudioReactionPreviewCapability.PlayModeOnly;
            public TextStudioReactionCaptureIntent CaptureIntent => TextStudioReactionCaptureIntent.Copy;
            public TextStudioReactionResourceClass CaptureResources => TextStudioReactionResourceClass.None;
            public bool CaptureTriggerAnchor { get; }
            public TextStudioReactionSpriteSpawnShape SpawnShape { get; }
            public int MaxConcurrent { get; }

            public bool CanStart(in TextStudioReactionContext context, ITextStudioReactionActionHost host) =>
                CanStart(in context, host, continuous: false);

            public bool CanStartContinuous(in TextStudioReactionContext context, ITextStudioReactionActionHost host) =>
                CanStart(in context, host, continuous: true);

            bool CanStart(in TextStudioReactionContext context, ITextStudioReactionActionHost host, bool continuous)
            {
                if (Texture == null || !(context.ResponseDuration > 0f) ||
                    !(host is ITextStudioReactionUIParticleHost particles) ||
                    host.MotionPolicy == TextStudioMotionPolicy.None)
                    return false;
                if (Space != TextStudioReactionSpriteSimulationSpace.Local &&
                    (!(host is ITextStudioReactionUISpriteSpaceHost spaceHost) ||
                        !spaceHost.SupportsReactionSpriteSpace(Space)))
                    return false;
                bool reduced = host.MotionPolicy == TextStudioMotionPolicy.Reduced;
                float afterParent = Mathf.Max(0f, context.ResponseDuration - Lifetime);
                float emissionTime = Mathf.Min(Emission, afterParent - GetDeathLifetime(afterParent, reduced));
                bool emits = continuous
                    ? !reduced && Rate > 0f
                    : Burst > 0 || (!reduced && emissionTime * Rate >= 1f);
                return emits && particles.CanAcquireReactionUIParticles(Capacity);
            }

            internal float GetDeathLifetime(float remainingTime, bool reduced) =>
                DeathBurst > 0 && !reduced ? Mathf.Min(DeathLifetime, remainingTime) : 0f;

            public ITextStudioReactionActionState CreateState() => new State(this);
        }

        sealed class State : ITextStudioReactionActionState, ITextStudioReactionSpriteEmitterState
        {
            readonly Command _settings;
            readonly TextStudioReactionUIParticle[] _newestFirst;
            ITextStudioReactionActionHost _host;
            TextStudioReactionUIParticleLease _output;
            int _previousCount;
            double _lastSampleTime = -1d;
            double _stopTime = double.PositiveInfinity;

            internal State(Command settings)
            {
                _settings = settings;
                if (settings.DeathBurst > 0)
                    _newestFirst = new TextStudioReactionUIParticle[settings.Capacity];
            }

            public void Start(in TextStudioReactionContext context, ITextStudioReactionActionHost host,
                in TextStudioReactionLease lease)
            {
                Release();
                if (!(host is ITextStudioReactionUIParticleHost particles)) return;
                TextStudioReactionAnchor anchor;
                bool anchored = _settings.CaptureTriggerAnchor
                    ? lease.TryGetAnchor(out anchor)
                    : host.TryGetReactionAnchor(in context, out anchor);
                if (!anchored || (anchor.Space != TextStudioReactionAnchorSpace.Panel &&
                    anchor.Space != TextStudioReactionAnchorSpace.World) ||
                    !particles.TryAcquireReactionUIParticles(in anchor, _settings.Capacity, out _output))
                    return;
                if (!_output.TryConfigureSprites(_settings.Texture) ||
                    _settings.Space != TextStudioReactionSpriteSimulationSpace.Local &&
                    !_output.TrySetSpriteSpace(_settings.Space))
                {
                    Release();
                    return;
                }
                _host = host;
            }

            public void StopEmission()
            {
                _stopTime = Math.Min(_stopTime, _lastSampleTime);
            }

            public TextStudioReactionActionSample Sample(in TextStudioReactionContext context,
                float progress, double hostTime) =>
                SampleTimeline(in context, Mathf.Clamp01(progress) * context.ResponseDuration,
                    hostTime, continuous: false);

            public TextStudioReactionActionSample SampleContinuous(in TextStudioReactionContext context,
                double elapsed, double hostTime) =>
                SampleTimeline(in context, Math.Max(0d, elapsed), hostTime, continuous: true);

            TextStudioReactionActionSample SampleTimeline(in TextStudioReactionContext context,
                double elapsed, double hostTime, bool continuous)
            {
                if (!_output.IsValid || _settings.Texture == null ||
                    _host.MotionPolicy == TextStudioMotionPolicy.None)
                    return TextStudioReactionActionSample.LostTarget(hostTime);
                bool reduced = _host.MotionPolicy == TextStudioMotionPolicy.Reduced;
                if (_stopTime < 0d || (continuous && reduced))
                    return new TextStudioReactionActionSample(TextStudioReactionActionEvents.Completed, hostTime);

                int burst = reduced ? Mathf.Min(_settings.Burst, 8) : _settings.Burst;
                float lifetime = continuous ? _settings.Lifetime : Mathf.Min(_settings.Lifetime, context.ResponseDuration);
                float afterParent = continuous ? float.PositiveInfinity : context.ResponseDuration - lifetime;
                float deathLifetime = _settings.GetDeathLifetime(afterParent, reduced);
                double emissionEnd = continuous ? double.PositiveInfinity :
                    Mathf.Min(_settings.Emission, afterParent - deathLifetime);
                double birthClock = Math.Min(elapsed, _stopTime);
                // Keep integer birth identities exact on double-precision clocks.
                if (continuous && !(birthClock * _settings.Rate < (1L << 48)))
                    return TextStudioReactionActionSample.LostTarget(hostTime);
                long total = burst + (reduced ? 0L : ContinuousCount(birthClock, emissionEnd, continuous));
                float intensity = Mathf.Clamp01(context.Intensity) * (reduced ? .35f : 1f);
                int written = deathLifetime > 0f
                    ? WriteParentsAndChildren(context.RandomSeed, burst, total, elapsed, lifetime,
                        deathLifetime, emissionEnd, birthClock, intensity, continuous)
                    : WriteParents(context.RandomSeed, burst, total, elapsed, lifetime, intensity, reduced, continuous);
                if (written < 0) return TextStudioReactionActionSample.LostTarget(hostTime);
                TextStudioReactionUIParticle empty = default;
                for (int i = written; i < _previousCount; i++)
                    if (!_output.TrySet(i, in empty))
                        return TextStudioReactionActionSample.LostTarget(hostTime);

                bool changed = written > 0 || _previousCount > 0;
                _previousCount = written;
                if (changed && !_output.Commit())
                    return TextStudioReactionActionSample.LostTarget(hostTime);
                _lastSampleTime = elapsed;
                return written == 0 && !double.IsPositiveInfinity(_stopTime)
                    ? new TextStudioReactionActionSample(TextStudioReactionActionEvents.Completed, hostTime)
                    : default;
            }

            long ContinuousCount(double elapsed, double emissionEnd, bool continuous) =>
                continuous
                    ? (long)Math.Floor(Math.Min(elapsed, emissionEnd) * _settings.Rate)
                    : Mathf.FloorToInt(Mathf.Min((float)elapsed, (float)emissionEnd) * _settings.Rate);

            double Birth(long index, int burst, bool continuous) =>
                index < burst ? 0d : continuous
                    ? (index - burst + 1) / (double)_settings.Rate
                    : (index - burst + 1) / _settings.Rate;

            int WriteParents(uint seed, int burst, long total, double elapsed, float lifetime,
                float intensity, bool reduced, bool continuous)
            {
                int written = 0;
                for (long i = Math.Max(0L, total - _settings.Capacity); i < total; i++)
                {
                    float age = (float)Math.Max(0d, elapsed - Birth(i, burst, continuous));
                    if (age >= lifetime) continue;
                    TextStudioReactionUIParticle particle =
                        SampleParticle(seed, i, age, age / lifetime, intensity, reduced);
                    if (!_output.TrySet(written++, in particle)) return -1;
                }
                return written;
            }

            int WriteParentsAndChildren(uint seed, int burst, long total, double elapsed,
                float lifetime, float deathLifetime, double emissionEnd, double birthClock,
                float intensity, bool continuous)
            {
                long parent = total - 1;
                long deadParent = birthClock < lifetime ? -1 :
                    burst + ContinuousCount(birthClock - lifetime, emissionEnd, continuous) - 1;
                int sibling = _settings.DeathBurst - 1;
                int selected = 0;
                Vector2 childOrigin = default;

                // Walk only the newest visible slots. Scheduled deaths survive slot replacement,
                // and at equal birth times children draw over parents.
                while (selected < _newestFirst.Length)
                {
                    double parentBirth = parent >= 0 ? Birth(parent, burst, continuous) : double.NegativeInfinity;
                    double childBirth = deadParent >= 0
                        ? Birth(deadParent, burst, continuous) + lifetime : double.NegativeInfinity;
                    if (!continuous) childBirth = (float)childBirth;
                    float parentAge = (float)Math.Max(0d, elapsed - parentBirth);
                    float childAge = (float)Math.Max(0d, elapsed - childBirth);
                    bool parentVisible = parentAge < lifetime;
                    bool childVisible = childAge < deathLifetime;
                    if (!parentVisible && !childVisible) break;

                    if (childVisible && (!parentVisible || childBirth >= parentBirth))
                    {
                        if (sibling == _settings.DeathBurst - 1)
                            childOrigin = ParticleOffset(seed, deadParent, lifetime, intensity);
                        uint childSeed = seed ^ 0x85EBCA6Bu ^ unchecked(IndexBits(deadParent) * 0x9E3779B9u);
                        _newestFirst[selected++] = SampleParticle(childSeed, sibling, childAge,
                            childAge / deathLifetime, intensity, false, childOrigin);
                        if (--sibling < 0)
                        {
                            deadParent--;
                            sibling = _settings.DeathBurst - 1;
                        }
                    }
                    else
                    {
                        _newestFirst[selected++] = SampleParticle(seed, parent--, parentAge,
                            parentAge / lifetime, intensity, false);
                    }
                }

                for (int i = 0; i < selected; i++)
                    if (!_output.TrySet(i, in _newestFirst[selected - 1 - i])) return -1;
                return selected;
            }

            static uint IndexBits(long index) =>
                unchecked((uint)index ^ ((uint)((ulong)index >> 32) * 0xC2B2AE35u));

            Vector2 ParticleOffset(uint seed, long index, float age, float intensity)
            {
                int variation = unchecked((int)(seed ^ (IndexBits(index + 1) * 0x9E3779B9u)));
                float angle = (_settings.Direction + TextStudioDeterministicHash.SignedValue(variation, 19) *
                    _settings.Spread * .5f) * Mathf.Deg2Rad;
                float speed = _settings.Speed * intensity;
                return new Vector2(
                    Mathf.Cos(angle) * speed * age + .5f * _settings.HorizontalAcceleration * intensity * age * age,
                    Mathf.Sin(angle) * speed * age + .5f * _settings.Acceleration * intensity * age * age);
            }

            TextStudioReactionUIParticle SampleParticle(uint seed, long index, float age, float life,
                float intensity, bool reduced, Vector2 origin = default)
            {
                Vector2 offset = origin + ParticleOffset(seed, index, age, intensity);
                float tintProgress = SampleCurve(_settings.TintProgress, life, life);
                Color tint = Color.LerpUnclamped(_settings.StartColor, _settings.EndColor, tintProgress);
                tint.a *= intensity;
                float sizeProgress = SampleCurve(_settings.SizeProgress, life, life);
                float size = Mathf.LerpUnclamped(_settings.StartSize, _settings.EndSize, sizeProgress);
                int frame = reduced ? 0 : Mathf.FloorToInt(age * _settings.FrameRate) % (_settings.Columns * _settings.Rows);
                int column = frame % _settings.Columns;
                int row = _settings.Rows - 1 - frame / _settings.Columns;
                Rect uv = Rect.MinMaxRect((float)column / _settings.Columns, (float)row / _settings.Rows,
                    (float)(column + 1) / _settings.Columns, (float)(row + 1) / _settings.Rows);
                return new TextStudioReactionUIParticle(offset, size, (Color32)tint,
                    reduced ? 0f : _settings.Spin * age * SampleCurve(_settings.SpinMultiplier, life, 1f), uv);
            }

            static float SampleCurve(AnimationCurve curve, float time, float fallback)
            {
                if (curve == null) return fallback;
                float sampled = curve.Evaluate(time);
                return float.IsNaN(sampled) ? fallback : Mathf.Clamp01(sampled);
            }

            public void Complete(in TextStudioReactionContext context) => Release();
            public void Cancel(in TextStudioReactionContext context, TextStudioReactionCancelReason reason) => Release();
            public void Dispose() => Release();

            void Release()
            {
                _output.Release();
                _output = default;
                _previousCount = 0;
                _lastSampleTime = -1d;
                _stopTime = double.PositiveInfinity;
                _host = null;
            }
        }
    }
}
