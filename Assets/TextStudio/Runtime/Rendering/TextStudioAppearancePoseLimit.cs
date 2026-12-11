namespace TextStudio
{
    /// <summary>
    /// Why an Appearance cannot follow a pose written into the text's glyph quads. Every route draws its glyph rows from those
    /// quads, so only rows and outputs that do not belong to one glyph limit it.
    /// </summary>
    internal enum TextStudioAppearancePoseLimit : byte
    {
        None = 0,
        /// <summary>A <see cref="TextStudioWorldBatchGroup"/> draws the text's primitives in its shared shards.</summary>
        WorldBatch = 1,
        /// <summary>The exact lens magnifier composites the source text in isolation.</summary>
        ExactLens = 2,
        /// <summary>Lines, plates or borders span several glyphs, which a per-glyph pose would tear apart.</summary>
        ConnectedDecorations = 3,
        /// <summary>A skip-ink mask is measured in the source plane of a line that a whole-text field would bend away from it.</summary>
        SkipInkLine = 4
    }

    /// <summary>Finds the Appearance rows that span several glyphs.</summary>
    internal static class TextStudioAppearanceConnectedRows
    {
        internal static TextStudioAppearancePoseLimit Resolve(CompiledTextStudio2DStyle style, CompiledTextStudioAppearancePlan plan)
        {
            if (plan is { HasInvocations: true })
            {
                TextStudioAppearancePoseLimit limit = TextStudioAppearancePoseLimit.None;
                for (int index = 0; index < plan.Programs.Count; index++)
                {
                    TextStudioAppearancePoseLimit program = ResolveStyle(plan.Programs[index]);
                    if (program > limit) limit = program;
                }
                return limit;
            }
            return ResolveStyle(style);
        }

        static TextStudioAppearancePoseLimit ResolveStyle(CompiledTextStudio2DStyle style)
        {
            if (style == null) return TextStudioAppearancePoseLimit.None;
            TextStudioAppearancePoseLimit limit = TextStudioAppearancePoseLimit.None;
            for (int index = 0; index < style.OperationCount; index++)
            {
                ref readonly TextStudio2DCompiledOperation operation = ref style.OperationAt(index);
                if (operation.Kind != TextStudio2DLayerKind.Decoration || operation.SurfaceOwnerOperationIndex >= 0) continue;
                // A silhouette backing is built from the posed glyph planes and already follows them.
                if (operation.Decoration.Shape == TextStudio2DDecorationShape.GlyphSilhouette &&
                    TextStudio2DStyleDecorations.IsBackground(operation.Decoration.Kind)) continue;
                if (!TextStudio2DStyleDecorations.IsBackground(operation.Decoration.Kind) &&
                    operation.Decoration.Line.SkipInk != TextStudio2DSkipInk.Off)
                    return TextStudioAppearancePoseLimit.SkipInkLine;
                limit = TextStudioAppearancePoseLimit.ConnectedDecorations;
            }
            return limit;
        }
    }
}
