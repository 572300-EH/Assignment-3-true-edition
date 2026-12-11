using System;
using TMPro;
using UnityEngine;

namespace TextStudio
{
    internal enum TextStudioTMPNativeMaterialModel
    {
        Unknown = 0,
        Mobile = 1,
        Full = 2
    }

    internal readonly struct TextStudioTMPMaterialCompatibility
    {
        internal const string NativeMaterialModelProperty = "_TextStudioNativeMaterialModel";

        internal TextStudioTMPNativeMaterialModel NativeMaterialModel { get; }
        internal bool IsSupported { get; }
        internal bool IsSprite { get; }
        internal bool IsOverlay { get; }
        internal string Reason { get; }

        TextStudioTMPMaterialCompatibility(bool isSupported, bool isSprite, bool isOverlay, string reason,
            TextStudioTMPNativeMaterialModel nativeMaterialModel = TextStudioTMPNativeMaterialModel.Unknown)
        {
            NativeMaterialModel = nativeMaterialModel;
            IsSupported = isSupported;
            IsSprite = isSprite;
            IsOverlay = isOverlay;
            Reason = reason ?? string.Empty;
        }

        internal static TextStudioTMPMaterialCompatibility Analyze(Material material)
        {
            if (material == null)
                return Unsupported("missing material");

            Shader shader = material.shader;
            if (shader == null)
                return Unsupported("missing shader");

            string shaderName = shader.name ?? string.Empty;
            if (shaderName is "TextMeshPro/Sprite" or "TextMeshPro/Default/Sprite")
                return new TextStudioTMPMaterialCompatibility(false, true, false, string.Empty);

            TextStudioTMPNativeMaterialModel nativeMaterialModel = ResolveNativeMaterialModel(material, shaderName);
            bool supportedShader = nativeMaterialModel != TextStudioTMPNativeMaterialModel.Unknown;
            if (!supportedShader)
                return Unsupported("shader '" + shaderName + "' is not a supported unlit Distance Field shader");

            if (shader.passCount != 1)
                return Unsupported("multi-pass TMP materials are not supported");
            if (!material.HasProperty(ShaderUtilities.ID_MainTex) ||
                !material.HasProperty(ShaderUtilities.ID_GradientScale) ||
                !material.HasProperty(ShaderUtilities.ID_TextureWidth) ||
                !material.HasProperty(ShaderUtilities.ID_TextureHeight))
            {
                return Unsupported("required SDF atlas properties are missing");
            }

            if (material.IsKeywordEnabled("BEVEL_ON"))
                return Unsupported("bevel rendering is enabled");
            if (material.IsKeywordEnabled("GLOW_ON"))
                return Unsupported("TMP glow rendering is enabled; use Text Studio Outline & Glow instead");
            if (material.IsKeywordEnabled("MASK_HARD") || material.IsKeywordEnabled("MASK_SOFT"))
                return Unsupported("TMP texture masking is enabled");

            bool overlay = shaderName.EndsWith(" Overlay", StringComparison.Ordinal);
            return new TextStudioTMPMaterialCompatibility(true, false, overlay, string.Empty, nativeMaterialModel);
        }

        // uGUI 7 resolves legacy lookup names as aliases, but Shader.name returns the packaged name.
        internal static TextStudioTMPNativeMaterialModel ResolveUnlitModel(string shaderName) => shaderName switch
        {
            "TextMeshPro/Distance Field" or "TextMeshPro/Default/Distance Field" => TextStudioTMPNativeMaterialModel.Full,
            "TextMeshPro/Mobile/Distance Field" or "TextMeshPro/Default/Mobile/Distance Field" => TextStudioTMPNativeMaterialModel.Mobile,
            _ => TextStudioTMPNativeMaterialModel.Unknown
        };

        static TextStudioTMPNativeMaterialModel ResolveNativeMaterialModel(Material material, string shaderName)
        {
            if (shaderName is "TextMeshPro/Distance Field Overlay" or "TextMeshPro/Default/Distance Field Overlay")
                return TextStudioTMPNativeMaterialModel.Full;
            if (shaderName is "TextMeshPro/Mobile/Distance Field Overlay" or "TextMeshPro/Default/Mobile/Distance Field Overlay")
                return TextStudioTMPNativeMaterialModel.Mobile;
            if (shaderName is "Text Studio/2D Production SDF" or "Text Studio/2D Production SDF Overlay")
            {
                // Prepared materials retain their source model. Existing authored production materials use Mobile math.
                return material.HasProperty(NativeMaterialModelProperty) &&
                       material.GetFloat(NativeMaterialModelProperty) == (float)TextStudioTMPNativeMaterialModel.Full
                    ? TextStudioTMPNativeMaterialModel.Full
                    : TextStudioTMPNativeMaterialModel.Mobile;
            }
            return ResolveUnlitModel(shaderName);
        }

        static TextStudioTMPMaterialCompatibility Unsupported(string reason)
        {
            return new TextStudioTMPMaterialCompatibility(false, false, false, reason);
        }
    }
}
