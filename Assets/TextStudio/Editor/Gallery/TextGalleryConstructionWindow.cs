using System;
using ImpossibleRobert.Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    internal sealed class TextGalleryConstructionWindow : EditorWindow
    {
        TextGalleryCard _card;
        VisualElement _anchor;
        ScrollView _scroll;
        bool _returnFocus;

        internal static TextGalleryConstructionWindow Show(EditorWindow owner, VisualElement anchor, TextGalleryCard card)
        {
            TextGalleryConstructionWindow window = CreateInstance<TextGalleryConstructionWindow>();
            window._card = card;
            window._anchor = anchor;
            window.titleContent = new GUIContent("How this look is built");
            CommonUITK.ShowAsDropDown(window, owner, anchor, new Vector2(360, 440));
            return window;
        }

        void OnEnable()
        {
            Undo.undoRedoPerformed += RefreshContent;
            EditorApplication.projectChanged += RefreshContent;
        }

        void OnDisable()
        {
            Undo.undoRedoPerformed -= RefreshContent;
            EditorApplication.projectChanged -= RefreshContent;
            if (_returnFocus && _anchor?.panel != null) _anchor.Focus();
        }

        public void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            CommonUITK.ApplyWindowLayout(root);
            root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;
                _returnFocus = true;
                evt.StopPropagation();
                Close();
            }, TrickleDown.TrickleDown);
            _scroll = new ScrollView(ScrollViewMode.Vertical);
            _scroll.style.flexGrow = 1;
            _scroll.contentContainer.style.paddingLeft = 12;
            _scroll.contentContainer.style.paddingRight = 12;
            _scroll.contentContainer.style.paddingTop = 10;
            _scroll.contentContainer.style.paddingBottom = 12;
            root.Add(_scroll);
            RefreshContent();
        }

        void RefreshContent()
        {
            if (_scroll == null || _card == null) return;
            Vector2 offset = _scroll.scrollOffset;
            VisualElement focused = _scroll.panel?.focusController?.focusedElement as VisualElement;
            string focusName = focused != null && _scroll.Contains(focused) ? focused.name : null;
            _scroll.Clear();
            try
            {
                _scroll.Add(CreateContent(_card, _card.GetConstructionDetails(), source =>
                {
                    Close();
                    Selection.activeObject = source;
                    EditorGUIUtility.PingObject(source);
                }));
            }
            catch (Exception exception)
            {
                _scroll.Add(new HelpBox("Construction details are unavailable: " + exception.Message, HelpBoxMessageType.Warning));
            }
            _scroll.scrollOffset = offset;
            if (!string.IsNullOrEmpty(focusName)) _scroll.Q<VisualElement>(focusName)?.Focus();
        }

        internal static VisualElement CreateContent(TextGalleryCard card, TextGalleryConstructionDetails details, Action<Object> inspect)
        {
            VisualElement content = TextStudioInspectorElements.CreateRoot("ts-gallery-construction-content");
            Label title = Paragraph(card.Title);
            title.name = "ts-gallery-construction-title";
            title.style.fontSize = 17;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            content.Add(title);
            content.Add(Paragraph(card.Description));
            if (details == null)
            {
                content.Add(Paragraph("Construction details are not provided for this item."));
                return content;
            }
            if (!string.IsNullOrEmpty(details.AvailabilityMessage))
                content.Add(new HelpBox(details.AvailabilityMessage, HelpBoxMessageType.Warning));
            AddSection(content, "What Create or Apply includes", details.ActionScope, "scope");
            AddSection(content, "How it is built", details.Construction, "construction");
            AddSection(content, "Make it your own", details.NextSteps, "next-steps");
            AddSection(content, "Gallery presentation", details.SceneExtras, "presentation");
            if (card.ProductionMetadata.IsSpecified)
                AddSection(content, "Requirements and behavior", card.ProductionMetadataTooltip, "requirements");
            for (int index = 0; index < details.Sources.Count; index++)
            {
                TextGalleryConstructionSource source = details.Sources[index];
                Button button = new Button(() => { if (source.Asset != null) inspect?.Invoke(source.Asset); })
                {
                    name = "ts-gallery-construction-source-" + index,
                    text = source.Label,
                    tooltip = source.Asset != null ? "Select " + source.Asset.name + " in the Inspector." : "This source asset is unavailable."
                };
                button.style.whiteSpace = WhiteSpace.Normal;
                button.style.minWidth = 0;
                button.style.minHeight = 24;
                button.SetEnabled(source.Asset != null);
                content.Add(button);
            }
            return content;
        }

        static void AddSection(VisualElement root, string title, string text, string name)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Label heading = Paragraph(title);
            heading.style.unityFontStyleAndWeight = FontStyle.Bold;
            heading.style.marginTop = 10;
            root.Add(heading);
            Label body = Paragraph(text);
            body.name = "ts-gallery-construction-" + name;
            root.Add(body);
        }

        static Label Paragraph(string text)
        {
            Label label = new Label(text) { enableRichText = false };
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.minWidth = 0;
            label.style.marginTop = 3;
            return label;
        }
    }
}
