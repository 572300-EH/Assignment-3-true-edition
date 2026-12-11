using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    [CustomEditor(typeof(TextStudioCageStyle))]
    internal sealed class TextStudioCageStyleEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var style = (TextStudioCageStyle)target;
            VisualElement root = TextStudioInspectorElements.CreateRoot("ts-cage-style");
            var preset = new EnumField("Shape", style.Preset);
            preset.tooltip = "Choose a cage shape or edit a reusable grid.";
            preset.AddToClassList(BaseField<System.Enum>.alignedFieldUssClassName);
            var amount = TextStudioInspectorElements.CreatePropertyField(serializedObject, "_amount", "Amount");
            Button convert = TextStudioInspectorElements.CreateButton(
                "Make Editable Grid", "Copy the current shape into independent editable control points.",
                null);
            var grid = new VisualElement();
            var coordinates = new Vector2Field[16];
            convert.clicked += () => Change("Make Editable Cage", style.MakeCustom);
            for (int row = 3; row >= 0; row--)
            {
                var band = new Foldout { text = "Row " + (row + 1), value = row == 3 };
                grid.Add(band);
                for (int column = 0; column < 4; column++)
                {
                    int x = column;
                    int y = row;
                    var field = new Vector2Field("Point " + (column + 1));
                    field.tooltip = "Normalized position relative to the original text bounds.";
                    field.AddToClassList(BaseField<Vector2>.alignedFieldUssClassName);
                    field.RegisterValueChangedCallback(evt =>
                        Change("Edit Cage Point", () => style.SetControlPoint(x, y, evt.newValue)));
                    band.Add(field);
                    coordinates[row * 4 + column] = field;
                }
            }
            root.Add(TextStudioInspectorElements.CreateSection("Whole Text Cage", "ts-cage-shape", preset, amount, convert, grid));
            preset.RegisterValueChangedCallback(evt =>
            {
                var shape = (TextStudioCagePreset)evt.newValue;
                if (shape == TextStudioCagePreset.Custom) Change("Make Editable Cage", style.MakeCustom);
                else Change("Choose Cage Shape", () => style.SetPreset(shape, style.Amount));
            });
            root.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            Refresh();
            return root;

            void Change(string undoName, System.Action change)
            {
                Undo.RecordObject(style, undoName);
                change();
                EditorUtility.SetDirty(style);
                serializedObject.Update();
                Refresh();
            }

            void Refresh()
            {
                bool custom = style.Preset == TextStudioCagePreset.Custom;
                preset.SetValueWithoutNotify(style.Preset);
                amount.style.display = custom || style.Preset == TextStudioCagePreset.Identity ? DisplayStyle.None : DisplayStyle.Flex;
                convert.style.display = custom ? DisplayStyle.None : DisplayStyle.Flex;
                grid.style.display = custom ? DisplayStyle.Flex : DisplayStyle.None;
                if (!custom) return;
                for (int index = 0; index < coordinates.Length; index++)
                    coordinates[index].SetValueWithoutNotify(style.GetControlPoint(index % 4, index / 4));
            }
        }
    }
}
