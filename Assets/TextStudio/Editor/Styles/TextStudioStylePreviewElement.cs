using System;
using TMPro;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    internal sealed class TextStudioStylePreviewElement : VisualElement, IDisposable
    {
        readonly TextStudio2DStyleAsset _style;
        readonly Image _image;
        readonly TextField _sample;
        readonly ObjectField _font;
        readonly ObjectField _fontData;
        readonly Button _play;
        readonly Label _status;
        readonly TextStudioStylePreviewLightingControls _lighting;
        IVisualElementScheduledItem _schedule;
        bool _attached;
        bool _changingPlayMode;
        bool _paused;
        bool _failed;
        float _previewTime;
        ulong _attemptedRevision;
        ulong _statusRevision = ulong.MaxValue;
        internal TextStudioStylePreviewSession Session { get; private set; }
        internal bool IsScheduled => _schedule != null;

        internal TextStudioStylePreviewElement(TextStudio2DStyleAsset style)
        {
            _style = style;
            name = "ts-2d-style-preview";
            _image = new Image { name = "ts-2d-style-preview-image", scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            _image.style.height = 210;
            _image.style.minWidth = 0;
            _image.style.backgroundColor = new Color(.12f, .13f, .15f);
            _sample = new TextField("Preview Text")
            {
                name = "ts-2d-style-preview-text", value = "Text Studio", multiline = true,
                tooltip = "Try the complete style with your own text or markup. This sample never changes the style or a scene object."
            };
            _sample.AddToClassList(BaseField<string>.alignedFieldUssClassName);
            _sample.RegisterValueChangedCallback(evt =>
            {
                _failed = false;
                Session?.SetText(evt.newValue);
            });
            _play = new Button(() => SetPaused(!_paused))
            {
                name = "ts-2d-style-preview-play", text = "Pause",
                tooltip = "Pause or resume animated treatments and text effects. Hidden previews pause their clock."
            };
            _play.style.display = DisplayStyle.None;
            _font = new ObjectField("Preview Font")
            {
                name = "ts-2d-style-preview-font", objectType = typeof(TMP_FontAsset), allowSceneObjects = false,
                tooltip = "Use a different font only in this preview. Leave empty to use the packaged, prepared sample font."
            };
            _fontData = new ObjectField("Prepared Font Data")
            {
                name = "ts-2d-style-preview-font-data", objectType = typeof(TextStudioFontAppearanceData), allowSceneObjects = false,
                tooltip = "Optional matching prepared data for a custom preview font. Contour and prepared-field treatments use this data without modifying it."
            };
            _font.AddToClassList(BaseField<UnityEngine.Object>.alignedFieldUssClassName);
            _fontData.AddToClassList(BaseField<UnityEngine.Object>.alignedFieldUssClassName);
            _font.RegisterValueChangedCallback(_ => ResetSession());
            _fontData.RegisterValueChangedCallback(_ => ResetSession());
            Foldout settings = new Foldout { text = "Preview Settings", value = false, tooltip = "Change preview typography without editing the style or scene." };
            settings.Add(_font);
            settings.Add(_fontData);
            _lighting = new TextStudioStylePreviewLightingControls(_image);
            _status = TextStudioInspectorElements.CreateMutedText(string.Empty);
            _status.name = "ts-2d-style-preview-status";
            Add(TextStudioInspectorElements.CreateSection("Preview", "ts-2d-style-preview-section", _image, _sample, _play, _lighting, settings, _status));
            RegisterCallback<AttachToPanelEvent>(_ => Attach());
            RegisterCallback<DetachFromPanelEvent>(_ => Dispose());
        }

        void Attach()
        {
            if (_attached) return;
            _attached = true;
            _changingPlayMode = EditorApplication.isPlayingOrWillChangePlaymode != EditorApplication.isPlaying;
            Undo.undoRedoPerformed += Invalidate;
            EditorApplication.projectChanged += Invalidate;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += Dispose;
            EditorApplication.quitting += Dispose;
            _schedule = schedule.Execute(Tick).Every(33);
            Invalidate();
        }

        internal void SetPaused(bool paused)
        {
            _paused = paused;
            _play.text = paused ? "Play" : "Pause";
            Session?.SetPaused(paused);
        }

        internal void Invalidate()
        {
            _failed = false;
            _statusRevision = ulong.MaxValue;
            Session?.InvalidateSourceAssets();
        }

        void ResetSession()
        {
            ReleaseSession();
            _failed = false;
            _statusRevision = ulong.MaxValue;
        }

        internal void Tick()
        {
            if (_changingPlayMode || !_attached) return;
            bool visible = TextStudioStylePreviewController.IsVisible(_image);
            if (!visible)
            {
                Session?.Tick(EditorApplication.timeSinceStartup, false);
                return;
            }
            if (_style == null || string.IsNullOrEmpty(_sample.value))
            {
                ReleaseSession();
                SetStatus(_style == null ? "Select a style to preview." : "Enter sample text to preview this style.");
                return;
            }

            if (_failed && _attemptedRevision == TextStudio2DStyleCompiler.ComputeDependencyRevision(_style)) return;
            try
            {
                int width = Mathf.Max(1, Mathf.CeilToInt(_image.contentRect.width * EditorGUIUtility.pixelsPerPoint));
                int height = Mathf.Max(1, Mathf.CeilToInt(_image.contentRect.height * EditorGUIUtility.pixelsPerPoint));
                if (Session == null)
                {
                    TextStudioFontAppearanceData data = _fontData.value as TextStudioFontAppearanceData;
                    TMP_FontAsset font = _font.value as TMP_FontAsset;
                    if (font == null && data != null) font = data.Font as TMP_FontAsset;
                    if (font == null) font = TextStudioVisualDesignCatalog.LoadAppearanceDisplayFont(string.Empty);
                    if (data != null && data.Font != font)
                        throw new InvalidOperationException("Choose prepared data that matches the preview font, or clear Prepared Font Data.");
                    Session = TextStudio2DStyleCatalogProvider.CreateAssetPreview(_style, _sample.value, font, width, height, data, _previewTime,
                        interactiveLighting: true);
                    Session.SetPaused(_paused);
                    _image.image = Session.Texture;
                    _lighting.SetSession(Session);
                    _statusRevision = ulong.MaxValue;
                }
                Session.Resize(width, height);
                if (Session.Tick(EditorApplication.timeSinceStartup, true))
                {
                    _image.MarkDirtyRepaint();
                    _lighting.SetSession(Session);
                }
                _play.style.display = Session.RequiresContinuousRendering ? DisplayStyle.Flex : DisplayStyle.None;
                if (_statusRevision != Session.DependencyRevision)
                {
                    _statusRevision = Session.DependencyRevision;
                    CompiledTextStudio2DStyle program = TextStudio2DStyleCompiler.Compile(_style);
                    SetStatus(!program.IsValid ? "This style has errors. See Needs Attention below."
                        : _font.value != null && _fontData.value == null
                            ? "For font-dependent treatments, assign matching Prepared Font Data in Preview Settings."
                            : string.Empty);
                }
            }
            catch (Exception exception)
            {
                ReleaseSession();
                _failed = true;
                _attemptedRevision = TextStudio2DStyleCompiler.ComputeDependencyRevision(_style);
                SetStatus("Preview unavailable: " + exception.Message);
            }
        }

        void SetStatus(string message)
        {
            if (_status.text != message) _status.text = message;
            _status.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        void OnPlayModeChanged(PlayModeStateChange state)
        {
            _changingPlayMode = state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode;
            if (_changingPlayMode) ReleaseSession();
            else Invalidate();
        }

        void ReleaseSession()
        {
            _lighting.SetSession(null);
            _image.image = null;
            if (Session != null) _previewTime = Session.PreviewTime;
            Session?.Dispose();
            Session = null;
            _play.style.display = DisplayStyle.None;
        }

        public void Dispose()
        {
            _schedule?.Pause();
            _schedule = null;
            if (_attached)
            {
                Undo.undoRedoPerformed -= Invalidate;
                EditorApplication.projectChanged -= Invalidate;
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
                EditorApplication.quitting -= Dispose;
                _attached = false;
            }
            ReleaseSession();
        }
    }
}
