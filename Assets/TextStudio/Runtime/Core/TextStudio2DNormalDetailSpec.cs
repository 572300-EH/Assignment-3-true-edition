using System;
using UnityEngine;

namespace TextStudio
{
    /// <summary>How the source texture encodes tangent-space normals.</summary>
    public enum TextStudio2DNormalMapEncoding : byte
    {
        /// <summary>Linear RGB stores XYZ as zero through one. Import with sRGB disabled.</summary>
        LinearRgb = 0,
        /// <summary>A texture imported using Unity's Normal Map texture type and platform packing.</summary>
        UnityNormalMap = 1
    }

    /// <summary>Optional glyph-local surface detail. A missing texture or zero strength preserves the original response.</summary>
    [Serializable]
    public struct TextStudio2DNormalDetailSpec
    {
        [SerializeField, Tooltip("Normal texture repeated over each glyph. Choose its matching encoding below. The shared linear half-float bank resamples it to 512 pixels and never modifies the source asset.")] Texture2D _texture;
        [SerializeField, Tooltip("Linear RGB requires sRGB off; Unity Normal Map decodes the platform-specific normal-map import format.")] TextStudio2DNormalMapEncoding _encoding;
        [SerializeField, Range(0f, 4f), Tooltip("Surface detail strength. Zero disables sampling and retains the existing material response.")] float _strength;
        [SerializeField, TextStudio2DParameter(TextStudio2DParameterKind.PaintScale), Tooltip("Glyph-local detail scale. Negative axes mirror both the pattern and its normal direction.")] Vector2 _scale;
        [SerializeField, Tooltip("Move the detail in glyph-local coordinates.")] Vector2 _offset;
        [SerializeField, Tooltip("Rotate the detail and its normal direction in degrees.")] float _angle;

        public Texture2D Texture => _texture;
        public TextStudio2DNormalMapEncoding Encoding => _encoding;
        public float Strength => _strength;
        public Vector2 Scale => _scale == Vector2.zero ? Vector2.one : _scale;
        public Vector2 Offset => _offset;
        public float Angle => _angle;
        public bool IsEnabled => _texture != null && _strength > 0f;

        /// <summary>Creates detail with explicit source encoding and glyph-local mapping.</summary>
        public TextStudio2DNormalDetailSpec(Texture2D texture, float strength = 1f,
            TextStudio2DNormalMapEncoding encoding = TextStudio2DNormalMapEncoding.LinearRgb,
            Vector2? scale = null, Vector2 offset = default, float angle = 0f)
        {
            _texture = texture;
            _encoding = encoding;
            _strength = strength;
            _scale = scale ?? Vector2.one;
            _offset = offset;
            _angle = angle;
        }
    }
}
