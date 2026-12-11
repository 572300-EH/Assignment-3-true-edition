using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TextStudio.BuiltIns;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    internal static class TextStudioMatchingHideAuthoring
    {
        const string UndoName = "Create Matching Hide";

        internal sealed class Draft : IDisposable
        {
            internal readonly TextStudioTypewriterSettings Original;
            internal readonly TextStudioTypewriterSettings Settings;
            internal readonly TextStudioComposedEffectAsset GeneratedEffect;
            readonly string _sourceJson;

            internal Draft(TextStudioTypewriterSettings original, TextStudioTypewriterSettings settings,
                TextStudioComposedEffectAsset generatedEffect)
            {
                Original = original;
                Settings = settings;
                GeneratedEffect = generatedEffect;
                _sourceJson = original.RevealEffect != null ? EditorJsonUtility.ToJson(original.RevealEffect) : null;
            }

            internal bool IsCurrent(TextStudioTypewriterSettings current) =>
                current.Equals(Original) && (_sourceJson == null ||
                    Original.RevealEffect != null && EditorJsonUtility.ToJson(Original.RevealEffect) == _sourceJson);

            public void Dispose()
            {
                if (GeneratedEffect != null && !EditorUtility.IsPersistent(GeneratedEffect))
                    Object.DestroyImmediate(GeneratedEffect);
            }
        }

        internal static string GetOwnerError(Object owner)
        {
            if (owner == null) return "Select one editable Typewriter owner.";
            if (owner is TextStudioText text)
            {
                if (text.UsesBehaviorProfileTypewriter)
                    return "Edit the Behavior Profile directly, or make its Typewriter settings local first.";
                if (text.TypewriterSource != TextStudioTypewriterSource.Inline)
                    return "Convert the Typewriter preset to Inline before creating a local Hide.";
            }
            else if (owner is TextStudioBehaviorProfile profile)
            {
                if (!profile.Provides(TextStudioBehaviorDomain.Typewriter) ||
                    profile.TypewriterSource != TextStudioTypewriterSource.Inline)
                    return "Enable this profile's Typewriter and convert its preset to Inline first.";
            }
            else if (!(owner is TextStudioTypewriterPreset))
                return "Select a Text Studio component, Behavior Profile, or custom Typewriter preset.";
            if (EditorUtility.IsPersistent(owner) && !AssetDatabase.IsOpenForEdit(owner))
                return "The selected asset is read-only. Make an editable custom copy first.";
            return string.Empty;
        }

        internal static bool TryPrepare(TextStudioTypewriterSettings original, out Draft draft, out string error)
        {
            draft = null;
            TextStudioTypewriterSettings settings = original;
            TextStudioComposedEffectAsset generated = null;
            if (original.RevealEffect != null)
            {
                if (!(original.RevealEffect is TextStudioComposedEffectAsset composed))
                {
                    error = "Matching Hide supports finite Composed Effect channels and inline Fade/Size tags. Code Effect assets need an independently authored Hide.";
                    return false;
                }
                if (!TryReverseComposition(composed, out generated, out error)) return false;
                settings.HideEffect = generated;
                settings.HideEffectExpression = string.Empty;
            }
            else
            {
                if (!TryMatchExpression(original.RevealEffectExpression, out string expression, out error)) return false;
                settings.HideEffect = null;
                settings.HideEffectExpression = expression;
            }
            draft = new Draft(original, settings, generated);
            error = string.Empty;
            return true;
        }

        internal static bool TryApply(Object owner, Func<TextStudioTypewriterSettings> read,
            Action<TextStudioTypewriterSettings> write, Draft draft, string assetPath, out string error)
        {
            error = GetOwnerError(owner);
            if (!string.IsNullOrEmpty(error)) return false;
            if (draft == null || !draft.IsCurrent(read()))
            {
                error = "The Typewriter or Reveal effect changed during review. Create a new matching Hide to preview the current settings.";
                return false;
            }
            if (draft.GeneratedEffect != null && !CanCreateAsset(assetPath, out error)) return false;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);
            TextStudioComposedEffectAsset saved = null;
            bool created = false;
            try
            {
                TextStudioTypewriterSettings settings = draft.Settings;
                if (draft.GeneratedEffect != null)
                {
                    saved = Object.Instantiate(draft.GeneratedEffect);
                    saved.hideFlags = HideFlags.None;
                    saved.name = Path.GetFileNameWithoutExtension(assetPath);
                    AssetDatabase.CreateAsset(saved, assetPath);
                    if (!AssetDatabase.Contains(saved)) throw new InvalidOperationException("The Hide effect could not be saved at the selected location.");
                    created = true;
                    Undo.RegisterCreatedObjectUndo(saved, UndoName);
                    settings.HideEffect = saved;
                }
                Undo.RecordObject(owner, UndoName);
                write(settings);
                if (owner is Component component)
                    PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                EditorUtility.SetDirty(owner);
                if (saved != null) AssetDatabase.SaveAssetIfDirty(saved);
                Undo.FlushUndoRecordObjects();
                Undo.CollapseUndoOperations(group);
                error = string.Empty;
                return true;
            }
            catch (Exception exception)
            {
                Undo.FlushUndoRecordObjects();
                Undo.RevertAllDownToGroup(group);
                if (created) AssetDatabase.DeleteAsset(assetPath);
                else if (saved != null) Object.DestroyImmediate(saved);
                error = "Matching Hide was not applied: " + exception.Message;
                return false;
            }
        }

        static bool CanCreateAsset(string path, out string error)
        {
            string normalized = path?.Replace('\\', '/');
            if (string.IsNullOrEmpty(normalized))
            {
                error = "Choose a location for the independent Hide effect, or cancel this review.";
                return false;
            }
            string directory = Path.GetDirectoryName(normalized)?.Replace('\\', '/');
            if (!normalized.StartsWith("Assets/", StringComparison.Ordinal) ||
                normalized.Contains("/../") || !normalized.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) ||
                !AssetDatabase.IsValidFolder(directory) || AssetDatabase.LoadMainAssetAtPath(normalized) != null ||
                File.Exists(normalized))
            {
                error = "Choose a new .asset file inside an existing Assets folder. Existing assets are never replaced.";
                return false;
            }
            error = string.Empty;
            return true;
        }

        static bool TryMatchExpression(string source, out string expression, out string error)
        {
            expression = string.Empty;
            List<TextStudioEffectInvocation> invocations = new List<TextStudioEffectInvocation>();
            if (!TextStudioTransitionStyleUtility.TryParseInvocations(source, invocations, out error)) return false;
            if (invocations.Count == 0)
            {
                error = "Choose a Reveal effect or enter Fade/Size reveal tags first.";
                return false;
            }
            StringBuilder result = new StringBuilder();
            foreach (TextStudioEffectInvocation invocation in invocations)
            {
                bool fade = invocation.EffectId == TextStudioBuiltInEffectIds.Fade;
                bool size = invocation.EffectId == TextStudioBuiltInEffectIds.Size;
                if ((!fade && !size) || invocation.PhaseMask != TextStudioPhaseMask.All ||
                    invocation.TimeOffset != 0f || invocation.HasRange || invocation.Intensity != 1f ||
                    invocation.Parameters.PositionalCount != 0)
                {
                    error = "Matching Hide supports Fade and Size tags without phase, range, timing or intensity overrides. Author other effects separately.";
                    return false;
                }
                foreach (TextStudioNamedTagParameter parameter in invocation.Parameters.Named)
                {
                    string name = parameter.Name.ToLowerInvariant();
                    bool supported = fade
                        ? name == "minalpha" || name == "min" || name == "maxalpha" || name == "max" || name == "color" || name == "c" || name == "mode"
                        : name == "startscale" || name == "start" || name == "a" || name == "amplitude" || name == "endscale" || name == "end" || name == "scale";
                    if (supported) continue;
                    error = "Parameter '" + parameter.Name + "' is not supported by Matching Hide. Keep a separate Hide for timed or extended effects.";
                    return false;
                }
                // These built-ins already reverse their transition endpoints in Disappearance.
                result.Append('<').Append(invocation.EffectId);
                string parameters = TextStudioEffectParameterUtility.BuildRawParameterString(invocation.Parameters.Positional, invocation.Parameters.Named);
                if (parameters.Length > 0) result.Append(' ').Append(parameters);
                result.Append('>');
            }
            expression = result.ToString();
            error = string.Empty;
            return true;
        }

        static bool TryReverseComposition(TextStudioComposedEffectAsset source,
            out TextStudioComposedEffectAsset result, out string error)
        {
            result = null;
            if (source.TagStack.Enabled && !string.IsNullOrWhiteSpace(source.TagStack.OpeningMarkup))
            {
                error = "Composed Effects with a Tag Stack need an independently authored Hide.";
                return false;
            }
            SerializedObject serialized = new SerializedObject(source);
            SerializedProperty layers = serialized.FindProperty("_layers");
            List<AnimationCurve> curves = new List<AnimationCurve>(source.Layers.Count);
            bool hasReveal = false;
            for (int i = 0; i < source.Layers.Count; i++)
            {
                TextStudioCompositionLayer layer = source.Layers[i];
                if (layer == null || !layer.Enabled || (layer.Phases & TextStudioPhaseMask.Reveal) == 0)
                {
                    curves.Add(null);
                    continue;
                }
                hasReveal = true;
                SerializedProperty property = layers.GetArrayElementAtIndex(i);
                TextStudioEffectPlaybackPreset playback = (TextStudioEffectPlaybackPreset)property.FindPropertyRelative("_playback").intValue;
                PhaseParams timing = layer.Timing;
                if (layer.Kind != TextStudioCompositionLayerKind.Channel || layer.UsesRenderProperty ||
                    layer.Channel == TextStudioCompositionChannel.Color ||
                    layer.Phases != TextStudioPhaseMask.Reveal ||
                    playback != TextStudioEffectPlaybackPreset.External && playback != TextStudioEffectPlaybackPreset.Once ||
                    layer.CustomPlayback != null || layer.CustomCurveAsset != null || layer.TimeOffset != 0f ||
                    timing.charOffset != 0f || timing.wordOffset != 0f || timing.lineOffset != 0f || timing.speed != 1f ||
                    layer.Sequence.Spread != 0f && layer.Sequence.Order != TextStudioSequenceOrder.AllAtOnce ||
                    layer.SpatialInfluence.HasEnabledFields)
                {
                    error = "Layer '" + layer.DisplayName + "' needs an independently authored Hide. Matching Hide supports Reveal-only channels with Once/External playback, inline curves and no timing or spatial-field overrides; effect, writing, color and custom renderer layers are excluded.";
                    return false;
                }
                if (!TryGetExactCurve(property, out AnimationCurve curve, out error))
                {
                    error = "Layer '" + layer.DisplayName + "': " + error;
                    return false;
                }
                curves.Add(ReverseCurve(curve));
            }
            if (!hasReveal)
            {
                error = "The Composed Effect has no enabled Reveal layer to match.";
                return false;
            }
            result = Object.Instantiate(source);
            result.hideFlags = HideFlags.HideAndDontSave;
            result.name = source.name + " Matching Hide";
            SerializedObject generated = new SerializedObject(result);
            generated.FindProperty("_id").stringValue = "matchingHide." + Guid.NewGuid().ToString("N");
            generated.FindProperty("_revealActiveBlendDuration").floatValue = 0f;
            SerializedProperty generatedLayers = generated.FindProperty("_layers");
            for (int i = curves.Count - 1; i >= 0; i--)
            {
                if (curves[i] == null)
                {
                    generatedLayers.DeleteArrayElementAtIndex(i);
                    continue;
                }
                SerializedProperty layer = generatedLayers.GetArrayElementAtIndex(i);
                layer.FindPropertyRelative("_phases").intValue = (int)TextStudioPhaseMask.Hide;
                layer.FindPropertyRelative("_curve").intValue = (int)TextStudioEffectCurvePreset.Custom;
                layer.FindPropertyRelative("_customCurve").animationCurveValue = curves[i];
            }
            generated.ApplyModifiedPropertiesWithoutUndo();
            error = string.Empty;
            return true;
        }

        static bool TryGetExactCurve(SerializedProperty layer, out AnimationCurve curve, out string error)
        {
            TextStudioEffectCurvePreset preset = (TextStudioEffectCurvePreset)layer.FindPropertyRelative("_curve").intValue;
            curve = preset switch
            {
                TextStudioEffectCurvePreset.Linear => AnimationCurve.Linear(0f, 0f, 1f, 1f),
                TextStudioEffectCurvePreset.ReverseLinear => AnimationCurve.Linear(0f, 1f, 1f, 0f),
                TextStudioEffectCurvePreset.Hold => AnimationCurve.Constant(0f, 1f, 1f),
                TextStudioEffectCurvePreset.EaseIn => new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f), new Keyframe(1f, 1f, 2f, 2f)),
                TextStudioEffectCurvePreset.EaseOut => new AnimationCurve(new Keyframe(0f, 0f, 2f, 2f), new Keyframe(1f, 1f, 0f, 0f)),
                TextStudioEffectCurvePreset.EaseInOut => AnimationCurve.EaseInOut(0f, 0f, 1f, 1f),
                TextStudioEffectCurvePreset.BackOut => new AnimationCurve(new Keyframe(0f, 0f, 4.70158f, 4.70158f), new Keyframe(1f, 1f, 0f, 0f)),
                TextStudioEffectCurvePreset.Custom => layer.FindPropertyRelative("_customCurve").animationCurveValue,
                _ => null
            };
            if (curve == null || curve.length < 2)
            {
                error = "Use an inline custom curve or Linear, Reverse Linear, Hold, Ease In/Out, Ease In Out or Back Out. Other curve shapes are not approximated.";
                return false;
            }
            foreach (Keyframe key in curve.keys)
            {
                if (float.IsFinite(key.time) && float.IsFinite(key.value) && float.IsFinite(key.inTangent) &&
                    float.IsFinite(key.outTangent) && float.IsFinite(key.inWeight) && float.IsFinite(key.outWeight)) continue;
                error = "The curve contains a discontinuous or non-finite key. Author its Hide separately.";
                return false;
            }
            error = string.Empty;
            return true;
        }

        internal static AnimationCurve ReverseCurve(AnimationCurve source)
        {
            Keyframe[] keys = source.keys;
            Keyframe[] reversed = new Keyframe[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                Keyframe key = keys[keys.Length - i - 1];
                reversed[i] = new Keyframe(1f - key.time, key.value, -key.outTangent, -key.inTangent, key.outWeight, key.inWeight)
                {
                    weightedMode = (key.weightedMode & WeightedMode.In) != 0 ? WeightedMode.Out : WeightedMode.None
                };
                if ((key.weightedMode & WeightedMode.Out) != 0) reversed[i].weightedMode |= WeightedMode.In;
            }
            return new AnimationCurve(reversed) { preWrapMode = source.postWrapMode, postWrapMode = source.preWrapMode };
        }
    }
}
