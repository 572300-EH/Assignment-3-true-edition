using System;
using System.Collections.Generic;
using ImpossibleRobert.Common;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

namespace TextStudio.Editor
{
    internal enum TextStudioReactionPreviewAcquisitionStage
    {
        Scene,
        Camera,
        Destination,
        RenderTarget,
        Readback,
        FirstFrame
    }

    /// <summary>Renders a qualified reaction session with native TMP glyph geometry in an isolated scene.</summary>
#if UNITY_6000_7_OR_NEWER
    // Preview resources are disposed explicitly before entering Play Mode and on editor shutdown.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal sealed class TextStudioReactionPreviewFrameRenderer : ITextStudioPreviewExportFrameRenderer
    {
        sealed class OutgoingLayer : IDisposable
        {
            readonly TextStudioReactionPreviewFrameRenderer _owner;
            readonly GameObject _object;
            readonly TextMeshPro _text;
            readonly TextStudioTMPFrameApplier _applier = new TextStudioTMPFrameApplier();
            readonly GlyphDirtyBits _dirty = new GlyphDirtyBits();
            readonly EvaluatedGlyphState[] _states;

            internal OutgoingLayer(TextStudioReactionPreviewFrameRenderer owner, int slot)
            {
                _owner = owner;
                _object = owner.CreateTextObject("Text Studio Reaction Output " + slot,
                    owner._beforeDisplay, owner._font, -0.05f);
                try
                {
                    _text = _object.GetComponent<TextMeshPro>();
                    _object.GetComponent<MeshRenderer>().sortingOrder = 1;
                    _applier.CacheSourceData(_text.textInfo, owner._session.BeforePlan);
                    _states = new EvaluatedGlyphState[owner._session.BeforePlan.VisibleGlyphCount];
                    _dirty.EnsureCapacity(_states.Length);
                    _object.SetActive(false);
                }
                catch
                {
                    _applier.Clear();
                    UnityEngine.Object.DestroyImmediate(_object);
                    throw;
                }
            }

            internal void Apply(int unit, in TextStudioReactionVisualSample sample,
                float time)
            {
                if (!_object.activeSelf)
                {
                    _object.SetActive(true);
                    _text.ForceMeshUpdate(true, true);
                    _applier.Clear();
                    _applier.CacheSourceData(_text.textInfo, _owner._session.BeforePlan);
                }
                for (int i = 0; i < _states.Length; i++)
                {
                    _states[i] = EvaluatedGlyphState.Identity;
                    _states[i].alpha = 0f;
                }
                if (unit >= 0 && unit < _states.Length && _owner._session.IsOutgoingChanged(unit))
                {
                    _states[unit].positionOffset = sample.LocalOffset;
                    _states[unit].rotation = sample.LocalRotation;
                    _states[unit].scale = sample.LocalScale;
                    _states[unit].alpha = sample.Alpha;
                    _states[unit].BlendColor(sample.Tint, TextStudioColorBlendMode.Set, 1f);
                }
                _dirty.SetAllDirty(_states.Length);
                TextStudioFrame frame = new TextStudioFrame(
                    _owner._session.BeforePlan, null, 0, null, PlacementMode.Linear,
                    _states, _states.Length, _dirty, 1f, DirtyFlags.Animation,
                    deltaTime: 0f, time: time);
                _applier.ApplyFrame(_text, in frame, null, null, true, 1f, false);
            }

            internal void Hide() => _object.SetActive(false);

            public void Dispose()
            {
                try { _applier.Clear(); }
                finally { if (_object != null) UnityEngine.Object.DestroyImmediate(_object); }
            }
        }

        static readonly HashSet<TextStudioReactionPreviewFrameRenderer> s_active =
            new HashSet<TextStudioReactionPreviewFrameRenderer>();

        static TextStudioReactionPreviewFrameRenderer()
        {
            AssemblyReloadEvents.beforeAssemblyReload += DisposeAll;
            EditorApplication.quitting += DisposeAll;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode) DisposeAll();
            };
        }

        static void DisposeAll()
        {
            if (s_active.Count == 0) return;
            TextStudioReactionPreviewFrameRenderer[] renderers =
                new TextStudioReactionPreviewFrameRenderer[s_active.Count];
            s_active.CopyTo(renderers);
            for (int i = 0; i < renderers.Length; i++)
                try { renderers[i].Dispose(); }
                catch (Exception exception) { Debug.LogException(exception); }
        }

        readonly TextStudioReactionPreviewSession _session;
        readonly bool _ownsSession;
        readonly TMP_FontAsset _font;
        readonly string _beforeDisplay;
        readonly Scene _scene;
        readonly GameObject _cameraObject;
        readonly GameObject _afterObject;
        readonly Camera _camera;
        readonly RenderTexture _target;
        readonly Texture2D _readback;
        readonly OutgoingLayer[] _layers;
        readonly TextStudioReactionPreviewParticleMesh[] _particleLayers;
        readonly TextStudioTMPFrameApplier _revealApplier;
        readonly EvaluatedGlyphState[] _revealStates;
        readonly GlyphDirtyBits _revealDirty;
        GlyphPlacement[] _timedPlacements;
        Vector3[] _timedBasePositions;
        TextStudioTMPFrameApplier.PlacementCoordinateMap _timedPlacementMap;
        bool _disposed;

        internal TextStudioReactionPreviewFrameRenderer(
            TextStudioReactionPreviewSession session, int width, int height,
            TMP_FontAsset font = null,
            Action<TextStudioReactionPreviewAcquisitionStage> afterAcquisition = null,
            bool ownsSession = true,
            TextStudioText pathSource = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _ownsSession = ownsSession;
            _font = font != null ? font : TMP_Settings.defaultFontAsset;
            if (_font == null || _font.atlasPopulationMode != AtlasPopulationMode.Static)
            {
                if (_ownsSession) _session.Dispose();
                throw new InvalidOperationException(
                    "Reaction preview needs a static TMP font asset with a stable atlas.");
            }
            _beforeDisplay = Display(session.BeforePlan);
            string afterDisplay = Display(session.AfterPlan);
            if (!FontContains(_font, _beforeDisplay) || !FontContains(_font, afterDisplay))
            {
                if (_ownsSession) _session.Dispose();
                throw new InvalidOperationException(
                    "The static TMP preview font does not contain every sample glyph.");
            }

            try
            {
                _scene = EditorSceneManager.NewPreviewScene();
                if (EditorSceneManager.GetSceneCullingMask(_scene) == 0)
                    throw new InvalidOperationException(
                        "Unity could not allocate an isolated reaction preview scene.");
                afterAcquisition?.Invoke(TextStudioReactionPreviewAcquisitionStage.Scene);
                _cameraObject = EditorUtility.CreateGameObjectWithHideFlags(
                    "Text Studio Reaction Preview Camera", HideFlags.HideAndDontSave,
                    typeof(Camera));
                SceneManager.MoveGameObjectToScene(_cameraObject, _scene);
                afterAcquisition?.Invoke(TextStudioReactionPreviewAcquisitionStage.Camera);
                _camera = _cameraObject.GetComponent<Camera>();
                _camera.scene = _scene;
                _camera.orthographic = true;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = new Color32(31, 34, 40, 255);
                _camera.nearClipPlane = .1f;
                _camera.farClipPlane = 100f;
                _camera.transform.position = new Vector3(0f, 0f, -20f);
                _camera.allowHDR = false;
                _camera.allowMSAA = false;

                _afterObject = CreateTextObject("Text Studio Reaction Destination",
                    afterDisplay, _font, 0f);
                _afterObject.GetComponent<MeshRenderer>().sortingOrder = 0;
                Bounds afterBounds = _afterObject.GetComponent<TextMeshPro>().textBounds;
                _layers = new OutgoingLayer[_session.OutputCapacity];
                if (_session.IsTimedReveal)
                {
                    _revealApplier = new TextStudioTMPFrameApplier();
                    _revealStates = new EvaluatedGlyphState[_session.AfterPlan.VisibleGlyphCount];
                    _revealDirty = new GlyphDirtyBits();
                    _revealDirty.EnsureCapacity(_revealStates.Length);
                    _revealApplier.CacheSourceData(
                        _afterObject.GetComponent<TextMeshPro>().textInfo, _session.AfterPlan);
                }
                if (_session.HasParticleActions)
                {
                    _particleLayers = new TextStudioReactionPreviewParticleMesh[
                        TextStudioReactionPreviewParticles.MaximumResponses];
                    if (_session.IsTimedReveal) CaptureTimedParticleAnchors(afterDisplay, pathSource);
                    else CaptureParticleAnchors();
                }
                afterAcquisition?.Invoke(TextStudioReactionPreviewAcquisitionStage.Destination);

                int safeWidth = Mathf.Clamp(width, 64, 4096);
                int safeHeight = Mathf.Clamp(height, 64, 4096);
                _target = new RenderTexture(safeWidth, safeHeight, 24,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    name = "Text Studio Reaction Preview Frame",
                    hideFlags = HideFlags.HideAndDontSave,
                    antiAliasing = 1,
                    useMipMap = false,
                    autoGenerateMips = false
                };
                _target.Create();
                _camera.targetTexture = _target;
                afterAcquisition?.Invoke(TextStudioReactionPreviewAcquisitionStage.RenderTarget);
                _readback = new Texture2D(safeWidth, safeHeight, TextureFormat.RGBA32,
                    false, false)
                {
                    name = "Text Studio Reaction Preview Readback",
                    hideFlags = HideFlags.HideAndDontSave
                };
                afterAcquisition?.Invoke(TextStudioReactionPreviewAcquisitionStage.Readback);

                if (_timedPlacements != null)
                    afterBounds = FrameStaticPlacements(afterBounds);
                Bounds beforeBounds = _session.IsTimedReveal ? afterBounds : MeasureText(_beforeDisplay, _font);
                float aspect = safeWidth / (float)safeHeight;
                float halfWidth = Mathf.Max(beforeBounds.extents.x, afterBounds.extents.x);
                float halfHeight = Mathf.Max(beforeBounds.extents.y, afterBounds.extents.y);
                _camera.orthographicSize = Mathf.Max(1f,
                    Mathf.Max(halfHeight, halfWidth / aspect) * 1.35f);
                s_active.Add(this);
                RenderAt(0f);
                afterAcquisition?.Invoke(TextStudioReactionPreviewAcquisitionStage.FirstFrame);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal RenderTexture Target => _target;
        internal TMP_FontAsset Font => _font;
        internal float TimedDuration => _session.TimedDuration;
        internal bool CanExportAnimation => !_disposed && _session.HasParticleActions;
        internal TextStudioReactionPreviewSession CreateAnimationSnapshot() =>
            _session.CreateAnimationSnapshot();

        Texture ITextStudioPreviewExportFrameRenderer.TargetTexture => _target;
        void ITextStudioPreviewExportFrameRenderer.RenderToTarget(float lifecycleTime) => RenderAt(lifecycleTime);
        void ITextStudioPreviewExportFrameRenderer.RenderToTarget(float continuousTime, float lifecycleTime) =>
            RenderAt(lifecycleTime);
        Texture2D ITextStudioPreviewExportFrameRenderer.Render(float lifecycleTime)
        {
            RenderAt(lifecycleTime);
            return Readback();
        }
        void ITextStudioPreviewExportFrameRenderer.ResetEvaluation() => _session.ResetEvaluation();

        internal int LiveNativeObjectCount => (_cameraObject != null ? 1 : 0) +
            (_afterObject != null ? 1 : 0) + ActiveLayerCount;
        internal int ActiveLayerCount
        {
            get
            {
                if (_layers == null) return 0;
                int count = 0;
                for (int i = 0; i < _layers.Length; i++)
                    if (_layers[i] != null) count++;
                return count;
            }
        }

        internal void RenderAt(float seconds)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TextStudioReactionPreviewFrameRenderer));
            try
            {
                _session.Seek(seconds);
                if (_revealApplier != null) ApplyTimedReveal();
                for (int slot = 0; slot < _layers.Length; slot++)
                {
                    if (_session.TryGetOutput(slot, out int unit,
                            out TextStudioReactionVisualSample sample))
                    {
                        _layers[slot] ??= new OutgoingLayer(this, slot);
                        _layers[slot].Apply(unit, in sample, seconds);
                    }
                    else
                        _layers[slot]?.Hide();
                }
                if (_particleLayers != null)
                    for (int slot = 0; slot < _particleLayers.Length; slot++)
                    {
                        TextStudioReactionPreviewParticles.Frame frame = _session.GetParticleOutput(slot);
                        if (frame != null)
                            _particleLayers[slot] ??= new TextStudioReactionPreviewParticleMesh(_scene);
                        _particleLayers[slot]?.Apply(frame);
                    }
                _camera.Render();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal Texture2D Readback()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TextStudioReactionPreviewFrameRenderer));
            try
            {
                RenderTexture previous = RenderTexture.active;
                try
                {
                    RenderTexture.active = _target;
                    _readback.ReadPixels(new Rect(0, 0, _target.width, _target.height), 0, 0);
                    _readback.Apply(false, false);
                    return _readback;
                }
                finally { RenderTexture.active = previous; }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        GameObject CreateTextObject(string name, string value, TMP_FontAsset font, float z)
        {
            GameObject go = EditorUtility.CreateGameObjectWithHideFlags(name,
                HideFlags.HideAndDontSave, typeof(TextMeshPro));
            try
            {
                SceneManager.MoveGameObjectToScene(go, _scene);
                TextMeshPro text = go.GetComponent<TextMeshPro>();
                text.font = font;
                text.text = value;
                text.fontSize = 4f;
                text.color = TextStudioEffectPreviewUtility.BaseColor;
                text.alignment = TextAlignmentOptions.Center;
                text.richText = false;
                text.enableAutoSizing = false;
                text.rectTransform.sizeDelta = new Vector2(24f, 9f);
                UnityUtils.SetTextMeshProWordWrapping(text, false);
                text.ForceMeshUpdate(true, true);
                go.transform.position = new Vector3(-text.textBounds.center.x,
                    -text.textBounds.center.y, z);
                return go;
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(go);
                throw;
            }
        }

        Bounds MeasureText(string value, TMP_FontAsset font)
        {
            GameObject measure = CreateTextObject("Text Studio Reaction Measure",
                value, font, 0f);
            try { return measure.GetComponent<TextMeshPro>().textBounds; }
            finally { UnityEngine.Object.DestroyImmediate(measure); }
        }

        void ApplyTimedReveal()
        {
            for (int unit = 0; unit < _revealStates.Length; unit++)
            {
                _revealStates[unit] = EvaluatedGlyphState.Identity;
                _revealStates[unit].alpha = _session.IsRevealed(unit) ? 1f : 0f;
            }
            _revealDirty.SetAllDirty(_revealStates.Length);
            TextStudioFrame frame = new TextStudioFrame(
                _session.AfterPlan, _timedPlacements, _timedPlacements?.Length ?? 0,
                _timedBasePositions, _timedPlacements == null ? PlacementMode.Linear : PlacementMode.Spline,
                _revealStates, _revealStates.Length, _revealDirty, 1f, DirtyFlags.Animation,
                deltaTime: 0f, time: _session.Time);
            TextMeshPro text = _afterObject.GetComponent<TextMeshPro>();
            _timedPlacementMap = _revealApplier.ResolvePlacementCoordinateMap(
                text.textInfo, in frame, _timedPlacements != null);
            _revealApplier.RetainHiddenGlyphGeometry = _timedPlacements != null;
            _revealApplier.ApplyFrame(text, in frame, null, null, true, 1f,
                _timedPlacements != null);
        }

        void CaptureTimedParticleAnchors(string display, TextStudioText pathSource)
        {
            GameObject specimen = CreateTextObject("Text Studio Reaction Timed Anchor Sample",
                display, _font, 0f);
            TextStudioTMPBridge bridge = null;
            try
            {
                // Resolve the same native layout used by live anchors, including whitespace.
                TextStudioText hub = specimen.AddComponent<TextStudioText>();
                bridge = new TextStudioTMPBridge(hub);
                bridge.FindTMP();
                var layout = new TextStudioLayout();
                if (!bridge.RunLayout(_session.AfterPlan, layout) ||
                    layout.GlyphCount != _session.AfterPlan.VisibleGlyphCount)
                    throw new InvalidOperationException("The static TMP sample did not produce a compatible layout.");

                _timedPlacements = _session.CopyTimedPlacements();
                if (pathSource != null)
                    _timedPlacements = CaptureStaticPlacements(pathSource, layout);
                if (_timedPlacements != null)
                {
                    foreach (GlyphPlacement placement in _timedPlacements)
                    {
                        Vector3 point = placement.position;
                        if (!float.IsFinite(point.x) || !float.IsFinite(point.y) || !float.IsFinite(point.z))
                            throw new InvalidOperationException("The selected spline has an invalid placement.");
                    }
                    _timedBasePositions = layout.BasePositions;
                    ApplyTimedReveal();
                    VerifyStaticNativeAnchors();
                }

                var anchors = new TextStudioReactionAnchor?[layout.GlyphCount];
                for (int unit = 0; unit < anchors.Length; unit++)
                    if (layout.HasSourceLayout(unit))
                    {
                        Vector3 position = layout.BasePositions[unit];
                        Quaternion rotation = Quaternion.identity;
                        if (_timedPlacements != null)
                        {
                            position = _timedPlacementMap.Transform(_timedPlacements[unit].position);
                            rotation = _timedPlacements[unit].rotation;
                        }
                        Transform destination = _afterObject.transform;
                        anchors[unit] = new TextStudioReactionAnchor(
                            destination.TransformPoint(position), destination.rotation * rotation,
                            TextStudioReactionAnchorSpace.World);
                    }
                _session.SetParticleAnchors(anchors);
                if (pathSource != null)
                    _session.SetTimedPlacements(_timedPlacements);
            }
            finally
            {
                try { bridge?.Dispose(); }
                finally { UnityEngine.Object.DestroyImmediate(specimen); }
            }
        }

        GlyphPlacement[] CaptureStaticPlacements(TextStudioText source, TextStudioLayout layout)
        {
            if (!_session.SupportsStaticPlacement)
                throw new InvalidOperationException("Static spline preview requires local particles at the captured reaction anchor.");
            if (!source.isActiveAndEnabled || !source.gameObject.scene.IsValid() ||
                source.UsesCustomTextBackend || !source.HasNativeTMPForPlacementPreview ||
                source.Renderers.Count != 0 || source.PlacementMode != PlacementMode.Spline)
                throw new InvalidOperationException("Choose a scene Text Studio object with native TMP and Spline placement.");
            if (source.TryGetComponent(out TextStudioCageDeformation cage) && cage.isActiveAndEnabled &&
                cage.Style != null && cage.Strength > 0f)
                throw new InvalidOperationException("Whole Text Cage is unavailable with Sprite Particles.");
            if (source.HasRegisteredPreviewFrameComposers)
                throw new InvalidOperationException("This spline has live glyph presentation that cannot be captured as static placement.");

            foreach (IPlacementStrategy strategy in source.PlacementStrategies)
            {
                if (strategy == null || strategy is UnityEngine.Object unityObject && unityObject == null ||
                    strategy.Mode != PlacementMode.Spline ||
                    strategy is Behaviour behaviour && !behaviour.isActiveAndEnabled)
                    continue;
                if (!(strategy is ITextStudioStaticPlacementPreviewSource provider))
                    break;

                PlacementContext context = new PlacementContext(layout.BasePositions, layout.GlyphCount,
                    layout.PlacementLineRanges, layout.PlacementLineCount, layout.AutoFitGlyphMargin,
                    layout.HasSourceCenterBaselineOffsets ? layout.SourceCenterBaselineOffsets : null,
                    layout.SourceAlignment, layout.SourceVisualBounds, layout.SourceLayoutValidity);
                var placements = new GlyphPlacement[layout.GlyphCount];
                if (!provider.TryCapturePlacements(in context, placements, out string reason))
                    throw new InvalidOperationException(reason);
                return placements;
            }
            throw new InvalidOperationException("The selected spline provider cannot capture static preview placement.");
        }

        void VerifyStaticNativeAnchors()
        {
            TMP_TextInfo info = _afterObject.GetComponent<TextMeshPro>().textInfo;
            var verified = new bool[_timedPlacements.Length];
            for (int index = 0; index < info.characterCount; index++)
            {
                ref readonly TMP_CharacterInfo character = ref info.characterInfo[index];
                if (!character.isVisible) continue;
                int unit = _session.AfterPlan.GetUnitIndexForDisplayChar(character.index);
                if ((uint)unit >= (uint)verified.Length || verified[unit])
                    throw new InvalidOperationException(
                        "Static spline preview requires one native glyph quad per visible text unit.");

                Vector3[] vertices = info.meshInfo[character.materialReferenceIndex].vertices;
                Vector3 center = (vertices[character.vertexIndex] + vertices[character.vertexIndex + 2]) * .5f;
                Vector3 expected = _timedPlacementMap.Transform(_timedPlacements[unit].position);
                if (!((center - expected).sqrMagnitude < .000001f))
                    throw new InvalidOperationException(
                        "The native spline glyph pose does not match its captured particle anchor. " +
                        "Unit " + unit + ", native " + center.ToString("G9") +
                        ", captured " + expected.ToString("G9") + ".");
                verified[unit] = true;
            }
        }

        Bounds FrameStaticPlacements(Bounds nativeBounds)
        {
            Vector3 first = _afterObject.transform.TransformPoint(
                _timedPlacementMap.Transform(_timedPlacements[0].position));
            Bounds bounds = new Bounds(first, Vector3.zero);
            foreach (GlyphPlacement placement in _timedPlacements)
                bounds.Encapsulate(_afterObject.transform.TransformPoint(
                    _timedPlacementMap.Transform(placement.position)));

            float glyphPadding = Mathf.Max(1f, nativeBounds.extents.y);
            bounds.Expand(2f * glyphPadding);
            Vector3 center = bounds.center;
            _camera.transform.position = new Vector3(center.x, center.y, bounds.min.z - 20f);
            _camera.farClipPlane = Mathf.Max(_camera.farClipPlane, 40f + bounds.size.z);
            return bounds;
        }

        void CaptureParticleAnchors()
        {
            TextStudioCompiledPlan plan = _session.BeforePlan;
            var anchors = new TextStudioReactionAnchor?[plan.VisibleGlyphCount];
            var seen = new bool[anchors.Length];
            GameObject specimen = CreateTextObject("Text Studio Reaction Anchor Sample",
                _beforeDisplay, _font, 0f);
            try
            {
                TMP_TextInfo info = specimen.GetComponent<TextMeshPro>().textInfo;
                for (int index = 0; index < info.characterCount; index++)
                {
                    ref readonly TMP_CharacterInfo character = ref info.characterInfo[index];
                    int unit = plan.GetUnitIndexForDisplayChar(character.index);
                    if ((uint)unit >= (uint)anchors.Length || !character.isVisible) continue;
                    if (seen[unit])
                    {
                        anchors[unit] = null;
                        continue;
                    }
                    seen[unit] = true;
                    if ((uint)character.materialReferenceIndex >= (uint)info.meshInfo.Length) continue;
                    Vector3[] vertices = info.meshInfo[character.materialReferenceIndex].vertices;
                    int vertex = character.vertexIndex;
                    if (vertices == null || vertex < 0 || vertex > vertices.Length - 4) continue;
                    Vector3 center = (vertices[vertex] + vertices[vertex + 2]) * .5f;
                    anchors[unit] = new TextStudioReactionAnchor(
                        specimen.transform.TransformPoint(center), Quaternion.identity,
                        TextStudioReactionAnchorSpace.World);
                }
                _session.SetParticleAnchors(anchors);
            }
            finally { UnityEngine.Object.DestroyImmediate(specimen); }
        }

        static string Display(TextStudioCompiledPlan plan) =>
            plan == null ? string.Empty :
            !string.IsNullOrEmpty(plan.DisplayText) ? plan.DisplayText : plan.ResolvedText;

        static bool FontContains(TMP_FontAsset font, string value)
        {
            for (int i = 0; i < value.Length; i++)
                if (value[i] != '\n' && value[i] != '\r' && value[i] != '\t' &&
                    !font.HasCharacter(value[i], false, false)) return false;
            return true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            s_active.Remove(this);
            Cleanup(() => { if (_camera != null) _camera.targetTexture = null; });
            Cleanup(() => _revealApplier?.Clear());
            if (_layers != null)
                for (int i = 0; i < _layers.Length; i++)
                {
                    int index = i;
                    Cleanup(() => _layers[index]?.Dispose());
                }
            if (_particleLayers != null)
                for (int i = 0; i < _particleLayers.Length; i++)
                {
                    int index = i;
                    Cleanup(() => _particleLayers[index]?.Dispose());
                }
            Cleanup(() =>
            {
                if (_target == null) return;
                try { _target.Release(); }
                finally { UnityEngine.Object.DestroyImmediate(_target); }
            });
            Cleanup(() => { if (_readback != null) UnityEngine.Object.DestroyImmediate(_readback); });
            Cleanup(() => { if (_afterObject != null) UnityEngine.Object.DestroyImmediate(_afterObject); });
            Cleanup(() => { if (_cameraObject != null) UnityEngine.Object.DestroyImmediate(_cameraObject); });
            Cleanup(() => { if (_scene.IsValid()) EditorSceneManager.ClosePreviewScene(_scene); });
            if (_ownsSession) Cleanup(_session.Dispose);
        }

        static void Cleanup(Action action)
        {
            try { action(); }
            catch (Exception exception) { Debug.LogException(exception); }
        }
    }
}
