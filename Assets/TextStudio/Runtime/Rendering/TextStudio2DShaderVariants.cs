using UnityEngine;

namespace TextStudio
{
    internal static class TextStudio2DResourceKeys
    {
        internal const string ProductionShader =
            "TextStudio2DProductionSDF";
        internal const string OverlayShader =
            "TextStudio2DProductionSDFOverlay";
        internal const string FieldShader =
            "TextStudio2DFieldSDF";
        internal const string FieldCanvasShader =
            "TextStudio2DFieldSDFCanvas";
        internal const string FieldOverlayShader =
            "TextStudio2DFieldSDFOverlay";
        internal const string FieldUniformShader =
            "TextStudio2DFieldUniform";
        internal const string FieldUniformCanvasShader =
            "TextStudio2DFieldUniformCanvas";
        internal const string StyleDecorationShader =
            "TextStudio2DStyleDecoration";
        internal const string WritingShader =
            "TextStudioWriting";
        internal const string HeroLayerShader =
            "TextStudio2DHeroLayer";
        internal const string HeroCompositeShader =
            "TextStudio2DHeroComposite";
        internal const string HeroEffectsShader =
            "TextStudio2DHeroEffects";
        internal const string HeroOutputShader =
            "TextStudio2DHeroOutput";
        internal const string HeroOutputCanvasShader =
            "TextStudio2DHeroOutputCanvas";
    }

#if UNITY_6000_3_OR_NEWER
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static partial class TextStudio2DShaderVariants
    {
        static byte s_warmedTiers = 0;

        internal static void WarmUp()
        {
            // Editor development compiles only the shader that is actually rendered. Eagerly warming every packaged SDF shader makes each domain reload pay the complete player startup cost and blocks the shader-authoring loop.
            if (Application.isEditor)
                return;

            byte required = TextStudio2DShaderTiers.BasicPrototypeEnabled ? (byte)3 : (byte)1;
            if ((s_warmedTiers & required) == required)
                return;
            if (WarmActiveTransport((byte)(required & ~s_warmedTiers)))
                s_warmedTiers |= required;
        }

        // Production and field programs compile one variant per data transport. Warming only the active transport keeps
        // player startup free of the unused route, which a device without structured buffers could not even create.
        static bool WarmActiveTransport(byte missingTiers)
        {
            if (!TextStudio2DTransport.IsSupported)
                return false;
#if UNITY_7000_0_OR_NEWER
            UnityEngine.Rendering.GraphicsStateCollection collection = new UnityEngine.Rendering.GraphicsStateCollection();
#else
            ShaderVariantCollection collection = new ShaderVariantCollection { hideFlags = HideFlags.HideAndDontSave };
#endif
            // A build without 2D appearance ships the field shaders without programs; loading them would only report that.
            bool appearance = TextStudioFeatures.IsAvailable(TextStudioBuildFeatures.Appearance2D);
            foreach (string key in new[]
                     {
                         TextStudio2DResourceKeys.ProductionShader, TextStudio2DResourceKeys.OverlayShader,
                         TextStudio2DResourceKeys.FieldShader, TextStudio2DResourceKeys.FieldCanvasShader, TextStudio2DResourceKeys.FieldOverlayShader
                     })
            {
                if (!appearance && key != TextStudio2DResourceKeys.ProductionShader && key != TextStudio2DResourceKeys.OverlayShader)
                    continue;
                Shader shader = Resources.Load<Shader>(key);
                if (shader != null && shader.isSupported && (missingTiers & 1) != 0)
                    AddVariant(collection, shader, UnityEngine.Rendering.PassType.Normal, TextStudio2DTransport.ActiveKeyword);
                if (shader != null && shader.isSupported && (missingTiers & 2) != 0 &&
                    TextStudio2DShaderTiers.SupportedTier(shader, TextStudio2DShaderTier.Basic) == TextStudio2DShaderTier.Basic)
                {
                    AddVariant(collection, shader, UnityEngine.Rendering.PassType.Normal,
                        TextStudio2DTransport.ActiveKeyword, TextStudio2DShaderTiers.BasicKeyword);
                    if (key == TextStudio2DResourceKeys.FieldShader)
                        AddVariant(collection, shader, UnityEngine.Rendering.PassType.ShadowCaster,
                            TextStudio2DTransport.ActiveKeyword, TextStudio2DShaderTiers.BasicKeyword);
                }
            }
#if UNITY_7000_0_OR_NEWER
            // Unity 7 deprecates variant collection warm-up. Completing the job keeps warm-up synchronous like the legacy path,
            // which graphics APIs without parallel pipeline state creation still use underneath.
            collection.WarmUp().Complete();
#else
            collection.WarmUp();
            Object.Destroy(collection);
#endif
            return true;
        }

#if UNITY_7000_0_OR_NEWER
        static readonly UnityEngine.Rendering.ShaderTagId s_lightModeTag = new UnityEngine.Rendering.ShaderTagId("LightMode");
        static readonly UnityEngine.Rendering.ShaderTagId s_shadowCasterLightMode = new UnityEngine.Rendering.ShaderTagId("ShadowCaster");

        // The warmed 2D programs have one subshader. Its untagged pass is the normal pass and the ShadowCaster pass casts shadows.
        static void AddVariant(UnityEngine.Rendering.GraphicsStateCollection collection, Shader shader, UnityEngine.Rendering.PassType passType,
            params string[] keywords)
        {
            UnityEngine.Rendering.ShaderTagId lightMode = passType == UnityEngine.Rendering.PassType.ShadowCaster
                ? s_shadowCasterLightMode
                : UnityEngine.Rendering.ShaderTagId.none;
            int passCount = shader.GetPassCountInSubshader(0);
            for (int pass = 0; pass < passCount; pass++)
            {
                if (shader.FindPassTagValue(0, pass, s_lightModeTag) != lightMode)
                    continue;
                UnityEngine.Rendering.LocalKeyword[] localKeywords = new UnityEngine.Rendering.LocalKeyword[keywords.Length];
                for (int i = 0; i < keywords.Length; i++)
                    localKeywords[i] = new UnityEngine.Rendering.LocalKeyword(shader, keywords[i]);
                collection.AddVariant(shader, new UnityEngine.Rendering.PassIdentifier(0, (uint)pass), localKeywords);
                return;
            }
        }
#else
        static void AddVariant(ShaderVariantCollection collection, Shader shader, UnityEngine.Rendering.PassType passType, params string[] keywords) =>
            collection.Add(new ShaderVariantCollection.ShaderVariant(shader, passType, keywords));
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#if UNITY_6000_7_OR_NEWER
        [UnityEngine.OnExitingPlayMode]
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
#endif
        static void ResetWarmup()
        {
            s_warmedTiers = 0;
        }
    }
#endif

    /// <summary>
    /// Resolves packaged 2D shaders without allowing a failed platform import to replace
    /// readable source rendering with Unity's magenta error output.
    /// </summary>
    internal static class TextStudio2DShaderResources
    {
        internal static Shader LoadSupported(
            string resourceKey,
            string featureName,
            ref bool warningLogged,
            out string failureReason)
        {
            Shader shader = Resources.Load<Shader>(resourceKey);
            if (IsUsable(shader))
            {
                failureReason = string.Empty;
                return shader;
            }

            failureReason = DescribeFailure(shader, resourceKey);
            // The data tables are released first when Play Mode ends or code reloads. A text that asks for a shader in
            // that window gets none for now. Nothing is wrong with the shader and nothing stays disabled, so this is
            // not reported and does not use up the one warning a real failure gets.
            if (shader != null && TextStudio2DGpuFallbackResources.IsShuttingDown)
                return null;
            if (!warningLogged)
            {
                warningLogged = true;
                Debug.LogWarning(
                    "[TextStudio] " + failureReason + " Text Studio is preserving " +
                    "source rendering and disabling only " + featureName + ".");
            }
            return null;
        }

        internal static bool IsUsable(Shader shader)
        {
            return IsUsable(shader, TextStudio2DGpuFallbackResources.RequiresDataTables(shader));
        }

        // Retained material owners know their shader contract. Passing it avoids allocating
        // Unity's shader-name string on every tick while keeping live device and binding checks.
        internal static bool IsUsable(Shader shader, bool requiresDataTables)
        {
            if (shader == null || !shader.isSupported || shader.passCount <= 0)
                return false;
            return !requiresDataTables || TextStudio2DGpuFallbackResources.EnsureInitialized();
        }

        internal static string DescribeFailure(Shader shader, string resourceKey)
        {
            if (shader == null)
            {
                return "Packaged shader resource '" + resourceKey +
                       "' is missing.";
            }

            if (shader.isSupported &&
                shader.passCount > 0 &&
                TextStudio2DGpuFallbackResources.RequiresDataTables(shader))
            {
                return TextStudio2DGpuFallbackResources.IsSupported
                    ? "Packaged shader resource '" + resourceKey +
                      "' could not establish its safe data-table bindings."
                    : "Packaged shader resource '" + resourceKey +
                      "' requires structured buffers or full-float data textures, and the active graphics device supports neither.";
            }

            if (!TextStudioFeatures.IsAvailable(TextStudioBuildFeatures.Appearance2D))
                return "Packaged shader resource '" + resourceKey +
                       "' has no programs in this build: no text of the build uses a 2D appearance style (Runtime Preparation > " +
                       "Settings > Shown at runtime keeps them for styles your scripts apply).";
            return "Packaged shader resource '" + resourceKey +
                   "' did not compile for the active graphics device.";
        }
    }
}
