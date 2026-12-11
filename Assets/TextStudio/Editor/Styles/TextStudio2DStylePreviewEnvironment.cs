using UnityEngine;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    /// <summary>Owns a temporary light profile for one live TMP style specimen.</summary>
    internal sealed class TextStudio2DStylePreviewEnvironment : ITextStudioStylePreviewEnvironment, ITextStudioStylePreviewLighting
    {
        const TextStudio2DShaderFeatures LitFeatures = TextStudio2DShaderFeatures.Bevel |
            TextStudio2DShaderFeatures.MaterialResponse | TextStudio2DShaderFeatures.FauxDepth;

        TextStudioText _hub;
        TextStudio2DLightingProfile _profile;

        public bool CanAdjust => _hub != null && _hub.CompiledAppearanceStyle is { IsValid: true } style &&
            (TextStudio2DGpuStylePacking.ResolveFeatures(style) & LitFeatures) != 0 && TextStudio2DStyleTable.IsGpuSupported;
        public float MinimumElevation => 1f;
        public TextStudioStylePreviewLight DefaultLight => new TextStudioStylePreviewLight(45f, 35f, 1f);

        internal void Attach(TextStudioText hub) => _hub = hub;

        public void SetPreviewLight(TextStudioStylePreviewLight light)
        {
            if (_hub == null) return;
            if (_profile == null)
            {
                _profile = ScriptableObject.CreateInstance<TextStudio2DLightingProfile>();
                _profile.hideFlags = HideFlags.HideAndDontSave;
            }

            _profile.SetLight(light.Azimuth, light.Elevation, light.Intensity);
            if (!ReferenceEquals(_hub.TypographyLighting, _profile))
                _hub.TypographyLighting = _profile;
        }

        public void ResetPreviewLight()
        {
            if (_hub != null && ReferenceEquals(_hub.TypographyLighting, _profile))
                _hub.TypographyLighting = null;
        }

        public void Render(Camera camera, Bounds subjectBounds) => camera.Render();

        public void Dispose()
        {
            ResetPreviewLight();
            if (_profile != null) Object.DestroyImmediate(_profile);
            _profile = null;
            _hub = null;
        }
    }
}
