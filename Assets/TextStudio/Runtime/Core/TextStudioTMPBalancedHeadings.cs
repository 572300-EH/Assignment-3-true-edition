using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

namespace TextStudio
{
    // The probe owns its TMP component. Measuring a candidate on the source would publish intermediate layouts.
    internal sealed class TextStudioTMPBalancedHeadings : ITextPreprocessor, IDisposable
    {
        readonly struct Break
        {
            public readonly int Index;
            public readonly bool ReplaceSpace;
            public readonly int SoftHyphen;
            public Break(int index, bool replaceSpace, int softHyphen)
            {
                Index = index;
                ReplaceSpace = replaceSpace;
                SoftHyphen = softHyphen;
            }
        }

        sealed class Paragraph
        {
            public int First;
            public int Last;
            public int Lines;
            public float Spread;
            public bool Eligible;
            public readonly List<Break> Breaks = new List<Break>(5);
        }

        TMP_Text _probe;
        readonly List<Paragraph> _paragraphs = new List<Paragraph>();
        readonly List<Break> _candidate = new List<Break>(5);
        readonly List<Break> _breaks = new List<Break>();
        readonly HashSet<TMP_TextElement> _metricSources = new HashSet<TMP_TextElement>();
        readonly HashSet<TMP_FontAsset> _fontSources = new HashSet<TMP_FontAsset>();
        int[] _baselineIndices = Array.Empty<int>();
        float[] _baselineSizes = Array.Empty<float>();
        int[] _baselinePages = Array.Empty<int>();
        int _baselineCount;
        int _settings;
        int _metrics;
        string _input;
        string _result;
        ITextPreprocessor _previous;
        TextStudioCompiledPlan _sourcePlan;
        internal int[] NativeToDisplay { get; private set; }
        internal bool HasBreaks => _result != null;
        internal bool HasHeadingLines { get; private set; }
        internal ITextPreprocessor Previous => _previous;

        public string PreprocessText(string text)
        {
            string input = _previous != null ? _previous.PreprocessText(text) : text;
            return _result != null && string.Equals(input, _input, StringComparison.Ordinal) ? _result : input;
        }

        internal bool Prepare(TMP_Text source, ITextPreprocessor previous, string text, TextStudioCompiledPlan plan)
        {
            string input = previous != null ? previous.PreprocessText(text) : text;
            int settings = SettingsFingerprint(source);
            if (ReferenceEquals(previous, _previous) && ReferenceEquals(plan, _sourcePlan) && settings == _settings && !string.IsNullOrEmpty(_input) &&
                string.Equals(input, _input, StringComparison.Ordinal) && _metrics == MetricsFingerprint())
                return false;

            bool hadBreaks = HasBreaks;
            _input = input;
            _settings = settings;
            _previous = previous;
            _sourcePlan = plan;
            _result = null;
            HasHeadingLines = false;
            NativeToDisplay = null;
            _fontSources.Clear();
            _metricSources.Clear();
            if (!string.IsNullOrEmpty(input) && source.font != null &&
                source.overflowMode != TextOverflowModes.Ellipsis && source.overflowMode != TextOverflowModes.Truncate &&
                source.overflowMode != TextOverflowModes.Linked && AllowsWrapping(source))
            {
                Vector2 box = source.rectTransform.rect.size;
                float width = box.x - source.margin.x - source.margin.z;
                if (float.IsFinite(width) && width > .001f && box.y > 0)
                    Build(source, input, plan, box, width);
            }
            _metrics = MetricsFingerprint();
            return hadBreaks || HasBreaks;
        }

        static bool AllowsWrapping(TMP_Text source)
        {
#if UNITY_2023_2_OR_NEWER
            return source.textWrappingMode == TextWrappingModes.Normal || source.textWrappingMode == TextWrappingModes.PreserveWhitespace;
#else
            return source.enableWordWrapping;
#endif
        }

        void Build(TMP_Text source, string input, TextStudioCompiledPlan plan, Vector2 box, float width)
        {
            EnsureProbe(source);
            CopySettings(source, box);
            Measure(input, box.x);
            TMP_TextInfo info = _probe.textInfo;
            if (info.characterCount == 0) return;
            float effectiveSize = _probe.fontSize;
            ReadBaseline(info, input);
            if (info.lineCount < 2) return;
            _probe.enableAutoSizing = false;
            _probe.fontSize = effectiveSize;
            _breaks.Clear();
            foreach (Paragraph paragraph in _paragraphs)
            {
                if (!paragraph.Eligible) continue;
                float low = 0;
                float high = width;
                float bestSpread = paragraph.Spread;
                for (int step = 0; step < 8; step++)
                {
                    float candidateWidth = (low + high) * .5f;
                    Measure(input, box.x - width + candidateWidth);
                    info = _probe.textInfo;
                    if (info.characterCount != _baselineCount) break;
                    int count = info.characterInfo[paragraph.Last].lineNumber - info.characterInfo[paragraph.First].lineNumber + 1;
                    if (count > paragraph.Lines) { low = candidateWidth; continue; }
                    high = candidateWidth;
                    if (count != paragraph.Lines) continue;
                    float spread = LineSpread(info, paragraph.First, paragraph.Last);
                    if (spread + width * .0001f >= bestSpread || !ReadBreaks(info, paragraph, input, plan)) continue;
                    bestSpread = spread;
                    paragraph.Breaks.Clear();
                    paragraph.Breaks.AddRange(_candidate);
                }
                _breaks.AddRange(paragraph.Breaks);
            }
            if (_breaks.Count == 0) return;
            MakeDisplay(input);
            // Verify the final full-width layout using the authored auto-size and paragraph settings.
            CopySettings(source, box);
            Measure(_result, box.x);
            if (!MatchesBaseline(_probe.textInfo, effectiveSize))
            {
                _result = null;
                NativeToDisplay = null;
            }
        }

        void ReadBaseline(TMP_TextInfo info, string input)
        {
            _paragraphs.Clear();
            _baselineCount = info.characterCount;
            if (_baselineIndices.Length < _baselineCount)
            {
                _baselineIndices = new int[_baselineCount];
                _baselineSizes = new float[_baselineCount];
                _baselinePages = new int[_baselineCount];
            }
            int first = 0;
            bool tabular = false;
            for (int i = 0; i < _baselineCount; i++)
            {
                ref readonly TMP_CharacterInfo c = ref info.characterInfo[i];
                _baselineIndices[i] = c.index;
                _baselineSizes[i] = c.pointSize;
                _baselinePages[i] = c.pageNumber;
                if (c.fontAsset != null) _fontSources.Add(c.fontAsset);
                if (c.textElement != null) _metricSources.Add(c.textElement);
                if (c.character == '\t') tabular = true;
                if (c.character != '\n' && c.character != '\v' && c.character != '\u2028' && c.character != '\u2029' && i != _baselineCount - 1) continue;
                int last = i;
                int count = info.characterInfo[last].lineNumber - info.characterInfo[first].lineNumber + 1;
                int sourceStart = Mathf.Clamp(info.characterInfo[first].index, 0, input.Length);
                int sourceEnd = Mathf.Clamp(c.index + c.stringLength, sourceStart, input.Length);
                bool table = tabular || input.IndexOf("<table", sourceStart, sourceEnd - sourceStart, StringComparison.OrdinalIgnoreCase) >= 0;
                bool samePage = info.characterInfo[first].pageNumber == info.characterInfo[last].pageNumber;
                bool eligible = count >= 2 && count <= 6 && samePage && !table;
                HasHeadingLines |= eligible;
                _paragraphs.Add(new Paragraph { First = first, Last = last, Lines = count, Spread = LineSpread(info, first, last), Eligible = eligible });
                first = i + 1;
                tabular = false;
            }
        }

        static float LineSpread(TMP_TextInfo info, int first, int last)
        {
            float shortest = float.PositiveInfinity;
            float longest = 0;
            // TMP keeps length in the native line's original coordinates. Its final alignment pass offsets maxAdvance and lineExtents.
            for (int line = info.characterInfo[first].lineNumber; line <= info.characterInfo[last].lineNumber; line++)
            {
                float length = Mathf.Abs(info.lineInfo[line].length);
                shortest = Mathf.Min(shortest, length);
                longest = Mathf.Max(longest, length);
            }
            return longest - shortest;
        }

        bool ReadBreaks(TMP_TextInfo info, Paragraph paragraph, string input, TextStudioCompiledPlan plan)
        {
            _candidate.Clear();
            for (int line = info.characterInfo[paragraph.First].lineNumber + 1; line <= info.characterInfo[paragraph.Last].lineNumber; line++)
            {
                int first = info.lineInfo[line].firstCharacterIndex;
                if (first <= paragraph.First || first > paragraph.Last) return false;
                ref readonly TMP_CharacterInfo previous = ref info.characterInfo[first - 1];
                ref readonly TMP_CharacterInfo next = ref info.characterInfo[first];
                if (previous.index < 0 || previous.index >= input.Length || next.index <= previous.index || next.index >= input.Length) return false;
                bool space = input[previous.index] == ' ';
                if (!space && plan != null && plan.GetUnitIndexForDisplayChar(previous.index) == plan.GetUnitIndexForDisplayChar(next.index)) return false;
                int softHyphen = input[previous.index] == '\u00ad' ? previous.index : -1;
                _candidate.Add(new Break(space ? previous.index : next.index, space, softHyphen));
            }
            return true;
        }

        void MakeDisplay(string input)
        {
            int inserts = 0;
            foreach (Break item in _breaks) if (!item.ReplaceSpace) inserts++;
            NativeToDisplay = inserts == 0 ? null : new int[input.Length + inserts];
            StringBuilder output = new StringBuilder(input.Length + inserts);
            int cut = 0;
            for (int i = 0; i < input.Length; i++)
            {
                Break item = cut < _breaks.Count ? _breaks[cut] : default;
                bool atBreak = cut < _breaks.Count && item.Index == i;
                if (atBreak && !item.ReplaceSpace)
                {
                    NativeToDisplay[output.Length] = -1;
                    output.Append('\u2028');
                }
                if (NativeToDisplay != null) NativeToDisplay[output.Length] = i;
                bool showHyphen = cut < _breaks.Count && item.SoftHyphen == i;
                output.Append(atBreak && item.ReplaceSpace ? '\u2028' : showHyphen ? '-' : input[i]);
                if (atBreak) cut++;
            }
            _result = output.ToString();
        }

        bool MatchesBaseline(TMP_TextInfo info, float size)
        {
            if (Mathf.Abs(_probe.fontSize - size) > .001f) return false;
            int original = 0;
            int paragraph = 0;
            int firstLine = 0;
            for (int i = 0; i < info.characterCount; i++)
            {
                ref readonly TMP_CharacterInfo c = ref info.characterInfo[i];
                int display = c.index;
                if (NativeToDisplay != null)
                {
                    if (display == _result.Length) display = _input.Length;
                    else if ((uint)display >= (uint)NativeToDisplay.Length) return false;
                    else display = NativeToDisplay[display];
                }
                if (display < 0) continue;
                if (original >= _baselineCount || display != _baselineIndices[original] || c.pageNumber != _baselinePages[original] ||
                    Mathf.Abs(c.pointSize - _baselineSizes[original]) > .001f || paragraph >= _paragraphs.Count) return false;
                Paragraph current = _paragraphs[paragraph];
                if (original == current.First) firstLine = c.lineNumber;
                if (original == current.Last)
                {
                    if (c.lineNumber - firstLine + 1 != current.Lines) return false;
                    paragraph++;
                }
                original++;
            }
            return original == _baselineCount && paragraph == _paragraphs.Count;
        }

        void EnsureProbe(TMP_Text source)
        {
            if (_probe != null && (_probe is TextMeshProUGUI) == (source is TextMeshProUGUI)) return;
            if (_probe != null) Dispose();
            GameObject go = new GameObject("Text Studio Heading Measurement", typeof(RectTransform)) { hideFlags = HideFlags.HideAndDontSave };
            if (source.gameObject.scene.IsValid() && source.gameObject.scene.isLoaded && go.scene != source.gameObject.scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, source.gameObject.scene);
            if (source is TextMeshProUGUI)
            {
                Canvas canvas = go.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                _probe = go.AddComponent<TextMeshProUGUI>();
            }
            else _probe = go.AddComponent<TextMeshPro>();
            _probe.enabled = false;
        }

        void CopySettings(TMP_Text source, Vector2 box)
        {
            _probe.rectTransform.pivot = source.rectTransform.pivot;
            _probe.rectTransform.sizeDelta = box;
            _probe.font = source.font;
            _probe.fontSharedMaterial = source.fontSharedMaterial;
            _probe.spriteAsset = source.spriteAsset;
            _probe.styleSheet = source.styleSheet;
            _probe.textStyle = source.textStyle;
            _probe.fontStyle = source.fontStyle;
            _probe.fontWeight = source.fontWeight;
            _probe.fontSize = source.fontSize;
            _probe.fontSizeMin = source.fontSizeMin;
            _probe.fontSizeMax = source.fontSizeMax;
            _probe.enableAutoSizing = source.enableAutoSizing;
            _probe.richText = source.richText;
            _probe.parseCtrlCharacters = source.parseCtrlCharacters;
            _probe.isRightToLeftText = source.isRightToLeftText;
            _probe.isOrthographic = source.isOrthographic;
            _probe.alignment = source.alignment;
            _probe.margin = source.margin;
            _probe.characterSpacing = source.characterSpacing;
            _probe.wordSpacing = source.wordSpacing;
            _probe.lineSpacing = source.lineSpacing;
            _probe.paragraphSpacing = source.paragraphSpacing;
            _probe.lineSpacingAdjustment = source.lineSpacingAdjustment;
            _probe.characterWidthAdjustment = source.characterWidthAdjustment;
            _probe.wordWrappingRatios = source.wordWrappingRatios;
            _probe.overflowMode = source.overflowMode;
            _probe.pageToDisplay = source.pageToDisplay;
            _probe.firstVisibleCharacter = source.firstVisibleCharacter;
            _probe.maxVisibleCharacters = source.maxVisibleCharacters;
            _probe.maxVisibleWords = source.maxVisibleWords;
            _probe.maxVisibleLines = source.maxVisibleLines;
            _probe.extraPadding = source.extraPadding;
            _probe.useMaxVisibleDescender = source.useMaxVisibleDescender;
#if UNITY_2023_2_OR_NEWER
            _probe.textWrappingMode = source.textWrappingMode;
            _probe.fontFeatures = source.fontFeatures;
#else
            _probe.enableWordWrapping = source.enableWordWrapping;
            _probe.enableKerning = source.enableKerning;
#endif
        }

        void Measure(string text, float width)
        {
            _probe.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            _probe.text = text;
            _probe.ForceMeshUpdate(true, true);
        }

        static int SettingsFingerprint(TMP_Text t)
        {
            HashCode h = new HashCode();
            h.Add(t is TextMeshProUGUI);
            h.Add(t.font); h.Add(t.fontSharedMaterial); h.Add(t.spriteAsset); h.Add(t.styleSheet); h.Add(t.textStyle?.hashCode);
            h.Add(t.fontStyle); h.Add(t.fontWeight); h.Add(t.enableAutoSizing);
            if (!t.enableAutoSizing) h.Add(t.fontSize);
            h.Add(t.fontSizeMin); h.Add(t.fontSizeMax); h.Add(t.richText); h.Add(t.parseCtrlCharacters);
            h.Add(t.isRightToLeftText); h.Add(t.isOrthographic); h.Add(t.alignment); h.Add(t.margin); h.Add(t.rectTransform.rect.size);
            h.Add(t.characterSpacing); h.Add(t.wordSpacing); h.Add(t.lineSpacing); h.Add(t.paragraphSpacing);
            h.Add(t.lineSpacingAdjustment); h.Add(t.characterWidthAdjustment); h.Add(t.wordWrappingRatios);
            h.Add(t.overflowMode); h.Add(t.extraPadding); h.Add(t.useMaxVisibleDescender);
            h.Add(t.firstVisibleCharacter); h.Add(t.maxVisibleCharacters); h.Add(t.maxVisibleWords); h.Add(t.maxVisibleLines);
            h.Add(t.rectTransform.pivot);
#if UNITY_2023_2_OR_NEWER
            h.Add(t.textWrappingMode);
            if (t.fontFeatures != null) foreach (var feature in t.fontFeatures) h.Add(feature);
#else
            h.Add(t.enableWordWrapping); h.Add(t.enableKerning);
#endif
            return h.ToHashCode();
        }

        int MetricsFingerprint()
        {
            HashCode h = new HashCode();
            foreach (TMP_FontAsset font in _fontSources)
            {
                if (font == null) continue;
                h.Add(font.faceInfo.pointSize); h.Add(font.faceInfo.scale); h.Add(font.faceInfo.lineHeight);
                h.Add(font.faceInfo.ascentLine); h.Add(font.faceInfo.descentLine);
                if (font.fallbackFontAssetTable != null) foreach (TMP_FontAsset entry in font.fallbackFontAssetTable) h.Add(entry);
            }
            foreach (TMP_TextElement element in _metricSources)
            {
                h.Add(element.scale);
                if (element.glyph != null) h.Add(element.glyph.metrics);
            }
            return h.ToHashCode();
        }

        public void Dispose()
        {
            if (_probe != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_probe.gameObject);
                else UnityEngine.Object.DestroyImmediate(_probe.gameObject);
            }
            _probe = null;
        }
    }
}
