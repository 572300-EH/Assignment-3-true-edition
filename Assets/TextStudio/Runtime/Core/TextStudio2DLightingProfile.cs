using System;
using UnityEngine;

namespace TextStudio
{
    /// <summary>A shared directional light override for explicitly bound TextMesh Pro appearance.</summary>
    [CreateAssetMenu(menuName = "Text Studio/2D Lighting Profile", fileName = "2D Lighting Profile", order = 108)]
    public sealed class TextStudio2DLightingProfile : ScriptableObject
    {
        [SerializeField, Tooltip("Use this light on bound text. Disabling restores each style's own lighting.")]
        bool _overrideLighting = true;
        [SerializeField, Range(-180f, 180f), Tooltip("Light angle in degrees in each glyph's local plane.")]
        float _azimuth = 45f;
        [SerializeField, Range(1f, 89f), Tooltip("Light elevation in degrees above the glyph's plane.")]
        float _elevation = 35f;
        [SerializeField, Range(0f, 2f), Tooltip("Strength of directional highlights, shadows and depth side lighting.")]
        float _intensity = 1f;

        bool _available;
        internal event Action<TextStudio2DLightingProfile> Changed;

        /// <summary>Whether to override the bound styles' own light.</summary>
        public bool OverrideLighting => _overrideLighting;
        /// <summary>Horizontal light angle in the glyph plane, in degrees.</summary>
        public float Azimuth => FiniteClamp(_azimuth, 45f, -180f, 180f);
        /// <summary>Light elevation in degrees above the glyph plane.</summary>
        public float Elevation => FiniteClamp(_elevation, 35f, 1f, 89f);
        /// <summary>Strength of the directional contribution.</summary>
        public float Intensity => FiniteClamp(_intensity, 1f, 0f, 2f);
        internal bool IsAvailable => _available;

        /// <summary>Publishes a single directional light change to all text bound to this profile.</summary>
        public void SetLight(float azimuth, float elevation, float intensity, bool overrideLighting = true)
        {
            azimuth = FiniteClamp(azimuth, 45f, -180f, 180f);
            elevation = FiniteClamp(elevation, 35f, 1f, 89f);
            intensity = FiniteClamp(intensity, 1f, 0f, 2f);
            if (_azimuth == azimuth && _elevation == elevation && _intensity == intensity && _overrideLighting == overrideLighting)
                return;

            _azimuth = azimuth;
            _elevation = elevation;
            _intensity = intensity;
            _overrideLighting = overrideLighting;
            Changed?.Invoke(this);
        }

        void OnEnable()
        {
            _available = true;
            Changed?.Invoke(this);
        }

        void OnDisable()
        {
            _available = false;
            Changed?.Invoke(this);
        }

        void OnValidate() => Changed?.Invoke(this);

        static float FiniteClamp(float value, float fallback, float min, float max) =>
            float.IsFinite(value) ? Mathf.Clamp(value, min, max) : fallback;
    }
}
