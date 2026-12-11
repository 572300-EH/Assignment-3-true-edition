#if !UNITY_EDITOR_WIN || !NET_4_6 || UNITY_6000_7_OR_NEWER
using System;
using System.IO;
using UnityEngine;

namespace ImpossibleRobert.Common
{
    public static partial class ImageUtils
    {
        private static Tuple<int, int> ReadFallbackDimensions(string path, bool ignoreErrors)
        {
            if (TryGetRegisteredImageDimensions(path, out int width, out int height))
            {
                return Tuple.Create(width, height);
            }

            if (!ignoreErrors && LogImageOperations)
            {
                string reason = _registeredBackend == null ? "no optional imaging backend is registered" : "the imaging backend could not read the file";
                Debug.LogWarning($"Could not determine image dimensions for '{path}': {reason}.");
            }

            return null;
        }

        private static bool ResizeImageForPlatform(string originalFile, string outputFile, int maxSize, bool scaleBeyondSize, string typeOverride, ImageHeader header)
        {
#if UNITY_EDITOR_OSX
            if (TryResizeImageNative(originalFile, outputFile, maxSize, scaleBeyondSize, typeOverride, header))
            {
                return true;
            }
#endif
            if (TryResizeWithUnityDecoder(originalFile, outputFile, maxSize, scaleBeyondSize, typeOverride, header))
            {
                return true;
            }

            if (TryResizeWithRegisteredBackend(originalFile, outputFile, maxSize, scaleBeyondSize, typeOverride))
            {
                return true;
            }

            if (_registeredBackend == null && !CanDecodeWithUnity(!string.IsNullOrEmpty(typeOverride) ? typeOverride : Path.GetExtension(originalFile))) LogMissingImageBackend("resize image", originalFile);
            return false;
        }

        /// <summary>Formats beyond the system and Unity decoder types that the registered backend resizes, such as WebP with Common Imaging.</summary>
        private static bool CanResizeWithPlatformBackend(string type)
        {
            return type == "webp" && _registeredBackend != null;
        }

        public static ulong ComputePerceptualHash(string filePath, int hashSize = 8)
        {
#if UNITY_EDITOR_OSX
            if (TryComputePerceptualHashNative(filePath, out ulong nativeHash, hashSize))
            {
                return nativeHash;
            }
#endif
            if (TryComputePerceptualHashWithRegisteredBackend(filePath, hashSize, out ulong hash))
            {
                return hash;
            }

            LogMissingImageBackend("compute perceptual hash for", filePath);
            return 0UL;
        }

        public static bool AreSimilar(string fileA, string fileB, double maxFractionDifferent = 0.15)
        {
            ulong hashA = ComputePerceptualHash(fileA);
            ulong hashB = ComputePerceptualHash(fileB);
            int dist = HammingDistance(hashA, hashB);
            double fraction = (double)dist / (8 * 8);
            return fraction <= maxFractionDifferent;
        }
    }
}
#endif
