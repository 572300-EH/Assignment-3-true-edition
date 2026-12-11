using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    /// <summary>Creates the alternate Canvas and world-space visuals for a karaoke marker.</summary>
    public static class TextStudioKaraokeMarkerSetup
    {
        const string Name = "Karaoke Marker";
        const string CanvasCirclePath = "UI/Skin/Knob.psd";
        const string WorldMaterialGuid = "a30392bc8bb849c8838299d4f440a8bd";

        /// <summary>Creates an undoable marker under the assigned text.</summary>
        public static TextStudioKaraokeMarker Create(TextStudioText target) => Create(target, true);

        /// <summary>Creates a marker under the assigned text with optional Undo recording.</summary>
        public static TextStudioKaraokeMarker Create(TextStudioText target, bool recordUndo)
        {
            TextStudioKaraokeMarker marker = CreateMarker(target, false);
            if (marker != null && recordUndo)
                Undo.RegisterCreatedObjectUndo(marker.gameObject, "Create Karaoke Marker");
            return marker;
        }

        internal static TextStudioKaraokeMarker CreatePreview(TextStudioText target, TextStudioKaraokeMarker authored)
        {
            if (authored == null) return null;
            TextStudioKaraokeMarker marker = CreateMarker(target, true);
            if (marker != null) marker.CopyAppearanceFrom(authored);
            return marker;
        }

        static TextStudioKaraokeMarker CreateMarker(TextStudioText target, bool preview)
        {
            if (target == null || EditorUtility.IsPersistent(target))
                return null;

            bool canvas = target.TMPText is TextMeshProUGUI;
            HideFlags flags = preview ? HideFlags.HideAndDontSave : HideFlags.None;
            GameObject root = canvas
                ? EditorUtility.CreateGameObjectWithHideFlags(Name, flags, typeof(RectTransform))
                : EditorUtility.CreateGameObjectWithHideFlags(Name, flags);
            root.layer = target.gameObject.layer;
            root.transform.SetParent(target.transform, false);

            GameObject visual = canvas ? CreateCanvasVisual(flags) : CreateWorldVisual(flags);
            if (visual == null)
            {
                Object.DestroyImmediate(root);
                return null;
            }
            visual.layer = root.layer;
            visual.transform.SetParent(root.transform, false);

            TextStudioKaraokeMarker marker = root.AddComponent<TextStudioKaraokeMarker>();
            marker.SetVisual(visual.transform);
            return marker;
        }

        static GameObject CreateCanvasVisual(HideFlags flags)
        {
            GameObject visual = EditorUtility.CreateGameObjectWithHideFlags(
                "Ball", flags, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform rect = (RectTransform)visual.transform;
            rect.sizeDelta = Vector2.one;

            Image image = visual.GetComponent<Image>();
            image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>(CanvasCirclePath);
            image.raycastTarget = false;
            return visual;
        }

        static GameObject CreateWorldVisual(HideFlags flags)
        {
            Mesh mesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            if (mesh == null) return null;

            GameObject visual = EditorUtility.CreateGameObjectWithHideFlags(
                "Ball", flags, typeof(MeshFilter), typeof(MeshRenderer));
            visual.GetComponent<MeshFilter>().sharedMesh = mesh;

            MeshRenderer renderer = visual.GetComponent<MeshRenderer>();
            string materialPath = AssetDatabase.GUIDToAssetPath(WorldMaterialGuid);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null) material = GraphicsSettings.currentRenderPipeline?.defaultMaterial;
            if (material == null) material = Resources.GetBuiltinResource<Material>("Default-Material.mat");
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return visual;
        }
    }
}
