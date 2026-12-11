using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    internal sealed partial class TextStudio2DStyleEditor
    {
        Button CreateResetTreatmentButton(SerializedProperty target)
        {
            string path = target.propertyPath;
            string identity = GetItemId(target.FindPropertyRelative("_itemId"));
            Button button = TextStudioInspectorElements.CreateButton("Reset Treatment",
                "Restore this treatment's factory visual values. Keep its type, name, enabled state, selection, relationships, source references and parameter bindings. Shared paint keeps its reference and only selected local overrides are reset. Undo restores the previous values.",
                () => ResetAuthoredValues(path, identity));
            button.name = "ts-2d-reset-treatment-" + identity;
            return button;
        }

        void AddParameterResetActions(VisualElement card, SerializedProperty layer)
        {
            string layerPath = layer.propertyPath;
            card.AddManipulator(new ContextualMenuManipulator(evt =>
            {
                VisualElement clicked = evt.target as VisualElement;
                SerializedProperty target = _serializedObject.FindProperty(layerPath);
                if (target == null) return;
                string propertyPath = FindResetParameterPath(clicked, card, layerPath);
                if (propertyPath == null) return;
                string relative = propertyPath.Substring(layerPath.Length + 1);
                const string treatmentPrefix = "_decoration._surfaceTreatments.Array.data[";
                if (relative.StartsWith(treatmentPrefix, StringComparison.Ordinal))
                {
                    int end = relative.IndexOf(']');
                    if (end < 0 || relative.Length <= end + 2) return;
                    target = target.FindPropertyRelative(relative.Substring(0, end + 1));
                    relative = relative.Substring(end + 2);
                }
                relative = TextStudio2DResetAuthoring.ParameterScope(relative);
                if (!TextStudio2DResetAuthoring.CanReset(target, relative)) return;
                string targetPath = target.propertyPath;
                string identity = GetItemId(target.FindPropertyRelative("_itemId"));
                string label = relative == "_fauxDepth._offset" ? "Reset Depth Offset" :
                    TextStudio2DResetAuthoring.ResetsRadiusRange(relative) ? "Reset Radius Range" :
                    target.FindPropertyRelative(relative).isArray ? "Reset " + ObjectNames.NicifyVariableName(target.FindPropertyRelative(relative).name) : "Reset Parameter";
                evt.menu.AppendAction(label, _ => ResetAuthoredValues(targetPath, identity, relative));
            }));
        }

        internal static string FindResetParameterPath(VisualElement clicked, VisualElement card, string layerPath)
        {
            for (VisualElement element = clicked; element != null && element != card; element = element.parent)
            {
                if (element is IBindable bindable && !string.IsNullOrEmpty(bindable.bindingPath) &&
                    bindable.bindingPath.StartsWith(layerPath + ".", StringComparison.Ordinal)) return bindable.bindingPath;
                if (element.name == "ts-2d-faux-depth-length" || element.name == "ts-2d-faux-depth-angle")
                    return layerPath + "._fauxDepth._offset";
                if (element.name == "ts-animated-effect-mapping") return layerPath + "._animatedEffect._mapping";
                string paintField = element.name switch
                {
                    "ts-gradient-custom-stops" => "_gradientStops",
                    "ts-four-corner-topLeft" => "_fourCornerGradient._topLeft",
                    "ts-four-corner-topRight" => "_fourCornerGradient._topRight",
                    "ts-four-corner-bottomLeft" => "_fourCornerGradient._bottomLeft",
                    "ts-four-corner-bottomRight" => "_fourCornerGradient._bottomRight",
                    _ => null
                };
                if (paintField == null) continue;
                TextStudio2DPaintAuthoringElement paint = element.GetFirstAncestorOfType<TextStudio2DPaintAuthoringElement>();
                PropertyField reference = paint?.Q<PropertyField>("ts-2d-paint-source");
                string sourcePath = reference?.bindingPath;
                if (!string.IsNullOrEmpty(sourcePath) && sourcePath.EndsWith("._source", StringComparison.Ordinal))
                    return sourcePath.Substring(0, sourcePath.Length - "_source".Length) + paintField;
            }
            return null;
        }

        internal bool ResetAuthoredValues(string targetPath, string identity, string relativePath = null)
        {
            if (_serializedObject.isEditingMultipleObjects) return false;
            _serializedObject.ApplyModifiedProperties();
            _serializedObject.UpdateIfRequiredOrScript();
            SerializedProperty target = _serializedObject.FindProperty(targetPath);
            if (target == null || GetItemId(target.FindPropertyRelative("_itemId")) != identity ||
                relativePath != null && !TextStudio2DResetAuthoring.CanReset(target, relativePath)) return false;
            RetainedState retained = CaptureRetainedState();
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            MutateLayers(relativePath == null ? "Reset Appearance Treatment" : "Reset Appearance Parameter", _ =>
                TextStudio2DResetAuthoring.Reset(_serializedObject.FindProperty(targetPath), relativePath),
                rebuildCards: relativePath == null, retained: retained);
            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(group);
            Undo.IncrementCurrentGroup();
            return true;
        }
    }
}
