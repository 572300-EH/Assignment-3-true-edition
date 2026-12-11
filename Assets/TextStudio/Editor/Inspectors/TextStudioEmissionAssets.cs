using System.IO;
using ImpossibleRobert.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    /// <summary>Creates the editable preset and complete host a Text Studio Emitter needs before it can emit.</summary>
    internal static class TextStudioEmissionAssets
    {
        internal const string DefaultFolder = "Assets/Text Studio/Temporary Text";
        internal const string DefaultPresetName = "Default Emission Preset";
        internal const string DefaultHostName = "World Text Emission Host";

        /// <summary>Loads the project's shared default preset and host, creating whichever is missing.</summary>
        internal static void GetOrCreateDefaults(out TextStudioEmissionPreset preset, out GameObject host) =>
            GetOrCreateDefaults(DefaultFolder, out preset, out host);

        internal static void GetOrCreateDefaults(string folder, out TextStudioEmissionPreset preset, out GameObject host)
        {
            string presetPath = folder + "/" + DefaultPresetName + ".asset";
            string hostPath = folder + "/" + DefaultHostName + ".prefab";
            preset = AssetDatabase.LoadAssetAtPath<TextStudioEmissionPreset>(presetPath);
            host = AssetDatabase.LoadAssetAtPath<GameObject>(hostPath);
            if (preset != null && host != null && host.GetComponentInChildren<TextStudioText>(true) != null)
                return;

            EnsureFolder(folder);
            // An unrelated asset already at a default path stays untouched; the default is created beside it.
            if (preset == null)
                preset = CreatePreset(AvailablePath(presetPath));
            if (host == null || host.GetComponentInChildren<TextStudioText>(true) == null)
                host = CreateHostPrefab(AvailablePath(hostPath));
        }

        static string AvailablePath(string path) =>
            AssetDatabase.LoadMainAssetAtPath(path) == null ? path : AssetDatabase.GenerateUniqueAssetPath(path);

        internal static TextStudioEmissionPreset CreatePreset(string path)
        {
            TextStudioEmissionPreset preset = ScriptableObject.CreateInstance<TextStudioEmissionPreset>();
            preset.NumberFormat = TextStudioNumberFormat.Default;
            AssetDatabase.CreateAsset(preset, path);
            AssetDatabase.SaveAssets();
            return preset;
        }

        /// <summary>A world-space TextMesh Pro host on one line. It changes one numeric value, so preparation includes
        /// its digits for players and merged values animate only the digits that change.</summary>
        internal static GameObject CreateHostPrefab(string path)
        {
            GameObject root = new GameObject(Path.GetFileNameWithoutExtension(path));
            try
            {
                TextMeshPro text = root.AddComponent<TextMeshPro>();
                text.text = "123";
                text.fontSize = 6f;
                text.alignment = TextAlignmentOptions.Center;
                text.richText = true;
                UnityUtils.SetTextMeshProWordWrapping(text, false);
                TextStudioText hub = root.AddComponent<TextStudioText>();
                hub.SetText("123");
                hub.TextChangeScope = TextStudioTextChangeScope.NumericValue;
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>True when the host's text changes one numeric value, which prepares its digits for players.</summary>
        internal static bool ShowsNumbers(GameObject host)
        {
            TextStudioText hub = host != null ? host.GetComponentInChildren<TextStudioText>(true) : null;
            return hub != null && hub.TextChangeScope == TextStudioTextChangeScope.NumericValue;
        }

        /// <summary>Sets the Text Change Scope of every text in a host prefab asset to Numeric Value.</summary>
        internal static bool UseNumericValue(GameObject hostPrefab)
        {
            string path = AssetDatabase.GetAssetPath(hostPrefab);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".prefab", System.StringComparison.OrdinalIgnoreCase))
                return false;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                TextStudioText[] texts = root.GetComponentsInChildren<TextStudioText>(true);
                if (texts.Length == 0)
                    return false;
                foreach (TextStudioText text in texts)
                    text.TextChangeScope = TextStudioTextChangeScope.NumericValue;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
