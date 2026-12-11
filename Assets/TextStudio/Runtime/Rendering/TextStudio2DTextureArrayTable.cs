using System;
using System.Collections.Generic;
using ImpossibleRobert.Common;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TextStudio
{
    internal enum TextStudio2DTextureArrayStatus : byte
    {
        Ready = 0,
        InvalidTexture = 1,
        UnsupportedPlatform = 2,
        CapacityExhausted = 3,
        ResourceConflict = 4,
        UploadFailed = 5,
        MemoryBudgetExceeded = 7
    }

    internal readonly struct TextStudio2DTextureArrayHandle :
        IEquatable<TextStudio2DTextureArrayHandle>
    {
        internal readonly int Entry;
        internal readonly uint Generation;
        internal readonly bool Normal;

        internal TextStudio2DTextureArrayHandle(int entry, uint generation, bool normal = false)
        {
            Entry = entry;
            Generation = generation;
            Normal = normal;
        }

        internal bool IsValid => Entry >= 0 && Generation != 0u;
        internal int Slice => Entry;

        public bool Equals(TextStudio2DTextureArrayHandle other)
        {
            return Entry == other.Entry && Generation == other.Generation && Normal == other.Normal;
        }

        public override bool Equals(object obj)
        {
            return obj is TextStudio2DTextureArrayHandle other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (Entry * 397 ^ (int)Generation) * 397 ^ Normal.GetHashCode();
            }
        }
    }

    internal readonly struct TextStudio2DTextureArrayStatistics
    {
        internal readonly int ActiveTextures;
        internal readonly int SliceCapacity;
        internal readonly int UploadCount;
        internal readonly int ResizeCount;
        internal readonly long EstimatedBytes;

        internal TextStudio2DTextureArrayStatistics(
            int activeTextures,
            int sliceCapacity,
            int uploadCount,
            int resizeCount,
            long estimatedBytes)
        {
            ActiveTextures = activeTextures;
            SliceCapacity = sliceCapacity;
            UploadCount = uploadCount;
            ResizeCount = resizeCount;
            EstimatedBytes = estimatedBytes;
        }
    }

    /// <summary>
    /// Shared canonical color-texture array for fused paints. Arbitrary source descriptors are
    /// resampled once on acquisition, while warmed rendering performs no copies or allocations.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    // Explicit lifecycle reset releases owned resources and restores leases before clearing state.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal sealed partial class TextStudio2DTextureArrayTable : IDisposable
    {
        internal const int CanonicalResolution = 512;
        internal const int InitialSliceCapacity = 4;
        internal const int MaximumTextures = 64;

        const string TextureProperty = "_TextStudio2DPaintTextures";
        const string EnabledProperty = "_TextStudio2DPaintTexturesEnabled";

        readonly int _textureProperty;
        readonly int _enabledProperty;
        readonly GraphicsFormat _graphicsFormat;
        readonly bool _normalData;

        static TextStudio2DTextureArrayTable s_shared;
        static TextStudio2DTextureArrayTable s_normals;

        readonly Entry[] _entries = new Entry[MaximumTextures];
        readonly int[] _freeEntries = new int[MaximumTextures];
        readonly Dictionary<string, int> _entriesByResourceId =
            new Dictionary<string, int>(StringComparer.Ordinal);

        RenderTexture _textureArray;
        TextStudioAppearanceMemoryLease _memory;
        int _freeEntryCount;
        int _activeTextureCount;
        int _sliceCapacity;
        int _uploadCount;
        int _resizeCount;
        bool _disposed;
        bool _memoryBudgetBlocked;

        struct Entry
        {
            internal uint Generation;
            internal bool Active;
            internal string ResourceId;
            internal Texture2D Source;
            internal int SourceInstanceId;
            internal uint SourceUpdateCount;
            internal Hash128 ContentHash;
            internal int ReferenceCount;
            internal TextStudioBorrowedTextureLease Borrowed;
            internal TextStudio2DNormalMapEncoding? Encoding;
        }

        internal static TextStudio2DTextureArrayTable Shared =>
            s_shared ??= new TextStudio2DTextureArrayTable();
        internal static TextStudio2DTextureArrayTable Normals =>
            s_normals ??= new TextStudio2DTextureArrayTable(true);
        internal static bool NormalSupported => IsSupported &&
            SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.Render) &&
            SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.Sample) &&
            SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.Linear);

        internal static void BindSharedResources()
        {
            s_shared?.BindGlobal();
            s_normals?.BindGlobal();
        }

        internal static void ReleaseShared(ref TextStudio2DTextureArrayHandle handle)
        {
            TextStudio2DTextureArrayTable bank = handle.Normal ? s_normals : s_shared;
            if (bank != null) bank.Release(ref handle);
            else handle = default;
        }

        // Devices without cross-type copies draw each slice instead (see TextStudio2DSliceCopy).
        internal static bool IsSupported => SystemInfo.supports2DArrayTextures;

        internal TextStudio2DTextureArrayStatistics Statistics =>
            new TextStudio2DTextureArrayStatistics(
                _activeTextureCount,
                _sliceCapacity,
                _uploadCount,
                _resizeCount,
                EstimateBytes(_sliceCapacity));

        TextStudio2DTextureArrayTable(bool normalData = false)
        {
            _normalData = normalData;
            _textureProperty = Shader.PropertyToID(normalData ? "_TextStudio2DNormalTextures" : TextureProperty);
            _enabledProperty = Shader.PropertyToID(normalData ? "_TextStudio2DNormalTexturesEnabled" : EnabledProperty);
            GraphicsFormat paintFormat = QualitySettings.activeColorSpace == ColorSpace.Linear
                ? GraphicsFormat.R8G8B8A8_SRGB
                : GraphicsFormat.R8G8B8A8_UNorm;
            _graphicsFormat = normalData ? GraphicsFormat.R16G16B16A16_SFloat : paintFormat;
            ResetEntries();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#if UNITY_6000_7_OR_NEWER
        [UnityEngine.OnExitingPlayMode]
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
#endif
        static void ResetOnSubsystemRegistration()
        {
            ResetRuntimeState();
        }

        internal bool TryAcquire(
            Texture2D texture,
            string resourceId,
            out TextStudio2DTextureArrayHandle handle,
            out TextStudio2DTextureArrayStatus status,
            TextStudio2DNormalMapEncoding encoding = TextStudio2DNormalMapEncoding.LinearRgb) =>
            TryAcquireCore(texture, resourceId, out handle, out status, encoding);

        // A null encoding requests a raw linear HDR upload into the same bank as decoded normals.
        internal bool TryAcquireReflection(Texture2D texture, string resourceId,
            out TextStudio2DTextureArrayHandle handle, out TextStudio2DTextureArrayStatus status) =>
            TryAcquireCore(texture, resourceId, out handle, out status, null);

        bool TryAcquireCore(Texture2D texture, string resourceId, out TextStudio2DTextureArrayHandle handle,
            out TextStudio2DTextureArrayStatus status, TextStudio2DNormalMapEncoding? encoding)
        {
            ThrowIfDisposed();
            _memoryBudgetBlocked = false;
            handle = default;
            if (texture == null || string.IsNullOrWhiteSpace(resourceId) ||
                (!encoding.HasValue
                    ? !_normalData || !TextStudio2DReflectionSpec.IsSupportedMap(texture)
                    : _normalData && (GraphicsFormatUtility.IsSRGBFormat(texture.graphicsFormat) ||
                        (uint)encoding.Value > (uint)TextStudio2DNormalMapEncoding.UnityNormalMap)))
            {
                status = TextStudio2DTextureArrayStatus.InvalidTexture;
                return false;
            }
            if (!IsSupported || _normalData && !NormalSupported)
            {
                status = TextStudio2DTextureArrayStatus.UnsupportedPlatform;
                return false;
            }

            if (_entriesByResourceId.TryGetValue(resourceId, out int existingIndex))
            {
                Entry existing = _entries[existingIndex];
                if (!existing.Active)
                {
                    _entriesByResourceId.Remove(resourceId);
                }
                else
                {
                    Hash128 contentHash = TextStudioTextureContent.ImportHash(texture);
                    bool sameSource = existing.SourceInstanceId == texture.GetStableId();
                    if (!sameSource || _normalData && existing.Encoding != encoding)
                    {
                        status = TextStudio2DTextureArrayStatus.ResourceConflict;
                        return false;
                    }

                    if (sameSource &&
                        (existing.SourceUpdateCount != texture.updateCount ||
                         !existing.ContentHash.Equals(contentHash)))
                    {
                        if (!TryUpload(texture, existingIndex, encoding: encoding))
                        {
                            status = _memoryBudgetBlocked ? TextStudio2DTextureArrayStatus.MemoryBudgetExceeded : TextStudio2DTextureArrayStatus.UploadFailed;
                            return false;
                        }
                        existing.SourceUpdateCount = texture.updateCount;
                        existing.ContentHash = contentHash;
                    }
                    existing.ReferenceCount++;
                    TextStudioAppearanceMemory.RecordCacheAccess(TextStudioAppearanceResourceKind.PaintTextures, true);
                    _entries[existingIndex] = existing;
                    handle = new TextStudio2DTextureArrayHandle(
                        existingIndex,
                        existing.Generation, _normalData);
                    status = TextStudio2DTextureArrayStatus.Ready;
                    return true;
                }
            }

            if (_freeEntryCount <= 0)
            {
                status = TextStudio2DTextureArrayStatus.CapacityExhausted;
                return false;
            }

            int entryIndex = _freeEntries[--_freeEntryCount];
            TextStudioAppearanceMemory.RecordCacheAccess(TextStudioAppearanceResourceKind.PaintTextures, false);
            if (!EnsureCapacity(entryIndex + 1) || !TryUpload(texture, entryIndex, encoding: encoding))
            {
                _freeEntries[_freeEntryCount++] = entryIndex;
                status = _memoryBudgetBlocked ? TextStudio2DTextureArrayStatus.MemoryBudgetExceeded : TextStudio2DTextureArrayStatus.UploadFailed;
                return false;
            }

            Entry entry = _entries[entryIndex];
            entry.Active = true;
            entry.ResourceId = resourceId;
            entry.Source = texture;
            entry.Borrowed = TextStudioAppearanceMemory.Borrow(texture);
            entry.SourceInstanceId = texture.GetStableId();
            entry.SourceUpdateCount = texture.updateCount;
            entry.ContentHash = TextStudioTextureContent.ImportHash(texture);
            entry.ReferenceCount = 1;
            entry.Encoding = encoding;
            _entries[entryIndex] = entry;
            _entriesByResourceId.Add(resourceId, entryIndex);
            _activeTextureCount++;
            handle = new TextStudio2DTextureArrayHandle(entryIndex, entry.Generation, _normalData);
            status = TextStudio2DTextureArrayStatus.Ready;
            return true;
        }

        internal void Release(ref TextStudio2DTextureArrayHandle handle)
        {
            if (_disposed || !IsCurrent(handle))
            {
                handle = default;
                return;
            }

            int index = handle.Entry;
            Entry entry = _entries[index];
            entry.ReferenceCount--;
            if (entry.ReferenceCount > 0)
            {
                _entries[index] = entry;
                handle = default;
                return;
            }

            _entriesByResourceId.Remove(entry.ResourceId);
            entry.Borrowed?.Dispose();
            entry.Borrowed = null;
            entry.Active = false;
            entry.ResourceId = string.Empty;
            entry.Source = null;
            entry.SourceInstanceId = 0;
            entry.SourceUpdateCount = 0u;
            entry.ContentHash = default;
            entry.ReferenceCount = 0;
            entry.Generation++;
            if (entry.Generation == 0u)
                entry.Generation = 1u;
            _entries[index] = entry;
            _freeEntries[_freeEntryCount++] = index;
            _activeTextureCount--;
            handle = default;

            if (_activeTextureCount == 0)
            {
                ReleaseTextureArray();
                ResetEntries();
            }
        }

        internal bool IsCurrent(TextStudio2DTextureArrayHandle handle)
        {
            return handle.IsValid &&
                   handle.Normal == _normalData &&
                   handle.Entry < MaximumTextures &&
                   _entries[handle.Entry].Active &&
                   _entries[handle.Entry].Generation == handle.Generation;
        }

        internal void BindGlobal()
        {
            ThrowIfDisposed();
            if (_activeTextureCount <= 0 || _textureArray == null || !RestoreContents())
            {
                Shader.SetGlobalFloat(_enabledProperty, 0f);
                return;
            }

            Shader.SetGlobalTexture(_textureProperty, _textureArray);
            Shader.SetGlobalFloat(_enabledProperty, 1f);
        }

        internal RenderTexture GetTextureArrayForTests()
        {
            return _textureArray;
        }

        bool EnsureCapacity(int requiredSlices)
        {
            if (_textureArray != null && !RestoreContents()) return false;
            if (_textureArray != null && requiredSlices <= _sliceCapacity)
                return true;
            if (requiredSlices > MaximumTextures)
                return false;

            int nextCapacity = Mathf.Min(
                MaximumTextures,
                Mathf.NextPowerOfTwo(Mathf.Max(InitialSliceCapacity, requiredSlices)));
            long bytes = EstimateBytes(nextCapacity);
            if (!TextStudioAppearanceMemory.TryReserve(TextStudioAppearanceResourceKind.PaintTextures, "Paint texture array",
                    bytes + EstimateBytes(1), 0, out TextStudioAppearanceMemoryLease memory)) { _memoryBudgetBlocked = true; return false; }
            RenderTexture replacement = null;
            try
            {
                RenderTextureDescriptor descriptor = new RenderTextureDescriptor(CanonicalResolution, CanonicalResolution)
                {
                    graphicsFormat = _graphicsFormat, depthStencilFormat = GraphicsFormat.None,
                    dimension = TextureDimension.Tex2DArray, volumeDepth = nextCapacity, msaaSamples = 1,
                    useMipMap = true, autoGenerateMips = false, sRGB = !_normalData,
                    mipCount = 1 + Mathf.FloorToInt(Mathf.Log(CanonicalResolution, 2))
                };
                replacement = new RenderTexture(descriptor)
                {
                    name = (_normalData ? "Text Studio 2D Normal Textures " : "Text Studio 2D Paint Textures ") + nextCapacity,
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Trilinear,
                    wrapMode = TextureWrapMode.Repeat,
                    anisoLevel = 4
                };
                if (!replacement.Create()) throw new InvalidOperationException("The paint texture array could not be created.");

                if (_textureArray != null && TextStudio2DSliceCopy.CopiesAcrossTypes)
                {
                    int mipCount = Mathf.Min(
                        _textureArray.mipmapCount,
                        replacement.mipmapCount);
                    for (int slice = 0; slice < _sliceCapacity; slice++)
                    {
                        for (int mip = 0; mip < mipCount; mip++)
                        {
                            Graphics.CopyTexture(
                                _textureArray,
                                slice,
                                mip,
                                replacement,
                                slice,
                                mip);
                        }
                    }
                }
            }
            catch
            {
                Destroy(replacement);
                memory.Dispose();
                return false;
            }

            bool redraw = _textureArray != null && !TextStudio2DSliceCopy.CopiesAcrossTypes;
            Destroy(_textureArray);
            _memory?.Dispose();
            _memory = memory;
            memory.Commit(bytes, 0);
            _textureArray = replacement;
            _sliceCapacity = nextCapacity;
            _resizeCount++;
            // Without cross-type copies the grown array is drawn again from the entries' sources.
            return !redraw || UploadActiveEntries();
        }

        bool RestoreContents()
        {
            if (_textureArray.IsCreated()) return true;
            if (!_textureArray.Create()) return false;
            if (UploadActiveEntries()) return true;
            _textureArray.Release();
            return false;
        }

        bool UploadActiveEntries()
        {
            bool drawn = !TextStudio2DSliceCopy.CopiesAcrossTypes;
            for (int index = 0; index < _entries.Length; index++)
            {
                if (!_entries[index].Active) continue;
                if (_entries[index].Source == null || !TryUpload(_entries[index].Source, index, !drawn, _entries[index].Encoding)) return false;
            }
            if (drawn) _textureArray.GenerateMips();
            return true;
        }

        bool TryUpload(Texture2D source, int slice, bool generateDrawnMips = true,
            TextStudio2DNormalMapEncoding? encoding = TextStudio2DNormalMapEncoding.LinearRgb)
        {
            if (_textureArray == null || slice < 0 || slice >= _sliceCapacity)
                return false;
            if (!TextStudioAppearanceMemory.TryReserve(TextStudioAppearanceResourceKind.Preparation, "Paint texture upload",
                    EstimateBytes(1), 0, out TextStudioAppearanceMemoryLease memory)) { _memoryBudgetBlocked = true; return false; }

            if (!TextStudio2DSliceCopy.CopiesAcrossTypes)
            {
                // Drawing the slice resamples like the staging blit; the array's own mips then match the staged chain.
                try
                {
                    if (_normalData && encoding.HasValue) TextStudio2DSliceCopy.DrawNormalSlice(source, _textureArray, slice, encoding.Value);
                    else if (_normalData) TextStudio2DSliceCopy.DrawLinearSlice(source, _textureArray, slice);
                    else TextStudio2DSliceCopy.DrawSlice(source, _textureArray, slice);
                    if (generateDrawnMips) _textureArray.GenerateMips();
                    _uploadCount++;
                    TextStudioAppearanceMemory.RecordUpload(TextStudioAppearanceResourceKind.PaintTextures, EstimateBytes(1));
                    return true;
                }
                catch
                {
                    return false;
                }
                finally
                {
                    memory.Dispose();
                }
            }

            RenderTexture staging = null;
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                RenderTextureDescriptor descriptor = new RenderTextureDescriptor(
                    CanonicalResolution,
                    CanonicalResolution)
                {
                    graphicsFormat = _graphicsFormat,
                    depthBufferBits = 0,
                    msaaSamples = 1,
                    volumeDepth = 1,
                    dimension = TextureDimension.Tex2D,
                    useMipMap = true,
                    autoGenerateMips = false
                };
                staging = new RenderTexture(descriptor)
                {
                    name = "Text Studio 2D Paint Upload",
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Trilinear,
                    wrapMode = TextureWrapMode.Repeat
                };
                if (!staging.Create())
                    return false;

                if (_normalData && encoding.HasValue) TextStudio2DSliceCopy.DrawNormalSlice(source, staging, -1, encoding.Value);
                else if (_normalData) TextStudio2DSliceCopy.DrawLinearSlice(source, staging, -1);
                else Graphics.Blit(source, staging);
                staging.GenerateMips();
                int mipCount = Mathf.Min(
                    staging.mipmapCount,
                    _textureArray.mipmapCount);
                for (int mip = 0; mip < mipCount; mip++)
                {
                    Graphics.CopyTexture(
                        staging,
                        0,
                        mip,
                        _textureArray,
                        slice,
                        mip);
                }
                _uploadCount++;
                TextStudioAppearanceMemory.RecordUpload(TextStudioAppearanceResourceKind.PaintTextures, EstimateBytes(1));
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (staging != null)
                {
                    if (RenderTexture.active == staging)
                        RenderTexture.active = previousActive;
                    staging.Release();
                    Destroy(staging);
                }
                memory.Dispose();
            }
        }

        long EstimateBytes(int sliceCapacity)
        {
            if (sliceCapacity <= 0)
                return 0L;
            return TextStudioAppearanceMemory.TextureBytes(CanonicalResolution, CanonicalResolution, sliceCapacity,
                1 + Mathf.FloorToInt(Mathf.Log(CanonicalResolution, 2)), _graphicsFormat);
        }

        void ResetEntries()
        {
            _freeEntryCount = 0;
            for (int index = 0; index < MaximumTextures; index++)
            {
                Entry entry = _entries[index];
                if (entry.Generation == 0u)
                    entry.Generation = 1u;
                _entries[index] = entry;
                _freeEntries[_freeEntryCount++] = MaximumTextures - index - 1;
            }
        }

        void ReleaseTextureArray()
        {
            Destroy(_textureArray);
            _memory?.Dispose();
            _memory = null;
            _textureArray = null;
            _sliceCapacity = 0;
            Shader.SetGlobalTexture(_textureProperty, null);
            Shader.SetGlobalFloat(_enabledProperty, 0f);
        }

        void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(TextStudio2DTextureArrayTable));
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            for (int index = 0; index < _entries.Length; index++) _entries[index].Borrowed?.Dispose();
            ReleaseTextureArray();
            _entriesByResourceId.Clear();
            _activeTextureCount = 0;
        }

        static void Destroy(Object value)
        {
            if (value == null)
                return;
            TextStudio2DHeroSubmission.Flush();
            if (value is RenderTexture target) target.Release();
            if (Application.isPlaying)
                Object.Destroy(value);
            else
                Object.DestroyImmediate(value);
        }

        internal static void ResetRuntimeState()
        {
            s_shared?.Dispose();
            s_normals?.Dispose();
            s_shared = null;
            s_normals = null;
            Shader.SetGlobalTexture(TextureProperty, null);
            Shader.SetGlobalFloat(EnabledProperty, 0f);
            Shader.SetGlobalTexture("_TextStudio2DNormalTextures", null);
            Shader.SetGlobalFloat("_TextStudio2DNormalTexturesEnabled", 0f);
        }
    }
}
