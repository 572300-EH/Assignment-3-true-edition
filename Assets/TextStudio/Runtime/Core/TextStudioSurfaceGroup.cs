using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace TextStudio
{
    /// <summary>Explicit additional lettering sources for glyph-derived surfaces on this text. The owning style renders the surface once.</summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(TextStudioText)), DefaultExecutionOrder(10000)]
    [AddComponentMenu("Text Studio/Appearance/Surface Group")]
    public sealed class TextStudioSurfaceGroup : MonoBehaviour
    {
        [SerializeField, Tooltip("Additional TextMeshPro objects whose letter and inline-image outlines join this text's Glyph Silhouette. Use parallel 2D planes and prepare the source fonts and images.")]
        TextStudioText[] _sources = Array.Empty<TextStudioText>();
        TextStudioText _owner;
        ulong _fingerprint;
        bool _hasFingerprint;
        readonly List<TextStudioText> _subscribed = new List<TextStudioText>();
        Dictionary<ulong, TextStudioColorSource> _nativeImages, _previousImages;
        bool _subscriptionsDirty;

        public int SourceCount => _sources?.Length ?? 0;
        /// <summary>Returns the source text component at the specified group index.</summary>
        public TextStudioText GetSource(int index) => _sources[index];

        /// <summary>Copies the source array, invalidates the group's fingerprint, and refreshes subscriptions when enabled.</summary>
        public void SetSources(params TextStudioText[] sources)
        {
            _sources = sources == null ? Array.Empty<TextStudioText>() : (TextStudioText[])sources.Clone();
            _hasFingerprint = false;
            if (isActiveAndEnabled) Subscribe();
        }

        void OnEnable() { _owner = GetComponent<TextStudioText>(); _hasFingerprint = false; Subscribe(); }
        void OnValidate() { _hasFingerprint = false; _subscriptionsDirty = true; }
        void OnDisable()
        {
            Unsubscribe(); _hasFingerprint = false;
            // Teardown and assembly reload must never recreate the owner's native buffers.
            if (_owner != null) _owner.ScheduleMeshRefresh();
        }

        void Subscribe()
        {
            Unsubscribe(); _subscriptionsDirty = false;
            for (int i = 0; i < SourceCount; i++)
                if (IsUniqueSource(i))
                {
                    _subscribed.Add(_sources[i]);
                    _sources[i].PresentationUpdated += RefreshGeometry;
                    _sources[i].RetainHiddenGlyphGeometry(true);
                }
        }

        void Unsubscribe()
        {
            foreach (TextStudioText source in _subscribed)
            {
                if (source == null) continue;
                source.PresentationUpdated -= RefreshGeometry;
                source.RetainHiddenGlyphGeometry(false);
            }
            _subscribed.Clear();
            _nativeImages?.Clear(); _previousImages?.Clear();
        }

        void LateUpdate() => RefreshGeometry();

        void RefreshGeometry()
        {
            if (_subscriptionsDirty) Subscribe();
            if (_owner == null || !_owner.isActiveAndEnabled) return;
            if (_nativeImages != null)
            {
                Dictionary<ulong, TextStudioColorSource> next = _previousImages ?? new Dictionary<ulong, TextStudioColorSource>();
                _previousImages = _nativeImages; _nativeImages = next;
            }
            TextStudioDeterministicHash64 hash = default;
            AddFingerprint(ref hash, includeOwner: true);
            _previousImages?.Clear();
            if (_hasFingerprint && _fingerprint == hash.Value) return;
            _fingerprint = hash.Value; _hasFingerprint = true;
            // Source completion also runs after editor-ticker updates, which do not follow MonoBehaviour LateUpdate order.
            _owner.ForceMeshRefresh(0);
        }

        internal void AddFingerprint(ref TextStudioDeterministicHash64 hash, bool includeOwner = false)
        {
            hash.Add(SourceCount);
            if (includeOwner) HashSource(ref hash, _owner);
            for (int i = 0; i < SourceCount; i++)
                if (IsUniqueSource(i)) HashSource(ref hash, _sources[i]);
        }

        bool IsUniqueSource(int index)
        {
            TextStudioText source = _sources[index];
            if (source == null || source == _owner) return false;
            for (int previous = 0; previous < index; previous++) if (_sources[previous] == source) return false;
            return true;
        }

        void HashSource(ref TextStudioDeterministicHash64 hash, TextStudioText source)
        {
            if (source == null) { hash.Add(false); return; }
            hash.Add(source.isActiveAndEnabled);
            if (!source.isActiveAndEnabled) return;
            Matrix4x4 matrix = transform.worldToLocalMatrix * source.transform.localToWorldMatrix;
            for (int i = 0; i < 16; i++) hash.Add(matrix[i]);
            MeshRenderer renderer = source.GetComponent<MeshRenderer>();
            hash.Add(renderer != null ? renderer.sortingLayerID : 0);
            hash.Add(renderer != null ? renderer.sortingOrder : 0);
            TMP_Text text = source.GetComponent<TMP_Text>();
            TMP_TextInfo info = text != null ? text.textInfo : null;
            hash.Add(info?.characterCount ?? 0);
            bool ready = info?.characterInfo != null && info.characterCount >= 0 && info.characterCount <= info.characterInfo.Length;
            hash.Add(ready);
            if (!ready) { _hasFingerprint = false; return; }
            TextStudioVisualSnapshot snapshot = source.CurrentVisualSnapshot;
            int cursor = 0;
            for (int i = 0; i < info.characterCount; i++)
            {
                ref readonly TMP_CharacterInfo character = ref info.characterInfo[i];
                hash.Add(character.isVisible); hash.Add(character.textElement?.glyphIndex ?? 0);
                if (!character.isVisible) continue;
                bool readyPlane = TrySourcePlane(source, text, i, in snapshot, ref cursor, out TextStudioColorSource image, out TextStudio2DTMPGlyphPlane plane);
                if (image != null && image.Texture != null)
                {
                    hash.Add(image.Identity); hash.Add(image.Texture.updateCount);
                    TextStudioPreparedColorField prepared = source.FindAppearanceImage(image, true) ?? _owner.FindAppearanceImage(image, true);
                    hash.Add(prepared?.Contours?.Fingerprint ?? TextStudioColorFieldCache.PublishedContourFingerprint(image));
                }
                else
                {
                    TextStudioFontAppearanceData font = source.FindAppearanceFont(character.fontAsset) ?? _owner.FindAppearanceFont(character.fontAsset);
                    hash.Add(font?.SourceHash); hash.Add(font?.Revision ?? 0);
                }
                if (readyPlane)
                {
                    TextStudioGlyphSilhouette.HashPlane(ref hash, in plane);
                    hash.Add(plane.MaximumAlpha);
                }
            }
        }

        internal float MaximumSourceAlpha()
        {
            float alpha = 0;
            for (int index = 0; index < SourceCount; index++)
            {
                if (!IsUniqueSource(index) || !_sources[index].isActiveAndEnabled) continue;
                TMP_Text text = _sources[index].GetComponent<TMP_Text>();
                int count = text != null ? text.textInfo.characterCount : 0;
                TextStudioVisualSnapshot snapshot = _sources[index].CurrentVisualSnapshot;
                int cursor = 0;
                for (int glyph = 0; glyph < count; glyph++)
                    if (text.textInfo.characterInfo != null && glyph < text.textInfo.characterInfo.Length && text.textInfo.characterInfo[glyph].isVisible &&
                        TrySourcePlane(_sources[index], text, glyph, in snapshot, ref cursor, out _, out TextStudio2DTMPGlyphPlane plane))
                        alpha = Mathf.Max(alpha, plane.MaximumAlpha);
            }
            return alpha;
        }

        // A shared backing must precede its lettering regardless of camera distance or changing text bounds.
        // Change only the generated output; authored renderer sorting remains untouched.
        internal static void ResolveWorldSorting(TMP_Text text, MeshRenderer authored, out int layer, out int order)
        {
            layer = authored.sortingLayerID;
            order = authored.sortingOrder;
            if (!text.TryGetComponent(out TextStudioSurfaceGroup group) || !group.isActiveAndEnabled) return;
            for (int index = 0; index < group.SourceCount; index++)
            {
                if (!group.IsUniqueSource(index) || !group._sources[index].isActiveAndEnabled) continue;
                if (!group._sources[index].TryGetComponent(out MeshRenderer source)) continue;
                int sourceLayer = SortingLayer.GetLayerValueFromID(source.sortingLayerID);
                int currentLayer = SortingLayer.GetLayerValueFromID(layer);
                if (sourceLayer < currentLayer)
                {
                    layer = source.sortingLayerID;
                    order = Mathf.Max(short.MinValue, source.sortingOrder - 1);
                }
                else if (sourceLayer == currentLayer)
                    order = Mathf.Min(order, Mathf.Max(short.MinValue, source.sortingOrder - 1));
            }
        }

        internal IEnumerable<TextStudioColorSource> VisibleImages(TextStudioText source)
        {
            TMP_Text text = source.GetComponent<TMP_Text>();
            TMP_TextInfo info = text != null ? text.textInfo : null;
            if (info?.characterInfo == null || info.characterCount > info.characterInfo.Length) yield break;
            TextStudioVisualSnapshot snapshot = source.CurrentVisualSnapshot;
            int cursor = 0;
            for (int i = 0; i < info.characterCount; i++)
                if (info.characterInfo[i].isVisible && info.characterInfo[i].elementType == TMP_TextElementType.Sprite &&
                    TrySourcePlane(source, text, i, in snapshot, ref cursor, out TextStudioColorSource image, out _)) yield return image;
        }

        bool TrySourcePlane(TextStudioText source, TMP_Text text, int character, in TextStudioVisualSnapshot snapshot, ref int cursor,
            out TextStudioColorSource image, out TextStudio2DTMPGlyphPlane plane)
        {
            image = null;
            if (text.textInfo.characterInfo[character].elementType == TMP_TextElementType.Character)
                return TextStudio2DTMPGlyphPlane.TryCreate(text, character, out plane);
            while (cursor < snapshot.RenderGlyphCount && snapshot.RenderGlyphAt(cursor).VisualIndex < character) cursor++;
            if (cursor < snapshot.RenderGlyphCount && snapshot.RenderGlyphAt(cursor).VisualIndex == character)
                image = snapshot.GetColorSource(in snapshot.RenderGlyphAt(cursor));
            if (image == null)
            {
                _nativeImages ??= new Dictionary<ulong, TextStudioColorSource>();
                image = source.ReadGroupImage(text.textInfo, in text.textInfo.characterInfo[character], _nativeImages, _previousImages);
            }
            return TextStudio2DTMPGlyphPlane.TryCreateImage(text, character, image, out plane);
        }

        internal void AddInputs(TextStudio2DStyleDecorations decorations, List<TextStudioGlyphSilhouette.Input> inputs,
            bool followTypewriter, ref TextStudioDeterministicHash64 hash)
        {
            if (SourceCount > 16) throw new InvalidOperationException("A surface group supports at most 16 additional text sources.");
            for (int sourceIndex = 0; sourceIndex < SourceCount; sourceIndex++)
            {
                if (!IsUniqueSource(sourceIndex)) continue;
                TextStudioText source = _sources[sourceIndex];
                if (!source.isActiveAndEnabled) continue;
                TMP_Text text = source.GetComponent<TMP_Text>();
                if (text == null) throw new NotSupportedException("Grouped glyph surfaces currently require TextMeshPro sources.");
                if (Mathf.Abs(Vector3.Dot(transform.forward, source.transform.forward)) < .9999f)
                    throw new NotSupportedException("Grouped glyph surfaces require parallel text planes.");
                Matrix4x4 matrix = transform.worldToLocalMatrix * source.transform.localToWorldMatrix;
                TMP_TextInfo info = text.textInfo;
                if (info?.characterInfo == null || info.characterCount < 0 || info.characterCount > info.characterInfo.Length)
                    throw new InvalidOperationException("A grouped text source is rebuilding its character layout.");
                TextStudioVisualSnapshot snapshot = source.CurrentVisualSnapshot;
                int cursor = 0;
                for (int index = 0; index < info.characterCount; index++)
                {
                    ref readonly TMP_CharacterInfo character = ref info.characterInfo[index];
                    if (!character.isVisible) continue;
                    if (!TrySourcePlane(source, text, index, in snapshot, ref cursor, out TextStudioColorSource image, out TextStudio2DTMPGlyphPlane plane))
                        throw new InvalidOperationException("A grouped text source has not produced a usable glyph plane yet.");
                    if (followTypewriter && !plane.HasVisibleSource) continue;
                    if (image != null)
                        decorations.TryAddImageInput(image, source.FindAppearanceImage(image, true) ?? _owner.FindAppearanceImage(image, true) ??
                            source.FindAppearanceImage(image) ?? _owner.FindAppearanceImage(image), in plane, in matrix, ref hash);
                    else
                    {
                        TextStudioFontAppearanceData font = source.FindAppearanceFont(character.fontAsset) ?? _owner.FindAppearanceFont(character.fontAsset);
                        if (font == null) throw new NotSupportedException("Every grouped font needs prepared glyph contours.");
                        inputs.Add(new TextStudioGlyphSilhouette.Input(font, character.textElement.glyphIndex, in plane, .0005f, in matrix));
                    }
                }
            }
        }
    }
}
