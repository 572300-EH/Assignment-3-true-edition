using UnityEngine;

namespace TextStudio
{
    /// <summary>Coordinate system used by a resolved reaction anchor.</summary>
    public enum TextStudioReactionAnchorSpace
    {
        /// <summary>Position and rotation are in Unity world space.</summary>
        World,
        /// <summary>Position and rotation are in the UI Toolkit panel coordinate system.</summary>
        Panel
    }

    /// <summary>How a Sprite Particles response chooses its origin from presented text.</summary>
    public enum TextStudioReactionSpriteSpawnShape
    {
        /// <summary>Uses the standard semantic reaction anchor.</summary>
        ReactionAnchor = 0,
        /// <summary>Uses the center of the visible quad bounds.</summary>
        GlyphBoundsCenter = 1,
        /// <summary>Chooses a seeded point inside the visible quad bounds.</summary>
        GlyphBox = 2,
        /// <summary>Chooses a seeded point along the top of the visible quad bounds.</summary>
        GlyphBoxTop = 3,
        /// <summary>Chooses a seeded point along the bottom of the visible quad bounds.</summary>
        GlyphBoxBottom = 4
    }

    internal interface ITextStudioReactionSpriteShapeCommand
    {
        TextStudioReactionSpriteSpawnShape SpawnShape { get; }
    }

    internal struct TextStudioReactionSpriteBounds
    {
        Vector3 _min;
        Vector3 _max;
        bool _valid;

        internal void Include(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 min = Vector3.Min(Vector3.Min(a, b), Vector3.Min(c, d));
            Vector3 max = Vector3.Max(Vector3.Max(a, b), Vector3.Max(c, d));
            if (!(max.x > min.x) || !(max.y > min.y)) return;
            _min = _valid ? Vector3.Min(_min, min) : min;
            _max = _valid ? Vector3.Max(_max, max) : max;
            _valid = true;
        }

        internal bool TrySample(TextStudioReactionSpriteSpawnShape shape, uint seed,
            bool yDown, out Vector3 point)
        {
            point = default;
            if (!_valid || shape == TextStudioReactionSpriteSpawnShape.ReactionAnchor ||
                (uint)shape > (uint)TextStudioReactionSpriteSpawnShape.GlyphBoxBottom)
                return false;
            point = (_min + _max) * .5f;
            if (shape == TextStudioReactionSpriteSpawnShape.GlyphBoundsCenter) return true;

            int hashSeed = unchecked((int)seed);
            float x = .5f + .5f * TextStudioDeterministicHash.SignedValue(hashSeed, 37);
            point.x = Mathf.LerpUnclamped(_min.x, _max.x, x);
            if (shape == TextStudioReactionSpriteSpawnShape.GlyphBox)
            {
                float y = .5f + .5f * TextStudioDeterministicHash.SignedValue(hashSeed, 73);
                point.y = Mathf.LerpUnclamped(_min.y, _max.y, y);
            }
            else
            {
                bool top = shape == TextStudioReactionSpriteSpawnShape.GlyphBoxTop;
                point.y = top != yDown ? _max.y : _min.y;
            }
            return true;
        }
    }

    /// <summary>A semantic text unit pose resolved by its current renderer host.</summary>
    public readonly struct TextStudioReactionAnchor
    {
        public Vector3 Position { get; }
        public Quaternion Rotation { get; }
        public TextStudioReactionAnchorSpace Space { get; }

        internal TextStudioReactionAnchor(
            Vector3 position,
            Quaternion rotation,
            TextStudioReactionAnchorSpace space)
        {
            Position = position;
            Rotation = rotation;
            Space = space;
        }
    }

    /// <summary>Optional native renderer pose for semantic reaction units.</summary>
    public interface ITextStudioReactionAnchorProvider
    {
        /// <summary>Attempts to resolve a visual anchor for the specified semantic unit index.</summary>
        bool TryGetReactionAnchor(int unitIndex, out TextStudioReactionAnchor anchor);
    }

    /// <summary>Optional renderer-defined anchor such as a 3D glyph socket.</summary>
    public interface ITextStudioReactionNamedAnchorProvider
    {
        /// <summary>Attempts to resolve the named visual anchor for a semantic unit index.</summary>
        bool TryGetReactionAnchor(int unitIndex, string anchorKey,
            out TextStudioReactionAnchor anchor);
    }

    /// <summary>Optional host route for actions that select a native renderer anchor.</summary>
    public interface ITextStudioReactionNamedAnchorHost
    {
        /// <summary>Attempts to resolve a named anchor for the semantic unit in the supplied reaction context.</summary>
        bool TryGetReactionAnchor(in TextStudioReactionContext context, string anchorKey,
            out TextStudioReactionAnchor anchor);
    }

    internal static class TextStudioReactionAnchorUtility
    {
        internal static bool TryResolveUnitPose(
            int unitIndex,
            Vector3[] basePositions,
            int unitCount,
            GlyphPlacement[] placements,
            int placementCount,
            EvaluatedGlyphState[] states,
            int stateCount,
            float[] effectUnitScales,
            out Vector3 position,
            out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            int count = basePositions != null
                ? Mathf.Min(Mathf.Max(0, unitCount), basePositions.Length)
                : 0;
            if ((uint)unitIndex >= (uint)count)
                return false;

            position = basePositions[unitIndex];
            Vector3 placementScale = Vector3.one;
            Quaternion placementRotation = Quaternion.identity;
            int safePlacementCount = placements != null
                ? Mathf.Min(Mathf.Max(0, placementCount), placements.Length)
                : 0;
            if ((uint)unitIndex < (uint)safePlacementCount)
            {
                ref GlyphPlacement placement = ref placements[unitIndex];
                position = placement.position;
                placementRotation = placement.rotation;
                placementScale = placement.scale;
            }

            int safeStateCount = states != null
                ? Mathf.Min(Mathf.Max(0, stateCount), states.Length)
                : 0;
            EvaluatedGlyphState state = (uint)unitIndex < (uint)safeStateCount
                ? states[unitIndex]
                : EvaluatedGlyphState.Identity;
            float unitScale = effectUnitScales != null && unitIndex < effectUnitScales.Length
                ? Mathf.Max(0.0001f, effectUnitScales[unitIndex])
                : 1f;
            if (state.positionOffset != Vector3.zero)
                position += placementRotation * Vector3.Scale(
                    placementScale,
                    state.positionOffset * unitScale);
            rotation = state.rotation == Quaternion.identity
                ? placementRotation
                : placementRotation * state.rotation;
            return true;
        }

        internal static bool TryResolveTextCenter(
            Vector3[] basePositions,
            int count,
            GlyphPlacement[] placements,
            int placementCount,
            EvaluatedGlyphState[] states,
            int stateCount,
            float[] effectUnitScales,
            out Vector3 center)
        {
            center = Vector3.zero;
            count = basePositions != null ? Mathf.Min(Mathf.Max(0, count), basePositions.Length) : 0;
            if (count <= 0)
                return false;

            TryResolveUnitPose(
                0,
                basePositions,
                count,
                placements,
                placementCount,
                states,
                stateCount,
                effectUnitScales,
                out Vector3 first,
                out _);
            Vector3 minimum = first;
            Vector3 maximum = minimum;
            for (int i = 1; i < count; i++)
            {
                TryResolveUnitPose(
                    i,
                    basePositions,
                    count,
                    placements,
                    placementCount,
                    states,
                    stateCount,
                    effectUnitScales,
                    out Vector3 position,
                    out _);
                minimum = Vector3.Min(minimum, position);
                maximum = Vector3.Max(maximum, position);
            }
            center = (minimum + maximum) * 0.5f;
            return true;
        }
    }
}
