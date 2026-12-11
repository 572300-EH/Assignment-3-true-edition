using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    [CustomEditor(typeof(TextStudioCageDeformation)), CanEditMultipleObjects]
    internal sealed class TextStudioCageDeformationEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = TextStudioInspectorElements.CreateRoot("ts-cage-deformation");
            var style = TextStudioInspectorElements.CreatePropertyField(serializedObject, "_style", "Style");
            var strength = TextStudioInspectorElements.CreatePropertyField(serializedObject, "_strength", "Strength");
            var mode = TextStudioInspectorElements.CreatePropertyField(serializedObject, "_glyphMode", "Glyph Shape");
            Button edit = TextStudioInspectorElements.CreateButton("Edit Cage in Scene",
                "Move points in the Scene view. You can also edit coordinates in the cage style Inspector.",
                () => ToolManager.SetActiveTool<TextStudioCagePlacementTool>());
            SerializedProperty styleProperty = serializedObject.FindProperty("_style");
            void Refresh() => edit.SetEnabled(!serializedObject.isEditingMultipleObjects && styleProperty.objectReferenceValue != null);
            edit.TrackPropertyValue(styleProperty, _ => Refresh());
            Refresh();
            root.Add(TextStudioInspectorElements.CreateSection("Whole Text Cage", "ts-cage-deformation-settings", style, strength, mode, edit));
            return root;
        }
    }
}
