using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;

namespace TextStudio.Editor
{
    /// <summary>
    /// 2D appearance styles render with the field, Hero and style decoration shaders. A build whose content has no 2D
    /// appearance, no 2D style asset and no script that creates one leaves the feature out.
    /// </summary>
    internal sealed class TextStudio2DAppearanceFeature : TextStudioFeatureDefinition
    {
        internal override string Id => TextStudioBuildFeatures.Appearance2D;
        internal override string Label => "2D appearance styles";
        internal override string Description => "Field, Hero and decoration shaders of 2D appearance styles. Without them, texts keep their plain TextMeshPro rendering.";
        internal override string AssetGuid => "2a6d4c81e9f34b57a0c3d5e7f9b1a246";
        internal override bool UsedBy(TextStudioText text, IReadOnlyList<string> known) => !text.ActiveAppearanceSettings.IsEmpty;
        internal override bool UsedBy(UnityEngine.Object content, IReadOnlyList<string> strings) => content is TextStudio2DStyleAsset;
    }

    /// <summary>
    /// Compiles no program of the 2D appearance shaders when the player build leaves out 2D appearance. They stay loadable
    /// Resources but report unsupported, so a text that unexpectedly asks for one keeps its source rendering with a warning.
    /// </summary>
    internal sealed class TextStudio2DAppearanceShaderStripping : IPreprocessShaders
    {
        internal static readonly string[] AppearanceShaderKeys =
        {
            TextStudio2DResourceKeys.FieldShader,
            TextStudio2DResourceKeys.FieldCanvasShader,
            TextStudio2DResourceKeys.FieldOverlayShader,
            TextStudio2DResourceKeys.FieldUniformShader,
            TextStudio2DResourceKeys.FieldUniformCanvasShader,
            TextStudio2DResourceKeys.StyleDecorationShader,
            TextStudio2DResourceKeys.HeroLayerShader,
            TextStudio2DResourceKeys.HeroEffectsShader,
            TextStudio2DResourceKeys.HeroOutputShader,
            TextStudio2DResourceKeys.HeroOutputCanvasShader
        };

        HashSet<Shader> _appearanceShaders;

        public int callbackOrder => 0;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (data.Count == 0 || !TextStudioFeaturePreparation.LeavesOutOfCurrentBuild(TextStudioBuildFeatures.Appearance2D)) return;
            if (_appearanceShaders == null)
            {
                _appearanceShaders = new HashSet<Shader>();
                foreach (string key in AppearanceShaderKeys)
                {
                    Shader appearance = Resources.Load<Shader>(key);
                    if (appearance != null) _appearanceShaders.Add(appearance);
                }
            }
            if (_appearanceShaders.Contains(shader)) data.Clear();
        }
    }
}
