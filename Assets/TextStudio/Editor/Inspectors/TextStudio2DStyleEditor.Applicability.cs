using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    internal sealed partial class TextStudio2DStyleEditor
    {
        static void AddApplicableTreatmentChildren(VisualElement parent, SerializedProperty spec, TextStudio2DLayerKind kind, bool surface = false)
        {
            SerializedProperty child = spec.Copy();
            SerializedProperty end = child.GetEndProperty();
            bool enter = true;
            while (child.NextVisible(enter) && !SerializedProperty.EqualContents(child, end))
            {
                enter = false;
                if (child.depth != spec.depth + 1) continue;
                string fieldName = child.name;
                if (surface && fieldName == "_preservesNativeAppearance") continue;
                if (surface && (fieldName == "_colorFace" || fieldName == "_rendering" || fieldName == "_join" || fieldName == "_miterLimit" ||
                    fieldName == "_dashPattern" || fieldName == "_dashOffset" || fieldName == "_dashCap" || fieldName == "_continueAcrossContours")) continue;
                VisualElement field;
                if (fieldName == "_halftoneSizeRamp")
                {
                    PropertyField ramp = CreateField(child.Copy(), "Dot Size Ramp", null);
                    SerializedProperty enabled = child.FindPropertyRelative("_enabled");
                    void RefreshRamp() => ramp.Query<PropertyField>().ForEach(parameter =>
                    {
                        if (parameter != ramp && parameter.bindingPath != null && !parameter.bindingPath.EndsWith("._enabled"))
                            parameter.style.display = enabled.boolValue ? DisplayStyle.Flex : DisplayStyle.None;
                    });
                    ramp.TrackPropertyValue(enabled, _ => RefreshRamp());
                    ramp.RegisterCallback<GeometryChangedEvent>(_ => RefreshRamp());
                    RefreshRamp();
                    field = ramp;
                }
                else if (fieldName == "_reflection" && kind == TextStudio2DLayerKind.MaterialResponse)
                    field = CreateReflectionMapFields(child.Copy());
                else if (fieldName == "_detailNormal" && kind == TextStudio2DLayerKind.MaterialResponse)
                    field = CreateMaterialNormalFields(child.Copy());
                else if (fieldName == "_mapping" && kind == TextStudio2DLayerKind.AnimatedEffect)
                    field = CreateAnimatedMappingField(spec);
                else field = CreateField(child.Copy(), Nicify(fieldName), null);
                parent.Add(field);
                void Refresh() => field.style.display = TreatmentFieldApplies(spec, kind, fieldName) ? DisplayStyle.Flex : DisplayStyle.None;
                field.TrackSerializedObjectValue(spec.serializedObject, _ => Refresh());
                Refresh();
            }
        }

        static VisualElement CreateReflectionMapFields(SerializedProperty reflection)
        {
            Foldout foldout = CreateGroupFoldout("HDR Reflection", "material-reflection-" + reflection.propertyPath, false);
            SerializedProperty map = reflection.FindPropertyRelative("_map");
            SerializedProperty strength = reflection.FindPropertyRelative("_strength");
            foldout.Add(CreateField(map, "Octahedral Map", null));
            foldout.Add(CreateField(strength, "Strength", null));
            HelpBox guidance = new HelpBox("Use a square octahedral map in linear, uncompressed RGBA Half.",
                HelpBoxMessageType.Info);
            foldout.Add(guidance);

            Foldout convert = CreateGroupFoldout("Convert a Cubemap", "cubemap-reflection-" + reflection.propertyPath, false);
            ObjectField source = new ObjectField("HDR Cubemap")
            {
                objectType = typeof(UnityEngine.Cubemap),
                allowSceneObjects = false
            };
            HelpBox status = new HelpBox("Choose an HDR Cubemap and save a reusable map in this project.", HelpBoxMessageType.Info);
            Button save = new Button(SaveAndAssign) { text = "Save and Assign Reflection Map" };
            convert.Add(source);
            convert.Add(save);
            convert.Add(status);
            foldout.Add(convert);

            void RefreshMap()
            {
                bool invalid = !map.hasMultipleDifferentValues && map.objectReferenceValue is UnityEngine.Texture2D texture &&
                    !TextStudio2DReflectionSpec.IsSupportedMap(texture);
                guidance.messageType = invalid ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info;
            }

            void RefreshSource()
            {
                var cubemap = source.value as UnityEngine.Cubemap;
                string error = reflection.serializedObject.isEditingMultipleObjects
                    ? "Select one style to convert and assign a Cubemap."
                    : TextStudio2DReflectionMapAuthoring.GetSourceError(cubemap);
                save.SetEnabled(error == null);
                status.text = error ?? "Save a reusable reflection map in this project.";
                status.messageType = error != null && cubemap != null ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info;
            }

            void SaveAndAssign()
            {
                if (source.value is not UnityEngine.Cubemap cubemap || reflection.serializedObject.isEditingMultipleObjects)
                    return;
                string path = EditorUtility.SaveFilePanelInProject("Save HDR Reflection Map", cubemap.name + " Reflection",
                    "asset", "Choose a location for the reusable reflection map.");
                if (string.IsNullOrEmpty(path)) return;

                const string undoName = "Assign HDR Reflection Map";
                Undo.IncrementCurrentGroup();
                int group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName(undoName);
                bool created = false;
                try
                {
                    SerializedObject owner = reflection.serializedObject;
                    string mapPath = map.propertyPath;
                    string strengthPath = strength.propertyPath;
                    UnityEngine.Texture2D texture = TextStudio2DReflectionMapAuthoring.SaveAsset(cubemap, path);
                    created = true;
                    Undo.RegisterCreatedObjectUndo(texture, undoName);
                    owner.UpdateIfRequiredOrScript();
                    SerializedProperty currentMap = owner.FindProperty(mapPath);
                    SerializedProperty currentStrength = owner.FindProperty(strengthPath);
                    if (currentMap == null || currentStrength == null)
                        throw new InvalidOperationException("The Material Response changed. Select the reflection field and try again.");
                    bool firstMap = currentMap.objectReferenceValue == null;
                    currentMap.objectReferenceValue = texture;
                    if (firstMap && currentStrength.floatValue == 0f) currentStrength.floatValue = 1f;
                    owner.ApplyModifiedProperties();
                    Undo.FlushUndoRecordObjects();
                    Undo.CollapseUndoOperations(group);
                    EditorGUIUtility.PingObject(texture);
                    status.text = "Saved and assigned " + texture.name + ".";
                    status.messageType = HelpBoxMessageType.Info;
                }
                catch (Exception exception)
                {
                    Undo.FlushUndoRecordObjects();
                    Undo.RevertAllDownToGroup(group);
                    if (created) AssetDatabase.DeleteAsset(path);
                    status.text = exception.Message;
                    status.messageType = HelpBoxMessageType.Error;
                }
            }

            foldout.TrackPropertyValue(map, _ => RefreshMap());
            source.RegisterValueChangedCallback(_ => RefreshSource());
            RefreshMap();
            RefreshSource();
            return foldout;
        }

        static VisualElement CreateMaterialNormalFields(SerializedProperty detail)
        {
            Foldout foldout = CreateGroupFoldout("Normal Map", "material-normal-" + detail.propertyPath, false);
            foldout.name = "ts-material-normal-map";
            SerializedProperty texture = detail.FindPropertyRelative("_texture");
            SerializedProperty encoding = detail.FindPropertyRelative("_encoding");
            foldout.Add(CreateField(texture, "Texture", null));

            VisualElement parameters = new VisualElement { name = "ts-material-normal-parameters" };
            parameters.Add(CreateField(encoding, "Encoding", null));
            parameters.Add(CreateField(detail.FindPropertyRelative("_strength"), "Strength", null));
            parameters.Add(CreateField(detail.FindPropertyRelative("_scale"), "Scale", null));
            parameters.Add(CreateField(detail.FindPropertyRelative("_offset"), "Offset", null));
            parameters.Add(CreateField(detail.FindPropertyRelative("_angle"), "Rotation", null));
            HelpBox guidance = new HelpBox(string.Empty, HelpBoxMessageType.Warning);
            parameters.Add(guidance);
            foldout.Add(parameters);

            void Refresh()
            {
                bool hasTexture = texture.objectReferenceValue != null;
                parameters.style.display = hasTexture || texture.hasMultipleDifferentValues
                    ? DisplayStyle.Flex : DisplayStyle.None;
                guidance.style.display = DisplayStyle.None;
                if (!hasTexture || texture.hasMultipleDifferentValues || encoding.hasMultipleDifferentValues)
                    return;

                string path = AssetDatabase.GetAssetPath(texture.objectReferenceValue);
                if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                    return;

                bool unityEncoding = encoding.intValue == (int)TextStudio2DNormalMapEncoding.UnityNormalMap;
                bool normalImport = importer.textureType == TextureImporterType.NormalMap;
                if (unityEncoding == normalImport && (normalImport || !importer.sRGBTexture))
                    return;

                guidance.text = normalImport
                    ? "Choose Unity Normal Map encoding for this texture."
                    : unityEncoding
                        ? "Import this texture as a Normal Map, or use Linear RGB with sRGB disabled."
                        : "Disable sRGB on this texture to use Linear RGB normals.";
                guidance.style.display = DisplayStyle.Flex;
            }

            foldout.TrackPropertyValue(texture, _ => Refresh());
            foldout.TrackPropertyValue(encoding, _ => Refresh());
            Refresh();
            return foldout;
        }

        static VisualElement CreateAnimatedMappingField(SerializedProperty spec)
        {
            SerializedObject serialized = spec.serializedObject;
            string mappingPath = spec.FindPropertyRelative("_mapping").propertyPath;
            string kindPath = spec.FindPropertyRelative("_kind").propertyPath;
            TextStudio2DMappingSpace[] mappings = (TextStudio2DMappingSpace[])Enum.GetValues(typeof(TextStudio2DMappingSpace));
            VisualElement container = new VisualElement();
            DropdownField dropdown = new DropdownField("Mapping") { name = "ts-animated-effect-mapping" };
            dropdown.AddToClassList("ts-property-field");
            dropdown.AddToClassList(BaseField<string>.alignedFieldUssClassName);
            HelpBox warning = new HelpBox(string.Empty, HelpBoxMessageType.Warning);
            container.Add(dropdown);
            container.Add(warning);
            bool requiresPostProcess = false;

            void Refresh()
            {
                serialized.UpdateIfRequiredOrScript();
                SerializedProperty mapping = serialized.FindProperty(mappingPath);
                SerializedProperty effectKind = serialized.FindProperty(kindPath);
                if (mapping == null || effectKind == null) return;
                requiresPostProcess = TextStudio2DAnimatedEffectUtility.RequiresPostProcess((TextStudio2DAnimatedEffectKind)effectKind.intValue);
                bool unsupported = !TextStudioVisualPrimitiveMath.SupportsMapping((TextStudio2DMappingSpace)mapping.intValue, requiresPostProcess);

                List<string> choices = new List<string>();
                foreach (TextStudio2DMappingSpace choice in mappings)
                    if (TextStudioVisualPrimitiveMath.SupportsMapping(choice, requiresPostProcess)) choices.Add(choice.ToString());
                dropdown.choices = choices;
                TextStudio2DMappingSpace current = (TextStudio2DMappingSpace)mapping.intValue;
                dropdown.SetValueWithoutNotify(current + (TextStudioVisualPrimitiveMath.SupportsMapping(current, requiresPostProcess) ? string.Empty : " (Unsupported)"));
                dropdown.tooltip = requiresPostProcess
                    ? "Image effects support Glyph and Text mapping. Changing the mapping preserves the effect's other settings."
                    : "Choose the coordinate frame for the treatment. Range uses the layer's selected text.";
                warning.text = requiresPostProcess
                    ? "An image effect uses an unsupported mapping. Choose Glyph or Text to restore its appearance."
                    : "An effect uses an unsupported mapping. Choose a valid mapping to restore its appearance.";
                warning.style.display = unsupported ? DisplayStyle.Flex : DisplayStyle.None;
            }

            dropdown.RegisterValueChangedCallback(evt =>
            {
                if (!Enum.TryParse(evt.newValue, out TextStudio2DMappingSpace chosen)) return;
                Refresh();
                if (!TextStudioVisualPrimitiveMath.SupportsMapping(chosen, requiresPostProcess)) return;
                SerializedProperty mapping = serialized.FindProperty(mappingPath);
                if (mapping == null) return;
                mapping.intValue = (int)chosen;
                serialized.ApplyModifiedProperties();
                Refresh();
            });
            container.TrackSerializedObjectValue(serialized, _ => Refresh());
            Refresh();
            return container;
        }

        // These predicates mirror the native SDF and Hero post-process branches, not preset values.
        internal static bool TreatmentFieldApplies(SerializedProperty spec, TextStudio2DLayerKind layer, string field)
        {
            if (layer == TextStudio2DLayerKind.GraphicEffect)
            {
                TextStudio2DGraphicEffectKind kind = (TextStudio2DGraphicEffectKind)spec.FindPropertyRelative("_kind").intValue;
                bool noise = kind is TextStudio2DGraphicEffectKind.Grain or TextStudio2DGraphicEffectKind.Duotone or TextStudio2DGraphicEffectKind.Distress or TextStudio2DGraphicEffectKind.InkBleed;
                bool pattern = noise || kind is TextStudio2DGraphicEffectKind.Halftone or TextStudio2DGraphicEffectKind.StencilCutout or TextStudio2DGraphicEffectKind.PrismaticEdge or TextStudio2DGraphicEffectKind.EngravedLine;
                bool ramp = kind == TextStudio2DGraphicEffectKind.Halftone && spec.FindPropertyRelative("_halftoneSizeRamp._enabled").boolValue;
                return field switch
                {
                    "_mapping" or "_scale" => pattern,
                    "_detail" => noise,
                    "_seed" => noise || kind == TextStudio2DGraphicEffectKind.PrismaticEdge,
                    "_angle" => kind is TextStudio2DGraphicEffectKind.Halftone or TextStudio2DGraphicEffectKind.Duotone or TextStudio2DGraphicEffectKind.Letterpress or TextStudio2DGraphicEffectKind.StencilCutout or TextStudio2DGraphicEffectKind.PrismaticEdge or TextStudio2DGraphicEffectKind.EngravedLine,
                    "_offset" => kind is TextStudio2DGraphicEffectKind.StickerPlate or TextStudio2DGraphicEffectKind.CmykOffset or TextStudio2DGraphicEffectKind.RgbSeparation,
                    "_intensity" => !ramp,
                    "_width" => !ramp && kind is not (TextStudio2DGraphicEffectKind.Grain or TextStudio2DGraphicEffectKind.Duotone or TextStudio2DGraphicEffectKind.Distress or TextStudio2DGraphicEffectKind.CmykOffset or TextStudio2DGraphicEffectKind.RgbSeparation),
                    "_softness" => kind is not (TextStudio2DGraphicEffectKind.Grain or TextStudio2DGraphicEffectKind.Duotone or TextStudio2DGraphicEffectKind.CmykOffset or TextStudio2DGraphicEffectKind.RgbSeparation),
                    "_halftoneSizeRamp" => kind == TextStudio2DGraphicEffectKind.Halftone,
                    _ => true
                };
            }
            if (layer == TextStudio2DLayerKind.AnimatedEffect)
            {
                TextStudio2DAnimatedEffectKind kind = (TextStudio2DAnimatedEffectKind)spec.FindPropertyRelative("_kind").intValue;
                return field switch
                {
                    "_scale" => kind is TextStudio2DAnimatedEffectKind.Shimmer or TextStudio2DAnimatedEffectKind.BurningEdge or TextStudio2DAnimatedEffectKind.ElectricOutline or TextStudio2DAnimatedEffectKind.GlitchDisplacement or TextStudio2DAnimatedEffectKind.HeatHaze or TextStudio2DAnimatedEffectKind.LiquidWarp or TextStudio2DAnimatedEffectKind.PixelDissolve,
                    "_width" => kind is not (TextStudio2DAnimatedEffectKind.Shimmer or TextStudio2DAnimatedEffectKind.GlitchDisplacement or TextStudio2DAnimatedEffectKind.HeatHaze or TextStudio2DAnimatedEffectKind.LiquidWarp or TextStudio2DAnimatedEffectKind.EchoTrails),
                    "_softness" => kind is not (TextStudio2DAnimatedEffectKind.HeatHaze or TextStudio2DAnimatedEffectKind.LiquidWarp or TextStudio2DAnimatedEffectKind.EchoTrails),
                    "_amplitude" => kind != TextStudio2DAnimatedEffectKind.LightSweep,
                    "_frequency" => kind is not (TextStudio2DAnimatedEffectKind.LightSweep or TextStudio2DAnimatedEffectKind.EchoTrails or TextStudio2DAnimatedEffectKind.ProgressiveBlurFocus),
                    "_direction" => kind != TextStudio2DAnimatedEffectKind.PixelDissolve,
                    "_seed" => kind is TextStudio2DAnimatedEffectKind.Shimmer or TextStudio2DAnimatedEffectKind.BurningEdge or TextStudio2DAnimatedEffectKind.ElectricOutline or TextStudio2DAnimatedEffectKind.PixelDissolve,
                    "_historyFrames" => kind == TextStudio2DAnimatedEffectKind.EchoTrails,
                    _ => true
                };
            }
            if (layer == TextStudio2DLayerKind.MaterialResponse && field == "_seed")
                return spec.FindPropertyRelative("_kind").intValue == (int)TextStudio2DMaterialResponseKind.Ice ||
                    spec.FindPropertyRelative("_iridescence").floatValue > 0 || spec.FindPropertyRelative("_sparkle").floatValue > 0;
            return true;
        }
    }
}
