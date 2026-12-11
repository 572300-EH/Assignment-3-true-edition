using System;
using TMPro;

namespace TextStudio
{
    public sealed partial class TextStudioText
    {
        // TextMeshPro Page overflow is part of the typewriter: the reveal never runs past the displayed page, a finished
        // page reports a Page wait, and AdvanceOrSkip turns pages. TextStudioPageNavigator is the public page surface.
        int _publishedPage;
        int _publishedPageCount;

        internal event Action<int, int> PageChanged;

        internal int CurrentPage => _runtime.DisplayedPage + 1;
        internal int PageCount => _runtime.PageCount;
        internal bool IsWaitingForPageTurn => _runtime.IsWaitingForPageTurn;

        internal void GoToPage(int page) => _runtime.ShowPage(page - 1);

        // Page overflow shows the runtime's displayed page; changing it rebuilds this tick's layout.
        void ApplyDisplayedPageToBackend()
        {
            if (UsesCustomTextBackend)
                return;

            TMP_Text tmpText = TmpBridge.TMPText;
            if (tmpText == null || tmpText.overflowMode != TextOverflowModes.Page)
                return;

            int page = CurrentPage;
            if (tmpText.pageToDisplay == page)
                return;

            tmpText.pageToDisplay = page;
            ScheduleLayoutRebuild();
        }

        void PublishPageState()
        {
            int page = CurrentPage;
            int pageCount = PageCount;
            if (page == _publishedPage && pageCount == _publishedPageCount)
                return;

            _publishedPage = page;
            _publishedPageCount = pageCount;
            PageChanged?.Invoke(page, pageCount);
        }
    }
}
