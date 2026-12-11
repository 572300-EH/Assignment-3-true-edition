using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    /// <summary>A renderer-owned lighting environment with the same lifetime as its preview specimen.</summary>
    internal interface ITextStudioStylePreviewEnvironment : IDisposable
    {
        void Render(Camera camera, Bounds subjectBounds);
    }

    /// <summary>One isolated rendered specimen, shared by live selection and generated thumbnails.</summary>
    internal sealed partial class TextStudioStylePreviewSession : IDisposable
    {
        Scene _scene;
        Camera _camera;
        TextMeshPro _text;
        TextStudioText _hub;
        RenderTexture _texture;
        TextStudioStylePreviewFonts _fonts;
        readonly bool _threeD;
        readonly Action _refresh;
        readonly ITextStudioStylePreviewEnvironment _environment;
        readonly Func<ulong> _dependencyRevision;
        readonly TextStudioStylePreviewController _controller;
        readonly Action<float> _render;
        float _presentedTime;
        bool _checkImportedFonts;
        Transform _framingDecoration;
        float _decorationHeadroom;
        readonly System.Collections.Generic.List<MeshRenderer> _renderers = new System.Collections.Generic.List<MeshRenderer>();
        internal Texture Texture => _texture;
        internal int RenderCount { get; private set; }
        internal bool RequiresContinuousRendering =>
            _hub != null && ((_lightingSweep && SupportsPreviewLighting) || _dependencyRevision == null || _hub.RequiresContinuousEvaluation);
        internal bool IsPaused => _controller.IsPaused;
        internal float PreviewTime => _controller.Time;
        internal ulong DependencyRevision => _controller.Revision;
        internal TMP_FontAsset Font => _text != null ? _text.font : null;
        internal TextStudioFontAppearanceData PreparedFont => _hub != null ? _hub.FindAppearanceFont(Font) : null;

        internal TextStudioStylePreviewSession(string sample, TMP_FontAsset font, int width, int height, bool threeD, Action<TextMeshPro, TextStudioText> configure, Action refresh = null, ITextStudioStylePreviewEnvironment environment = null, Func<ulong> dependencyRevision = null, float initialTime = 0f, bool interactiveLighting = false)
        {
            _threeD = threeD;
            _refresh = refresh;
            _environment = environment;
            _lighting = interactiveLighting ? environment as ITextStudioStylePreviewLighting : null;
            if (_lighting != null) _light = _lighting.DefaultLight;
            _dependencyRevision = dependencyRevision;
            _controller = new TextStudioStylePreviewController(EditorApplication.timeSinceStartup, initialTime);
            _render = Render;
            try
            {
                _scene = EditorSceneManager.NewPreviewScene();
                if (!_scene.IsValid() || EditorSceneManager.GetSceneCullingMask(_scene) == 0)
                    throw new InvalidOperationException("Close unused preview windows, then try again.");
                GameObject cameraObject = NewObject("Style Preview Camera", typeof(Camera));
                _camera = cameraObject.GetComponent<Camera>();
                _camera.scene = _scene;
                _camera.enabled = false;
                _camera.orthographic = true;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = new Color(.12f, .13f, .15f);
                _camera.nearClipPlane = .01f;
                _camera.farClipPlane = 1000;
                _camera.transform.rotation = threeD ? Quaternion.Euler(10f, -18f, 0f) : Quaternion.identity;
                _texture = new RenderTexture(width, height, 24) { hideFlags = HideFlags.HideAndDontSave, antiAliasing = 4 };
                _texture.Create();
                _camera.targetTexture = _texture;
                GameObject textObject = NewObject("Style Preview Text");
                textObject.SetActive(false);
                _text = textObject.AddComponent<TextMeshPro>();
                TMP_FontAsset sourceFont = font != null ? font : TMP_Settings.defaultFontAsset;
                if (sourceFont == null) throw new InvalidOperationException("Assign a default TextMeshPro font to preview this style.");
                _fonts = new TextStudioStylePreviewFonts(sourceFont);
                _text.font = _fonts.Font;
                _text.fontSize = 6;
                _text.alignment = TextAlignmentOptions.Center;
                _text.rectTransform.sizeDelta = new Vector2(36, 18);
                _text.text = sample;
                _hub = textObject.AddComponent<TextStudioText>();
                _hub.SetAuthoringMode(TextStudioAuthoringMode.Preview);
                _hub.SetRevealMode(RevealMode.Instant);
                configure(_text, _hub);
                _fonts.BindPreparedFonts(_hub);
                // This session supplies the clock; the shared editor ticker must not advance its specimen.
                using (SerializedObject settings = new SerializedObject(_hub))
                {
                    settings.FindProperty("_timing").FindPropertyRelative("_tickInEditMode").boolValue = false;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                }
                textObject.SetActive(true);
                _hub.SetText(sample);
                _hub.SkipReveal();
                _hub.DiscoverRenderersAndProviders();
                FrameCamera();
                Tick(EditorApplication.timeSinceStartup, true);
            }
            catch { Dispose(); throw; }
        }

        GameObject NewObject(string name, params Type[] types)
        {
            GameObject result = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave, types);
            SceneManager.MoveGameObjectToScene(result, _scene);
            return result;
        }

        internal void SetText(string text)
        {
            if (_hub == null) return;
            _hub.SetText(text);
            Invalidate();
        }

        internal void Invalidate() => _controller.Invalidate();

        internal void ExcludeDecorationFromFraming(Transform decoration, float relativeHeadroom)
        {
            _framingDecoration = decoration;
            _decorationHeadroom = Mathf.Max(0f, relativeHeadroom);
            Invalidate();
        }

        internal Func<bool> CaptureContentValidity()
        {
            if (_hub == null || _fonts == null || _dependencyRevision == null) return null;
            Func<ulong> revision = _dependencyRevision;
            ulong version = revision();
            RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
            ColorSpace colorSpace = QualitySettings.activeColorSpace;
            HashSet<Object> sources = new HashSet<Object> { pipeline };
            foreach (Renderer renderer in _text.GetComponentsInChildren<Renderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                    if (material != null) sources.Add(material.shader);
            Func<bool> sourcesCurrent = _fonts.CaptureSourceValidity(sources);
            return () => revision() == version && sourcesCurrent() &&
                GraphicsSettings.currentRenderPipeline == pipeline && QualitySettings.activeColorSpace == colorSpace;
        }

        internal void InvalidateSourceAssets()
        {
            _checkImportedFonts = true;
            Invalidate();
        }

        internal void SetPaused(bool paused) => _controller.SetPaused(paused, EditorApplication.timeSinceStartup);

        internal bool Tick(double now, bool visible)
        {
            if (_hub == null) return false;
            if (visible)
            {
                if (_fonts != null && _fonts.SourcesChanged(_checkImportedFonts)) RefreshFonts();
                _checkImportedFonts = false;
            }
            return _controller.Tick(now, visible, visible && RequiresContinuousRendering,
                visible && _dependencyRevision != null ? _dependencyRevision() : 0, _render);
        }

        void RefreshFonts()
        {
            TextStudioStylePreviewFonts replacement = _fonts.CreateUpdatedCopy();
            try { replacement.ApplyTo(_text, _hub); }
            catch { replacement.Dispose(); throw; }
            _fonts.Dispose();
            _fonts = replacement;
            Invalidate();
        }

        internal void Resize(int width, int height)
        {
            width = Mathf.Clamp(width, 1, SystemInfo.maxTextureSize);
            height = Mathf.Clamp(height, 1, SystemInfo.maxTextureSize);
            if (_texture == null || _texture.width == width && _texture.height == height) return;
            _texture.Release();
            _texture.width = width;
            _texture.height = height;
            _texture.Create();
            Invalidate();
        }

        Bounds FrameCamera()
        {
            Bounds bounds = _text.bounds;
            if (_threeD)
            {
                _renderers.Clear();
                _hub.GetComponentsInChildren(false, _renderers);
                bool found = false;
                foreach (MeshRenderer renderer in _renderers)
                {
                    if (!renderer.enabled || renderer.gameObject == _text.gameObject) continue;
                    if (_framingDecoration != null && renderer.transform.IsChildOf(_framingDecoration)) continue;
                    if (!found) { bounds = renderer.bounds; found = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
            }
            if (_framingDecoration != null && _decorationHeadroom > 0f)
            {
                bounds.Encapsulate(bounds.center +
                    Vector3.up * (bounds.extents.y + bounds.size.y * _decorationHeadroom));
            }
            _camera.aspect = (float)_texture.width / _texture.height;
            float radius = Mathf.Max(.5f, bounds.extents.magnitude);
            _camera.transform.position = bounds.center - _camera.transform.forward * Mathf.Max(20f, radius * 4f);
            Quaternion inverseRotation = Quaternion.Inverse(_camera.transform.rotation);
            Vector3 minimum = bounds.min;
            Vector3 maximum = bounds.max;
            float halfWidth = 0f;
            float halfHeight = 0f;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = new Vector3(
                    (corner & 1) == 0 ? minimum.x : maximum.x,
                    (corner & 2) == 0 ? minimum.y : maximum.y,
                    (corner & 4) == 0 ? minimum.z : maximum.z);
                Vector3 projected = inverseRotation * (point - bounds.center);
                halfWidth = Mathf.Max(halfWidth, Mathf.Abs(projected.x));
                halfHeight = Mathf.Max(halfHeight, Mathf.Abs(projected.y));
            }
            _camera.orthographicSize = Mathf.Max(.05f,
                Mathf.Max(halfHeight, halfWidth / _camera.aspect) * (_threeD ? 1.18f : 1.4f));
            return bounds;
        }

        internal void Render(float time) => Render(time, forceMeshRefresh: true);

        internal void Render(float time, bool forceMeshRefresh)
        {
            if (_hub == null || _camera == null) return;
            RenderTexture previousTexture = RenderTexture.active;
            try
            {
                Camera previousCamera = Camera.current;
                try
                {
                    // Prepared fields must measure this output, including before the disabled camera's first render.
                    Camera.SetupCurrent(_camera);
                    // The controller gives elapsed session time, while the hub advances by delta.
                    float deltaTime = Mathf.Max(0f, time - _presentedTime);
                    _presentedTime += deltaTime;
                    if (forceMeshRefresh)
                        _hub.ForceMeshRefresh(deltaTime);
                    else
                    {
                        _hub.PerformTick(deltaTime);
                        TextStudio2DHeroSubmission.Flush();
                    }
                    _refresh?.Invoke();
                }
                finally { Camera.SetupCurrent(previousCamera); }
                Bounds bounds = FrameCamera();
                if (_lightingSweep && SupportsPreviewLighting) _lighting.SetPreviewLight(LightAt(time));
                if (_environment != null) _environment.Render(_camera, bounds);
                else _camera.Render();
                RenderCount++;
            }
            finally { RenderTexture.active = previousTexture; }
        }

        internal Texture2D Capture()
        {
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = _texture;
                Texture2D image = new Texture2D(_texture.width, _texture.height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
                image.Apply(false, false);
                return image;
            }
            finally { RenderTexture.active = previous; }
        }

        public void Dispose()
        {
            if (_camera != null) _camera.targetTexture = null;
            try { _environment?.Dispose(); }
            finally
            {
                if (_scene.IsValid()) EditorSceneManager.ClosePreviewScene(_scene);
                _scene = default;
                _fonts?.Dispose();
                _fonts = null;
                if (_texture != null) { _texture.Release(); Object.DestroyImmediate(_texture); }
                _texture = null; _hub = null; _text = null; _camera = null;
                _renderers.Clear();
            }
        }
    }
}
