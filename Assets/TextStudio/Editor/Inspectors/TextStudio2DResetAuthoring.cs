using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    internal static class TextStudio2DResetAuthoring
    {
        internal static string Specification(TextStudio2DLayerKind kind) => kind switch
        {
            TextStudio2DLayerKind.Fill => "_fill",
            TextStudio2DLayerKind.Stroke => "_stroke",
            TextStudio2DLayerKind.InnerShadow or TextStudio2DLayerKind.OuterShadow => "_shadow",
            TextStudio2DLayerKind.InnerGlow or TextStudio2DLayerKind.OuterGlow => "_glow",
            TextStudio2DLayerKind.Bevel => "_bevel",
            TextStudio2DLayerKind.FauxDepth => "_fauxDepth",
            TextStudio2DLayerKind.Decoration => "_decoration",
            TextStudio2DLayerKind.Mask => "_mask",
            TextStudio2DLayerKind.MaterialResponse => "_materialResponse",
            TextStudio2DLayerKind.GraphicEffect => "_graphicEffect",
            TextStudio2DLayerKind.AnimatedEffect => "_animatedEffect",
            TextStudio2DLayerKind.ColorAdjustment or TextStudio2DLayerKind.CompositeAdjustment => "_colorAdjustment",
            _ => string.Empty
        };

        internal static bool CanReset(SerializedProperty target, string relativePath)
        {
            if (target == null || target.serializedObject.isEditingMultipleObjects || string.IsNullOrEmpty(relativePath)) return false;
            SerializedProperty kindProperty = target.FindPropertyRelative("_kind");
            if (kindProperty == null || target.FindPropertyRelative("_itemId") == null) return false;
            TextStudio2DLayerKind kind = (TextStudio2DLayerKind)kindProperty.intValue;
            if (relativePath == "_opacity" || relativePath == "_blendMode" || relativePath == "_participatesInAnimatedTint") return true;
            string root = relativePath.Split('.')[0];
            if (root != "_paint" && root != Specification(kind)) return false;
            if (target.FindPropertyRelative(relativePath) == null) return false;
            foreach (string part in relativePath.Split('.'))
            {
                if (part == "_kind" || part == "_shape" || part == "_mode" || part == "_sourceItemId" ||
                    part == "_surfaceTreatments" || part == "_customPoints" || part == "_surfaceSelection" ||
                    part == "_source" || part == "_useSource" || part == "_overrides" ||
                    part == "_texture" || part == "_resourceId") return false;
            }
            if (root != "_paint") return true;
            SerializedProperty paint = target.FindPropertyRelative("_paint");
            if (paint.FindPropertyRelative("_source").objectReferenceValue == null) return true;
            if (relativePath == "_paint") return true;
            string field = relativePath.Substring("_paint.".Length).Split('.')[0];
            TextStudio2DPaintOverrides required = field switch
            {
                "_mapping" or "_rangeMapping" => TextStudio2DPaintOverrides.Mapping,
                "_color" => TextStudio2DPaintOverrides.Tint,
                "_angle" or "_center" or "_scale" or "_offset" => TextStudio2DPaintOverrides.Transform,
                "_spread" => TextStudio2DPaintOverrides.Spread,
                "_gradientDither" => TextStudio2DPaintOverrides.GradientDither,
                "_textureFit" => TextStudio2DPaintOverrides.TextureFit,
                "_distanceDomain" or "_distanceRange" => TextStudio2DPaintOverrides.Distance,
                _ => TextStudio2DPaintOverrides.None
            };
            return required != TextStudio2DPaintOverrides.None &&
                ((TextStudio2DPaintOverrides)paint.FindPropertyRelative("_overrides").intValue & required) != 0;
        }

        internal static string ParameterScope(string relativePath)
        {
            int array = relativePath.IndexOf(".Array.", StringComparison.Ordinal);
            if (array >= 0) return relativePath.Substring(0, array);
            return relativePath;
        }

        internal static bool ResetsRadiusRange(string relativePath) =>
            relativePath == "_graphicEffect._halftoneSizeRamp._minimumRadius" ||
            relativePath == "_graphicEffect._halftoneSizeRamp._maximumRadius";

        internal static void Reset(SerializedProperty target, string relativePath = null)
        {
            if (target == null || target.serializedObject.isEditingMultipleObjects) return;
            if (relativePath != null && !CanReset(target, relativePath)) return;
            TextStudio2DResetDefaults holder = ScriptableObject.CreateInstance<TextStudio2DResetDefaults>();
            holder.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                TextStudio2DLayerKind kind = (TextStudio2DLayerKind)target.FindPropertyRelative("_kind").intValue;
                TextStudio2DLayer defaults = TextStudio2DLayerDefaults.Create(kind);
                if (kind == TextStudio2DLayerKind.MaterialResponse)
                    defaults = TextStudio2DLayer.CreateMaterialResponse(defaults.DisplayName,
                        TextStudio2DMaterialResponseSpec.Preset(((TextStudio2DMaterialResponseSpec)target.FindPropertyRelative("_materialResponse").boxedValue).Kind));
                else if (kind == TextStudio2DLayerKind.GraphicEffect)
                    defaults = TextStudio2DLayer.CreateGraphicEffect(defaults.DisplayName,
                        TextStudio2DGraphicEffectSpec.Preset(((TextStudio2DGraphicEffectSpec)target.FindPropertyRelative("_graphicEffect").boxedValue).Kind));
                else if (kind == TextStudio2DLayerKind.AnimatedEffect)
                    defaults = TextStudio2DLayer.CreateAnimatedEffect(defaults.DisplayName,
                        TextStudio2DAnimatedEffectSpec.Preset(((TextStudio2DAnimatedEffectSpec)target.FindPropertyRelative("_animatedEffect").boxedValue).Kind));
                else if (TextStudio2DColorAdjustmentUtility.IsAdjustment(kind) &&
                    ((TextStudio2DColorAdjustmentSpec)target.FindPropertyRelative("_colorAdjustment").boxedValue).Mode == TextStudio2DColorAdjustmentMode.Matrix)
                    defaults = TextStudio2DLayer.CreateColorAdjustment(defaults.DisplayName, defaults.ColorAdjustment.Resolve());
                defaults = defaults.WithPaint(DefaultPaint((TextStudio2DPaint)target.FindPropertyRelative("_paint").boxedValue, defaults.Paint));
                holder.Layer = defaults;
                using SerializedObject serializedDefaults = new SerializedObject(holder);
                SerializedProperty source = serializedDefaults.FindProperty("Layer");
                if (relativePath == null)
                {
                    Copy(target, source, "_opacity");
                    Copy(target, source, "_blendMode");
                    Copy(target, source, "_participatesInAnimatedTint");
                    Copy(target, source, "_paint");
                    string specification = Specification(kind);
                    if (!string.IsNullOrEmpty(specification)) Copy(target, source, specification);
                }
                else if (ResetsRadiusRange(relativePath))
                {
                    // These two values form one valid range; resetting either endpoint alone can invert it.
                    Copy(target, source, "_graphicEffect._halftoneSizeRamp._minimumRadius");
                    Copy(target, source, "_graphicEffect._halftoneSizeRamp._maximumRadius");
                }
                else Copy(target, source, relativePath);
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        static void Copy(SerializedProperty target, SerializedProperty defaults, string relativePath)
        {
            if (!CanReset(target, relativePath)) return;
            SerializedProperty destination = target.FindPropertyRelative(relativePath);
            SerializedProperty source = defaults.FindPropertyRelative(relativePath);
            if (source == null) return;
            if (source.isArray && source.propertyType != SerializedPropertyType.String)
            {
                destination.arraySize = source.arraySize;
                for (int i = 0; i < source.arraySize; i++)
                    destination.GetArrayElementAtIndex(i).boxedValue = source.GetArrayElementAtIndex(i).boxedValue;
            }
            else if (source.propertyType == SerializedPropertyType.Generic)
            {
                SerializedProperty child = source.Copy();
                SerializedProperty end = child.GetEndProperty();
                bool enterChildren = true;
                while (child.NextVisible(enterChildren) && !SerializedProperty.EqualContents(child, end))
                {
                    enterChildren = false;
                    Copy(target, defaults, relativePath + "." + child.name);
                }
            }
            else destination.boxedValue = source.boxedValue;
        }

        static TextStudio2DPaint DefaultPaint(TextStudio2DPaint current, TextStudio2DPaint defaults)
        {
            TextStudioGradientRecipe recipe = TextStudioGradientCatalog.GetDefault(current.Kind);
            if (recipe != null)
            {
                return current.Kind == TextStudio2DPaintKind.FourCornerGradient
                    ? TextStudio2DPaint.FourCorner(TextStudio2DMappingSpace.Glyph, recipe.FourCorner)
                    : TextStudio2DPaint.Gradient(current.Kind, TextStudio2DMappingSpace.Glyph, recipe.CopyStops(), recipe.Angle, recipe.Center, recipe.Scale, recipe.Offset);
            }
            return current.Kind switch
            {
                TextStudio2DPaintKind.DistanceGradient => TextStudio2DPaint.DistanceGradient(defaults.DistanceDomain,
                    TextStudioGradientCatalog.GetDefault(TextStudio2DPaintKind.LinearGradient).CopyStops(), defaults.DistanceRange),
                TextStudio2DPaintKind.Texture => TextStudio2DPaint.TexturePaint(current.Texture, current.ResourceId),
                TextStudio2DPaintKind.Pattern => TextStudio2DPaint.PatternPaint(current.Texture, current.ResourceId),
                TextStudio2DPaintKind.ProceduralNoise => TextStudio2DPaint.Noise(defaults.Color, defaults.NoiseScale, defaults.NoiseDetail, defaults.NoiseSeed),
                _ => defaults
            };
        }
    }

    internal sealed class TextStudio2DResetDefaults : ScriptableObject
    {
        public TextStudio2DLayer Layer;
    }
}
