using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    /// <summary>
    /// An optional runtime feature of a Text Studio package: the feature asset that carries it and how Runtime Preparation
    /// recognizes build content that uses it. Packages register theirs with <see cref="TextStudioFeaturePreparation.Register"/>.
    /// </summary>
    internal abstract class TextStudioFeatureDefinition
    {
        internal abstract string Id { get; }
        /// <summary>Name in Runtime Preparation, such as "3D GPU effects".</summary>
        internal abstract string Label { get; }
        /// <summary>What the feature adds and what texts show without it.</summary>
        internal abstract string Description { get; }
        /// <summary>GUID of the feature asset in the package.</summary>
        internal abstract string AssetGuid { get; }
        /// <summary>A component the build must contain before other content counts, such as the 3D text component.</summary>
        internal virtual Type RequiredComponent => null;
        /// <summary>Whether a text of the build uses the feature; known holds its text and the strings its components store.</summary>
        internal virtual bool UsedBy(TextStudioText text, IReadOnlyList<string> known) => false;
        /// <summary>Whether other content uses it: an asset or component of the build, or (null) phrases shown at runtime.</summary>
        internal virtual bool UsedBy(Object content, IReadOnlyList<string> strings) => false;

        internal TextStudioFeatureAsset LoadAsset() =>
            AssetDatabase.LoadAssetAtPath<TextStudioFeatureAsset>(AssetDatabase.GUIDToAssetPath(AssetGuid));
    }

    /// <summary>What player builds include of one feature, and why.</summary>
    internal sealed class TextStudioFeatureDecision
    {
        const int ListedUsers = 3;
        readonly List<string> _users = new List<string>();

        internal TextStudioFeatureDecision(TextStudioFeatureDefinition definition, TextStudioFeatureMode mode)
        {
            Definition = definition;
            Mode = mode;
        }

        internal TextStudioFeatureDefinition Definition { get; }
        internal TextStudioFeatureMode Mode { get; }
        /// <summary>The first texts or assets that use the feature, as "'Name' in path".</summary>
        internal IReadOnlyList<string> Users => _users;
        internal int UserCount { get; private set; }
        internal bool Included => Mode == TextStudioFeatureMode.AlwaysInclude || (Mode == TextStudioFeatureMode.Automatic && UserCount > 0);

        internal void AddUser(string user)
        {
            UserCount++;
            if (_users.Count < ListedUsers) _users.Add(user);
        }

        internal string Reason
        {
            get
            {
                string users = UserCount == 0 ? null : UserCount == 1 ? _users[0] : _users[0] + " and " + (UserCount - 1) + " more";
                switch (Mode)
                {
                    case TextStudioFeatureMode.AlwaysInclude: return "set to Always include";
                    case TextStudioFeatureMode.LeaveOut: return users == null ? "set to Leave out" : "set to Leave out, although " + users + (UserCount == 1 ? " uses it" : " use it");
                    default: return users == null ? "nothing in the build uses it" : "used by " + users;
                }
            }
        }
    }

    /// <summary>What the content of a build uses of the optional features.</summary>
    internal sealed class TextStudioFeatureReport
    {
        internal int TextCount { get; set; }
        internal List<TextStudioFeatureDecision> Decisions { get; } = new List<TextStudioFeatureDecision>();

        internal TextStudioFeatureDecision Find(string id) => Decisions.FirstOrDefault(decision => decision.Definition.Id == id);

        internal string Describe()
        {
            string Join(bool included) => string.Join("; ", Decisions.Where(decision => decision.Included == included)
                .Select(decision => decision.Definition.Label + " (" + decision.Reason + ")"));
            string included = Join(true), leftOut = Join(false);
            return "[TextStudio] Build content: " + TextCount + " texts. Included: " + (included.Length > 0 ? included : "no optional features") +
                ". Left out: " + (leftOut.Length > 0 ? leftOut : "nothing") + ".";
        }
    }

    /// <summary>
    /// Decides which optional features player builds include. Before every build it lists in Text Studio's project settings
    /// the features the build's texts and assets use, plus those set to Always include, so the player contains exactly their
    /// assets; shader variants of the features it leaves out are stripped.
    /// </summary>
    [InitializeOnLoad]
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class TextStudioFeaturePreparation
    {
        const int MaximumArrayEntries = 256;
        static readonly List<TextStudioFeatureDefinition> s_definitions = new List<TextStudioFeatureDefinition>();
        static HashSet<string> s_leftOutOfBuild;

        static TextStudioFeaturePreparation()
        {
            TextStudioFeatures.EditorLoader = id => Find(id)?.LoadAsset();
            Register(new TextStudio2DAppearanceFeature());
        }

        internal static void Register(TextStudioFeatureDefinition definition)
        {
            if (definition != null && s_definitions.All(existing => existing.Id != definition.Id)) s_definitions.Add(definition);
        }

        internal static IReadOnlyList<TextStudioFeatureDefinition> Definitions => s_definitions;

        internal static TextStudioFeatureDefinition Find(string id) => s_definitions.FirstOrDefault(definition => definition.Id == id);

        static TextStudioProjectSettings Settings() =>
            TextStudioProjectSettingsEditorUtility.FindCanonical() ?? TextStudioProjectSettingsEditorUtility.FindActiveOrFirst();

        /// <summary>The project's choice for a feature; Automatic while no project settings asset exists.</summary>
        internal static TextStudioFeatureMode ModeOf(string id)
        {
            TextStudioProjectSettings settings = Settings();
            return settings != null ? settings.FeatureMode(id) : TextStudioFeatureMode.Automatic;
        }

        internal static void SetMode(string id, TextStudioFeatureMode mode)
        {
            TextStudioProjectSettings settings = Settings();
            if (settings == null && mode == TextStudioFeatureMode.Automatic) return;
            if (settings == null) settings = TextStudioProjectSettingsEditorUtility.GetOrCreateCanonical();
            if (settings == null || settings.FeatureMode(id) == mode) return;
            Undo.RecordObject(settings, "Change Text Studio build feature");
            settings.SetFeatureMode(id, mode);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
        }

        /// <summary>Whether the player build in progress leaves out this feature; false outside player builds.</summary>
        internal static bool LeavesOutOfCurrentBuild(string id) =>
            BuildPipeline.isBuildingPlayer && s_leftOutOfBuild != null && s_leftOutOfBuild.Contains(id);

        internal static void FinishBuild() => s_leftOutOfBuild = null;

        /// <summary>Lists the features of this build in the project settings and remembers what it leaves out.</summary>
        internal static TextStudioFeatureReport PrepareBuild(IEnumerable<string> playerRoots)
        {
            TextStudioFeatureReport report = Analyze(playerRoots);
            List<TextStudioFeatureAsset> included = new List<TextStudioFeatureAsset>();
            List<string> missing = new List<string>();
            foreach (TextStudioFeatureDecision decision in report.Decisions.Where(decision => decision.Included))
            {
                TextStudioFeatureAsset asset = decision.Definition.LoadAsset();
                if (asset == null) missing.Add(decision.Definition.Label);
                else included.Add(asset);
            }
            if (missing.Count > 0)
                throw new BuildFailedException("Text Studio cannot find the feature assets of " + string.Join(", ", missing) +
                    ". Reinstall the Text Studio packages.");
            TextStudioProjectSettings settings = Settings();
            if (settings == null && included.Count > 0) settings = TextStudioProjectSettingsEditorUtility.GetOrCreateCanonical();
            if (settings != null && settings.SetIncludedFeatures(included))
            {
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssetIfDirty(settings);
            }
            s_leftOutOfBuild = new HashSet<string>(report.Decisions.Where(decision => !decision.Included)
                .Select(decision => decision.Definition.Id), StringComparer.Ordinal);
            Debug.Log(report.Describe());
            return report;
        }

        /// <summary>What the enabled build scenes, Resources and preloaded assets use, without changing anything.</summary>
        internal static TextStudioFeatureReport AnalyzeBuildSettings() => Analyze(TextStudioRuntimePreparationBuildProcessor.PlayerRoots(
            EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path)));

        /// <summary>What the content of these player roots (scenes, Resources, preloaded assets) uses of each feature.</summary>
        internal static TextStudioFeatureReport Analyze(IEnumerable<string> playerRoots)
        {
            string[] roots = (playerRoots ?? Array.Empty<string>()).Where(path => !string.IsNullOrEmpty(path)).Distinct().ToArray();
            string[] paths = roots.Length == 0 ? Array.Empty<string>()
                : AssetDatabase.GetDependencies(roots, true).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            TextStudioFeatureReport report = new TextStudioFeatureReport();
            foreach (TextStudioFeatureDefinition definition in s_definitions)
                report.Decisions.Add(new TextStudioFeatureDecision(definition, ModeOf(definition.Id)));
            Visit visit = new Visit(report);
            Dictionary<string, bool> textStudioScripts = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (string path in paths)
            {
                if (path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                {
                    if (!UsesTextStudio(path, textStudioScripts)) continue;
                    Scene scene = EditorSceneManager.OpenPreviewScene(path);
                    try { visit.Objects(scene.GetRootGameObjects(), path); }
                    finally { EditorSceneManager.ClosePreviewScene(scene); }
                }
                else if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                {
                    GameObject root = UsesTextStudio(path, textStudioScripts) ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
                    if (root != null) visit.Objects(new[] { root }, path);
                }
                else if (IsTextStudioType(AssetDatabase.GetMainAssetTypeAtPath(path)))
                    foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                        if (asset != null && IsTextStudioType(asset.GetType()) && !(asset is TextStudioFeatureAsset) && !(asset is TextStudioProjectSettings))
                            visit.Content(asset, "'" + asset.name + "' (" + path + ")");
            }
            string phrases = TextStudioRuntimePreparationSettings.instance.additionalText;
            if (!string.IsNullOrEmpty(phrases)) visit.Content(null, "phrases shown at runtime", phrases);
            visit.Finish();
            return report;
        }

        sealed class Visit
        {
            readonly TextStudioFeatureReport _report;
            readonly HashSet<Type> _components = new HashSet<Type>();
            readonly List<(TextStudioFeatureDecision decision, string user)> _pending = new List<(TextStudioFeatureDecision, string)>();

            internal Visit(TextStudioFeatureReport report) => _report = report;

            internal void Objects(IEnumerable<GameObject> roots, string path)
            {
                foreach (GameObject root in roots)
                foreach (Component component in root.GetComponentsInChildren<Component>(true))
                {
                    if (component == null) continue;
                    _components.Add(component.GetType());
                    if (component is TextStudioText text) Text(text, path);
                    else if (IsTextStudioType(component.GetType()) && component.GetComponent<TextStudioText>() == null)
                        Content(component, "'" + component.name + "' in " + path);
                }
            }

            void Text(TextStudioText text, string path)
            {
                _report.TextCount++;
                List<string> known = KnownStrings(text);
                foreach (TextStudioFeatureDecision decision in _report.Decisions)
                    if (decision.Definition.UsedBy(text, known)) decision.AddUser("'" + text.name + "' in " + path);
            }

            internal void Content(Object content, string user, string phrases = null)
            {
                IReadOnlyList<string> strings = content != null ? Strings(content) : new[] { phrases };
                foreach (TextStudioFeatureDecision decision in _report.Decisions)
                {
                    if (!decision.Definition.UsedBy(content, strings)) continue;
                    if (decision.Definition.RequiredComponent == null) decision.AddUser(user);
                    else _pending.Add((decision, user));
                }
            }

            // Content other than texts only counts when the build contains the component that would show it.
            internal void Finish()
            {
                foreach ((TextStudioFeatureDecision decision, string user) in _pending)
                    if (_components.Any(decision.Definition.RequiredComponent.IsAssignableFrom)) decision.AddUser(user);
            }
        }

        /// <summary>A text's authored and known text plus the strings its Text Studio and TextMeshPro components store.</summary>
        internal static List<string> KnownStrings(TextStudioText text)
        {
            List<string> known = new List<string>();
            TextStudioRuntimePreparation.CollectText(text, known);
            foreach (Component component in text.GetComponents<Component>())
                if (component != null && (IsTextStudioType(component.GetType()) || component is TMP_Text)) known.AddRange(Strings(component));
            return known;
        }

        /// <summary>Stored strings of an object, skipping long arrays such as prepared geometry or glyph tables.</summary>
        internal static List<string> Strings(Object target)
        {
            List<string> values = new List<string>();
            using (SerializedObject serialized = new SerializedObject(target))
            {
                SerializedProperty property = serialized.GetIterator();
                bool enter = true;
                while (property.Next(enter))
                {
                    enter = true;
                    if (property.propertyType == SerializedPropertyType.String)
                    {
                        if (!string.IsNullOrEmpty(property.stringValue)) values.Add(property.stringValue);
                        enter = false;
                    }
                    else if (property.isArray && property.arraySize > MaximumArrayEntries) enter = false;
                }
            }
            return values;
        }

        /// <summary>Whether a string names an identifier on its own, as in a tag, an expression or a literal.</summary>
        internal static bool Mentions(string value, string identifier)
        {
            if (string.IsNullOrEmpty(value) || string.IsNullOrEmpty(identifier)) return false;
            int index = value.IndexOf(identifier, StringComparison.Ordinal);
            while (index >= 0)
            {
                int end = index + identifier.Length;
                if ((index == 0 || !IsIdentifierCharacter(value[index - 1])) && (end == value.Length || !IsIdentifierCharacter(value[end])))
                    return true;
                index = value.IndexOf(identifier, index + 1, StringComparison.Ordinal);
            }
            return false;
        }

        static bool IsIdentifierCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';

        /// <summary>Emoji presentation and pictographic blocks, plus the variation selector and keycap that turn text into emoji.</summary>
        internal static bool ContainsEmoji(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < value.Length; i++)
            {
                int codepoint = value[i];
                if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                    codepoint = char.ConvertToUtf32(value[i], value[++i]);
                if (codepoint >= 0x1F000 && codepoint <= 0x1FAFF) return true;
                if (codepoint >= 0x2600 && codepoint <= 0x27BF) return true;
                if (codepoint >= 0x2B00 && codepoint <= 0x2BFF) return true;
                if (codepoint == 0xFE0F || codepoint == 0x20E3) return true;
            }
            return false;
        }

        /// <summary>Whether a scene or prefab depends on a script of Text Studio or one of its add-ons; results are cached per script.</summary>
        static bool UsesTextStudio(string path, Dictionary<string, bool> textStudioScripts)
        {
            foreach (string dependency in AssetDatabase.GetDependencies(path, true))
            {
                if (!dependency.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) continue;
                if (!textStudioScripts.TryGetValue(dependency, out bool textStudio))
                {
                    MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(dependency);
                    textStudioScripts[dependency] = textStudio = script != null && IsTextStudioType(script.GetClass());
                }
                if (textStudio) return true;
            }
            return false;
        }

        /// <summary>Types of Text Studio and its add-ons and integrations, which store effect IDs, recipes and known texts.</summary>
        internal static bool IsTextStudioType(Type type)
        {
            if (type == null || !typeof(Object).IsAssignableFrom(type)) return false;
            return type.Assembly.GetName().Name.StartsWith("TextStudio", StringComparison.Ordinal);
        }
    }
}
