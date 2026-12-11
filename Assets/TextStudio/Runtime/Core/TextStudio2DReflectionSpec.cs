using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace TextStudio
{
    /// <summary>Optional glyph-local reflection from a square octahedral radiance map.</summary>
    [Serializable]
    public struct TextStudio2DReflectionSpec
    {
        [SerializeField, Tooltip("Square octahedral map with +Z at the center and -Z in the corners. Import as linear, uncompressed RGBA Half.")]
        Texture2D _map;
        [SerializeField, Range(0f, 1f), Tooltip("Blend the authored Environment color toward the sampled radiance. Environment alpha still controls contribution.")]
        float _strength;

        public Texture2D Map => _map;
        public float Strength => _strength;
        public bool IsEnabled => _map != null && _strength > 0f;

        /// <summary>Creates a reflection setting from an octahedral radiance map and its environment-color blend strength.</summary>
        public TextStudio2DReflectionSpec(Texture2D map, float strength = 1f)
        {
            _map = map;
            _strength = strength;
        }

        internal static bool IsSupportedMap(Texture2D map) =>
            map != null && map.width == map.height &&
            map.graphicsFormat == GraphicsFormat.R16G16B16A16_SFloat;
    }
}
