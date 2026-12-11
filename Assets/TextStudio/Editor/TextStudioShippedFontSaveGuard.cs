using System;
using System.Collections.Generic;
using ImpossibleRobert.Common.Editor.Packages;
using UnityEditor;

namespace TextStudio.Editor
{
    /// <summary>
    /// Keeps the dynamic TextMesh Pro fonts Text Studio ships unchanged on disk. Laying out text adds glyphs to them in
    /// memory, and saving that would rewrite package files and show them as modified in version control, so a save that
    /// would add glyphs is skipped and the glyphs stay in memory, where text keeps using them. Their saved glyphs are
    /// prepared gallery inputs that builds keep; tools that curate them save with
    /// <see cref="ShippedFontGlyphs.SaveWithAddedGlyphs"/>.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal sealed class TextStudioShippedFontSaveGuard : AssetModificationProcessor
    {
        // The shipped dynamic font assets, by GUID so the package can live anywhere.
        internal static readonly HashSet<string> ShippedFontGuids = new HashSet<string>(StringComparer.Ordinal)
        {
            "0decf751316365340b942bb4acd3f81f", // Audiowide-Regular Gallery SDF
            "f9de952024ca42146926e21a43508e0d", // BebasNeue-Regular Gallery SDF
            "73980046ac2880a46bc06326bcda35f2", // Bungee-Regular Gallery SDF
            "474065c53b010de429a3c1a77b71bd04", // CinzelDecorative-Bold Gallery SDF
            "e7a45e08f5e4f4e04ae3d5b3cc201346", // Kalam Writing SDF
        };

        static string[] OnWillSaveAssets(string[] paths) => ShippedFontGlyphs.KeepAddedGlyphsInMemory(paths, ShippedFontGuids);
    }
}
