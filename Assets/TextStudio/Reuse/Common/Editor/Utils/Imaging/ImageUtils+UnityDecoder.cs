using System;
using System.IO;
using System.Reflection;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace ImpossibleRobert.Common
{
    public static partial class ImageUtils
    {
        // Formats the decoder behind Unity's texture import reads, checked from Unity 2022.3 to 7.0. DDS, WebP and SVG are not among them.
        private static readonly string[] UNITY_DECODER_TYPES = {"png", "jpg", "jpeg", "bmp", "gif", "tga", "tif", "tiff", "psd", "exr", "hdr", "ico"};

        /// <summary>True when Unity's native image decoder reads files of this type. It works on any thread and needs no import.</summary>
        public static bool CanDecodeWithUnity(string type)
        {
            return UnityImageDecoder.IsAvailable && Array.IndexOf(UNITY_DECODER_TYPES, NormalizeImageType(type)) >= 0;
        }

        /// <summary>True when <see cref="ResizeImage"/> can create a preview of this type without importing it. Like ResizeImage itself, it is safe to call from worker threads.</summary>
        public static bool CanResizeImage(string type)
        {
            string normalized = NormalizeImageType(type);
            return SYSTEM_IMAGE_TYPES.Contains(normalized) || CanDecodeWithUnity(normalized) || CanResizeWithPlatformBackend(normalized);
        }

        /// <summary>True for formats Unity decodes to linear float pixels, which take four times the memory of 8-bit ones.</summary>
        public static bool DecodesToFloat(string type)
        {
            string normalized = NormalizeImageType(type);
            return normalized == "exr" || normalized == "hdr";
        }

        // Texture formats whose previews came from Unity's importer before the decoder could read them. The system types and formats Unity imports no texture for, such as ICO, always keep their alpha.
        private static readonly string[] IMPORTER_ALPHA_TYPES = {"tga", "psd", "exr", "hdr"};

        /// <summary>
        /// Unity previews a texture without alpha unless its importer treats alpha as transparency, since many textures keep masks such as smoothness there.
        /// Formats that used to get Unity's preview follow the importer settings next to the file; without them they are opaque like a default import.
        /// </summary>
        internal static bool KeepsAlpha(string file, string type)
        {
            string normalized = NormalizeImageType(type);
            if (SYSTEM_IMAGE_TYPES.Contains(normalized) || Array.IndexOf(IMPORTER_ALPHA_TYPES, normalized) < 0) return true;
            try
            {
                string meta = IOUtils.ToLongPath(file + ".meta");
                if (!File.Exists(meta)) return false;
                foreach (string line in File.ReadLines(meta))
                {
                    string trimmed = line.Trim();
                    if (trimmed == "alphaIsTransparency: 1" || trimmed == "textureType: 8" || trimmed == "textureType: 2") return true;
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            return false;
        }

        private static string NormalizeImageType(string type)
        {
            return string.IsNullOrEmpty(type) ? string.Empty : type.TrimStart('.').ToLowerInvariant();
        }

        private static string GetResizeType(string file, string typeOverride, ImageHeader header)
        {
            string type = string.IsNullOrEmpty(typeOverride) ? Path.GetExtension(file) : typeOverride;
            return string.IsNullOrEmpty(type) ? header.Type : NormalizeImageType(type);
        }

        internal static bool TryResizeWithUnityDecoder(string originalFile, string outputFile, int maxSize, bool scaleBeyondSize, string typeOverride, ImageHeader? knownHeader = null)
        {
            ImageHeader header = knownHeader ?? ReadDecodeHeader(originalFile, typeOverride);
            string type = GetResizeType(originalFile, typeOverride, header);
            if (!CanDecodeWithUnity(type)) return false;

            DecodedImage decoded = null;
            try
            {
                ResizeParams? resize = CalculateResizeParams(originalFile, outputFile, maxSize, scaleBeyondSize, typeOverride,
                    () => UnityImageDecoder.TryDecode(originalFile, out decoded, header) ? (decoded.Width, decoded.Height) : ((int, int)?)null,
                    out bool fileCopied, header);
                if (fileCopied) return true;
                if (resize == null) return false;
                if (decoded == null && !UnityImageDecoder.TryDecode(originalFile, out decoded, header)) return false;

                int width = resize.Value.NewWidth;
                int height = resize.Value.NewHeight;
                if (decoded.Width != resize.Value.OriginalWidth || decoded.Height != resize.Value.OriginalHeight)
                {
                    // A header can describe another canvas than the decoded pixels, as an EXR data window does; the decoded size wins.
                    (width, height) = CalculateTargetSize(decoded.Width, decoded.Height, maxSize, scaleBeyondSize);
                }

                byte[] pixels = ImageResampler.Resize(decoded, width, height, !KeepsAlpha(originalFile, type));
                // The source buffer can be a few hundred MB; release it before encoding.
                decoded.Dispose();
                byte[] png = ImageConversion.EncodeArrayToPNG(pixels, GraphicsFormat.R8G8B8A8_UNorm, (uint)width, (uint)height);
                if (png == null || png.Length == 0) return false;
                File.WriteAllBytes(IOUtils.ToLongPath(outputFile), png);
                return true;
            }
            catch (Exception e)
            {
                if (LogImageOperations) Debug.LogWarning($"Unity's image decoder could not resize '{originalFile}': {e.Message}");
                return false;
            }
            finally
            {
                decoded?.Dispose();
            }
        }
    }

    /// <summary>
    /// Bridge to the decoder behind Unity's texture import, which reads PNG, JPEG, BMP, GIF, TGA, TIFF, PSD, EXR, HDR and ICO files into native memory on any thread.
    /// Unity keeps it internal, so it is resolved once by its signature; when a Unity version lacks it, <see cref="IsAvailable"/> is false and callers use the other decoders.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class UnityImageDecoder
    {
        private static readonly MethodInfo LoadImageDataAtPath = Resolve();

        internal static bool IsAvailable => LoadImageDataAtPath != null;

        /// <summary>Decodes a file into native memory. The caller disposes the result. Returns false for files or pixel formats it cannot read.</summary>
        internal static bool TryDecode(string path, out DecodedImage image, ImageUtils.ImageHeader? knownHeader = null)
        {
            image = null;
            if (LoadImageDataAtPath == null || string.IsNullOrEmpty(path)) return false;
            // The native allocator can terminate the editor before reflection returns a managed exception.
            ImageUtils.ImageHeader header = knownHeader ?? ImageUtils.ReadDecodeHeader(path, null);
            if (header.SkipDecode(path)) return false;

            object[] arguments = {path, 0, 0, 0, GraphicsFormat.None};
            NativeArray<byte> data;
            try
            {
                data = (NativeArray<byte>)LoadImageDataAtPath.Invoke(null, arguments);
            }
            catch (TargetInvocationException)
            {
                // Unity throws for files it cannot read, for example a corrupt image.
                return false;
            }
            if (!data.IsCreated) return false;

            int width = (int)arguments[1];
            int height = (int)arguments[2];
            int rowBytes = (int)arguments[3];
            if (!TryGetLayout((GraphicsFormat)arguments[4], out ImagePixelLayout layout, out int bytesPerPixel)
                || width < 1 || height < 1 || rowBytes < (long)width * bytesPerPixel || rowBytes % DecodedImage.ChannelBytes(layout) != 0
                || (long)rowBytes * height > data.Length || data.Length % DecodedImage.ChannelBytes(layout) != 0)
            {
                data.Dispose();
                return false;
            }

            image = new DecodedImage(data, width, height, rowBytes, layout);
            return true;
        }

        private static bool TryGetLayout(GraphicsFormat format, out ImagePixelLayout layout, out int bytesPerPixel)
        {
            switch (format)
            {
                case GraphicsFormat.R8G8B8A8_UNorm:
                case GraphicsFormat.R8G8B8A8_SRGB:
                    layout = ImagePixelLayout.Rgba8;
                    bytesPerPixel = 4;
                    return true;
                case GraphicsFormat.R16G16B16A16_UNorm:
                    layout = ImagePixelLayout.Rgba16;
                    bytesPerPixel = 8;
                    return true;
                case GraphicsFormat.R16G16B16A16_SFloat:
                    layout = ImagePixelLayout.RgbaHalf;
                    bytesPerPixel = 8;
                    return true;
                case GraphicsFormat.R32G32B32A32_SFloat:
                    layout = ImagePixelLayout.RgbaFloat;
                    bytesPerPixel = 16;
                    return true;
                default:
                    layout = default;
                    bytesPerPixel = 0;
                    return false;
            }
        }

        private static MethodInfo Resolve()
        {
            Type[] parameters = {typeof(string), typeof(int).MakeByRefType(), typeof(int).MakeByRefType(), typeof(int).MakeByRefType(), typeof(GraphicsFormat).MakeByRefType()};
            MethodInfo method = typeof(ImageConversion).GetMethod("LoadImageDataAtPath", BindingFlags.NonPublic | BindingFlags.Static, null, parameters, null);
            return method != null && method.ReturnType == typeof(NativeArray<byte>) ? method : null;
        }
    }
}
