using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    internal sealed class TextStudioMatchingHideControl : VisualElement
    {
        readonly Object _owner;
        readonly Func<TextStudioTypewriterSettings> _read;
        readonly Action<TextStudioTypewriterSettings> _write;
        readonly Action _applied;
        readonly Func<string> _editError;
        readonly Label _message;
        readonly VisualElement _review;
        TextStudioMatchingHideAuthoring.Draft _draft;
        TextStudioTypewriterPreset _previewPreset;
        TextStudioTypewriterPresetPreview _preview;

        internal TextStudioMatchingHideControl(Object owner, Func<TextStudioTypewriterSettings> read,
            Action<TextStudioTypewriterSettings> write, Action applied, Func<string> editError = null)
        {
            name = "ts-matching-hide";
            _owner = owner;
            _read = read;
            _write = write;
            _applied = applied;
            _editError = editError;
            Button create = TextStudioInspectorElements.CreateButton(
                "Create Matching Hide",
                "Preview an independent Hide derived from supported Reveal effects. Existing Hide settings remain until Apply; timing, order and Reveal stay unchanged.",
                BeginReview);
            create.name = "ts-matching-hide-create";
            Add(create);
            _message = TextStudioInspectorElements.CreateMutedText(string.Empty, "ts-matching-hide-message");
            _message.style.display = DisplayStyle.None;
            Add(_message);
            _review = new VisualElement { name = "ts-matching-hide-review" };
            Add(_review);
            string error = EditError();
            create.SetEnabled(string.IsNullOrEmpty(error));
            if (!string.IsNullOrEmpty(error)) SetMessage(error);
            RegisterCallback<DetachFromPanelEvent>(_ => CancelReview());
        }

        string EditError() => _editError?.Invoke() ?? TextStudioMatchingHideAuthoring.GetOwnerError(_owner);

        internal void BeginReview()
        {
            CancelReview();
            string error = EditError();
            if (!string.IsNullOrEmpty(error)) { SetMessage(error); return; }
            if (!TextStudioMatchingHideAuthoring.TryPrepare(_read(), out _draft, out error))
            {
                SetMessage(error);
                return;
            }
            bool replacing = _draft.Original.HideEffect != null || !string.IsNullOrWhiteSpace(_draft.Original.HideEffectExpression);
            SetMessage((replacing ? "Review the replacement Hide. " : "Review the new Hide. ") +
                "Reveal, timing, sequence order, waits and other settings stay unchanged. Apply edits " + _owner.name + "." +
                (_owner is TextStudioText ? string.Empty : " Other users of this selected asset will use its new Hide."));
            _previewPreset = ScriptableObject.CreateInstance<TextStudioTypewriterPreset>();
            _previewPreset.hideFlags = HideFlags.HideAndDontSave;
            _previewPreset.Settings = _draft.Settings;
            if (_owner is TextStudioTypewriterPreset preset) _previewPreset.SampleText = preset.SampleText;
            _preview = new TextStudioTypewriterPresetPreview();
            _review.Add(_preview);
            _preview.Refresh(_previewPreset);
            Label ownership = TextStudioInspectorElements.CreateMutedText(_draft.GeneratedEffect != null
                ? "Apply saves a new Hide effect at a location you choose. The Reveal asset remains independent."
                : "The generated Hide is stored as inline tags on this owner. It has no live link to Reveal.");
            _review.Add(ownership);
            Button apply = TextStudioInspectorElements.CreateButton(
                replacing ? "Apply Replacement Hide" : "Apply Matching Hide",
                "Apply the reviewed Hide as one Undoable change. Reveal and unrelated settings remain unchanged.",
                ApplyReview);
            apply.name = "ts-matching-hide-apply";
            _review.Add(apply);
            Button cancel = TextStudioInspectorElements.CreateButton("Cancel", "Discard this preview and retain the current Hide.", () =>
            {
                CancelReview();
                SetMessage("Matching Hide cancelled. The current settings were preserved.");
            });
            cancel.name = "ts-matching-hide-cancel";
            _review.Add(cancel);
        }

        void ApplyReview()
        {
            string error = EditError();
            if (!string.IsNullOrEmpty(error)) { SetMessage(error); return; }
            if (_draft == null) return;
            string path = string.Empty;
            if (_draft.GeneratedEffect != null)
            {
                path = EditorUtility.SaveFilePanelInProject("Save Matching Hide", "Matching Hide", "asset",
                    "Choose a new asset for this independent Hide effect. Existing assets will not be overwritten.");
                if (string.IsNullOrEmpty(path)) return;
            }
            if (!TextStudioMatchingHideAuthoring.TryApply(_owner, _read, _write, _draft, path, out error))
            {
                SetMessage(error);
                return;
            }
            CancelReview();
            SetMessage("Matching Hide applied. Reveal remains independent; Undo restores the previous Hide.");
            _applied?.Invoke();
        }

        internal void CancelReview()
        {
            _preview?.Dispose();
            _preview = null;
            _review.Clear();
            if (_previewPreset != null) Object.DestroyImmediate(_previewPreset);
            _previewPreset = null;
            _draft?.Dispose();
            _draft = null;
        }

        void SetMessage(string message)
        {
            _message.text = message;
            _message.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
