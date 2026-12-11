using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ImpossibleRobert.Common
{
    // DDS previews without an import: DdsImageReader locates mip 0 in the file and the GPU decodes and scales it.
    public static partial class ImageUtils
    {
        private enum DdsPixels
        {
            Srgb,
            Linear,
            Hdr
        }

        /// <summary>Renders a preview of a DDS file without importing it. Mip 0 of the first surface is decoded and scaled on the GPU to fit maxSize like other image previews. Supports BC1 (DXT1), BC3 (DXT5), BC4, BC5, BC6H, BC7, 8-bit RGBA, BGRA, BGR, luminance and red, and half and float RGBA. Main thread only; returns false without a graphics device and for malformed or unsupported files.</summary>
        /// <param name="fileBytes">Contents of the DDS file.</param>
        /// <param name="maxSize">Largest width or height of the preview.</param>
        /// <param name="scaleBeyondSize">Enlarges images smaller than maxSize.</param>
        /// <param name="rgba">8-bit sRGB RGBA pixels with rows from bottom to top, as ImageConversion.EncodeArrayToPNG expects them.</param>
        /// <param name="width">Width of the preview in pixels.</param>
        /// <param name="height">Height of the preview in pixels.</param>
        public static bool TryRenderDdsPreview(byte[] fileBytes, int maxSize, bool scaleBeyondSize, out byte[] rgba, out int width, out int height)
        {
            rgba = null;
            width = 0;
            height = 0;
            if (maxSize < 1 || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !DdsImageReader.TryRead(fileBytes, out DdsImage image)) return false;

            try
            {
                if (!SystemInfo.SupportsTextureFormat(image.Format)) return false;

                (int targetWidth, int targetHeight) = CalculateTargetSize(image.Width, image.Height, maxSize, scaleBeyondSize);
                rgba = RenderDdsPreview(image, targetWidth, targetHeight);
                if (rgba == null) return false;

                width = targetWidth;
                height = targetHeight;
                return true;
            }
            catch (Exception e)
            {
                rgba = null;
                if (LogImageOperations) Debug.LogWarning($"Could not render a DDS preview: {e.Message}");
                return false;
            }
        }

        private static byte[] RenderDdsPreview(DdsImage image, int targetWidth, int targetHeight)
        {
            DdsPixels pixels = GetDdsPixels(image.Format);
            bool floatPixels = image.Format == TextureFormat.RGBAFloat;
            RenderTextureFormat targetFormat = pixels != DdsPixels.Hdr ? RenderTextureFormat.ARGB32 : floatPixels ? RenderTextureFormat.ARGBFloat : RenderTextureFormat.ARGBHalf;

            // Direct3D creates block-compressed textures only in whole blocks, which the data holds anyway; the blits sample just the image.
            bool blocks = DdsImageReader.GetBlockBytes(image.Format) > 0;
            int textureWidth = blocks ? (image.Width + 3) & ~3 : image.Width;
            int textureHeight = blocks ? (image.Height + 3) & ~3 : image.Height;
            int maxTextureSize = SystemInfo.maxTextureSize;
            if (!SystemInfo.SupportsRenderTextureFormat(targetFormat) || Math.Max(textureWidth, textureHeight) > maxTextureSize || Math.Max(targetWidth, targetHeight) > maxTextureSize) return null;

            // An sRGB texture and target keep 8-bit colors exact in gamma and linear projects. Data and HDR formats have no sRGB variant, so their targets stay linear too.
            RenderTextureReadWrite readWrite = pixels == DdsPixels.Srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear;
            RenderTexture previousActive = RenderTexture.active;
            Texture2D source = null;
            Texture2D readback = null;
            RenderTexture previous = null;
            RenderTexture current = null;
            try
            {
                // TextureFormat.BC6H is unsigned, so signed blocks take the matching graphics format
                source = image.Signed
                    ? new Texture2D(textureWidth, textureHeight, GraphicsFormat.RGB_BC6H_SFloat, TextureCreationFlags.DontInitializePixels)
                    : new Texture2D(textureWidth, textureHeight, image.Format, false, false, true);
                source.hideFlags = HideFlags.HideAndDontSave;
                source.wrapMode = TextureWrapMode.Clamp;
                // a copy at the original size samples whole texels so 8-bit values survive unchanged
                source.filterMode = image.Width == targetWidth && image.Height == targetHeight ? FilterMode.Point : FilterMode.Bilinear;
                LoadDdsPixels(source, image);

                // DDS rows run from top to bottom, so the first blit flips them into Unity's order and crops the block padding
                Vector2 scale = new Vector2((float)image.Width / textureWidth, -(float)image.Height / textureHeight);
                Vector2 offset = new Vector2(0f, (float)image.Height / textureHeight);
                int width = image.Width;
                int height = image.Height;
                do
                {
                    // 2:1 steps average every texel; one large bilinear step would skip most of them and alias
                    bool halve = width > targetWidth * 2 || height > targetHeight * 2;
                    width = halve ? Math.Max(targetWidth, width / 2) : targetWidth;
                    height = halve ? Math.Max(targetHeight, height / 2) : targetHeight;

                    RenderTexture next = GetDdsRenderTexture(width, height, targetFormat, readWrite);
                    previous = current;
                    current = next;
                    UnityEngine.Graphics.Blit(previous != null ? (Texture)previous : source, current, scale, offset);
                    if (previous != null) RenderTexture.ReleaseTemporary(previous);
                    previous = null;
                    scale = Vector2.one;
                    offset = Vector2.zero;
                } while (width != targetWidth || height != targetHeight);

                RenderTexture.active = current;
                TextureFormat readbackFormat = pixels != DdsPixels.Hdr ? TextureFormat.RGBA32 : floatPixels ? TextureFormat.RGBAFloat : TextureFormat.RGBAHalf;
                readback = new Texture2D(targetWidth, targetHeight, readbackFormat, false, pixels != DdsPixels.Srgb, true);
                readback.hideFlags = HideFlags.HideAndDontSave;
                readback.ReadPixels(new Rect(0, 0, targetWidth, targetHeight), 0, 0, false);
                return pixels == DdsPixels.Hdr ? EncodeDdsHdrPixels(readback, floatPixels) : FinishDdsPixels(readback.GetRawTextureData(), image);
            }
            finally
            {
                RenderTexture.active = previousActive;
                if (previous != null) RenderTexture.ReleaseTemporary(previous);
                if (current != null) RenderTexture.ReleaseTemporary(current);
                if (source != null) Object.DestroyImmediate(source);
                if (readback != null) Object.DestroyImmediate(readback);
            }
        }

        private static DdsPixels GetDdsPixels(TextureFormat format)
        {
            switch (format)
            {
                case TextureFormat.BC4:
                case TextureFormat.BC5:
                    return DdsPixels.Linear;
                case TextureFormat.BC6H:
                case TextureFormat.RGBAHalf:
                case TextureFormat.RGBAFloat:
                    return DdsPixels.Hdr;
                default:
                    return DdsPixels.Srgb;
            }
        }

        // uploads mip 0 straight from the file bytes and keeps no CPU copy
        private static void LoadDdsPixels(Texture2D texture, DdsImage image)
        {
            GCHandle handle = GCHandle.Alloc(image.Data, GCHandleType.Pinned);
            try
            {
                texture.LoadRawTextureData(handle.AddrOfPinnedObject() + image.Offset, image.Length);
            }
            finally
            {
                handle.Free();
            }

            texture.Apply(false, true);
        }

        private static RenderTexture GetDdsRenderTexture(int width, int height, RenderTextureFormat format, RenderTextureReadWrite readWrite)
        {
            RenderTexture texture = RenderTexture.GetTemporary(width, height, 0, format, readWrite);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            return texture;
        }

        // BC4 samples as red only, and opaque layouts carry padding in their alpha byte.
        private static byte[] FinishDdsPixels(byte[] rgba, DdsImage image)
        {
            bool gray = image.Format == TextureFormat.BC4;
            if (!gray && !image.Opaque) return rgba;

            for (int i = 0; i < rgba.Length; i += 4)
            {
                if (gray)
                {
                    rgba[i + 1] = rgba[i];
                    rgba[i + 2] = rgba[i];
                }

                if (image.Opaque) rgba[i + 3] = 255;
            }

            return rgba;
        }

        // Light is clamped and sRGB encoded on the CPU, which works the same in gamma and linear projects.
        private static byte[] EncodeDdsHdrPixels(Texture2D readback, bool floatPixels)
        {
            byte[] rgba = new byte[readback.width * readback.height * 4];
            if (floatPixels)
            {
                NativeArray<float> values = readback.GetRawTextureData<float>();
                for (int i = 0; i < rgba.Length; i++) rgba[i] = EncodeDdsHdrValue(values[i], (i & 3) == 3);
            }
            else
            {
                NativeArray<ushort> values = readback.GetRawTextureData<ushort>();
                for (int i = 0; i < rgba.Length; i++) rgba[i] = EncodeDdsHdrValue(Mathf.HalfToFloat(values[i]), (i & 3) == 3);
            }

            return rgba;
        }

        private static byte EncodeDdsHdrValue(float value, bool alpha)
        {
            // negative and invalid values count as 0
            if (!(value > 0f)) return 0;
            if (value >= 1f) return 255;

            if (!alpha) value = ImageResampler.LinearToSrgb(value);
            return (byte)(value * 255f + 0.5f);
        }
    }
}
