using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TextStudio
{
    /// <summary>IDs of optional features of the base package.</summary>
    internal static class TextStudioBuildFeatures
    {
        /// <summary>2D appearance styles: field, Hero and style decoration shaders.</summary>
        internal const string Appearance2D = "TextStudio.2DAppearance";
    }

    /// <summary>
    /// Optional runtime features by ID. A player has the features its project settings list: before every build Runtime
    /// Preparation lists those the build's texts use, plus the ones set to Always include. The Editor has every feature,
    /// so Edit Mode and Play Mode look like a build that includes it.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    // Loaded assets register once; entering Play Mode without a domain reload keeps them loaded.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class TextStudioFeatures
    {
        static readonly Dictionary<string, TextStudioFeatureAsset> s_loaded = new Dictionary<string, TextStudioFeatureAsset>(StringComparer.Ordinal);
        static readonly HashSet<string> s_warned = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Editor-only: loads a feature asset from the project by ID. Players leave it null.</summary>
        internal static Func<string, TextStudioFeatureAsset> EditorLoader;

        /// <summary>Editor-only, for tests: features to treat as missing, the way a player built without them sees it.</summary>
        internal static readonly HashSet<string> SimulatedMissing = new HashSet<string>(StringComparer.Ordinal);

        internal static void Register(TextStudioFeatureAsset asset)
        {
            if (asset != null && asset.Id.Length > 0) s_loaded[asset.Id] = asset;
        }

        internal static void Unregister(TextStudioFeatureAsset asset)
        {
            if (asset != null && s_loaded.TryGetValue(asset.Id, out TextStudioFeatureAsset current) && ReferenceEquals(current, asset))
                s_loaded.Remove(asset.Id);
        }

        internal static TextStudioFeatureAsset Get(string id)
        {
            if (string.IsNullOrEmpty(id) || SimulatedMissing.Contains(id)) return null;
            if (s_loaded.TryGetValue(id, out TextStudioFeatureAsset asset) && asset != null) return asset;
            Func<string, TextStudioFeatureAsset> loader = EditorLoader;
            if (loader == null) return null;
            asset = loader(id);
            if (asset != null) s_loaded[id] = asset;
            return asset;
        }

        /// <summary>Whether this feature's content and shader variants are part of this player (always in the Editor).</summary>
        internal static bool IsAvailable(string id) => Get(id) != null;

        internal static T Find<T>(string id, string name = null) where T : Object
        {
            TextStudioFeatureAsset asset = Get(id);
            return asset != null ? asset.Find<T>(name) : null;
        }

        /// <summary>Why a feature is missing, for warnings that already say what falls back; null after the first time.</summary>
        internal static string DescribeMissing(string id, string label)
        {
            if (!s_warned.Add(id)) return null;
            if (EditorLoader != null && !SimulatedMissing.Contains(id))
                return label + " is missing from the Text Studio package. Reinstall the package.";
            TextStudioProjectSettings settings = TextStudioProjectSettings.Active;
            return settings != null && settings.FeatureMode(id) == TextStudioFeatureMode.LeaveOut
                ? label + " is left out of this build (Runtime Preparation > Settings > Shown at runtime)."
                : label + " is not part of this build because no text of the build uses it. For text your scripts create, " +
                  "set it to Always include in Runtime Preparation > Settings > Shown at runtime.";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetWarnings() => s_warned.Clear();
    }
}
