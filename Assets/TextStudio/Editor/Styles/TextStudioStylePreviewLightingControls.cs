using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    internal sealed class TextStudioStylePreviewLightingControls : Foldout
    {
        readonly Image _preview;
        readonly PickingMode _defaultPreviewPicking;
        readonly Slider _azimuth;
        readonly Slider _elevation;
        readonly Slider _intensity;
        readonly Button _sweep;
        TextStudioStylePreviewSession _session;
        bool _updatingFields;
        int _pointer = -1;
        Vector2 _lastPosition;

        internal TextStudioStylePreviewLightingControls(Image preview)
        {
            _preview = preview;
            _defaultPreviewPicking = preview.pickingMode;
            name = "ts-preview-lighting";
            text = "Preview Lighting";
            tooltip = "Adjust lighting for this preview only.";
            value = false;
            Add(TextStudioInspectorElements.CreateMutedText("Drag the preview to aim the light. Reset restores the original lighting."));
            _azimuth = AddSlider("Azimuth", "Horizontal key light angle in degrees.", -180f, 180f);
            _elevation = AddSlider("Elevation", "Vertical key light angle in degrees.", -85f, 85f);
            _intensity = AddSlider("Intensity", "Directional light strength. 1 uses full strength.", 0f, 2f);
            _sweep = TextStudioInspectorElements.CreateButton("Play Sweep", "Orbit the preview key light. Pause to inspect the current angle.", ToggleSweep);
            _sweep.name = "ts-preview-light-sweep";
            Add(_sweep);
            Add(TextStudioInspectorElements.CreateButton("Reset Light", "Restore the preview's original lighting.", ResetLight));

            preview.RegisterCallback<PointerDownEvent>(OnPointerDown);
            preview.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            preview.RegisterCallback<PointerUpEvent>(evt => EndDrag(evt.pointerId));
            preview.RegisterCallback<PointerCancelEvent>(evt => EndDrag(evt.pointerId));
            preview.RegisterCallback<PointerCaptureOutEvent>(evt =>
            {
                if (_pointer == evt.pointerId) _pointer = -1;
            });
            this.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != this) return;
                if (!evt.newValue) EndDrag(_pointer);
                UpdatePreviewPicking();
            });
            style.display = DisplayStyle.None;
        }

        Slider AddSlider(string label, string help, float min, float max)
        {
            Slider slider = new Slider(label, min, max) { showInputField = true, tooltip = help };
            slider.AddToClassList(BaseField<float>.alignedFieldUssClassName);
            slider.RegisterValueChangedCallback(_ =>
            {
                if (_updatingFields || _session == null) return;
                _session.SetPreviewLight(new TextStudioStylePreviewLight(_azimuth.value, _elevation.value, _intensity.value));
                Refresh();
            });
            Add(slider);
            return slider;
        }

        internal void SetSession(TextStudioStylePreviewSession session)
        {
            TextStudioStylePreviewSession adjustable = session != null && session.SupportsPreviewLighting ? session : null;
            if (ReferenceEquals(_session, adjustable)) return;
            EndDrag(_pointer);
            _session = adjustable;
            style.display = _session == null ? DisplayStyle.None : DisplayStyle.Flex;
            UpdatePreviewPicking();
            if (_session == null) return;
            _updatingFields = true;
            try
            {
                _elevation.lowValue = _session.PreviewLightMinimumElevation;
                Refresh();
            }
            finally { _updatingFields = false; }
        }

        void UpdatePreviewPicking()
        {
            _preview.pickingMode = _session != null && value ? PickingMode.Position : _defaultPreviewPicking;
        }

        void Refresh()
        {
            if (_session == null) return;
            TextStudioStylePreviewLight light = _session.PreviewLight;
            _azimuth.SetValueWithoutNotify(light.Azimuth);
            _elevation.SetValueWithoutNotify(light.Elevation);
            _intensity.SetValueWithoutNotify(light.Intensity);
            bool playing = _session.IsLightingSweepPlaying;
            _azimuth.SetEnabled(!playing);
            _elevation.SetEnabled(!playing);
            _intensity.SetEnabled(!playing);
            _sweep.text = playing ? "Pause Sweep" : "Play Sweep";
        }

        void ToggleSweep()
        {
            if (_session == null) return;
            _session.SetLightingSweep(!_session.IsLightingSweepPlaying);
            Refresh();
        }

        void ResetLight()
        {
            _session?.ResetPreviewLight();
            Refresh();
        }

        void OnPointerDown(PointerDownEvent evt)
        {
            if (_session == null || !value || evt.button != 0 || _pointer >= 0) return;
            _session.SetLightingSweep(false);
            Refresh();
            _pointer = evt.pointerId;
            _lastPosition = evt.position;
            _preview.CapturePointer(_pointer);
            evt.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent evt)
        {
            if (_session == null || evt.pointerId != _pointer) return;
            Vector2 position = evt.position;
            Vector2 delta = position - _lastPosition;
            _lastPosition = position;
            TextStudioStylePreviewLight light = _session.PreviewLight;
            float azimuth = Mathf.Repeat(light.Azimuth + delta.x * .7f + 180f, 360f) - 180f;
            _session.SetPreviewLight(new TextStudioStylePreviewLight(azimuth, light.Elevation - delta.y * .5f, light.Intensity));
            Refresh();
            evt.StopPropagation();
        }

        void EndDrag(int pointer)
        {
            if (pointer < 0 || pointer != _pointer) return;
            _pointer = -1;
            if (_preview.HasPointerCapture(pointer)) _preview.ReleasePointer(pointer);
        }
    }
}
