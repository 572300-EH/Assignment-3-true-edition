using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace TextStudio
{
    internal sealed partial class TextStudio2DStyleDecorations
    {
        readonly List<TextStudioGlyphSilhouette.Input> _glyphSurfaceInputs = new List<TextStudioGlyphSilhouette.Input>();
        readonly List<Vector2[]> _glyphSurfaceContours = new List<Vector2[]>();
        ImageOutlines _imageOutlines;
        float _minimumImageDensity;
        internal bool NeedsImageOutlineRefresh => _imageOutlines?.NeedsRefresh == true;
        internal bool WatchesImageOutlines => _imageOutlines?.Count > 0;
        internal void ReleaseImageOutlines() => _imageOutlines?.End(releaseAll: true);

        void EmitGlyphSurfaces(GeometryBuffer target, in TextStudioFrame frame, in TextStudioVisualSnapshot snapshot,
            TMP_Text text, in TextStudio2DCompiledOperation operation, int operationIndex, int styleSlot,
            TextStudioPreparedFieldDemand demand, TextStudioTMPFrameApplier applier)
        {
            try
            {
                TextStudio2DResolvedSelection selection = _binding.GetSelection(in frame, operation.SelectorIndex);
                TextStudio2DDecorationSpec decoration = operation.Decoration;
                _minimumImageDensity = frame.AppearanceStyle.SourceFieldRequest.MinimumPixelsPerEm;
                TextStudioText hub = text.GetComponent<TextStudioText>();
                TextStudioSurfaceGroup group = text.GetComponent<TextStudioSurfaceGroup>();
                if (group != null && !group.isActiveAndEnabled) group = null;
                for (int match = 0; match < selection.MatchCount; match++)
                {
                    _incompleteGlyphSurface = false;
                    _glyphSurfaceInputs.Clear(); _surfaceMembers.Clear();
                    TextStudioDeterministicHash64 hash = default;
                    hash.Add(decoration.GlyphPadding); hash.Add(decoration.GlyphBridgeRadius); hash.Add(decoration.GlyphFillHoles);
                    bool follow = decoration.BackplateVisibility == TextStudio2DBackplateVisibility.FollowTypewriter;
                    hash.Add(follow);
                    float opacity = follow ? group != null ? group.MaximumSourceAlpha() : 0 : 1;
                    float em = 0;
                    IReadOnlyList<int> renderGlyphs = ScopedRenderGlyphs(in frame);
                    int renderCount = renderGlyphs?.Count ?? snapshot.RenderGlyphCount;
                    for (int row = 0; row < renderCount; row++)
                    {
                        int index = renderGlyphs != null ? renderGlyphs[row] : row;
                        ref readonly TextStudioVisualGlyph glyph = ref snapshot.RenderGlyphAt(index);
                        if (!IsSelected(glyph.TextUnitIndex) || selection.GetOwner(glyph.TextUnitIndex) != match || !glyph.IsVisible) continue;
                        TextStudioColorSource image = snapshot.GetColorSource(in glyph);
                        bool isImage = glyph.SourceKind != TextStudioVisualSourceKind.FontGlyph;
                        TextStudio2DTMPGlyphPlane plane;
                        if (!(isImage ? TextStudio2DTMPGlyphPlane.TryCreateImage(text, glyph.VisualIndex, image, out plane) :
                            TextStudio2DTMPGlyphPlane.TryCreate(text, in glyph, out plane, applier, demand)))
                            throw new InvalidOperationException("The selected glyph has not produced a usable silhouette plane.");
                        _surfaceMembers.Add(glyph.TextUnitIndex);
                        em = Mathf.Max(em, glyph.LocalEmSize > 0 ? glyph.LocalEmSize : frame.GetEffectUnitScale(glyph.TextUnitIndex));
                        if (follow && !plane.HasVisibleSource) continue;
                        opacity = Mathf.Max(opacity, plane.MaximumAlpha);
                        if (isImage)
                        {
                            if (!TryAddImageInput(image, hub.FindAppearanceImage(image, true) ?? hub.FindAppearanceImage(image), in plane, Matrix4x4.identity, ref hash))
                                continue;
                        }
                        else
                        {
                            TMP_FontAsset nativeFont = text.textInfo.characterInfo[glyph.VisualIndex].fontAsset;
                            TextStudioFontAppearanceData font = snapshot.TryGetFontSource(glyph.FontIdentity, out TextStudioVisualFontSource source)
                                ? source.AppearanceData : hub.FindAppearanceFont(nativeFont);
                            if (font == null)
                                throw new NotSupportedException("Glyph Silhouette requires prepared contours for '" + (nativeFont != null ? nativeFont.name : "unknown font") + "'.");
                            float tolerance = ResolveInkTolerance(demand, glyph.FontIdentity);
                            _glyphSurfaceInputs.Add(new TextStudioGlyphSilhouette.Input(font, glyph.GlyphIndex, in plane, tolerance, Matrix4x4.identity));
                            hash.Add(font.Revision); hash.Add(font.SourceHash); hash.Add(glyph.GlyphIndex); hash.Add(tolerance);
                        }
                        TextStudioGlyphSilhouette.HashPlane(ref hash, in plane);
                    }
                    if (_surfaceMembers.Count == 0 || opacity <= 0) continue;
                    hash.Add(em); hash.Add(group != null);
                    if (group != null)
                    {
                        group.AddFingerprint(ref hash);
                        group.AddInputs(this, _glyphSurfaceInputs, follow, ref hash);
                    }
                    if (_incompleteGlyphSurface || _glyphSurfaceInputs.Count == 0) continue;
                    if (_activeSurfaces >= 128) throw new InvalidOperationException("This text exceeds the 128 connected-surface budget.");
                    while (_surfaces.Count <= _activeSurfaces) _surfaces.Add(new ConnectedSurface());
                    ConnectedSurface surface = _surfaces[_activeSurfaces++];
                    if (surface.Geometry == null || surface.InputFingerprint != hash.Value)
                    {
                        _glyphSurfaceContours.Clear();
                        foreach (TextStudioGlyphSilhouette.Input input in _glyphSurfaceInputs) input.AppendTo(_glyphSurfaceContours);
                        surface.Geometry = TextStudioGlyphSilhouette.Build(_glyphSurfaceContours, decoration.GlyphPadding * em,
                            decoration.GlyphBridgeRadius * em, decoration.GlyphFillHoles, Mathf.Max(.00001f, em * .001f));
                        surface.InputFingerprint = hash.Value;
                    }
                    Vector4 mask = _binding.SurfaceAdjustmentMask(in frame, operationIndex, _surfaceMembers);
                    if (!TextStudio2DSurfaceTable.Shared.TryUpdate(ref surface.Handle, surface.Geometry, mask))
                        throw new InvalidOperationException("The glyph-surface geometry pool is full. Reduce outline detail or active surfaces.");
                    // The union is already in the owner's final text plane. Applying placement again would bend it twice.
                    EmitSurfaceQuad(target, surface, text, in frame, in snapshot, in operation, operationIndex, styleSlot, em, alreadyPlaced: true, surfaceOpacity: opacity);
                }
                TextStudio2DSurfaceTable.Shared.FlushAndBind();
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException || exception is NotSupportedException)
            {
                CompatibilityWarning = "The glyph-derived backing could not be prepared: " + exception.Message;
            }
        }

        bool _incompleteGlyphSurface;

        internal bool TryAddImageInput(TextStudioColorSource source, TextStudioPreparedColorField prepared,
            in TextStudio2DTMPGlyphPlane plane, in Matrix4x4 transform, ref TextStudioDeterministicHash64 hash)
        {
            float density = Mathf.NextPowerOfTwo(Mathf.CeilToInt(Mathf.Clamp(Mathf.Max(_minimumImageDensity,
                TextStudio2DHeroCompositor.ResolveColorDensity(source)), 16, 1024)));
            TextStudioColorContours ink = prepared?.Contours;
            if (ink == null || prepared.RequestedPixelsPerEm < density && SystemInfo.supportsAsyncGPUReadback)
            {
                _imageOutlines ??= new ImageOutlines();
                ink = _imageOutlines.Get(source, prepared, density, out string error) ?? ink;
                if (ink == null)
                {
                    _incompleteGlyphSurface = true;
                    CompatibilityWarning = string.IsNullOrEmpty(error) ? "Preparing the inline image outline for Glyph Silhouette." : error;
                    return false;
                }
            }
            if (ink.Count > 0) _glyphSurfaceInputs.Add(new TextStudioGlyphSilhouette.Input(source, ink, in plane, in transform));
            hash.Add(source.Identity); hash.Add(source.Texture.updateCount); hash.Add(ink.Fingerprint);
            return true;
        }

        sealed class ImageOutlines
        {
            sealed class Watched
            {
                internal TextStudioColorFieldCache.Entry Entry;
                internal TextStudioColorContours Published;
                internal string Diagnostic;
                internal bool Used;
            }
            readonly Dictionary<(ulong, uint), Watched> _leases = new Dictionary<(ulong, uint), Watched>();
            readonly List<(ulong, uint)> _unused = new List<(ulong, uint)>();
            internal int Count => _leases.Count;
            internal long ManagedPayloadBytes => TextStudioAppearanceManagedMemory.ListBytes(_unused) +
                (long)_leases.EnsureCapacity(0) * (sizeof(ulong) + sizeof(uint) + 2 * sizeof(int) + IntPtr.Size) +
                (long)_leases.Count * (3 * IntPtr.Size + sizeof(bool));
            internal bool NeedsRefresh
            {
                get
                {
                    foreach (Watched tracked in _leases.Values)
                    {
                        TextStudioColorFieldCache.Entry entry = tracked.Entry;
                        if (!entry.IsCurrent || entry.Contours != tracked.Published || Diagnostic(entry) != tracked.Diagnostic ||
                            !entry.Running && entry.NeedsGeneration && entry.Owner.RunningJobs < 2) return true;
                    }
                    return false;
                }
            }
            static string Diagnostic(TextStudioColorFieldCache.Entry entry) => entry.ContourError.Length > 0 ? entry.ContourError : entry.Error;
            internal TextStudioColorContours Get(TextStudioColorSource source, TextStudioPreparedColorField prepared, float density, out string error)
            {
                var key = (source.Identity, source.Texture.updateCount);
                if (!_leases.TryGetValue(key, out Watched tracked))
                {
                    TextStudioColorFieldCache.Entry entry = TextStudioColorFieldCache.Shared.Acquire(source, density, 0, out error, prepared, wantContours: true);
                    if (entry == null) return null;
                    tracked = new Watched { Entry = entry };
                    _leases.Add(key, tracked);
                }
                tracked.Used = true;
                tracked.Entry.Owner.Request(tracked.Entry, density, 0);
                tracked.Entry.Owner.TryGet(tracked.Entry);
                tracked.Diagnostic = error = Diagnostic(tracked.Entry);
                tracked.Published = tracked.Entry.Contours;
                return tracked.Published;
            }

            internal void End(bool releaseAll = false)
            {
                _unused.Clear();
                foreach (KeyValuePair<(ulong, uint), Watched> item in _leases)
                {
                    if (!item.Value.Used || releaseAll) _unused.Add(item.Key);
                    item.Value.Used = false;
                }
                foreach ((ulong, uint) key in _unused)
                {
                    Watched tracked = _leases[key];
                    tracked.Entry.Owner.Release(ref tracked.Entry);
                    _leases.Remove(key);
                }
            }
        }
    }
}
