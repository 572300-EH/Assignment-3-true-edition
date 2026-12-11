using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    [CustomEditor(typeof(TextStudio2DLightingScope)), CanEditMultipleObjects]
    internal sealed class TextStudio2DLightingScopeEditor : UnityEditor.Editor
    {
        [InitializeOnLoadMethod]
        static void TrackHierarchy()
        {
            EditorApplication.hierarchyChanged += TextStudio2DLightingScope.RefreshBindingsAfterHierarchyChange;
            Undo.undoRedoPerformed += TextStudio2DLightingScope.RefreshBindingsAfterHierarchyChange;
        }

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new VisualElement();
            root.Add(TextStudioInspectorElements.CreateMutedText(
                "Enable Inherit Lighting on each Text Studio text that should use this scope. A profile assigned directly to a text takes precedence."));
            root.Add(new PropertyField(serializedObject.FindProperty("_mode"), "Apply To"));
            root.Add(new PropertyField(serializedObject.FindProperty("_profile"), "Lighting Profile"));

            HelpBox conflict = new HelpBox(
                "This scene has more than one lighting default. Keep one enabled Scene Default with an assigned profile. Until then, text without a nearer scope uses its authored lighting.",
                HelpBoxMessageType.Warning);
            root.Add(conflict);

            void UpdateConflict()
            {
                bool ambiguous = false;
                foreach (UnityEngine.Object item in targets)
                    if (item is TextStudio2DLightingScope scope && scope != null && scope.HasAmbiguousSceneDefault)
                        ambiguous = true;
                conflict.style.display = ambiguous ? DisplayStyle.Flex : DisplayStyle.None;
            }

            root.TrackSerializedObjectValue(serializedObject, _ =>
            {
                foreach (UnityEngine.Object item in targets)
                    if (item is TextStudio2DLightingScope scope && scope != null) scope.RefreshBindings();
                UpdateConflict();
                SceneView.RepaintAll();
            });
            root.RegisterCallback<AttachToPanelEvent>(_ => EditorApplication.hierarchyChanged += UpdateConflict);
            root.RegisterCallback<DetachFromPanelEvent>(_ => EditorApplication.hierarchyChanged -= UpdateConflict);
            UpdateConflict();
            return root;
        }
    }
}
