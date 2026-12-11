using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    internal static partial class TextStudioVisualDesignCatalog
    {
        internal static TextGalleryConstructionDetails DescribeConstruction(TextStudioVisualDesignEntry entry)
        {
            const string presentation = "Create New makes one editable text object. The gallery's camera, framing and background belong to the preview.";
            List<TextGalleryConstructionSource> sources = new List<TextGalleryConstructionSource>();
            string scope;
            string construction;
            string next;
            Object source;
            switch (entry.Kind)
            {
                case TextStudioVisualDesignAssetKind.Appearance:
                    TextStudio2DStyleAsset appearance = LoadAsset<TextStudio2DStyleAsset>(entry);
                    source = appearance;
                    scope = "Apply assigns the reusable Appearance style to selected text. Create New also supplies the sample text, gallery font and its prepared font data.";
                    construction = DescribeAppearance(appearance);
                    next = "Inspect Appearance Style to edit its ordered layers. Use Make Inline on a text object when you want an independent local variation.";
                    sources.Add(new TextGalleryConstructionSource("Inspect Appearance Style", appearance));
                    AddAppearanceSources(appearance, sources);
                    break;
                case TextStudioVisualDesignAssetKind.Writing:
                    TextStudioWritingStyleAsset writing = LoadAsset<TextStudioWritingStyleAsset>(entry);
                    source = writing;
                    scope = "Apply sets the text's typewriter writing treatment. Create New also supplies the sample phrase and writing typography.";
                    construction = "The Writing Style supplies the drawing treatment; Text Studio's typewriter controls its reveal and hide lifecycle.";
                    if (entry.Id == "WritingCaptionLineWipe") construction += " This recipe reveals one line at a time.";
                    if (entry.Id == "WritingReverseErase") construction += " This recipe also enables erasing during Hide.";
                    if (writing != null && writing.PhraseAsset != null)
                        construction += " It includes a prepared phrase. Different text follows the style's configured fallback behavior.";
                    next = "Inspect Writing Style to change the treatment. Adjust Typewriter timing on the text object, then preview Reveal and Hide.";
                    sources.Add(new TextGalleryConstructionSource("Inspect Writing Style", writing));
                    AddWritingSources(writing, sources);
                    break;
                default:
                    TextStudioDesignPresetAsset design = LoadAsset<TextStudioDesignPresetAsset>(entry);
                    source = design;
                    scope = "Apply links the design's Appearance style and Behavior Profile to selected text. Create New also supplies the catalog sample and typography.";
                    construction = "The Design Preset links existing reusable assets. Its Behavior Profile controls the design's timing and motion.";
                    if (design != null) construction += "\n" + DescribeAppearance(design.AppearanceStyle);
                    next = "Inspect the design and its linked assets below. Edit a shared asset to update its users, or make the relevant settings inline on one text object for a local variation.";
                    sources.Add(new TextGalleryConstructionSource("Inspect Design Preset", design));
                    if (design != null)
                    {
                        if (design.AppearanceStyle != null) sources.Add(new TextGalleryConstructionSource("Inspect Appearance Style", design.AppearanceStyle));
                        if (design.BehaviorProfile != null) sources.Add(new TextGalleryConstructionSource("Inspect Behavior Profile", design.BehaviorProfile));
                        if (design.WritingStyle != null) sources.Add(new TextGalleryConstructionSource("Inspect Writing Style", design.WritingStyle));
                    }
                    break;
            }
            string unavailable = source != null ? string.Empty : "The preset asset is unavailable. Restore its package assets to inspect or create this design.";
            return new TextGalleryConstructionDetails(scope, construction, next, presentation, sources, unavailable);
        }

        internal static string DescribeAppearance(TextStudio2DStyleAsset style)
        {
            if (style == null) return "The Appearance style is unavailable.";
            CompiledTextStudio2DStyle program = TextStudio2DStyleCompiler.Compile(style);
            List<string> kinds = new List<string>();
            HashSet<TextStudio2DLayerKind> included = new HashSet<TextStudio2DLayerKind>();
            for (int index = 0; index < program.OperationCount; index++)
            {
                TextStudio2DLayerKind kind = program.GetOperation(index).AuthoredKind;
                if (included.Add(kind)) kinds.Add(ObjectNames.NicifyVariableName(kind.ToString()));
            }
            string description = kinds.Count == 0
                ? "This style currently has no active appearance treatments."
                : "Treatment types in this style: " + string.Join(", ", kinds) + ".";
            if (style.BaseStyle != null && style.InheritanceMode != TextStudio2DStyleInheritanceMode.Replace)
                description += " It inherits from " + style.BaseStyle.name + ".";
            if (program.RequiresContinuousRendering)
                description += " Animated surface treatments supply the visible motion.";
            if (!program.IsValid)
                description += " Inspect the style's Needs Attention section before using it.";
            return description;
        }

        static void AddAppearanceSources(TextStudio2DStyleAsset style, List<TextGalleryConstructionSource> sources)
        {
            if (style != null && style.BaseStyle != null && style.InheritanceMode != TextStudio2DStyleInheritanceMode.Replace)
                sources.Add(new TextGalleryConstructionSource("Inspect Base Style", style.BaseStyle));
        }

        static void AddWritingSources(TextStudioWritingStyleAsset style, List<TextGalleryConstructionSource> sources)
        {
            if (style == null) return;
            if (style.PhraseAsset != null) sources.Add(new TextGalleryConstructionSource("Inspect Prepared Phrase", style.PhraseAsset));
            if (style.FontAsset != null) sources.Add(new TextGalleryConstructionSource("Inspect Writing Font", style.FontAsset));
        }
    }
}
