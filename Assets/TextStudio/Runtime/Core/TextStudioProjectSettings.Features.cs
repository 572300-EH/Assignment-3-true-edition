using System;
using System.Collections.Generic;
using UnityEngine;

namespace TextStudio
{
    /// <summary>How player builds treat an optional runtime feature.</summary>
    internal enum TextStudioFeatureMode
    {
        /// <summary>Included when a text of the build uses it.</summary>
        Automatic = 0,
        /// <summary>Always included, for texts that only scripts create.</summary>
        AlwaysInclude = 1,
        /// <summary>Never included; texts that use it fall back without it.</summary>
        LeaveOut = 2
    }

    [Serializable]
    internal struct TextStudioFeatureOverride
    {
        public string id;
        public TextStudioFeatureMode mode;
    }

    public sealed partial class TextStudioProjectSettings
    {
        [SerializeField, HideInInspector] List<TextStudioFeatureOverride> _featureOverrides = new List<TextStudioFeatureOverride>();
        // The features player builds include: those the build's texts and assets use, plus Always include. Runtime
        // Preparation writes the list before every player build; the settings load before the first scene.
        [SerializeField, HideInInspector] List<TextStudioFeatureAsset> _includedFeatures = new List<TextStudioFeatureAsset>();

        internal TextStudioFeatureMode FeatureMode(string id)
        {
            if (_featureOverrides != null)
                foreach (TextStudioFeatureOverride entry in _featureOverrides)
                    if (string.Equals(entry.id, id, StringComparison.Ordinal)) return entry.mode;
            return TextStudioFeatureMode.Automatic;
        }

        internal IReadOnlyList<TextStudioFeatureAsset> IncludedFeatures =>
            _includedFeatures ?? (IReadOnlyList<TextStudioFeatureAsset>)Array.Empty<TextStudioFeatureAsset>();

#if UNITY_EDITOR
        internal void SetFeatureMode(string id, TextStudioFeatureMode mode)
        {
            if (_featureOverrides == null) _featureOverrides = new List<TextStudioFeatureOverride>();
            _featureOverrides.RemoveAll(entry => string.Equals(entry.id, id, StringComparison.Ordinal));
            if (mode != TextStudioFeatureMode.Automatic) _featureOverrides.Add(new TextStudioFeatureOverride { id = id, mode = mode });
        }

        /// <summary>Replaces the features player builds include; returns whether anything changed.</summary>
        internal bool SetIncludedFeatures(IReadOnlyList<TextStudioFeatureAsset> features)
        {
            if (_includedFeatures == null) _includedFeatures = new List<TextStudioFeatureAsset>();
            bool same = _includedFeatures.Count == features.Count;
            for (int i = 0; same && i < features.Count; i++) same = _includedFeatures[i] == features[i];
            if (same) return false;
            _includedFeatures.Clear();
            _includedFeatures.AddRange(features);
            return true;
        }
#endif
    }
}
