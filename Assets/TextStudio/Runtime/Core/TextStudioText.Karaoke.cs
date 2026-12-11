using TMPro;

namespace TextStudio
{
    public sealed partial class TextStudioText
    {
        TextStudioKaraokePlayer _karaokePresenter;
        TMP_Text _karaokeRichTextOverride;

        internal void PresentKaraokeText(TextStudioKaraokePlayer presenter, string text)
        {
            if (_karaokePresenter == presenter && _runtime.IsPresentingLiteralText && _runtime.Markup == text)
                return;

            _karaokePresenter = presenter;
            TMP_Text tmpText = TMPText;
            if (tmpText != null && !tmpText.richText)
            {
                RestoreKaraokeRichText();
                // The literal plan protects angle brackets with TMP's noparse spans.
                tmpText.richText = true;
                _karaokeRichTextOverride = tmpText;
            }
            _preview?.TakeRuntimePlaybackOwnership();
            _layoutInterpolation?.Reset();
            ClearPendingTextChangeState();
            _startRevealAfterDeferredPipeline = false;
            _runtime.SetPresentationText(text, literal: true);
            _runtime.SnapToEndState();
            ScheduleVisualStateUpdate();
        }

        internal bool IsPresentingKaraokeText(TextStudioKaraokePlayer presenter) =>
            _karaokePresenter == presenter && _runtime.IsPresentingLiteralText;

        internal void ReleaseKaraokeText(TextStudioKaraokePlayer presenter)
        {
            if (_karaokePresenter != presenter)
                return;
            _karaokePresenter = null;
            RestoreKaraokeRichText();
            if (_runtime.IsPresentingLiteralText)
            {
                _runtime.SetPresentationText(Markup, literal: false);
                ScheduleVisualStateUpdate();
            }
        }

        void RestoreKaraokeRichText()
        {
            if (_karaokeRichTextOverride != null)
                _karaokeRichTextOverride.richText = false;
            _karaokeRichTextOverride = null;
        }
    }
}
