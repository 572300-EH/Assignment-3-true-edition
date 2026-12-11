using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    /// <summary>
    /// Remembers which UXML Labels the binding inspector switched to the Raw preview. UI Builder replaces a Label's
    /// bindings whenever it is selected or edited and rebuilds its canvas after saving, so a new binding on that Label
    /// starts in the raw authoring view until the Label is switched back to Live. Entries last for the editor session.
    /// </summary>
    [InitializeOnLoad]
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class TextStudioUxmlRawPreviewMemory
    {
        const string SessionKey = "TextStudio.UxmlRawPreviews";
        const char Separator = ';';

        static readonly HashSet<string> s_RawLabels = new HashSet<string>(StringComparer.Ordinal);

        static TextStudioUxmlRawPreviewMemory()
        {
            string stored = SessionState.GetString(SessionKey, string.Empty);
            foreach (string key in stored.Split(new[] { Separator }, StringSplitOptions.RemoveEmptyEntries))
                s_RawLabels.Add(key);
            TextStudioBinding.EditorRawAuthoringViewResolver = IsRaw;
        }

        internal static void Remember(VisualTreeAsset document, int elementId, bool raw)
        {
            if (!TryBuildKey(document, elementId, out string key))
                return;

            bool changed = raw ? s_RawLabels.Add(key) : s_RawLabels.Remove(key);
            if (changed)
                Save();
        }

        internal static bool IsRaw(VisualTreeAsset document, int elementId)
        {
            return s_RawLabels.Count > 0 &&
                   TryBuildKey(document, elementId, out string key) &&
                   s_RawLabels.Contains(key);
        }

        static bool IsRaw(TextElement element)
        {
            return s_RawLabels.Count > 0 &&
                   TextStudioUxmlCanvasTarget.TryIdentifyHierarchyElement(
                       element,
                       out VisualTreeAsset document,
                       out int elementId) &&
                   IsRaw(document, elementId);
        }

        // Asset GUIDs stay valid across domain reloads; documents that were never saved have none.
        static bool TryBuildKey(VisualTreeAsset document, int elementId, out string key)
        {
            key = null;
            if (document == null ||
                !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(document, out string guid, out long _) ||
                string.IsNullOrEmpty(guid))
            {
                return false;
            }

            key = guid + ":" + elementId;
            return true;
        }

        static void Save()
        {
            // Entries of deleted documents are dropped.
            s_RawLabels.RemoveWhere(key =>
            {
                int separator = key.IndexOf(':');
                return separator <= 0 ||
                       string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(key.Substring(0, separator)));
            });
            SessionState.SetString(SessionKey, string.Join(Separator.ToString(), s_RawLabels));
        }
    }
}
