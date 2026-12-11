using TMPro;
using UnityEngine;

namespace TextStudio
{
    public partial class TextStudioText
    {
        TextStudioCageDeformation _cageDeformation;
        bool _hadCageConfiguration;
        string _cageStatus = string.Empty;

        bool RequiresCageFrame =>
            _hadCageConfiguration ||
            (_cageDeformation != null && _cageDeformation.isActiveAndEnabled && _cageDeformation.Strength > 0f &&
             _cageDeformation.Style != null && _cageDeformation.Style.TryGetField(out TextStudioCageField cageField, out _) &&
             !cageField.IsIdentity);

        internal void RegisterCageDeformation(TextStudioCageDeformation cage)
        {
            if (_cageDeformation != cage)
            {
                _cageDeformation = cage;
                ScheduleVisualStateUpdate();
            }
            _runtime.RetainExternalEffectsForLayoutReplay = RequiresCageFrame;
        }
        internal void UnregisterCageDeformation(TextStudioCageDeformation cage)
        {
            if (_cageDeformation != cage) return;
            _cageDeformation = null;
            ScheduleVisualStateUpdate();
        }
        internal string GetCageStatus(TextStudioCageDeformation cage)
        {
            if (cage == null || cage.Style == null || cage.Strength <= 0f) return string.Empty;
            if (!cage.Style.TryGetField(out _, out string error)) return error;
            string limitation = CageIneligibility(ActiveCompiledAppearanceStyle, ActiveCompiledAppearancePlan,
                CompiledPlan, _compiledWritingStyle);
            if (!string.IsNullOrEmpty(limitation)) return limitation;
            return !string.IsNullOrEmpty(_cageStatus) ? _cageStatus : TmpBridge.CageOutputDiagnostic;
        }

        void ConfigureCageDeformation(in TextStudioFrame frame)
        {
            if (_cageDeformation == null && !_hadCageConfiguration) return;
            TextStudioCageField field = null;
            float strength = 0f;
            _cageStatus = string.Empty;
            Rect bounds = Rect.MinMaxRect(frame.VisualSnapshot.SourceBounds.x, frame.VisualSnapshot.SourceBounds.y,
                frame.VisualSnapshot.SourceBounds.z, frame.VisualSnapshot.SourceBounds.w);
            if ((bounds.width <= 0f || bounds.height <= 0f) && TMPText != null)
            {
                Bounds native = TMPText.textBounds;
                bounds = Rect.MinMaxRect(native.min.x, native.min.y, native.max.x, native.max.y);
            }
            if (_cageDeformation != null && _cageDeformation.isActiveAndEnabled &&
                _cageDeformation.Style != null && _cageDeformation.Strength > 0f)
            {
                _cageDeformation.ReferenceBounds = bounds;
                _cageStatus = CageIneligibility(frame.AppearanceStyle, frame.AppearancePlan,
                    frame.Plan.CompiledPlan, frame.WritingStyle);
                if (string.IsNullOrEmpty(_cageStatus) && !frame.RenderProperties.IsEmpty)
                    _cageStatus = "Whole Text Cage does not yet support renderer-specific effect properties.";
                if (string.IsNullOrEmpty(_cageStatus) &&
                    _cageDeformation.Style.TryGetField(out field, out _cageStatus))
                    strength = Mathf.Clamp01(_cageDeformation.Strength);
                if (field != null && field.IsIdentity) field = null;
            }
            _hadCageConfiguration = field != null;
            _runtime.RetainExternalEffectsForLayoutReplay = _hadCageConfiguration;
            TmpBridge.ConfigureCage(field, bounds, strength, _cageDeformation != null
                ? _cageDeformation.GlyphMode : TextStudioCageGlyphMode.Deform);
        }

        string CageIneligibility(CompiledTextStudio2DStyle appearance, CompiledTextStudioAppearancePlan appearancePlan,
            TextStudioCompiledPlan effects, CompiledTextStudioWritingStyle writing)
        {
            if (!IsDrivingTMPText)
                return "Use Text Studio Preview to see the cage while editing.";
            if (UsesCustomTextBackend || _renderers.Count != 0)
                return "Whole Text Cage needs a renderer that consumes the cage pose. Custom backends and additional renderers, including 3D, keep their original geometry.";
            if (TextStudioWritingRenderer.RequiresWritingMaterial(effects, writing))
                return "Whole Text Cage does not support Writing coverage and stroke geometry.";
            if (IsWorldBatched)
                return "Whole Text Cage does not yet support text drawn by a World Batch Group.";
            switch (ResolveAppearancePoseLimit(appearance, appearancePlan, effects))
            {
                case TextStudioAppearancePoseLimit.ExactLens:
                    return "Whole Text Cage does not yet support 2D Appearance composited with the exact Lens Magnifier.";
                case TextStudioAppearancePoseLimit.SkipInkLine:
                    return "Whole Text Cage does not yet support Appearance lines that skip ink. Turn Skip Ink off on the line.";
            }
            if (TextStudioMotionSettings.Resolve(_motionPolicy) != TextStudioMotionPolicy.Full)
                return "Whole Text Cage is disabled by the current motion policy.";
            TextStudioReactionRecipe reactions = _behaviorProfile != null && _behaviorProfile.Provides(TextStudioBehaviorDomain.Reactions)
                ? _behaviorProfile.Reactions : _reactions;
            if (reactions.Source != TextStudioReactionSource.None)
                return "Whole Text Cage does not yet support reaction anchors or retained reaction output.";
            if (TextChangeMode == TextStudioTextChangeMode.OverlapHandoff)
                return "Whole Text Cage does not yet support overlapping text replacement output.";
            TMP_Text text = TMPText;
            if (text == null) return "Whole Text Cage requires native TMP text on this object.";
            if (text.isVolumetricText)
                return "Whole Text Cage does not support volumetric TMP glyph geometry.";
            const FontStyles connectedStyles = FontStyles.Underline | FontStyles.Strikethrough | FontStyles.Highlight;
            if ((text.fontStyle & connectedStyles) != 0 || _runtime.Plan?.CharDecorations != null)
                return "Whole Text Cage does not support connected decoration geometry.";
            if (text.GetComponentInParent<TMP_InputField>() != null || text.textInfo != null && text.textInfo.linkCount > 0)
                return "Whole Text Cage does not yet support input fields or clickable text links.";
            if (text.textInfo != null)
                for (int i = 0; i < text.textInfo.characterCount; i++)
                    if ((text.textInfo.characterInfo[i].style & connectedStyles) != 0)
                        return "Whole Text Cage does not yet support native underline, strikethrough or highlight geometry.";
            return string.Empty;
        }
    }
}
