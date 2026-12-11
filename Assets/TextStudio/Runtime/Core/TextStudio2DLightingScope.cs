using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TextStudio
{
    /// <summary>Which opted-in Text Studio text can use a shared directional light.</summary>
    public enum TextStudio2DLightingScopeMode
    {
        /// <summary>The nearest matching object in the text's parent hierarchy.</summary>
        Hierarchy = 0,
        /// <summary>A fallback for opted-in text in the same scene.</summary>
        SceneDefault = 1
    }

    /// <summary>Shares a directional light with opted-in TextMesh Pro appearances.</summary>
#if UNITY_6000_7_OR_NEWER
    // Scope and text lifecycle callbacks maintain these registrations across fast Play Mode entry.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Text Studio/Appearance/2D Lighting Scope")]
    public sealed class TextStudio2DLightingScope : MonoBehaviour
    {
        static readonly HashSet<TextStudio2DLightingScope> s_scopes = new HashSet<TextStudio2DLightingScope>();
        static readonly HashSet<TextStudioText> s_inheritors = new HashSet<TextStudioText>();

        [SerializeField] TextStudio2DLightingScopeMode _mode;
        [SerializeField] TextStudio2DLightingProfile _profile;

        /// <summary>Whether this profile applies to the hierarchy or to eligible text in this scene.</summary>
        public TextStudio2DLightingScopeMode Mode
        {
            get => _mode;
            set
            {
                if (_mode == value) return;
                _mode = value;
                RefreshBindings();
            }
        }

        /// <summary>Profile selected at this scope. An empty field makes this scope ineligible.</summary>
        public TextStudio2DLightingProfile Profile
        {
            get => _profile;
            set
            {
                if (ReferenceEquals(_profile, value)) return;
                _profile = value;
                if (s_scopes.Contains(this)) RefreshScene(gameObject.scene, ScopeRoot);
            }
        }

        /// <summary>Whether multiple active scene defaults with assigned profiles make the fallback ambiguous.</summary>
        public bool HasAmbiguousSceneDefault
        {
            get
            {
                if (_mode != TextStudio2DLightingScopeMode.SceneDefault || !s_scopes.Contains(this)) return false;
                FindSceneDefault(gameObject.scene, out bool ambiguous);
                return ambiguous;
            }
        }

        Transform ScopeRoot => _mode == TextStudio2DLightingScopeMode.Hierarchy ? transform : null;

        void OnEnable()
        {
            if (s_scopes.Add(this)) RefreshScene(gameObject.scene, ScopeRoot);
        }

        void OnDisable()
        {
            if (s_scopes.Remove(this)) RefreshScene(gameObject.scene, ScopeRoot);
        }

        void OnTransformParentChanged()
        {
            if (s_scopes.Contains(this)) RefreshBindingsAfterHierarchyChange();
        }

        internal void RefreshBindings()
        {
            if (s_scopes.Contains(this)) RefreshScene(gameObject.scene);
        }

        /// <summary>
        /// Refreshes opted-in text after a runtime scene move or reparenting a container whose descendants did not receive
        /// a hierarchy callback. Call once after a group of such hierarchy changes. Direct text moves update automatically.
        /// </summary>
        public static void RefreshBindingsAfterHierarchyChange()
        {
            foreach (TextStudioText hub in s_inheritors)
                if (hub != null) hub.RefreshInheritedTypographyLighting();
            if (s_inheritors.Count > 0 && !Application.isPlaying) TextStudioEditorHooks.RequestRepaint();
        }

        static void RefreshScene(Scene scene, Transform root = null)
        {
            foreach (TextStudioText hub in s_inheritors)
            {
                if (hub == null || hub.gameObject.scene != scene) continue;
                if (root == null || hub.transform == root || hub.transform.IsChildOf(root))
                    hub.RefreshInheritedTypographyLighting();
            }
            if (s_inheritors.Count > 0 && !Application.isPlaying) TextStudioEditorHooks.RequestRepaint();
        }

        internal static void SetListening(TextStudioText hub, bool listening)
        {
            if (listening) s_inheritors.Add(hub);
            else s_inheritors.Remove(hub);
        }

        internal static TextStudio2DLightingProfile Resolve(Transform text)
        {
            if (s_scopes.Count == 0) return null;

            for (Transform current = text; current != null; current = current.parent)
                if (current.TryGetComponent(out TextStudio2DLightingScope scope) && s_scopes.Contains(scope) &&
                    scope._mode == TextStudio2DLightingScopeMode.Hierarchy && scope._profile != null)
                    return scope._profile;

            return FindSceneDefault(text.gameObject.scene, out _);
        }

        static TextStudio2DLightingProfile FindSceneDefault(Scene scene, out bool ambiguous)
        {
            ambiguous = false;
            TextStudio2DLightingProfile profile = null;
            foreach (TextStudio2DLightingScope scope in s_scopes)
            {
                if (scope == null || scope._mode != TextStudio2DLightingScopeMode.SceneDefault ||
                    scope.gameObject.scene != scene || scope._profile == null) continue;
                if (profile != null)
                {
                    ambiguous = true;
                    return null;
                }
                profile = scope._profile;
            }
            return profile;
        }
    }
}
