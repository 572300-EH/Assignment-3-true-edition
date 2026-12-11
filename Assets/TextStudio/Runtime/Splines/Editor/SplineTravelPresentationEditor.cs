using TextStudio.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace TextStudio.Splines.Editor
{
    [CustomEditor(typeof(SplineTravelPresentation))]
    internal sealed class SplineTravelPresentationEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var presentation = (SplineTravelPresentation)target;
            VisualElement root = TextStudioInspectorElements.CreateRoot("ts-spline-travel-inspector");
            SerializedProperty timing = serializedObject.FindProperty("_timing");
            PropertyField entryDistance = TextStudioInspectorElements.CreatePropertyField(serializedObject, "_entryDistance", "Entry Distance");
            var speed = new VisualElement { name = "ts-spline-travel-speed-fields" };
            speed.Add(TextStudioInspectorElements.CreatePropertyField(serializedObject, "_entryPoint", "Entry Point"));
            speed.Add(TextStudioInspectorElements.CreatePropertyField(serializedObject, "_minimumSpeed", "Minimum Speed"));
            Label speedDescription = TextStudioInspectorElements.CreateMutedText(string.Empty);
            speed.Add(speedDescription);
            void RefreshTiming(SerializedProperty property)
            {
                bool extendsReveal = property.intValue == (int)SplineTravelTiming.ExtendRevealForPathSpeed;
                bool usesSpeed = extendsReveal || property.intValue == (int)SplineTravelTiming.MinimumPathSpeed;
                speedDescription.text = extendsReveal
                    ? "The reveal waits for longer trips to finish. Shorter trips can arrive early. Hide returns from the current path position."
                    : "Units can arrive early and speed up when needed to reach their destinations before reveal ends. Hide returns from the current path position.";
                entryDistance.style.display = usesSpeed ? DisplayStyle.None : DisplayStyle.Flex;
                speed.style.display = usesSpeed ? DisplayStyle.Flex : DisplayStyle.None;
            }
            RefreshTiming(timing);
            root.TrackPropertyValue(timing, RefreshTiming);
            root.Add(TextStudioInspectorElements.CreateSection(
                "Travel", "ts-spline-travel",
                TextStudioInspectorElements.CreateMutedText(
                    "Travel shifts each unit along the spline while preserving its authored orientation."),
                TextStudioInspectorElements.CreatePropertyField(serializedObject, "_timing", "Timing"),
                entryDistance,
                speed,
                TextStudioInspectorElements.CreatePropertyField(serializedObject, "_pathOffset", "Path Offset")));

            var window = new VisualElement { name = "ts-spline-travel-window-range" };
            window.Add(TextStudioInspectorElements.CreatePropertyField(serializedObject, "_windowStart", "Start"));
            window.Add(TextStudioInspectorElements.CreatePropertyField(serializedObject, "_windowEnd", "End"));
            window.Add(TextStudioInspectorElements.CreatePropertyField(serializedObject, "_windowFeather", "Feather"));
            SerializedProperty enabled = serializedObject.FindProperty("_windowEnabled");
            void RefreshWindow(SerializedProperty property) =>
                window.style.display = property.boolValue ? DisplayStyle.Flex : DisplayStyle.None;
            RefreshWindow(enabled);
            root.TrackPropertyValue(enabled, RefreshWindow);
            root.Add(TextStudioInspectorElements.CreateSection(
                "Visibility Window", "ts-spline-travel-window",
                TextStudioInspectorElements.CreatePropertyField(serializedObject, "_windowEnabled", "Enable Window"),
                window,
                TextStudioInspectorElements.CreateMutedText(
                    "The window changes opacity without replaying reveal events. On a closed path, an end before the start crosses the seam.")));

            HelpBox status = TextStudioInspectorElements.CreateHelpBox(
                string.Empty, HelpBoxMessageType.Info, "ts-spline-travel-status");
            root.Add(status);
            void RefreshStatus()
            {
                if (presentation == null) return;
                status.text = presentation.ReadinessMessage;
                status.style.display = string.IsNullOrEmpty(status.text) ? DisplayStyle.None : DisplayStyle.Flex;
            }
            RefreshStatus();
            TextStudioInspectorElements.SchedulePeriodicRefresh(root, RefreshStatus, 250);
            return root;
        }
    }
}
