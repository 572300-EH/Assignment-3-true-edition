using UnityEngine;
using UnityEngine.Events;

namespace TextStudio
{
    /// <summary>
    /// Page surface for TextMeshPro Page overflow: reports the displayed page, turns pages from UI, and can end each Page
    /// wait after a delay. The typewriter itself reveals one page at a time and AdvanceOrSkip turns pages without it.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Text Studio/Layout/Page Navigator")]
    public sealed class TextStudioPageNavigator : MonoBehaviour
    {
        [SerializeField] TextStudioText _textStudio;
        [SerializeField] bool _autoTurnPages;
        [SerializeField, Min(0f)] float _autoTurnDelay = 2f;
        [SerializeField] UnityEvent<int, int> _onPageChanged = new UnityEvent<int, int>();

        TextStudioText _subscribedTarget;
        float _autoTurnRemaining = -1f;

        public TextStudioText Target
        {
            get => _textStudio;
            set
            {
                if (_textStudio == value)
                    return;

                _textStudio = value;
                _autoTurnRemaining = -1f;
                if (isActiveAndEnabled)
                    Subscribe();
            }
        }

        /// <summary>Ends each Page wait by turning to the next page once <see cref="AutoTurnDelay"/> passes in Play Mode.</summary>
        public bool AutoTurnPages
        {
            get => _autoTurnPages;
            set
            {
                _autoTurnPages = value;
                if (!value)
                    _autoTurnRemaining = -1f;
            }
        }

        /// <summary>Unscaled seconds a finished page stays before an automatic turn.</summary>
        public float AutoTurnDelay
        {
            get => _autoTurnDelay;
            set => _autoTurnDelay = Mathf.Max(0f, value);
        }

        /// <summary>One-based displayed page.</summary>
        public int CurrentPage => _textStudio != null ? _textStudio.CurrentPage : 1;

        /// <summary>Number of laid-out pages that hold glyphs.</summary>
        public int PageCount => _textStudio != null ? _textStudio.PageCount : 1;

        /// <summary>Invoked with the one-based page and the page count when either changes.</summary>
        public UnityEvent<int, int> OnPageChanged => _onPageChanged;

        void Reset()
        {
            _textStudio = GetComponent<TextStudioText>();
        }

        void OnEnable()
        {
            if (_textStudio == null)
                _textStudio = GetComponent<TextStudioText>();
            Subscribe();
        }

        void OnDisable()
        {
            Unsubscribe();
            _autoTurnRemaining = -1f;
        }

        void OnValidate()
        {
            _autoTurnDelay = Mathf.Max(0f, _autoTurnDelay);
        }

        void Update()
        {
            if (_autoTurnRemaining < 0f)
                return;

            _autoTurnRemaining -= Time.unscaledDeltaTime;
            if (_autoTurnRemaining > 0f)
                return;

            _autoTurnRemaining = -1f;
            if (_textStudio != null && _textStudio.IsWaitingForPageTurn)
                _textStudio.GoToPage(_textStudio.CurrentPage + 1);
        }

        /// <summary>Displays the next page; the pages before it finish revealing at once.</summary>
        public void NextPage()
        {
            GoToPage(CurrentPage + 1);
        }

        /// <summary>Displays the previous page. The typewriter waits until its own page is displayed again.</summary>
        public void PreviousPage()
        {
            GoToPage(CurrentPage - 1);
        }

        /// <summary>Displays the first page.</summary>
        public void FirstPage()
        {
            GoToPage(1);
        }

        /// <summary>Displays the last page; the pages before it finish revealing at once.</summary>
        public void LastPage()
        {
            GoToPage(PageCount);
        }

        /// <summary>Displays a one-based page clamped to the laid-out pages.</summary>
        public void GoToPage(int page)
        {
            if (_textStudio != null)
                _textStudio.GoToPage(page);
        }

        void Subscribe()
        {
            Unsubscribe();
            if (_textStudio == null)
                return;

            _subscribedTarget = _textStudio;
            _subscribedTarget.PageChanged += HandlePageChanged;
            _subscribedTarget.OnTypewriterWaitStarted += HandleWaitStarted;
            _subscribedTarget.OnTypewriterWaitFinished += HandleWaitFinished;
        }

        void Unsubscribe()
        {
            // A destroyed target still holds its managed delegates, so the subscription is released either way.
            if (ReferenceEquals(_subscribedTarget, null))
                return;

            _subscribedTarget.PageChanged -= HandlePageChanged;
            _subscribedTarget.OnTypewriterWaitStarted -= HandleWaitStarted;
            _subscribedTarget.OnTypewriterWaitFinished -= HandleWaitFinished;
            _subscribedTarget = null;
        }

        void HandlePageChanged(int page, int pageCount)
        {
            _onPageChanged.Invoke(page, pageCount);
        }

        void HandleWaitStarted(TextStudioTypewriterWaitInfo info)
        {
            if (info.Kind == TextStudioTypewriterWaitKind.Page && _autoTurnPages && Application.isPlaying)
                _autoTurnRemaining = _autoTurnDelay;
        }

        void HandleWaitFinished(TextStudioTypewriterWaitInfo info)
        {
            if (info.Kind == TextStudioTypewriterWaitKind.Page)
                _autoTurnRemaining = -1f;
        }
    }
}
