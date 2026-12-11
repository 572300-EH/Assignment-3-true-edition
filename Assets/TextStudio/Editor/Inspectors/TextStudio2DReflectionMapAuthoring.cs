using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    internal static class TextStudio2DReflectionMapAuthoring
    {
        const string ConversionShaderGuid = "9435b5a4dc2847eda01846f6359abec0";
        const GraphicsFormat OutputFormat = GraphicsFormat.R16G16B16A16_SFloat;

        internal static string GetSourceError(Cubemap source)
        {
            if (source == null) return "Choose an HDR Cubemap to convert.";

            GraphicsFormat format = source.graphicsFormat;
            if (format != GraphicsFormat.R16G16B16A16_SFloat &&
                format != GraphicsFormat.B10G11R11_UFloatPack32 &&
                format != GraphicsFormat.RGB_BC6H_UFloat)
                return "Use a native HDR Cubemap. In the Cubemap import settings, select RGBA Half or BC6H HDR for this platform.";

            return SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Sample)
                ? null : "This graphics device cannot sample the Cubemap format. Choose RGBA Half in the Cubemap import settings.";
        }

        internal static Texture2D SaveAsset(Cubemap source, string path)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) ||
                !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) ||
                !AssetDatabase.IsValidFolder(Path.GetDirectoryName(path)?.Replace('\\', '/')))
                throw new ArgumentException("Choose a new .asset file in the project's Assets folder.", nameof(path));

            if (File.Exists(path) || AssetDatabase.LoadMainAssetAtPath(path) != null)
                throw new InvalidOperationException("Choose a new file name. The selected asset already exists.");

            Texture2D result = Convert(source);
            try
            {
                result.name = Path.GetFileNameWithoutExtension(path);
                AssetDatabase.CreateAsset(result, path);
                if (!AssetDatabase.Contains(result))
                    throw new InvalidOperationException("Unity could not save the reflection map at the chosen location.");
                return result;
            }
            catch
            {
                if (AssetDatabase.GetAssetPath(result) == path) AssetDatabase.DeleteAsset(path);
                else Object.DestroyImmediate(result);
                throw;
            }
        }

        internal static Texture2D Convert(Cubemap source)
        {
            string sourceError = GetSourceError(source);
            if (sourceError != null) throw new ArgumentException(sourceError, nameof(source));
            if (!SystemInfo.IsFormatSupported(OutputFormat, GraphicsFormatUsage.Render) ||
                !SystemInfo.IsFormatSupported(OutputFormat, GraphicsFormatUsage.ReadPixels) ||
                !SystemInfo.IsFormatSupported(OutputFormat, GraphicsFormatUsage.Sample) ||
                !SystemInfo.IsFormatSupported(OutputFormat, GraphicsFormatUsage.Linear))
                throw new InvalidOperationException("This graphics device cannot render and read back a linear RGBA Half map.");

            string shaderPath = AssetDatabase.GUIDToAssetPath(ConversionShaderGuid);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("Unity could not load the Text Studio HDR conversion shader.");

            int size = TextStudio2DTextureArrayTable.CanonicalResolution;
            int mipCount = 1 + Mathf.FloorToInt(Mathf.Log(size, 2f));
            long targetBytes = TextStudioAppearanceMemory.TextureBytes(size, size, 1, 1, OutputFormat);
            long mapBytes = TextStudioAppearanceMemory.TextureBytes(size, size, 1, mipCount, OutputFormat);
            if (!TextStudioAppearanceMemory.TryReserve(TextStudioAppearanceResourceKind.Preparation,
                    "HDR reflection map conversion", targetBytes + mapBytes, mapBytes, out TextStudioAppearanceMemoryLease lease))
                throw new InvalidOperationException("The Text Studio appearance budget cannot fit this conversion. Close an active preview or increase the appearance budget.");

            RenderTexture previous = RenderTexture.active;
            RenderTexture target = null;
            Material material = null;
            Texture2D map = null;
            try
            {
                target = new RenderTexture(new RenderTextureDescriptor(size, size)
                {
                    graphicsFormat = OutputFormat,
                    depthBufferBits = 0,
                    msaaSamples = 1
                }) { hideFlags = HideFlags.HideAndDontSave };
                if (!target.Create())
                    throw new InvalidOperationException("Unity could not create the HDR conversion target.");

                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                material.SetTexture("_Environment", source);
                Graphics.Blit(Texture2D.blackTexture, target, material, 0);
                RenderTexture.active = target;
                map = new Texture2D(size, size, TextureFormat.RGBAHalf, true, true)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear
                };
                map.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                map.Apply(true, false);
                return map;
            }
            catch
            {
                if (map != null) Object.DestroyImmediate(map);
                throw;
            }
            finally
            {
                RenderTexture.active = previous;
                if (target != null) Object.DestroyImmediate(target);
                if (material != null) Object.DestroyImmediate(material);
                lease.Dispose();
            }
        }
    }
}
