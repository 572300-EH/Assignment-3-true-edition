using UnityEngine;

namespace TextStudio
{
    /// <summary>Coordinate frame retained by a sprite reaction after it begins.</summary>
    public enum TextStudioReactionSpriteSimulationSpace
    {
        /// <summary>Particles follow the text renderer's local transform.</summary>
        Local = 0,
        /// <summary>Particles keep their starting transform within the Canvas or panel.</summary>
        CanvasOrPanel = 1,
        /// <summary>Particles keep their starting world pose. Requires a world-space Canvas.</summary>
        World = 2
    }

    /// <summary>One particle in UI units relative to the response anchor.</summary>
    public readonly struct TextStudioReactionUIParticle
    {
        public readonly Vector2 Offset;
        public readonly float Size;
        public readonly Color32 Color;
        public readonly float RotationDegrees;
        public readonly Rect UV;

        /// <summary>Creates one UI particle with a local offset, size, and color relative to its event anchor.</summary>
        public TextStudioReactionUIParticle(Vector2 offset, float size, Color32 color)
        {
            Offset = offset;
            Size = size;
            Color = color;
            RotationDegrees = 0f;
            UV = new Rect(0f, 0f, 1f, 1f);
        }

        /// <summary>Creates a sprite particle with a texture rectangle in normalized coordinates.</summary>
        public TextStudioReactionUIParticle(Vector2 offset, float size, Color32 color,
            float rotationDegrees, Rect uv)
        {
            Offset = offset;
            Size = size;
            Color = color;
            RotationDegrees = rotationDegrees;
            UV = uv;
        }

        internal void GetSpriteAxes(bool yDown, out Vector2 right, out Vector2 up)
        {
            float angle = RotationDegrees * Mathf.Deg2Rad;
            float x = Mathf.Cos(angle) * Size * .5f;
            float y = Mathf.Sin(angle) * Size * .5f;
            right = new Vector2(x, yDown ? -y : y);
            up = new Vector2(-y, yDown ? -x : x);
        }

        internal bool HasValidSpriteCoordinates() =>
            IsFinite(RotationDegrees) && IsFinite(UV.xMin) && IsFinite(UV.xMax) &&
            IsFinite(UV.yMin) && IsFinite(UV.yMax) && UV.width >= 0f && UV.height >= 0f &&
            UV.xMin >= 0f && UV.xMax <= 1f && UV.yMin >= 0f && UV.yMax <= 1f;

        static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    /// <summary>A versioned output owned by the active UI renderer.</summary>
    public readonly struct TextStudioReactionUIParticleLease
    {
        readonly ITextStudioReactionUIParticleOutput _owner;
        readonly int _slot;
        readonly uint _version;

        /// <summary>Creates a versioned UI particle lease for an output provider slot.</summary>
        public TextStudioReactionUIParticleLease(
            ITextStudioReactionUIParticleOutput owner, int slot, uint version)
        {
            _owner = owner;
            _slot = slot;
            _version = version;
        }

        public bool IsValid => _owner != null && _slot >= 0 && _version != 0;

        /// <summary>Attempts to write a particle at the specified index while this lease is valid.</summary>
        public bool TrySet(int index, in TextStudioReactionUIParticle particle) =>
            IsValid && _owner.TrySet(_slot, _version, index, in particle);

        /// <summary>Publishes the particle values written through this valid lease.</summary>
        public bool Commit() => IsValid && _owner.Commit(_slot, _version);

        /// <summary>Configures a sprite sheet on an output that supports host-local sprite particles.</summary>
        public bool TryConfigureSprites(Texture2D texture) =>
            IsValid && texture != null && _owner is ITextStudioReactionUISpriteParticleOutput output &&
            output.TryConfigureSprites(_slot, _version, texture);

        /// <summary>Configures an optional reference frame for an already configured sprite output.</summary>
        public bool TrySetSpriteSpace(TextStudioReactionSpriteSimulationSpace space) =>
            IsValid && (_owner is ITextStudioReactionUISpriteSpaceOutput output
                ? output.TrySetSpriteSpace(_slot, _version, space)
                : space == TextStudioReactionSpriteSimulationSpace.Local);

        /// <summary>Releases the particle output through its owner when this lease is valid.</summary>
        public void Release()
        {
            if (IsValid) _owner.Release(_slot, _version);
        }
    }

    /// <summary>Renderer-neutral commands write particles without owning UI elements.</summary>
    public interface ITextStudioReactionUIParticleOutput
    {
        /// <summary>Attempts to write one particle into the output identified by its slot and version.</summary>
        bool TrySet(int slot, uint version, int index,
            in TextStudioReactionUIParticle particle);
        /// <summary>Publishes the particles written to the specified versioned output.</summary>
        bool Commit(int slot, uint version);
        /// <summary>Releases the UI particle output identified by its slot and version.</summary>
        void Release(int slot, uint version);
    }

    /// <summary>Optional extension for a single sprite texture shared by all particles in a lease.</summary>
    public interface ITextStudioReactionUISpriteParticleOutput
    {
        /// <summary>Uses the supplied sheet and interprets particle offsets in the host's local UI space.</summary>
        bool TryConfigureSprites(int slot, uint version, Texture2D texture);
    }

    /// <summary>Optional support for a fixed sprite reference frame.</summary>
    public interface ITextStudioReactionUISpriteSpaceOutput
    {
        /// <summary>Retains the starting text pose in a supported simulation space.</summary>
        bool TrySetSpriteSpace(int slot, uint version, TextStudioReactionSpriteSimulationSpace space);
    }

    /// <summary>Optional host capability for sprite reference frames other than Local.</summary>
    public interface ITextStudioReactionUISpriteSpaceHost
    {
        /// <summary>Reports whether this host supports the requested simulation space.</summary>
        bool SupportsReactionSpriteSpace(TextStudioReactionSpriteSimulationSpace space);
    }

    /// <summary>Optional host service for acquiring bounded particle output from the active UI renderer.</summary>
    public interface ITextStudioReactionUIParticleHost
    {
        /// <summary>Reports whether the UI renderer can provide a particle output of the requested size.</summary>
        bool CanAcquireReactionUIParticles(int count);
        /// <summary>Attempts to acquire a bounded UI particle lease anchored to the supplied reaction position.</summary>
        bool TryAcquireReactionUIParticles(in TextStudioReactionAnchor anchor,
            int count, out TextStudioReactionUIParticleLease lease);
    }
}
