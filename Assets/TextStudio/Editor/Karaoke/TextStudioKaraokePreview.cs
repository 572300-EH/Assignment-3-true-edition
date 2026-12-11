using System;
using ImpossibleRobert.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    /// <summary>Renders a karaoke track on a private specimen using the shared style preview stage.</summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal sealed partial class TextStudioKaraokePreview : IDisposable
    {
        internal readonly struct RendererSetup
        {
            internal readonly Action<TextStudioText> Configure;
            internal readonly ITextStudioStylePreviewEnvironment Environment;

            internal RendererSetup(Action<TextStudioText> configure, ITextStudioStylePreviewEnvironment environment)
            {
                Configure = configure;
                Environment = environment;
            }
        }

        const int PreviewWidth = 960;
        const int PreviewHeight = 320;
        static Func<TextStudioText, RendererSetup> s_rendererSetup;
        TextStudioStylePreviewSession _session;
        TextStudioKaraokePlayer _player;
        Material _nativeMaterial;

        internal Texture Texture => _session?.Texture;

        // The add-on supplies only its own renderer and lighting. The song and clock remain in the base package.
        internal static void RegisterRenderer(Func<TextStudioText, RendererSetup> setup) => s_rendererSetup = setup;

        internal TextStudioKaraokePreview(TextStudioKaraokePlayer source = null)
        {
            TextStudioText sourceHub = source != null ? source.Target : null;
            TMP_Text sourceText = sourceHub != null ? sourceHub.GetComponent<TMP_Text>() : null;
            RendererSetup renderer = sourceHub != null && s_rendererSetup != null
                ? s_rendererSetup(sourceHub)
                : default;
            TextStudioKaraokeMarker sourceMarker = source != null ? source.Marker : null;

            try
            {
                _session = new TextStudioStylePreviewSession(
                    string.Empty,
                    sourceText != null ? sourceText.font : null,
                    PreviewWidth,
                    PreviewHeight,
                    renderer.Configure != null,
                    (text, hub) =>
                    {
                        if (sourceText != null) CopyTypography(sourceText, text);
                        if (sourceHub != null) CopyAppearance(sourceHub, hub);
                        hub.SetRunActionsInPreview(false);
                        renderer.Configure?.Invoke(hub);

                        _player = hub.gameObject.AddComponent<TextStudioKaraokePlayer>();
                        if (sourceMarker != null)
                            _player.Marker = TextStudioKaraokeMarkerSetup.CreatePreview(hub, sourceMarker);
                    },
                    refresh: () => _player.RefreshMarker(),
                    environment: renderer.Environment);

                TextStudioKaraokeMarker marker = _player.Marker;
                if (marker != null)
                    _session.ExcludeDecorationFromFraming(marker.transform, marker.Size + marker.Clearance + marker.HopHeight);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Render(TextStudioKaraokeTrack track, TextStudioKaraokeHighlightStyle style, float seconds)
        {
            if (_session == null || _player == null) return;
            if (_player.Track != track || _player.Style != style)
                _player.Configure(track, null, style);

            _player.SetPlaybackTime(seconds);
            // Each frame evaluates the requested song time, independent of editor ticks or scrub direction.
            _session.Render(0f, forceMeshRefresh: false);
        }

        void CopyTypography(TMP_Text source, TextMeshPro destination)
        {
            destination.color = source.color;
            destination.fontStyle = source.fontStyle;
            destination.fontWeight = source.fontWeight;
            destination.fontSize = source.fontSize;
            destination.fontSizeMin = source.fontSizeMin;
            destination.fontSizeMax = source.fontSizeMax;
            destination.enableAutoSizing = source.enableAutoSizing;
            destination.alignment = source.alignment;
            destination.characterSpacing = source.characterSpacing;
            destination.wordSpacing = source.wordSpacing;
            destination.lineSpacing = source.lineSpacing;
            destination.paragraphSpacing = source.paragraphSpacing;
            destination.margin = source.margin;
            destination.overflowMode = source.overflowMode;
            destination.enableVertexGradient = source.enableVertexGradient;
            destination.colorGradient = source.colorGradient;
            destination.colorGradientPreset = source.colorGradientPreset;
            UnityUtils.SetTextMeshProWordWrapping(destination, UnityUtils.GetTextMeshProWordWrapping(source));

            RectTransform sourceRect = source.rectTransform;
            Vector2 size = sourceRect.rect.size;
            RectTransform previewRect = destination.rectTransform;
            Vector2 defaultSize = previewRect.sizeDelta;
            previewRect.pivot = sourceRect.pivot;
            previewRect.sizeDelta = new Vector2(
                size.x > 0f ? size.x : defaultSize.x,
                size.y > 0f ? size.y : defaultSize.y);

            // Canvas-space text can use hundreds of units. Keep the same proportions inside the stage's clip planes.
            float layoutSize = Mathf.Max(Mathf.Max(size.x, size.y), source.fontSize);
            if (layoutSize > 80f)
                previewRect.localScale = Vector3.one * (80f / layoutSize);

            CopyTextDirection(source, destination);
            Material sourceMaterial = source.fontSharedMaterial;
            if (sourceMaterial == null || destination.font == null ||
                (source.font != null && sourceMaterial == source.font.material))
                return;

            _nativeMaterial = new Material(sourceMaterial) { hideFlags = HideFlags.HideAndDontSave };
            if (destination.font.atlasTextures.Length > 0)
                _nativeMaterial.mainTexture = destination.font.atlasTextures[0];
            destination.fontSharedMaterial = _nativeMaterial;
        }

        static void CopyTextDirection(TMP_Text source, TMP_Text destination)
        {
            using SerializedObject sourceSettings = new SerializedObject(source);
            using SerializedObject destinationSettings = new SerializedObject(destination);
            SerializedProperty direction = sourceSettings.FindProperty("m_isRightToLeft") ??
                sourceSettings.FindProperty("m_TextDirection") ??
                sourceSettings.FindProperty("m_textDirection");
            if (direction == null || destinationSettings.FindProperty(direction.propertyPath) == null)
                return;
            destinationSettings.CopyFromSerializedProperty(direction);
            destinationSettings.ApplyModifiedPropertiesWithoutUndo();
        }

        static void CopyAppearance(TextStudioText source, TextStudioText destination)
        {
            for (int index = 0; index < source.AppearanceFontCount; index++)
            {
                TextStudioFontAppearanceData font = source.GetAppearanceFont(index);
                if (font != null) destination.SetAppearanceFont(font);
            }

            if (source.AppearanceSource == TextStudioAppearanceSource.Style)
                destination.SetAppearanceStyle(source.AppearanceStyle);
            else
                destination.ApplyAppearanceSettings(source.InlineAppearanceSettings);

            destination.TypographyLighting = source.TypographyLighting;
            destination.MotionPolicy = source.MotionPolicy;
        }

        public void Dispose()
        {
            try { _session?.Dispose(); }
            finally
            {
                _session = null;
                _player = null;
                if (_nativeMaterial != null) Object.DestroyImmediate(_nativeMaterial);
                _nativeMaterial = null;
            }
        }
    }
}
