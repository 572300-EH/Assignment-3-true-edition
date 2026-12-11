using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio
{
    public sealed partial class TextStudioBinding
    {
        TextStudioCageStyle _cageStyle;
        TextStudioCageStyle _subscribedCageStyle;
        float _cageStrength = 1f;
        TextStudioCageGlyphMode _cageGlyphMode;
        string _cageMeshDiagnostic = string.Empty;

        /// <summary>Optional whole-text field applied to the native UI Toolkit text mesh.</summary>
        [UxmlAttribute("cage-style")]
        public TextStudioCageStyle CageStyle
        {
            get => _cageStyle;
            set
            {
                if (_cageStyle == value) return;
                _cageStyle = value;
                SyncCageStyleSubscription(_element != null);
                RequestCageRepaint();
            }
        }

        /// <summary>Blend between the native mesh and the cage pose.</summary>
        [UxmlAttribute("cage-strength")]
        public float CageStrength
        {
            get => _cageStrength;
            set
            {
                if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
                float strength = Mathf.Clamp01(value);
                if (_cageStrength.Equals(strength)) return;
                _cageStrength = strength;
                RequestCageRepaint();
            }
        }

        /// <summary>Choose geometric deformation or rigid glyph motion.</summary>
        [UxmlAttribute("cage-glyph-mode")]
        public TextStudioCageGlyphMode CageGlyphMode
        {
            get => _cageGlyphMode;
            set
            {
                TextStudioCageGlyphMode mode = value == TextStudioCageGlyphMode.Rigid ? value : TextStudioCageGlyphMode.Deform;
                if (_cageGlyphMode == mode) return;
                _cageGlyphMode = mode;
                RequestCageRepaint();
            }
        }

        /// <summary>Why an active cage cannot deform the current target. Empty when inactive or eligible.</summary>
        public string CageStatus => TryGetCage(out _, out string diagnostic) ? _cageMeshDiagnostic : diagnostic;

        void SyncCageStyleSubscription(bool attached)
        {
            TextStudioCageStyle next = attached ? _cageStyle : null;
            if (_subscribedCageStyle == next) return;
            if (_subscribedCageStyle != null) _subscribedCageStyle.Changed -= RequestCageRepaint;
            _subscribedCageStyle = next;
            if (next != null) next.Changed += RequestCageRepaint;
        }

        void RequestCageRepaint()
        {
            _cageMeshDiagnostic = string.Empty;
            if (!_editorRawAuthoringView) _element?.MarkDirtyRepaint();
        }

        internal void SetCageMeshDiagnostic(string diagnostic) => _cageMeshDiagnostic = diagnostic;

        internal bool TryGetCage(out TextStudioCageField field, out string diagnostic)
        {
            field = null;
            diagnostic = string.Empty;
            if (_cageStyle == null || _cageStrength <= 0f) return false;
            if (!_cageStyle.TryGetField(out TextStudioCageField candidate, out diagnostic) || candidate.IsIdentity) return false;
#if UNITY_6000_2_OR_NEWER
            if (_element == null || _editorRawAuthoringView || !IsFullParity)
                diagnostic = "Whole Text Cage needs a live UI Toolkit glyph-mesh binding on Unity 6000.2 or newer.";
            else if (TextStudioMotionSettings.Resolve(_motionPolicy) != TextStudioMotionPolicy.Full)
                diagnostic = "Whole Text Cage is disabled by the current motion policy.";
            else if (_element.selection.isSelectable)
                diagnostic = "Whole Text Cage leaves selectable and editable text in its native layout.";
            else if (_element.isElided)
                diagnostic = "Whole Text Cage needs the full rendered text. Turn off text ellipsis for this label.";
            else if (_runtime.Plan?.CharDecorations != null ||
                     _element.enableRichText && HasCageIncompatibleMarkup(_visibleText))
                diagnostic = "Whole Text Cage needs a label without linked or decorated text. UI Toolkit exposes glyph vertices separately.";
            else if (TextChangeMode == TextStudioTextChangeMode.OverlapHandoff)
                diagnostic = "Whole Text Cage does not yet support overlapping text replacement output.";
            else
            {
                field = candidate;
                return true;
            }
#else
            diagnostic = "Whole Text Cage needs a live UI Toolkit glyph-mesh binding on Unity 6000.2 or newer.";
#endif
            return false;
        }

        static bool HasCageIncompatibleMarkup(string text)
        {
            return ContainsTag(text, "<u") || ContainsTag(text, "<s") || ContainsTag(text, "<mark") ||
                   ContainsTag(text, "<link") || ContainsTag(text, "<a") || ContainsTag(text, "<style");
        }

        static bool ContainsTag(string text, string name)
        {
            for (int start = 0; start < text.Length;)
            {
                int index = text.IndexOf(name, start, StringComparison.OrdinalIgnoreCase);
                if (index < 0) return false;
                start = index + name.Length;
                if (start == text.Length) return false;
                char boundary = text[start];
                if (boundary == '>' || boundary == '=' || boundary == '/' || char.IsWhiteSpace(boundary))
                    return true;
            }
            return false;
        }
    }
}
