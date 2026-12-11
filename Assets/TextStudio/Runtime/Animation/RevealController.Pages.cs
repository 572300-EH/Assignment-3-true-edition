using System;
using UnityEngine;

namespace TextStudio
{
    internal sealed partial class RevealController
    {
        // TextMeshPro Page overflow lays glyphs out on pages that are contiguous in logical order. The reveal order is
        // page-major, so _pageEnds[page] counts the glyphs through a page and also indexes the reveal order. Reader-paced
        // playback never reveals glyphs or dispatches cues past the displayed page, and waits at a page end until the next
        // page is displayed; preview playback, scrubbing and external clocks move the displayed page with the reveal.
        int[] _glyphPages = Array.Empty<int>();
        int[] _pageEnds = Array.Empty<int>();
        int[] _pageOrderOffsets = Array.Empty<int>();
        int[] _pageOrderScratch = Array.Empty<int>();
        int _pageCount = 1;
        int _displayedPage;
        bool _isDrivenExternally;
        bool _layoutPagesDiscarded;

        internal int PageCount => _pageCount;
        internal int DisplayedPage => _displayedPage;
        internal bool PagesFollowReveal { get; set; }
        internal bool HasPageAfterDisplayed => _displayedPage < _pageCount - 1;
        internal bool IsDisplayedPageRevealed => _revealedCount >= DisplayedPageEnd;

        /// <summary>
        /// True while the reveal has finished a page and its next glyph starts a page that is not displayed yet. Displaying
        /// that page ends the wait.
        /// </summary>
        internal bool IsWaitingForPageTurn
        {
            get
            {
                if (!LimitsRevealToDisplayedPage || IsPaused || _isDisappearing ||
                    _revealedCount <= 0 || _revealedCount >= _totalCount)
                {
                    return false;
                }

                int nextPage = GetGlyphPage(GetRevealGlyphAt(_revealedCount));
                return nextPage > _displayedPage &&
                       nextPage > GetGlyphPage(GetRevealGlyphAt(_revealedCount - 1)) &&
                       _accumulatedTime >= _orderedRevealTimes[_revealedCount];
            }
        }

        int DisplayedPageEnd => GetPageEnd(_displayedPage);
        bool LimitsRevealToDisplayedPage => _pageCount > 1 && !PagesFollowReveal && !_isDrivenExternally;

        int GetPageEnd(int page) => _pageCount > 1 ? _pageEnds[Mathf.Clamp(page, 0, _pageCount - 1)] : _totalCount;

        int GetGlyphPage(int glyphIndex) =>
            _pageCount > 1 && glyphIndex >= 0 && glyphIndex < _totalCount ? _glyphPages[glyphIndex] : 0;

        int GetRevealedPage() => _revealedCount > 0 ? GetGlyphPage(GetRevealGlyphAt(_revealedCount - 1)) : 0;

        // Cues at the next page's first glyph wait for the page turn unless they were written before an authored <page> there.
        int CueGlyphLimit => LimitsRevealToDisplayedPage && HasPageAfterDisplayed ? DisplayedPageEnd : int.MaxValue;

        bool IsRevealOrderBeyondDisplayedPage(int order) => LimitsRevealToDisplayedPage && order >= DisplayedPageEnd;

        /// <summary>Displays a zero-based page clamped to the laid-out pages.</summary>
        internal bool ShowPage(int page)
        {
            page = Mathf.Clamp(page, 0, _pageCount - 1);
            if (page == _displayedPage)
                return false;

            _displayedPage = page;
            _changedThisUpdate = true;
            return true;
        }

        internal void ResetDisplayedPage()
        {
            _displayedPage = 0;
        }

        /// <summary>Treats the text as one page until the next layout, so new text never reads the previous text's pages.</summary>
        internal void DiscardLayoutPages()
        {
            _layoutPagesDiscarded = true;
            RefreshGlyphPages();
        }

        /// <summary>
        /// Reveals every glyph through a page at once. Earlier markers fire or are dropped by the skip policy, skippable
        /// extension tags flush, and the reveal clock waits at the next page's first glyph.
        /// </summary>
        internal void RevealThroughPage(int page, TextStudioCompiledPlan plan, bool triggerMarkers, bool settleAppearances)
        {
            if (_revealedFlags == null || _totalCount == 0)
                return;

            int end = GetPageEnd(page);
            SettleCuesBefore(plan, end < _totalCount ? end : int.MaxValue, triggerMarkers);
            float settledStartTime = _appearanceTime - _appearanceDuration;
            for (int order = _revealedCount; order < end; order++)
            {
                int glyphIndex = GetRevealGlyphAt(order);
                MarkGlyphRevealed(glyphIndex, settleAppearances ? settledStartTime : _appearanceTime);
                OnGlyphRevealed?.Invoke(glyphIndex);
            }

            if (settleAppearances && _appearanceStartTimes != null)
            {
                for (int glyphIndex = 0; glyphIndex < end; glyphIndex++)
                {
                    if (_revealedFlags[glyphIndex])
                        _appearanceStartTimes[glyphIndex] = Mathf.Min(_appearanceStartTimes[glyphIndex], settledStartTime);
                }
            }

            _revealedCount = Mathf.Max(_revealedCount, end);
            _pauseDepth = 0;
            if (end < _totalCount && _accumulatedTime < _orderedRevealTimes[end])
                _accumulatedTime = _orderedRevealTimes[end];
            _revealProgress = ResolveTimelineProgress(_accumulatedTime);
            _changedThisUpdate = true;
            DispatchAppearanceCompletions();
        }

        bool RefreshGlyphPages()
        {
            int count = _totalCount;
            int previousPageCount = _pageCount;
            if (count <= 0 || _layoutGlyphs == null || _layoutGlyphCount <= 0 || _layoutPagesDiscarded)
            {
                _pageCount = 1;
                ClampDisplayedPage();
                return previousPageCount != 1;
            }

            if (_glyphPages.Length < count)
                _glyphPages = new int[TextStudioBufferCapacity.ForCount(count)];

            bool changed = false;
            int page = 0;
            int layoutCount = Mathf.Min(_layoutGlyphCount, _layoutGlyphs.Length);
            for (int glyphIndex = 0; glyphIndex < count; glyphIndex++)
            {
                // A unit without a backend character stays on the page before it.
                if (glyphIndex < layoutCount)
                    page = Mathf.Max(page, _layoutGlyphs[glyphIndex].PageIndex);
                if (_glyphPages[glyphIndex] != page)
                {
                    _glyphPages[glyphIndex] = page;
                    changed = true;
                }
            }

            _pageCount = page + 1;
            if (_pageEnds.Length < _pageCount)
                _pageEnds = new int[TextStudioBufferCapacity.ForCount(_pageCount)];
            int endPage = 0;
            for (int glyphIndex = 0; glyphIndex < count; glyphIndex++)
            {
                while (endPage < _glyphPages[glyphIndex])
                    _pageEnds[endPage++] = glyphIndex;
            }
            while (endPage < _pageCount)
                _pageEnds[endPage++] = count;

            ClampDisplayedPage();
            return changed || previousPageCount != _pageCount;
        }

        // Keeps the reveal order page-major: a stable counting sort of the ordered units by the page they start on.
        void ApplyPageOrder(int unitCount, int[] order)
        {
            if (_pageCount <= 1 || unitCount <= 1)
                return;

            if (_pageOrderOffsets.Length < _pageCount + 1)
                _pageOrderOffsets = new int[TextStudioBufferCapacity.ForCount(_pageCount + 1)];
            if (_pageOrderScratch.Length < unitCount)
                _pageOrderScratch = new int[TextStudioBufferCapacity.ForCount(unitCount)];

            Array.Clear(_pageOrderOffsets, 0, _pageCount + 1);
            for (int i = 0; i < unitCount; i++)
                _pageOrderOffsets[GetGlyphPage(_unitStarts[order[i]]) + 1]++;
            for (int page = 1; page <= _pageCount; page++)
                _pageOrderOffsets[page] += _pageOrderOffsets[page - 1];
            for (int i = 0; i < unitCount; i++)
            {
                int unit = order[i];
                _pageOrderScratch[_pageOrderOffsets[GetGlyphPage(_unitStarts[unit])]++] = unit;
            }

            Array.Copy(_pageOrderScratch, order, unitCount);
        }

        void ClampDisplayedPage()
        {
            _displayedPage = Mathf.Clamp(_displayedPage, 0, _pageCount - 1);
        }

        void FollowRevealWithDisplayedPage()
        {
            if (PagesFollowReveal)
                ShowPage(GetRevealedPage());
        }

        // Holds the reveal clock at the next page's first glyph, so the page turn continues the schedule without a burst.
        void HoldRevealClockAtDisplayedPageEnd()
        {
            if (!LimitsRevealToDisplayedPage || _revealedCount >= _totalCount || _revealedCount < DisplayedPageEnd)
                return;

            float nextRevealTime = _orderedRevealTimes[_revealedCount];
            if (_accumulatedTime > nextRevealTime)
                _accumulatedTime = nextRevealTime;
        }

        void SettleCuesBefore(TextStudioCompiledPlan plan, int glyphLimit, bool triggerMarkers)
        {
            if (plan == null)
                return;

            if (plan.ActionMarkers != null)
            {
                for (int m = 0; m < plan.ActionMarkerCount; m++)
                {
                    ActionMarker marker = plan.ActionMarkers[m];
                    if (IsMarkerBeyondPage(plan, m, marker.sourceIndex, glyphLimit))
                        break;
                    if (IsMarkerDispatched(m))
                        continue;

                    if (triggerMarkers)
                    {
                        OnMarkerReached?.Invoke(marker.actionId, marker.parameters);
                        OnActionMarkerReached?.Invoke(marker);
                    }

                    SetMarkerDispatched(m);
                    _lastDispatchedMarkerIndex = m;
                }
            }

            DispatchReadyExtensionTags(plan, flushingSkip: true, glyphLimit: glyphLimit);
        }

        static bool IsMarkerBeyondPage(TextStudioCompiledPlan plan, int markerIndex, int sourceIndex, int glyphLimit)
        {
            if (sourceIndex != glyphLimit)
                return sourceIndex > glyphLimit;

            return !TryGetPageBreak(plan, glyphLimit, out TextStudioPageBreak pageBreak) || markerIndex >= pageBreak.MarkerIndex;
        }

        static bool IsExtensionTagBeyondPage(TextStudioCompiledPlan plan, in TextStudioExtensionTag tag, int glyphLimit)
        {
            if (tag.GlyphStart != glyphLimit)
                return tag.GlyphStart > glyphLimit;

            return !TryGetPageBreak(plan, glyphLimit, out TextStudioPageBreak pageBreak) || tag.SourceStart >= pageBreak.SourceStart;
        }

        static bool TryGetPageBreak(TextStudioCompiledPlan plan, int glyphIndex, out TextStudioPageBreak pageBreak)
        {
            if (plan != null && plan.PageBreaks != null)
            {
                for (int i = 0; i < plan.PageBreakCount; i++)
                {
                    if (plan.PageBreaks[i].GlyphIndex != glyphIndex)
                        continue;

                    pageBreak = plan.PageBreaks[i];
                    return true;
                }
            }

            pageBreak = default;
            return false;
        }
    }
}
