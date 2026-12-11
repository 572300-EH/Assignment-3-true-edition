using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    /// <summary>
    /// Finds the live editor canvas element, such as UI Builder's, that was created for the UXML element owning a binding.
    /// Elements are matched by document position, so the owner does not need a name. This requires the tree-shaped
    /// <see cref="VisualTreeAsset"/> serialization of Unity 6.3+. UI Builder's Hierarchy lists the canvas elements;
    /// other canvases are recognized by the document their cloned elements report.
    /// </summary>
    internal sealed class TextStudioUxmlCanvasTarget
    {
        const string TreeRootPath = "m_VisualTree";
        const string SerializedDataSuffix = ".m_SerializedData.";
        const string BuiltInResourcesPrefix = "Library/";
        const double RetryInterval = 0.5d;

        readonly SerializedObject _serializedObject;
        readonly string _elementPath;

        TextElement _element;
        SerializedObject _documentObject;
        bool _editsCopy;
        double _nextSearchTime;

        public TextStudioUxmlCanvasTarget(SerializedObject serializedObject, string ownerPrefix)
        {
            _serializedObject = serializedObject;
            _elementPath = ownerPrefix != null &&
                           ownerPrefix.StartsWith(TreeRootPath + ".", StringComparison.Ordinal) &&
                           ownerPrefix.EndsWith(SerializedDataSuffix, StringComparison.Ordinal)
                ? ownerPrefix.Substring(0, ownerPrefix.Length - SerializedDataSuffix.Length)
                : string.Empty;
        }

        /// <summary>True when the owner's serialized layout allows finding its canvas element by position.</summary>
        public bool IsSupported =>
            !string.IsNullOrEmpty(_elementPath) &&
            _serializedObject?.targetObject is VisualTreeAsset;

        public TextElement Element => IsCachedTargetValid() ? _element : null;

        /// <summary>The document the canvas shows, or null when an edited copy's source document is unknown.</summary>
        public SerializedObject DocumentObject => IsCachedTargetValid() ? _documentObject : null;

        /// <summary>True when the binding is edited in a copy of the canvas document, as in UI Builder's Add Binding window.</summary>
        public bool EditsCopy => IsCachedTargetValid() && _editsCopy;

        /// <summary>Returns the cached canvas element or searches open editor panels at a throttled rate.</summary>
        public bool TryResolve(IPanel preferredPanel)
        {
            if (IsCachedTargetValid())
                return true;

            Clear();
            if (!IsSupported)
                return false;

            double now = EditorApplication.timeSinceStartup;
            if (now < _nextSearchTime)
                return false;

            _nextSearchTime = now + RetryInterval;
            return Search(preferredPanel);
        }

        public void Clear()
        {
            _element = null;
            _documentObject = null;
            _editsCopy = false;
        }

        /// <summary>Returns the canvas document and the UXML element identifier of the resolved owner.</summary>
        public bool TryGetDocumentElement(out VisualTreeAsset document, out int elementId)
        {
            SerializedObject documentObject = DocumentObject;
            document = documentObject?.targetObject as VisualTreeAsset;
            elementId = 0;
            return document != null && TryReadElementId(documentObject, _elementPath, out elementId);
        }

        /// <summary>Finds the document and UXML element identifier of an element listed in a UI Builder style Hierarchy.</summary>
        internal static bool TryIdentifyHierarchyElement(
            VisualElement element,
            out VisualTreeAsset document,
            out int elementId)
        {
            document = null;
            elementId = 0;
            VisualElement root = element?.panel?.visualTree;
            if (root == null)
                return false;

            List<VisualElement> elements = new List<VisualElement>();
            VisualTreeAsset source = null;
            int index = -1;
            int count = 0;
            root.Query<BaseTreeView>().ForEach(tree =>
            {
                if (index >= 0 || !TryCollectHierarchyElements(tree, elements, out VisualTreeAsset listed))
                    return;

                index = elements.IndexOf(element);
                source = listed;
                count = elements.Count;
            });
            if (index < 0 || source == null)
                return false;

            // A filtered Hierarchy lists fewer elements than the document, so positions do not identify them.
            SerializedObject serializedDocument = new SerializedObject(source);
            List<DocumentNode> nodes = CollectDocumentNodes(serializedDocument);
            if (nodes.Count != count || !TryReadElementId(serializedDocument, nodes[index].Path, out elementId))
                return false;

            document = source;
            return true;
        }

        /// <summary>Collects the document elements a UI Builder style Hierarchy lists, in document order.</summary>
        internal static bool TryCollectHierarchyElements(
            BaseTreeView tree,
            List<VisualElement> elements,
            out VisualTreeAsset document)
        {
            elements.Clear();
            document = null;
            // UI Builder's Hierarchy stores its elements as TreeViewItemData<VisualElement>.
            if (!(tree?.viewController is DefaultTreeViewController<VisualElement> controller))
                return false;

            bool consistent = true;
            // Root items are the document containers; their descendants are the document's elements.
            foreach (int rootId in controller.GetRootItemIds())
            {
                if (controller.GetDataForId(rootId) == null)
                    return false;
                AppendHierarchyChildren(controller, rootId, elements, ref document, ref consistent);
            }
            return consistent && elements.Count > 0;
        }

        static void AppendHierarchyChildren(
            DefaultTreeViewController<VisualElement> controller,
            int parentId,
            List<VisualElement> elements,
            ref VisualTreeAsset document,
            ref bool consistent)
        {
            foreach (int id in controller.GetChildrenIds(parentId))
            {
                VisualElement element = controller.GetDataForId(id);
                if (element == null)
                {
                    consistent = false;
                    return;
                }

                elements.Add(element);
                // Elements added since the document loaded report no source; cloned ones must agree on it.
                VisualTreeAsset source = element.visualTreeAssetSource;
                if (source != null && !IsBuiltInResource(source))
                {
                    if (document == null)
                        document = source;
                    else if (!ReferenceEquals(document, source))
                        consistent = false;
                }

                // Template instance content belongs to the template's own document.
                if (!(element is TemplateContainer))
                    AppendHierarchyChildren(controller, id, elements, ref document, ref consistent);
            }
        }

        internal static bool IsBuiltInResource(VisualTreeAsset asset)
        {
            return AssetDatabase.GetAssetPath(asset).StartsWith(BuiltInResourcesPrefix, StringComparison.Ordinal);
        }

        bool IsCachedTargetValid()
        {
            return _element != null &&
                   _element.panel != null &&
                   _serializedObject?.targetObject != null &&
                   (_documentObject == null || _documentObject.targetObject != null);
        }

        bool Search(IPanel preferredPanel)
        {
            _serializedObject.UpdateIfRequiredOrScript();
            VisualTreeAsset editedDocument = _serializedObject.targetObject as VisualTreeAsset;
            if (editedDocument == null ||
                !TryReadElementId(_serializedObject, _elementPath, out int ownerId))
            {
                return false;
            }

            List<DocumentNode> nodes = CollectDocumentNodes(_serializedObject);
            int ownerIndex = IndexOfPath(nodes, _elementPath);
            if (ownerIndex < 0)
                return false;

            bool editsBindingCopy = TextStudioUIToolkitUxmlAuthoringStore.IsUIBuilderBindingCopy(editedDocument);
            TextElement match = null;
            SerializedObject matchObject = null;
            bool matchEditsCopy = false;
            bool matchPreferred = false;
            int matchCount = 0;
            foreach (CanvasGroup group in CollectCanvasGroups())
            {
                if (!TryAlign(nodes, ownerIndex, group, out TextElement element))
                    continue;

                VisualTreeAsset document = group.Document;
                SerializedObject documentObject = null;
                if (document == null)
                {
                    // Only elements added since the document loaded: the edited document, or the source of its copy.
                    if (editsBindingCopy)
                        document = FindBindingCopySource(editedDocument, _elementPath, ownerId);
                    else
                        document = editedDocument;
                }

                if (ReferenceEquals(document, editedDocument))
                {
                    documentObject = _serializedObject;
                }
                else if (document != null)
                {
                    // A copy keeps the source's element identifiers, which unrelated documents do not share.
                    documentObject = new SerializedObject(document);
                    if (!TryReadElementId(documentObject, _elementPath, out int sourceId) || sourceId != ownerId)
                        continue;

                    // The canvas mirrors the source document, which may have changed since the copy was taken.
                    List<DocumentNode> sourceNodes = CollectDocumentNodes(documentObject);
                    int sourceOwnerIndex = IndexOfPath(sourceNodes, _elementPath);
                    if (sourceOwnerIndex < 0 ||
                        !TryAlign(sourceNodes, sourceOwnerIndex, group, out element))
                    {
                        continue;
                    }
                }

                bool preferred = preferredPanel != null && ReferenceEquals(group.Panel, preferredPanel);
                if (match != null && matchPreferred && !preferred)
                    continue;
                if (match == null || preferred && !matchPreferred)
                {
                    matchCount = 0;
                    matchPreferred = preferred;
                }

                match = element;
                matchObject = documentObject;
                matchEditsCopy = !ReferenceEquals(document, editedDocument);
                matchCount++;
            }

            // Two equally plausible canvases cannot be told apart, so neither is driven.
            if (match == null || matchCount != 1)
                return false;

            _element = match;
            _documentObject = matchObject;
            _editsCopy = matchEditsCopy;
            return true;
        }

        // UI Builder names its Add Binding copy after the document; the element identifier confirms the source.
        static VisualTreeAsset FindBindingCopySource(VisualTreeAsset copy, string elementPath, int ownerId)
        {
            string sourceName = TextStudioUIToolkitUxmlAuthoringStore.GetBindingCopySourceName(copy);
            if (string.IsNullOrEmpty(sourceName))
                return null;

            VisualTreeAsset match = null;
            bool matchPersistent = false;
            int matchCount = 0;
            foreach (VisualTreeAsset candidate in Resources.FindObjectsOfTypeAll<VisualTreeAsset>())
            {
                if (candidate == null ||
                    ReferenceEquals(candidate, copy) ||
                    !string.Equals(candidate.name, sourceName, StringComparison.Ordinal) ||
                    TextStudioUIToolkitUxmlAuthoringStore.IsUIBuilderBindingCopy(candidate) ||
                    !TryReadElementId(new SerializedObject(candidate), elementPath, out int candidateId) ||
                    candidateId != ownerId)
                {
                    continue;
                }

                // UI Builder edits the imported asset and keeps an in-memory backup with the same name.
                bool persistent = EditorUtility.IsPersistent(candidate);
                if (match != null && matchPersistent && !persistent)
                    continue;
                if (match == null || persistent && !matchPersistent)
                {
                    matchCount = 0;
                    matchPersistent = persistent;
                }

                match = candidate;
                matchCount++;
            }

            return matchCount == 1 ? match : null;
        }

        static bool TryReadElementId(SerializedObject serializedObject, string elementPath, out int id)
        {
            SerializedProperty property = serializedObject?.FindProperty(elementPath + ".m_Id");
            id = property?.intValue ?? 0;
            return property != null && property.propertyType == SerializedPropertyType.Integer;
        }

        static int IndexOfPath(List<DocumentNode> nodes, string elementPath)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (string.Equals(nodes[i].Path, elementPath, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }

        static List<DocumentNode> CollectDocumentNodes(SerializedObject serializedObject)
        {
            List<DocumentNode> nodes = new List<DocumentNode>();
            AppendDocumentNodes(serializedObject.FindProperty(TreeRootPath), nodes);
            return nodes;
        }

        // Mirrors VisualTreeAsset cloning: depth-first, document order, without skipped subtrees or UXML objects.
        // Template instances are kept, their content is not, matching the canvas groups.
        static void AppendDocumentNodes(SerializedProperty parent, List<DocumentNode> nodes)
        {
            SerializedProperty children = parent?.FindPropertyRelative("m_Children");
            if (children == null || !children.isArray)
                return;

            for (int i = 0; i < children.arraySize; i++)
            {
                SerializedProperty child = children.GetArrayElementAtIndex(i);
                SerializedProperty skipClone = child.FindPropertyRelative("m_SkipClone");
                if (skipClone == null || skipClone.boolValue)
                    continue;

                bool isTemplate = child.managedReferenceFullTypename.EndsWith(".TemplateAsset", StringComparison.Ordinal);
                nodes.Add(new DocumentNode(
                    child.propertyPath,
                    child.FindPropertyRelative("m_FullTypeName")?.stringValue ?? string.Empty,
                    isTemplate));
                if (!isTemplate)
                    AppendDocumentNodes(child, nodes);
            }
        }

        static List<CanvasGroup> CollectCanvasGroups()
        {
            List<CanvasGroup> groups = new List<CanvasGroup>();
            HashSet<IPanel> panels = new HashSet<IPanel>();
            HashSet<VisualElement> listed = new HashSet<VisualElement>();
            Dictionary<VisualTreeAsset, CanvasGroup> panelGroups = new Dictionary<VisualTreeAsset, CanvasGroup>();
            List<VisualElement> hierarchy = new List<VisualElement>();
            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                IPanel panel = window != null ? window.rootVisualElement?.panel : null;
                if (panel == null || !panels.Add(panel))
                    continue;

                listed.Clear();
                panel.visualTree.Query<BaseTreeView>().ForEach(tree =>
                {
                    if (!TryCollectHierarchyElements(tree, hierarchy, out VisualTreeAsset document))
                        return;
                    CanvasGroup group = new CanvasGroup(panel, document, listsWholeDocument: true);
                    group.Elements.AddRange(hierarchy);
                    groups.Add(group);
                    listed.UnionWith(hierarchy);
                });

                panelGroups.Clear();
                AppendCanvasElements(panel.visualTree, panel, listed, panelGroups, null, groups);
            }
            return groups;
        }

        static void AppendCanvasElements(
            VisualElement element,
            IPanel panel,
            HashSet<VisualElement> listed,
            Dictionary<VisualTreeAsset, CanvasGroup> panelGroups,
            VisualTreeAsset templateDocument,
            List<CanvasGroup> groups)
        {
            VisualTreeAsset source = element.visualTreeAssetSource;
            bool documentElement = source != null &&
                                   !listed.Contains(element) &&
                                   !ReferenceEquals(source, templateDocument);
            if (documentElement)
            {
                if (!panelGroups.TryGetValue(source, out CanvasGroup group))
                {
                    group = new CanvasGroup(panel, source, listsWholeDocument: false);
                    panelGroups.Add(source, group);
                    groups.Add(group);
                }
                group.Elements.Add(element);

                // Template instance content belongs to the template's own document.
                if (element is TemplateContainer)
                    templateDocument = source;
            }

            VisualElement.Hierarchy hierarchy = element.hierarchy;
            for (int i = 0; i < hierarchy.childCount; i++)
                AppendCanvasElements(hierarchy[i], panel, listed, panelGroups, templateDocument, groups);
        }

        static bool TryAlign(
            List<DocumentNode> nodes,
            int ownerIndex,
            CanvasGroup group,
            out TextElement owner)
        {
            owner = null;
            List<VisualElement> elements = group.Elements;
            if (elements.Count == 0 || elements.Count > nodes.Count)
                return false;

            // A complete canvas maps by position, which also covers elements with custom UXML names.
            if (elements.Count == nodes.Count)
            {
                owner = elements[ownerIndex] as TextElement;
                return owner != null;
            }

            // A Hierarchy lists every element unless it is filtered, and a filtered list cannot be placed safely.
            if (group.ListsWholeDocument)
                return false;

            // Otherwise some document nodes have no element, so each element takes the next node of its type.
            int nodeIndex = 0;
            for (int i = 0; i < elements.Count; i++)
            {
                while (nodeIndex < nodes.Count && !Matches(nodes[nodeIndex], elements[i]))
                    nodeIndex++;
                if (nodeIndex == nodes.Count)
                {
                    owner = null;
                    return false;
                }

                if (nodeIndex == ownerIndex)
                    owner = elements[i] as TextElement;
                nodeIndex++;
            }
            return owner != null;
        }

        static bool Matches(DocumentNode node, VisualElement element)
        {
            if (node.IsTemplate)
                return element is TemplateContainer;

            Type type = element.GetType();
            string fullName = type.FullName ?? type.Name;
            if (string.Equals(fullName, node.TypeName, StringComparison.Ordinal) ||
                string.Equals(fullName.Replace('+', '.'), node.TypeName, StringComparison.Ordinal))
            {
                return true;
            }

            int separator = node.TypeName.LastIndexOf('.');
            return separator >= 0 &&
                   string.Equals(type.Name, node.TypeName.Substring(separator + 1), StringComparison.Ordinal);
        }

        readonly struct DocumentNode
        {
            public readonly string Path;
            public readonly string TypeName;
            public readonly bool IsTemplate;

            public DocumentNode(string path, string typeName, bool isTemplate)
            {
                Path = path;
                TypeName = typeName;
                IsTemplate = isTemplate;
            }
        }

        sealed class CanvasGroup
        {
            public readonly IPanel Panel;
            public readonly VisualTreeAsset Document;
            public readonly bool ListsWholeDocument;
            public readonly List<VisualElement> Elements = new List<VisualElement>();

            public CanvasGroup(IPanel panel, VisualTreeAsset document, bool listsWholeDocument)
            {
                Panel = panel;
                Document = document;
                ListsWholeDocument = listsWholeDocument;
            }
        }
    }
}
