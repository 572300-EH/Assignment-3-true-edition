using TMPro;
using UnityEngine;

namespace TextStudio
{
    internal sealed partial class TextStudioTMPFrameApplier
    {
        TextStudioCageField _cageField;
        Rect _cageBounds;
        float _cageStrength;
        TextStudioCageGlyphMode _cageMode;
        bool _cageChanged;
        bool _cageApplied;
        bool _cageOutputChanged;
        TextStudioCageQuad[] _cageOriginal;
        TextStudioCageQuad[] _cageDeformed;

        internal bool RequiresCageVertexPass => _cageField != null || _cageChanged || _cageApplied;
        internal string CageOutputDiagnostic { get; private set; } = string.Empty;

        /// <summary>The cage field the next submission deforms the glyph quads with, or null.</summary>
        internal TextStudioCageField CageField => _cageField;
        /// <summary>The field the submitted quads hold, or null while a folded cage left them at their source pose.</summary>
        internal TextStudioCageField AppliedCageField => _cageApplied ? _cageField : null;
        internal Rect CageBounds => _cageBounds;
        internal float CageStrength => _cageStrength;

        /// <summary>
        /// True while the submitted quads hold a pose the frame's own animated states and placements do not describe, so
        /// retained rows read that pose from the mesh instead of composing it again.
        /// </summary>
        internal bool HasSubmittedPose(in TextStudioFrame frame) =>
            _cageApplied || frame.GlyphStates.IsCreated && frame.GlyphStateCount > 0;

        /// <summary>
        /// Reports once that a cage change moved the submitted quads. Renderers holding a copy of those quads rebuild for it,
        /// because no glyph of the frame is dirty for a change of strength, field or bounds.
        /// </summary>
        internal bool ConsumeCageOutputChange()
        {
            bool changed = _cageOutputChanged;
            _cageOutputChanged = false;
            return changed;
        }

        internal void ConfigureCage(TextStudioCageField field, Rect bounds, float strength, TextStudioCageGlyphMode mode)
        {
            if (ReferenceEquals(_cageField, field) &&
                (field == null || (_cageBounds.Equals(bounds) && _cageStrength.Equals(strength) && _cageMode == mode)))
                return;

            _cageField = field;
            _cageBounds = bounds;
            _cageStrength = strength;
            _cageMode = mode;
            _cageChanged = true;
            CageOutputDiagnostic = string.Empty;
        }

        void ClearCageOutput()
        {
            _cageApplied = false;
            _cageChanged = _cageField != null;
            _cageOriginal = null;
            _cageDeformed = null;
            CageOutputDiagnostic = string.Empty;
        }

        Vector3[] GetCageQuad(TMP_TextInfo info, in TMP_CharacterInfo character)
        {
            if (!character.isVisible || (uint)character.materialReferenceIndex >= (uint)info.meshInfo.Length)
                return null;

            Vector3[] vertices = info.meshInfo[character.materialReferenceIndex].vertices;
            return HasQuad(vertices, character.vertexIndex) ? vertices : null;
        }

        bool RestoreCageVertices(TMP_TextInfo info)
        {
            if (!_cageApplied) return false;
            _cageApplied = false;
            CopyCageVertices(info, _cageOriginal);
            return true;
        }

        bool ApplyCageVertices(TMP_TextInfo info)
        {
            _cageOutputChanged |= _cageChanged;
            _cageChanged = false;
            if (_cageField == null)
            {
                _cageOriginal = null;
                _cageDeformed = null;
                return false;
            }

            int count = Mathf.Min(info.characterCount, info.characterInfo.Length);
            if (_cageOriginal == null || _cageOriginal.Length < count)
            {
                int capacity = TextStudioBufferCapacity.ForCount(count);
                _cageOriginal = new TextStudioCageQuad[capacity];
                _cageDeformed = new TextStudioCageQuad[capacity];
            }

            // Use native addresses, including fallback and sprite glyphs without a Text Studio unit.
            for (int index = 0; index < count; index++)
            {
                ref readonly TMP_CharacterInfo character = ref info.characterInfo[index];
                Vector3[] vertices = GetCageQuad(info, in character);
                if (vertices == null) continue;

                int start = character.vertexIndex;
                TextStudioCageQuad quad = new TextStudioCageQuad(vertices[start], vertices[start + 1], vertices[start + 2], vertices[start + 3]);
                _cageOriginal[index] = quad;
                if (!quad.TryDeform(_cageField, _cageBounds, _cageStrength, _cageMode, out _cageDeformed[index], out string diagnostic))
                {
                    CageOutputDiagnostic = diagnostic;
                    return false;
                }
            }

            CageOutputDiagnostic = string.Empty;
            CopyCageVertices(info, _cageDeformed);
            _cageApplied = true;
            return true;
        }

        void CopyCageVertices(TMP_TextInfo info, TextStudioCageQuad[] source)
        {
            int count = Mathf.Min(info.characterCount, Mathf.Min(info.characterInfo.Length, source.Length));
            for (int index = 0; index < count; index++)
            {
                ref readonly TMP_CharacterInfo character = ref info.characterInfo[index];
                Vector3[] vertices = GetCageQuad(info, in character);
                if (vertices == null) continue;
                int start = character.vertexIndex;
                for (int corner = 0; corner < 4; corner++) vertices[start + corner] = source[index].GetCorner(corner);
            }
        }
    }
}
