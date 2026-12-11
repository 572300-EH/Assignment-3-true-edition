using TMPro;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace TextStudio.Editor
{
    /// <summary>Edits the shared cage in the text's original local bounds.</summary>
    [EditorTool("Edit Text Cage", typeof(TextStudioCageDeformation))]
    internal sealed class TextStudioCagePlacementTool : EditorTool
    {
        readonly Vector3[] _points = new Vector3[16];

        public override void OnToolGUI(EditorWindow window)
        {
            if (window is not SceneView || target is not TextStudioCageDeformation cage)
                return;
            TextStudioCageStyle style = cage.Style;
            if (style == null)
            {
                DrawMessage("Assign a cage style in the Inspector to edit its grid.");
                return;
            }
            if (!cage.isActiveAndEnabled || cage.Strength <= .001f)
            {
                DrawMessage("Enable Whole Text Cage and increase Strength to edit its visible grid.");
                return;
            }
            if (!string.IsNullOrEmpty(cage.Status))
            {
                DrawMessage(cage.Status);
                return;
            }

            Rect bounds = cage.ReferenceBounds;
            if ((bounds.width <= 0 || bounds.height <= 0) && cage.TryGetComponent(out TMP_Text text))
            {
                Bounds source = text.textBounds;
                bounds = Rect.MinMaxRect(source.min.x, source.min.y, source.max.x, source.max.y);
            }
            if (bounds.width <= .00001f || bounds.height <= .00001f)
            {
                DrawMessage("Preview text with visible glyphs to establish the cage bounds.");
                return;
            }

            float strength = cage.Strength;
            for (int index = 0; index < _points.Length; index++)
                _points[index] = HandlePosition(bounds, style.GetControlPoint(index % 4, index / 4), strength, index);

            Color previousColor = Handles.color;
            using (new Handles.DrawingScope(cage.transform.localToWorldMatrix))
            {
                try
                {
                    DrawReference(bounds);
                    Handles.color = new Color(.28f, .8f, 1f);
                    DrawGrid();
                    for (int index = 0; index < _points.Length; index++)
                    {
                        Vector3 point = _points[index];
                        float size = HandleUtility.GetHandleSize(cage.transform.TransformPoint(point)) * .047f;
                        EditorGUI.BeginChangeCheck();
                        Vector3 moved = Handles.Slider2D(point, Vector3.forward, Vector3.right, Vector3.up,
                            size, Handles.DotHandleCap, Vector2.zero);
                        if (!EditorGUI.EndChangeCheck()) continue;

                        Vector2 authored = AuthoredPosition(bounds, moved, strength, index);
                        Undo.RecordObject(style, "Move Text Cage Point");
                        style.SetControlPoint(index % 4, index / 4, authored);
                        EditorUtility.SetDirty(style);
                        break;
                    }
                }
                finally { Handles.color = previousColor; }
            }
            DrawMessage("Editing " + style.name + " changes all text using this cage style.");
        }

        static void DrawReference(Rect bounds)
        {
            Handles.color = new Color(.76f, .82f, .91f, .6f);
            Vector3 lowerLeft = new Vector3(bounds.xMin, bounds.yMin);
            Vector3 upperLeft = new Vector3(bounds.xMin, bounds.yMax);
            Vector3 upperRight = new Vector3(bounds.xMax, bounds.yMax);
            Vector3 lowerRight = new Vector3(bounds.xMax, bounds.yMin);
            Handles.DrawDottedLine(lowerLeft, upperLeft, 4f);
            Handles.DrawDottedLine(upperLeft, upperRight, 4f);
            Handles.DrawDottedLine(upperRight, lowerRight, 4f);
            Handles.DrawDottedLine(lowerRight, lowerLeft, 4f);
        }

        void DrawGrid()
        {
            for (int index = 0; index < _points.Length; index++)
            {
                if (index % 4 != 3) Handles.DrawLine(_points[index], _points[index + 1]);
                if (index < 12) Handles.DrawLine(_points[index], _points[index + 4]);
            }
        }

        static void DrawMessage(string message)
        {
            Handles.BeginGUI();
            GUILayout.BeginArea(new Rect(12f, 12f, Mathf.Min(510f, EditorGUIUtility.currentViewWidth - 24f), 54f));
            EditorGUILayout.HelpBox(message, MessageType.Info);
            GUILayout.EndArea();
            Handles.EndGUI();
        }

        internal static Vector2 HandlePosition(Rect bounds, Vector2 authored, float strength, int index)
        {
            Vector2 grid = Vector2.LerpUnclamped(GridPosition(index), authored, strength);
            return bounds.min + Vector2.Scale(bounds.size, grid);
        }

        internal static Vector2 AuthoredPosition(Rect bounds, Vector2 local, float strength, int index)
        {
            Vector2 fromOrigin = local - bounds.min;
            Vector2 actual = new Vector2(fromOrigin.x / bounds.width, fromOrigin.y / bounds.height);
            return Vector2.LerpUnclamped(GridPosition(index), actual, 1f / strength);
        }

        static Vector2 GridPosition(int index) => new Vector2((index % 4) / 3f, (index / 4) / 3f);
    }
}
