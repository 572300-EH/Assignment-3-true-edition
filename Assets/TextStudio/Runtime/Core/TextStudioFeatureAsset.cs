using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TextStudio
{
    /// <summary>
    /// The packaged content of an optional runtime feature, such as a fallback font, a detail texture or shaders. Text
    /// Studio's project settings reference the features a build includes, so a player contains exactly those; while
    /// loaded the asset registers under its ID.
    /// </summary>
    internal sealed class TextStudioFeatureAsset : ScriptableObject
    {
        [SerializeField] string _id = string.Empty;
        [SerializeField] Object[] _content = Array.Empty<Object>();

        internal string Id => _id ?? string.Empty;
        internal IReadOnlyList<Object> Content => _content ?? Array.Empty<Object>();

        /// <summary>The first content object of this type, with this name when one is given.</summary>
        internal T Find<T>(string name = null) where T : Object
        {
            foreach (Object item in Content)
                if (item is T typed && typed != null && (name == null || string.Equals(item.name, name, StringComparison.Ordinal)))
                    return typed;
            return null;
        }

        void OnEnable() => TextStudioFeatures.Register(this);
        void OnDisable() => TextStudioFeatures.Unregister(this);
    }
}
