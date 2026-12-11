using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    /// <summary>Owns mutable TMP font state while retaining source typography and read-only prepared fields.</summary>
    internal sealed class TextStudioStylePreviewFonts : IDisposable
    {
        readonly Dictionary<TMP_FontAsset, TMP_FontAsset> _fonts = new Dictionary<TMP_FontAsset, TMP_FontAsset>();
        readonly HashSet<Texture2D> _sourceTextures = new HashSet<Texture2D>();
        readonly HashSet<Material> _sourceMaterials = new HashSet<Material>();
        readonly List<TextStudioFontAppearanceData> _prepared = new List<TextStudioFontAppearanceData>();
        readonly List<TextStudioFontAppearanceData> _preparedSources = new List<TextStudioFontAppearanceData>();
        readonly Dictionary<Object, int> _sourceVersions = new Dictionary<Object, int>();
        readonly Dictionary<string, Hash128> _assetVersions = new Dictionary<string, Hash128>();
        readonly TMP_FontAsset _source;
        internal TMP_FontAsset Font { get; private set; }

        internal TextStudioStylePreviewFonts(TMP_FontAsset source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            _source = source;
            try
            {
                TrackSource(TMP_Settings.instance);
                Font = Copy(source);
                // Preserve TMP's local, project fallback, then default-font search order without writing those assets.
                if (TMP_Settings.fallbackFontAssets != null)
                    foreach (TMP_FontAsset fallback in TMP_Settings.fallbackFontAssets)
                        AppendFallback(fallback);
                AppendFallback(TMP_Settings.defaultFontAsset);
            }
            catch { Dispose(); throw; }
        }

        void AppendFallback(TMP_FontAsset source)
        {
            TMP_FontAsset fallback = Copy(source);
            if (fallback != null && fallback != Font && !Font.fallbackFontAssetTable.Contains(fallback))
                Font.fallbackFontAssetTable.Add(fallback);
        }

        TMP_FontAsset Copy(TMP_FontAsset source)
        {
            if (source == null) return null;
            if (_fonts.TryGetValue(source, out TMP_FontAsset existing)) return existing;
            TrackSource(source);
            TrackSource(source.sourceFontFile);
            TMP_FontAsset copy = Object.Instantiate(source);
            copy.hideFlags = HideFlags.HideAndDontSave;
            _fonts.Add(source, copy);
            // TMP destroys its atlas and material when a font is destroyed, including after partial acquisition.
            copy.atlasTextures = Array.Empty<Texture2D>();
            copy.material = null;
            Texture2D[] sourceAtlases = source.atlasTextures;
            if (sourceAtlases != null)
            {
                Texture2D[] atlases = new Texture2D[sourceAtlases.Length];
                copy.atlasTextures = atlases;
                for (int index = 0; index < atlases.Length; index++)
                {
                    Texture2D atlas = sourceAtlases[index];
                    if (atlas == null) continue;
                    TrackSource(atlas);
                    _sourceTextures.Add(atlas);
                    if (source.atlasPopulationMode == AtlasPopulationMode.Static)
                        atlases[index] = atlas;
                    else
                    {
                        atlases[index] = Object.Instantiate(atlas);
                        atlases[index].hideFlags = HideFlags.HideAndDontSave;
                    }
                }
            }
            if (source.material != null)
            {
                TrackSource(source.material);
                _sourceMaterials.Add(source.material);
                copy.material = new Material(source.material) { hideFlags = HideFlags.HideAndDontSave };
                if (copy.atlasTextures.Length > 0) copy.material.mainTexture = copy.atlasTextures[0];
            }
            List<TMP_FontAsset> fallbacks = new List<TMP_FontAsset>();
            copy.fallbackFontAssetTable = fallbacks;
            if (source.fallbackFontAssetTable != null)
                foreach (TMP_FontAsset fallback in source.fallbackFontAssetTable)
                    fallbacks.Add(Copy(fallback));
            TMP_FontWeightPair[] weights = copy.fontWeightTable;
            for (int index = 0; weights != null && index < weights.Length; index++)
            {
                TMP_FontWeightPair weight = weights[index];
                weight.regularTypeface = Copy(weight.regularTypeface);
                weight.italicTypeface = Copy(weight.italicTypeface);
                weights[index] = weight;
            }
            copy.ReadFontAssetDefinition();
            return copy;
        }

        internal void BindPreparedFonts(TextStudioText hub)
        {
            int count = hub.AppearanceFontCount;
            for (int index = 0; index < count; index++)
            {
                TextStudioFontAppearanceData source = hub.GetAppearanceFont(index);
                if (source == null || source.Font is not TMP_FontAsset sourceFont) continue;
                CopyPreparedFont(source, sourceFont);
            }
            ApplyPreparedFonts(hub);
        }

        void CopyPreparedFont(TextStudioFontAppearanceData source, TMP_FontAsset sourceFont)
        {
            TrackSource(source);
            _preparedSources.Add(source);
            TextStudioPreparedFieldTier[] tiers = new TextStudioPreparedFieldTier[source.TierCount];
            for (int tier = 0; tier < tiers.Length; tier++)
            {
                tiers[tier] = source.GetTier(tier);
                for (int page = 0; page < tiers[tier].PageCount; page++) TrackSource(tiers[tier].GetPage(page));
            }
            TextStudioFontAppearanceData binding = ScriptableObject.CreateInstance<TextStudioFontAppearanceData>();
            binding.hideFlags = HideFlags.HideAndDontSave;
            _prepared.Add(binding);
            binding.Configure(Copy(sourceFont), source.CopySourceBytes(), source.FaceIndex, source.SourceHash, tiers, source.SourceName);
        }

        void TrackSource(Object source)
        {
            if (source == null || _sourceVersions.ContainsKey(source)) return;
            _sourceVersions.Add(source, EditorUtility.GetDirtyCount(source));
            string path = AssetDatabase.GetAssetPath(source);
            if (!string.IsNullOrEmpty(path) && !_assetVersions.ContainsKey(path))
                _assetVersions.Add(path, AssetDatabase.GetAssetDependencyHash(path));
        }

        internal bool SourcesChanged(bool checkImportedAssets)
        {
            foreach (KeyValuePair<Object, int> entry in _sourceVersions)
                if (entry.Key == null || EditorUtility.GetDirtyCount(entry.Key) != entry.Value) return true;
            if (checkImportedAssets)
                foreach (KeyValuePair<string, Hash128> entry in _assetVersions)
                    if (AssetDatabase.GetAssetDependencyHash(entry.Key) != entry.Value) return true;
            return false;
        }

        internal Func<bool> CaptureSourceValidity(IEnumerable<Object> additionalSources)
        {
            Dictionary<Object, int> sources = new Dictionary<Object, int>(_sourceVersions);
            Dictionary<string, Hash128> assets = new Dictionary<string, Hash128>(_assetVersions);
            foreach (Object source in additionalSources)
            {
                if (source == null || sources.ContainsKey(source)) continue;
                sources.Add(source, EditorUtility.GetDirtyCount(source));
                string path = AssetDatabase.GetAssetPath(source);
                if (!string.IsNullOrEmpty(path) && !assets.ContainsKey(path))
                    assets.Add(path, AssetDatabase.GetAssetDependencyHash(path));
            }
            // These snapshots borrow source assets only and remain valid after the private preview font graph is released.
            return () =>
            {
                foreach (KeyValuePair<Object, int> entry in sources)
                    if (entry.Key == null || EditorUtility.GetDirtyCount(entry.Key) != entry.Value) return false;
                foreach (KeyValuePair<string, Hash128> entry in assets)
                    if (AssetDatabase.GetAssetDependencyHash(entry.Key) != entry.Value) return false;
                return true;
            };
        }

        internal TextStudioStylePreviewFonts CreateUpdatedCopy()
        {
            TextStudioStylePreviewFonts replacement = new TextStudioStylePreviewFonts(_source);
            try
            {
                foreach (TextStudioFontAppearanceData source in _preparedSources)
                    if (source != null && source.Font is TMP_FontAsset sourceFont)
                        replacement.CopyPreparedFont(source, sourceFont);
                return replacement;
            }
            catch { replacement.Dispose(); throw; }
        }

        internal void ApplyTo(TextMeshPro text, TextStudioText hub)
        {
            text.font = Font;
            ApplyPreparedFonts(hub);
        }

        void ApplyPreparedFonts(TextStudioText hub)
        {
            // This owned preview hub must not retain stale bindings to previously disposed font copies.
            using SerializedObject serialized = new SerializedObject(hub);
            SerializedProperty bindings = serialized.FindProperty("_appearanceFonts");
            bindings.arraySize = _prepared.Count;
            for (int index = 0; index < _prepared.Count; index++)
                bindings.GetArrayElementAtIndex(index).objectReferenceValue = _prepared[index];
            serialized.ApplyModifiedPropertiesWithoutUndo();
            foreach (TextStudioFontAppearanceData binding in _prepared) hub.SetAppearanceFont(binding);
        }

        public void Dispose()
        {
            HashSet<Texture2D> textures = new HashSet<Texture2D>();
            HashSet<Material> materials = new HashSet<Material>();
            foreach (TMP_FontAsset font in _fonts.Values)
            {
                if (font == null) continue;
                if (font.atlasTextures != null)
                    foreach (Texture2D atlas in font.atlasTextures)
                        if (atlas != null && !_sourceTextures.Contains(atlas)) textures.Add(atlas);
                if (font.material != null && !_sourceMaterials.Contains(font.material)) materials.Add(font.material);
                font.atlasTextures = Array.Empty<Texture2D>();
                font.material = null;
                Object.DestroyImmediate(font);
            }
            foreach (Texture2D texture in textures) if (texture != null) Object.DestroyImmediate(texture);
            foreach (Material material in materials) if (material != null) Object.DestroyImmediate(material);
            foreach (TextStudioFontAppearanceData binding in _prepared)
            {
                TextStudioPreparationSourceValidation.Forget(binding);
                if (binding != null) Object.DestroyImmediate(binding);
            }
            _fonts.Clear();
            _prepared.Clear();
            _preparedSources.Clear();
            _sourceVersions.Clear();
            _assetVersions.Clear();
            _sourceTextures.Clear();
            _sourceMaterials.Clear();
            Font = null;
        }
    }
}
