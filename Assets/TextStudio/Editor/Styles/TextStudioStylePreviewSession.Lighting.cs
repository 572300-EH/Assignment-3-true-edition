using UnityEngine;

namespace TextStudio.Editor
{
    internal readonly struct TextStudioStylePreviewLight
    {
        internal readonly float Azimuth;
        internal readonly float Elevation;
        internal readonly float Intensity;

        internal TextStudioStylePreviewLight(float azimuth, float elevation, float intensity)
        {
            Azimuth = float.IsNaN(azimuth) ? 0f : Mathf.Clamp(azimuth, -180f, 180f);
            Elevation = float.IsNaN(elevation) ? 0f : Mathf.Clamp(elevation, -85f, 85f);
            Intensity = float.IsNaN(intensity) ? 1f : Mathf.Clamp(intensity, 0f, 2f);
        }
    }

    /// <summary>Controls only a preview environment's owned key light.</summary>
    internal interface ITextStudioStylePreviewLighting
    {
        bool CanAdjust { get; }
        float MinimumElevation { get; }
        TextStudioStylePreviewLight DefaultLight { get; }
        void SetPreviewLight(TextStudioStylePreviewLight light);
        void ResetPreviewLight();
    }

    internal sealed partial class TextStudioStylePreviewSession
    {
        readonly ITextStudioStylePreviewLighting _lighting;
        TextStudioStylePreviewLight _light;
        bool _lightingSweep;
        float _sweepStart;

        internal bool SupportsPreviewLighting => _hub != null && _lighting?.CanAdjust == true;
        internal float PreviewLightMinimumElevation => _lighting?.MinimumElevation ?? -85f;
        internal bool IsLightingSweepPlaying => _lightingSweep;
        internal TextStudioStylePreviewLight PreviewLight => LightAt(PreviewTime);

        internal void SetPreviewLight(TextStudioStylePreviewLight light)
        {
            if (!SupportsPreviewLighting) return;
            _lightingSweep = false;
            _light = new TextStudioStylePreviewLight(light.Azimuth,
                Mathf.Max(light.Elevation, PreviewLightMinimumElevation), light.Intensity);
            _lighting.SetPreviewLight(_light);
            Invalidate();
        }

        internal void ResetPreviewLight()
        {
            if (_hub == null || _lighting == null) return;
            _lightingSweep = false;
            _light = _lighting.DefaultLight;
            _lighting.ResetPreviewLight();
            Invalidate();
        }

        internal void SetLightingSweep(bool playing)
        {
            if (!SupportsPreviewLighting || _lightingSweep == playing) return;
            if (!playing)
            {
                SetPreviewLight(PreviewLight);
                return;
            }

            _sweepStart = PreviewTime;
            _lightingSweep = true;
            Invalidate();
        }

        TextStudioStylePreviewLight LightAt(float time)
        {
            if (!_lightingSweep) return _light;
            float azimuth = Mathf.Repeat(_light.Azimuth + 45f * (time - _sweepStart) + 180f, 360f) - 180f;
            return new TextStudioStylePreviewLight(azimuth, _light.Elevation, _light.Intensity);
        }
    }
}
