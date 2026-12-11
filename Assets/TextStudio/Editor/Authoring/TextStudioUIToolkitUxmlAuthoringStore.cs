using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    internal interface IUIToolkitUxmlAuthoringStore
    {
        bool IsAvailable { get; }
        string Guidance { get; }
        string Text { get; }
        string ElementName { get; }
        SerializedProperty TextProperty { get; }
        IReadOnlyList<string> GetElementNames();
        bool TrySetText(string text, string undoName);
        bool TrySetElementName(string elementName, string undoName);
    }

    internal sealed class TextStudioUIToolkitUxmlAuthoringStore : IUIToolkitUxmlAuthoringStore
    {
        const string BindingPathMarker = "bindings.Array.data[";
        const string PropertiesPathMarker = "m_Properties.Array.data[";
        const string SerializedDataMarker = "m_SerializedData.";
        const string TextAttributeName = "text";
        // Newer Unity versions store the UXML text attribute separately from the runtime text property.
        const string TextUxmlFieldName = "textUXML";
        // UI Builder's Add Binding window edits a "(Binding Copy)" of the document and transfers only the new binding.
        const string UIBuilderBindingCopySuffix = "(Binding Copy)";
        const string DefaultElementName = "text-studio-label";
        const int MaxElementNameStemLength = 24;

        readonly SerializedObject _serializedObject;
        readonly string _ownerPrefix;
        readonly string _ownerTextPath;
        readonly string _guidance;
        SerializedObject _documentObject;

        public TextStudioUIToolkitUxmlAuthoringStore(SerializedProperty bindingProperty)
        {
            _serializedObject = bindingProperty?.serializedObject;
            if (bindingProperty == null ||
                !TryBuildOwnerPrefix(bindingProperty.propertyPath, out _ownerPrefix))
            {
                _guidance =
                    "Edit Label Text in the main UI Builder Inspector. This Unity version's owner serialization layout was not recognized.";
                return;
            }

            SerializedProperty text = _serializedObject.FindProperty(_ownerPrefix + TextAttributeName) ??
                                      _serializedObject.FindProperty(_ownerPrefix + TextUxmlFieldName);
            if (text == null || text.propertyType != SerializedPropertyType.String)
            {
                _guidance =
                    "Edit Label Text in the main UI Builder Inspector. The owning Label text could not be resolved safely.";
                return;
            }

            _ownerTextPath = text.propertyPath;
            _guidance = string.Empty;
        }

        public bool IsAvailable => TextProperty != null;
        public string Guidance => _guidance;
        public string Text => TextProperty?.stringValue ?? string.Empty;
        public string OwnerPrefix => _ownerPrefix ?? string.Empty;

        /// <summary>True when this store edits UI Builder's Add Binding copy, whose Label attributes are discarded.</summary>
        public bool EditsBindingCopy => IsUIBuilderBindingCopy(_serializedObject?.targetObject);

        public string ElementName
        {
            get
            {
                if (_serializedObject == null || string.IsNullOrEmpty(_ownerPrefix))
                    return string.Empty;
                SerializedProperty property = _serializedObject.FindProperty(_ownerPrefix + "name");
                return property?.stringValue ?? string.Empty;
            }
        }

        public SerializedProperty TextProperty
        {
            get
            {
                if (_serializedObject == null || string.IsNullOrEmpty(_ownerTextPath))
                    return null;
                return _serializedObject.FindProperty(_ownerTextPath);
            }
        }

        public IReadOnlyList<string> GetElementNames()
        {
            return CollectNamedElementNames(_serializedObject);
        }

        /// <summary>
        /// Mirrors Label edits into the document a canvas was cloned from while this store edits a copy of it.
        /// The document must share the copy's serialized layout.
        /// </summary>
        public void SetDocumentMirror(SerializedObject documentObject)
        {
            _documentObject = documentObject != null &&
                              !ReferenceEquals(documentObject.targetObject, _serializedObject?.targetObject)
                ? documentObject
                : null;
        }

        public bool TrySetText(string text, string undoName)
        {
            return TrySetOwnerString(
                _ownerTextPath,
                text,
                string.IsNullOrWhiteSpace(undoName) ? "Edit Text Studio Markup" : undoName);
        }

        public bool TrySetElementName(string elementName, string undoName)
        {
            return !string.IsNullOrEmpty(_ownerPrefix) &&
                   TrySetOwnerString(
                       _ownerPrefix + "name",
                       elementName,
                       string.IsNullOrWhiteSpace(undoName) ? "Name Text Studio Label" : undoName);
        }

        bool TrySetOwnerString(string propertyPath, string value, string undoName)
        {
            if (string.IsNullOrEmpty(propertyPath) ||
                !TryWriteString(_serializedObject, propertyPath, value, undoName, out bool applied))
            {
                return false;
            }

            if (_documentObject != null)
                TryWriteString(_documentObject, propertyPath, value, undoName, out _);

            SerializedProperty written = _serializedObject.FindProperty(propertyPath);
            return applied ||
                   written != null &&
                   string.Equals(written.stringValue, value ?? string.Empty, StringComparison.Ordinal);
        }

        static bool TryWriteString(
            SerializedObject serializedObject,
            string propertyPath,
            string value,
            string undoName,
            out bool applied)
        {
            applied = false;
            SerializedProperty property = serializedObject?.FindProperty(propertyPath);
            if (property == null || property.propertyType != SerializedPropertyType.String)
                return false;

            UnityEngine.Object[] targets = serializedObject.targetObjects;
            Undo.RecordObjects(targets, undoName);
            serializedObject.UpdateIfRequiredOrScript();
            property = serializedObject.FindProperty(propertyPath);
            if (property == null)
                return false;

            property.stringValue = value ?? string.Empty;
            MarkAttributeOverridden(serializedObject, propertyPath);
            WriteUxmlAttribute(serializedObject, propertyPath, value);
            applied = serializedObject.ApplyModifiedProperties();
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] != null)
                    EditorUtility.SetDirty(targets[i]);
            }
            return true;
        }

        internal static bool IsUIBuilderBindingCopy(UnityEngine.Object target)
        {
            return target is VisualTreeAsset &&
                   !EditorUtility.IsPersistent(target) &&
                   target.name.EndsWith(UIBuilderBindingCopySuffix, StringComparison.Ordinal);
        }

        /// <summary>Returns the name of the document an Add Binding copy was taken from, or null for other assets.</summary>
        internal static string GetBindingCopySourceName(UnityEngine.Object target)
        {
            return IsUIBuilderBindingCopy(target)
                ? target.name.Substring(0, target.name.Length - UIBuilderBindingCopySuffix.Length)
                : null;
        }

        internal static bool IsOwnerTextPropertyPath(string propertyPath)
        {
            return propertyPath != null &&
                   (propertyPath.EndsWith("." + SerializedDataMarker + TextAttributeName, StringComparison.Ordinal) ||
                    propertyPath.EndsWith("." + SerializedDataMarker + TextUxmlFieldName, StringComparison.Ordinal));
        }

        static bool TryBuildOwnerPrefix(string bindingPropertyPath, out string ownerPrefix)
        {
            ownerPrefix = string.Empty;
            if (string.IsNullOrEmpty(bindingPropertyPath))
                return false;

            int marker = bindingPropertyPath.LastIndexOf(BindingPathMarker, StringComparison.Ordinal);
            if (marker < 0)
                return false;

            ownerPrefix = bindingPropertyPath.Substring(0, marker);
            return true;
        }

        /// <summary>Builds a readable element name from the visible Label text that no listed element uses.</summary>
        internal static string CreateUniqueElementName(string text, IReadOnlyList<string> existingNames)
        {
            string stem = BuildElementNameStem(text);
            if (CountNamedElementMatches(existingNames, stem) == 0)
                return stem;

            for (int suffix = 2; ; suffix++)
            {
                string candidate = stem + "-" + suffix;
                if (CountNamedElementMatches(existingNames, candidate) == 0)
                    return candidate;
            }
        }

        static string BuildElementNameStem(string text)
        {
            StringBuilder builder = new StringBuilder(MaxElementNameStemLength);
            bool insideTag = false;
            string source = text ?? string.Empty;
            for (int i = 0; i < source.Length && builder.Length < MaxElementNameStemLength; i++)
            {
                char character = source[i];
                if (character == '<')
                {
                    insideTag = true;
                    continue;
                }

                if (character == '>' && insideTag)
                {
                    insideTag = false;
                    AppendNameSeparator(builder);
                    continue;
                }

                if (insideTag)
                    continue;

                if (character < 128 && char.IsLetterOrDigit(character))
                    builder.Append(char.ToLowerInvariant(character));
                else
                    AppendNameSeparator(builder);
            }

            while (builder.Length > 0 && builder[builder.Length - 1] == '-')
                builder.Length--;
            if (builder.Length == 0)
                return DefaultElementName;
            return char.IsDigit(builder[0]) ? "label-" + builder : builder.ToString();
        }

        static void AppendNameSeparator(StringBuilder builder)
        {
            if (builder.Length > 0 && builder[builder.Length - 1] != '-')
                builder.Append('-');
        }

        internal static IReadOnlyList<string> CollectNamedElementNames(
            SerializedObject serializedObject)
        {
            List<string> names = new List<string>();
            if (serializedObject == null)
                return names;

            serializedObject.UpdateIfRequiredOrScript();
            SerializedProperty iterator = serializedObject.GetIterator();
            bool enterChildren = true;
            while (iterator.NextVisible(enterChildren))
            {
                enterChildren = true;
                if (iterator.propertyType != SerializedPropertyType.String ||
                    !iterator.propertyPath.Contains(PropertiesPathMarker) ||
                    !string.Equals(iterator.stringValue, "name", StringComparison.Ordinal))
                {
                    continue;
                }

                string valuePath = ResolveAttributeValuePath(iterator.propertyPath);
                SerializedProperty value = string.IsNullOrEmpty(valuePath)
                    ? null
                    : serializedObject.FindProperty(valuePath);
                if (value != null &&
                    value.propertyType == SerializedPropertyType.String &&
                    !string.IsNullOrWhiteSpace(value.stringValue))
                {
                    names.Add(value.stringValue);
                }
            }

            return names;
        }

        static string ResolveAttributeValuePath(string attributeNamePath)
        {
            // Unity 6.3+ stores UXML attributes as name/value records.
            if (attributeNamePath.EndsWith(".name", StringComparison.Ordinal))
                return attributeNamePath.Substring(0, attributeNamePath.Length - ".name".Length) + ".value";

            // Earlier versions store alternating attribute name and value strings.
            if (!attributeNamePath.EndsWith("]", StringComparison.Ordinal))
                return string.Empty;
            int open = attributeNamePath.LastIndexOf('[');
            if (open < 0 ||
                !int.TryParse(
                    attributeNamePath.Substring(open + 1, attributeNamePath.Length - open - 2),
                    out int index) ||
                index % 2 != 0)
            {
                return string.Empty;
            }

            return attributeNamePath.Substring(0, open + 1) + (index + 1) + "]";
        }

        internal static int CountNamedElementMatches(
            IReadOnlyList<string> elementNames,
            string candidate)
        {
            if (elementNames == null || string.IsNullOrWhiteSpace(candidate))
                return 0;

            int matches = 0;
            for (int i = 0; i < elementNames.Count; i++)
            {
                if (string.Equals(elementNames[i], candidate, StringComparison.Ordinal))
                    matches++;
            }
            return matches;
        }

        // UI Builder saves the UXML attribute strings rather than the serialized data, and skips its own attribute
        // update when the canvas element already shows the new value, as a Label in the Raw preview does.
        internal static void WriteUxmlAttribute(
            SerializedObject serializedObject,
            string serializedDataPath,
            string value)
        {
            int marker = serializedDataPath?.LastIndexOf(SerializedDataMarker, StringComparison.Ordinal) ?? -1;
            if (serializedObject == null || marker < 0)
                return;

            string attributeName = serializedDataPath.Substring(marker + SerializedDataMarker.Length);
            if (attributeName == TextUxmlFieldName)
                attributeName = TextAttributeName;
            SerializedProperty attributes = serializedObject.FindProperty(
                serializedDataPath.Substring(0, marker) + "m_Properties");
            if (attributes == null || !attributes.isArray || attributeName.IndexOf('.') >= 0)
                return;

            // Unity 6.3+ stores name/value records; earlier versions store alternating name and value strings.
            bool records = !string.Equals(attributes.arrayElementType, "string", StringComparison.Ordinal);
            int stride = records ? 1 : 2;
            for (int i = 0; i + stride <= attributes.arraySize; i += stride)
            {
                SerializedProperty entry = attributes.GetArrayElementAtIndex(i);
                SerializedProperty name = records ? entry.FindPropertyRelative("name") : entry;
                if (name == null || !string.Equals(name.stringValue, attributeName, StringComparison.Ordinal))
                    continue;

                SerializedProperty stored = records
                    ? entry.FindPropertyRelative("value")
                    : attributes.GetArrayElementAtIndex(i + 1);
                if (stored != null)
                    stored.stringValue = value ?? string.Empty;
                return;
            }

            int index = attributes.arraySize;
            attributes.arraySize = index + stride;
            if (records)
            {
                SerializedProperty entry = attributes.GetArrayElementAtIndex(index);
                SerializedProperty name = entry.FindPropertyRelative("name");
                SerializedProperty stored = entry.FindPropertyRelative("value");
                if (name == null || stored == null)
                {
                    attributes.arraySize = index;
                    return;
                }

                name.stringValue = attributeName;
                stored.stringValue = value ?? string.Empty;
            }
            else
            {
                attributes.GetArrayElementAtIndex(index).stringValue = attributeName;
                attributes.GetArrayElementAtIndex(index + 1).stringValue = value ?? string.Empty;
            }
        }

        internal static void MarkAttributeOverridden(
            SerializedObject serializedObject,
            string propertyPath)
        {
            if (serializedObject == null || string.IsNullOrEmpty(propertyPath))
                return;

            SerializedProperty flags = serializedObject.FindProperty(
                propertyPath + "_UxmlAttributeFlags");
            if (flags != null)
            {
                const string overriddenFlagName = "OverriddenInUxml";
                int overriddenFlagIndex = Array.IndexOf(flags.enumNames, overriddenFlagName);
                if (overriddenFlagIndex >= 0)
                    flags.enumValueIndex = overriddenFlagIndex;
                else
                    flags.intValue = 1;
            }
        }
    }
}
