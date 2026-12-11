using System.Collections.Generic;
using UnityEngine;

namespace TextStudio
{
    /// <summary>Whether a cage bends each glyph or moves it as a rigid shape.</summary>
    public enum TextStudioCageGlyphMode
    {
        /// <summary>Deform every glyph corner independently.</summary>
        Deform = 0,
        /// <summary>Move the glyph center and rotate with the cage tangent, retaining its shape.</summary>
        Rigid = 1
    }

    /// <summary>Applies a whole-text cage to the submitted TMP quads after placement and animation, which 2D Appearance draws its glyph rows from. Other output routes report their current limits.</summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(TextStudioText))]
    [AddComponentMenu("Text Studio/Whole Text Cage")]
    public sealed class TextStudioCageDeformation : MonoBehaviour, ITextStudioCapabilityReportProvider
    {
        [SerializeField, Tooltip("Reusable whole-text control cage. No assigned style leaves the native output unchanged.")]
        TextStudioCageStyle _style;
        [SerializeField, Range(0f, 1f), Tooltip("Blend from unchanged native geometry to the authored cage. Changing strength does not rebuild text layout.")]
        float _strength = 1f;
        TextStudioText _text;
        [SerializeField, Tooltip("Deform bends the glyph itself. Rigid moves and turns the glyph without changing its shape.")]
        TextStudioCageGlyphMode _glyphMode;
        TextStudioCageStyle _subscribedStyle;
        float _lastStrength;
        TextStudioCageGlyphMode _lastGlyphMode;

        public TextStudioCageStyle Style
        {
            get => _style;
            set { if (_style == value) return; _style = value; Subscribe(); Refresh(); }
        }
        public float Strength
        {
            get => _strength;
            set
            {
                if (!float.IsFinite(value)) throw new System.ArgumentOutOfRangeException(nameof(value));
                _strength = Mathf.Clamp01(value);
                Refresh();
            }
        }
        /// <summary>Whether glyphs bend or retain their native shape under the cage.</summary>
        public TextStudioCageGlyphMode GlyphMode
        {
            get => _glyphMode == TextStudioCageGlyphMode.Rigid ? _glyphMode : TextStudioCageGlyphMode.Deform;
            set
            {
                if (_glyphMode == value) return;
                _glyphMode = value;
                Refresh();
            }
        }

        /// <summary>Current eligibility or output validation message. An empty message means the configured output is supported.</summary>
        public string Status => _text != null ? _text.GetCageStatus(this) : "Add Text Studio and a native TMP text component.";
        /// <summary>Stable native source bounds used by the last submitted cage frame, in text-local coordinates.</summary>
        public Rect ReferenceBounds { get; internal set; }

        void OnEnable()
        {
            _text = GetComponent<TextStudioText>();
            Subscribe();
            Refresh();
        }
        void OnDisable()
        {
            if (_subscribedStyle != null) _subscribedStyle.Changed -= Refresh;
            _subscribedStyle = null;
            _text?.UnregisterCageDeformation(this);
        }
        void OnValidate() { Subscribe(); Refresh(); }
        void Update()
        {
            if (_subscribedStyle != _style) { Subscribe(); Refresh(); }
            else if (!_lastStrength.Equals(_strength) || _lastGlyphMode != _glyphMode) Refresh();
        }
        void Subscribe()
        {
            if (_subscribedStyle != null) _subscribedStyle.Changed -= Refresh;
            _subscribedStyle = isActiveAndEnabled ? _style : null;
            if (_subscribedStyle != null) _subscribedStyle.Changed += Refresh;
        }
        void Refresh()
        {
            _lastStrength = _strength;
            _lastGlyphMode = _glyphMode;
            if (_text == null) _text = GetComponent<TextStudioText>();
            if (_text != null)
            {
                if (isActiveAndEnabled) _text.RegisterCageDeformation(this);
                _text.ScheduleVisualStateUpdate();
            }
        }
        public void CollectCapabilityDiagnostics(List<TextStudioPreviewDiagnostic> diagnostics)
        {
            if (diagnostics == null || _style == null || _strength <= 0f) return;
            string status = Status;
            if (!string.IsNullOrEmpty(status)) diagnostics.Add(new TextStudioPreviewDiagnostic(
                TextStudioPreviewDiagnosticSeverity.Warning, status,
                "Use native TMP output without Writing, native decorations, links, input fields or reactions, or disable Whole Text Cage."));
        }
    }
}
