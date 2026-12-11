using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    /// <summary>An inspectable asset used to construct a gallery example.</summary>
    public readonly struct TextGalleryConstructionSource
    {
        public string Label { get; }
        public Object Asset { get; }

        /// <summary>Associates an inspectable source asset with its label in a gallery card's construction details.</summary>
        public TextGalleryConstructionSource(string label, Object asset)
        {
            Label = label ?? string.Empty;
            Asset = asset;
        }
    }

    /// <summary>Optional construction guidance, resolved when a user opens a gallery card's details.</summary>
    public sealed class TextGalleryConstructionDetails
    {
        public string ActionScope { get; }
        public string Construction { get; }
        public string NextSteps { get; }
        public string SceneExtras { get; }
        public string AvailabilityMessage { get; }
        public IReadOnlyList<TextGalleryConstructionSource> Sources { get; }

        /// <summary>Captures gallery construction guidance and copies the optional list of inspectable source assets.</summary>
        public TextGalleryConstructionDetails(string actionScope, string construction, string nextSteps, string sceneExtras,
            IEnumerable<TextGalleryConstructionSource> sources = null, string availabilityMessage = null)
        {
            ActionScope = actionScope ?? string.Empty;
            Construction = construction ?? string.Empty;
            NextSteps = nextSteps ?? string.Empty;
            SceneExtras = sceneExtras ?? string.Empty;
            AvailabilityMessage = availabilityMessage ?? string.Empty;
            Sources = sources == null
                ? Array.Empty<TextGalleryConstructionSource>()
                : new List<TextGalleryConstructionSource>(sources).AsReadOnly();
        }
    }
}
