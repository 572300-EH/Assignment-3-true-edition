using System;
using System.Collections.Generic;
using System.IO;
using ImpossibleRobert.Common.Editor.Packages;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Compilation;
using UnityEditorInternal;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace TextStudio.Editor
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class TextStudioGameCreatorActivation
    {
        const string Core2 = "game-creator-2";
        const string Dialogue2 = "game-creator-2-dialogue";
        const string Dialogue3 = "game-creator-3-dialogue";
        internal const string Dialogue3Package = "works.catsoft.gamecreator-dialogue";
        const string VisualScriptPackage = "works.catsoft.visualscript";
        const string Core2Sdk = "406c89e0bc84d48f4b079c3c4cd13320";
        const string Dialogue2Sdk = "290e982b583fd4816a19eb9ddff4d872";
        const string Core2Instruction = "002ef4f02588a4b62badb4a68cccc6aa";
        const string Dialogue2Unit = "208b0e61a9e64432a4a1a5a341009733";
        const string Core2Adapter = "0178d435cb2ab57409537ac79feac4de";
        const string Dialogue2Adapter = "6bdd9254df23fb946b85f0c7c49c3781";
        const string Core2Symbol = "TEXTSTUDIO_GC2_CORE_AVAILABLE";
        const string Dialogue2Symbol = "TEXTSTUDIO_GC2_DIALOGUE_AVAILABLE";
        const string DisableDialogue3Symbol = "TEXTSTUDIO_DISABLE_GC3_DIALOGUE";
        const string TargetGroupsKey = "TextStudio.GameCreator.TargetGroups";

        [InitializeOnLoadMethod]
        static void Initialize()
        {
            QueueSynchronization();
            CompilationPipeline.compilationFinished += OnCompilationFinished;
            EditorApplication.quitting += ClearLegacyAvailability;
        }

        static void OnCompilationFinished(object _) => QueueSynchronization();

        internal static void QueueSynchronization()
        {
            EditorApplication.delayCall -= Synchronize;
            EditorApplication.delayCall += Synchronize;
        }

        internal static bool Supports(string id) => id is Core2 or Dialogue2 or Dialogue3;

        internal static string DeactivationTooltip(string id) => id switch
        {
            Core2 => "Stop compiling the Game Creator 2 commands and their dependent Dialogue adapter. Installed files and Dialogue's activation preference are retained.",
            Dialogue3 => "Stop compiling this adapter. To keep using configured Dialogue Skins with Game Creator's renderer, use Assets > Text Studio > Restore Native Dialogue Skin first.",
            _ => "Stop compiling this adapter. Installed files and serialized setup are retained for reactivation."
        };

        internal static void SetDeactivated(string id, bool deactivated)
        {
            TextStudioGameCreatorPreferences preferences = TextStudioGameCreatorPreferences.instance;
            switch (id)
            {
                case Core2: preferences.disableCore2 = deactivated; break;
                case Dialogue2: preferences.disableDialogue2 = deactivated; break;
                case Dialogue3: preferences.disableDialogue3 = deactivated; break;
                default: return;
            }
            preferences.Persist();
            Synchronize();
        }

        internal static void Evaluate(TextStudioIntegrationState state)
        {
            string id = state.Definition.Id;
            if (!Supports(id))
                return;
            TextStudioGameCreatorPreferences preferences = TextStudioGameCreatorPreferences.instance;
            if (id == Dialogue3)
            {
                state.Deactivated = preferences.disableDialogue3;
                PackageInfo visualScript = PackageInfo.FindForPackageName(VisualScriptPackage);
                ValidateDialogue3(state, visualScript?.version);
                return;
            }

            bool core = id == Core2;
            state.Deactivated = core ? preferences.disableCore2 : preferences.disableDialogue2;
            if (state.IntegrationInstalled)
            {
                string path = AssetDatabase.GUIDToAssetPath(core ? Core2Adapter : Dialogue2Adapter);
                AssemblyDefinitionAsset adapter = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(path);
                string symbol = core ? Core2Symbol : Dialogue2Symbol;
                state.NeedsActivationUpdate = adapter == null || adapter.text.IndexOf("\"" + symbol + "\"", StringComparison.Ordinal) < 0;
                if (state.NeedsActivationUpdate)
                {
                    state.Deactivated = false;
                    state.AddIssue(new TextStudioIntegrationIssue(TextStudioIntegrationIssueSeverity.Warning,
                        "Update the adapter before removing its SDK", "This installed adapter predates activation controls.",
                        "Import the updated Text Studio integration from the current bundle."));
                }
            }
            // Both editions use GameCreator.Runtime.Dialogue. An exact GC2 API asset disambiguates them even during reload.
            state.CompanionInstalled = core
                ? HasFile(Core2Sdk) && HasFile(Core2Instruction)
                : HasFile(Dialogue2Sdk) && HasFile(Dialogue2Unit);
            if (state.CompanionInstalled && (PackageInfo.FindForPackageName(VisualScriptPackage) != null ||
                !core && PackageInfo.FindForPackageName(Dialogue3Package) != null))
            {
                state.AddIssue(new TextStudioIntegrationIssue(TextStudioIntegrationIssueSeverity.Info,
                    "Game Creator 3 is installed", "The Game Creator 2 adapter is suspended while its successor is installed.",
                    "Use the Game Creator 3 Dialogue integration.", true));
            }
        }

        internal static void ValidateDialogue3(TextStudioIntegrationState state, string visualScriptVersion)
        {
#if !UNITY_6000_5_OR_NEWER
            state.CompanionVersionSupported = false;
            state.AddIssue(new TextStudioIntegrationIssue(TextStudioIntegrationIssueSeverity.Error,
                "Unity 6.5 required", "Dialogue 3 requires Unity 6.5 or newer.",
                "Open the project in a supported Unity editor.", true));
#endif
            if (!state.CompanionInstalled)
                return;
            if (!InRange(state.CompanionVersion, "3.0.0", "4.0.0"))
            {
                state.CompanionVersionSupported = false;
                state.AddIssue(new TextStudioIntegrationIssue(TextStudioIntegrationIssueSeverity.Error,
                    "Unsupported Dialogue edition", "This adapter supports Dialogue 3.x.",
                    "Install Dialogue 3 through Package Manager.", true));
            }
            if (!InRange(visualScriptVersion, "1.0.5", "2.0.0"))
            {
                state.CompanionVersionSupported = false;
                state.AddIssue(new TextStudioIntegrationIssue(TextStudioIntegrationIssueSeverity.Error,
                    "Visual Script dependency required", "Dialogue 3 requires Visual Script 1.x, version 1.0.5 or newer.",
                    "Install or update Catsoft Visual Script.", true));
            }
        }

        static bool InRange(string version, string minimum, string maximum) =>
            IntegrationPackageRevisionComparer.TryCompareVersions(version, minimum, out int lower) && lower >= 0 &&
            IntegrationPackageRevisionComparer.TryCompareVersions(version, maximum, out int upper) && upper < 0;

        static bool HasFile(string guid, string deletingPath = null)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || !File.Exists(FileUtil.GetPhysicalPath(path)))
                return false;
            return string.IsNullOrEmpty(deletingPath) || !string.Equals(path, deletingPath, StringComparison.OrdinalIgnoreCase) &&
                !path.StartsWith(deletingPath + "/", StringComparison.OrdinalIgnoreCase);
        }

        static void Synchronize() => Synchronize(null, false);

        static void ClearLegacyAvailability() => Synchronize(null, true);

        internal static void BeforeDelete(string path)
        {
            if ((AssetDatabase.IsValidFolder(path) || RelevantAsset(path)) &&
                (ContainsAsset(path, Core2Sdk) || ContainsAsset(path, Core2Instruction) ||
                 ContainsAsset(path, Dialogue2Sdk) || ContainsAsset(path, Dialogue2Unit) ||
                 ContainsAsset(path, Core2Adapter) || ContainsAsset(path, Dialogue2Adapter)))
                Synchronize(path, false);
        }

        static bool ContainsAsset(string root, string guid)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            return string.Equals(root, path, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool RelevantAsset(string path)
        {
            string name = Path.GetFileName(path);
            return name is "GameCreator.Runtime.Core.asmdef" or "GameCreator.Runtime.Dialogue.asmdef" or
                "TextStudio.Integration.GameCreator2.asmdef" or "TextStudio.Integration.GameCreator2.Dialogue.asmdef" or
                "Instruction.cs" or "TDialogueUnitUI.cs";
        }

        static void Synchronize(string deletingPath, bool closing)
        {
            if (AssetDatabase.IsAssetImportWorkerProcess())
                return;
            TextStudioGameCreatorPreferences preferences = TextStudioGameCreatorPreferences.instance;
            bool core = !closing && !preferences.disableCore2 && HasFile(Core2Adapter, deletingPath) &&
                HasFile(Core2Sdk, deletingPath) && HasFile(Core2Instruction, deletingPath) &&
                PackageInfo.FindForPackageName(VisualScriptPackage) == null;
            bool dialogue = core && !preferences.disableDialogue2 && HasFile(Dialogue2Adapter, deletingPath) &&
                HasFile(Dialogue2Sdk, deletingPath) && HasFile(Dialogue2Unit, deletingPath) &&
                PackageInfo.FindForPackageName(Dialogue3Package) == null;
            HashSet<BuildTargetGroup> groups = new HashSet<BuildTargetGroup>();
            string recorded = SessionState.GetString(TargetGroupsKey, string.Empty);
            foreach (string entry in recorded.Split(','))
                if (int.TryParse(entry, out int value))
                    groups.Add((BuildTargetGroup)value);
            BuildTargetGroup active = BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);
            bool addedActive = active != BuildTargetGroup.Unknown && groups.Add(active);
            bool changed = false;
            foreach (BuildTargetGroup group in groups)
            {
                changed |= SetSymbols(NamedBuildTarget.FromBuildTargetGroup(group), core, dialogue, preferences.disableDialogue3);
                if (group == BuildTargetGroup.Standalone)
                    changed |= SetSymbols(NamedBuildTarget.Server, core, dialogue, preferences.disableDialogue3);
            }
            if (addedActive && (changed || core || dialogue || preferences.disableDialogue3) && !closing)
                SessionState.SetString(TargetGroupsKey, string.IsNullOrEmpty(recorded) ? ((int)active).ToString() : recorded + "," + (int)active);
            if (closing && changed)
            {
                foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset"))
                    if (asset is PlayerSettings)
                        AssetDatabase.SaveAssetIfDirty(asset);
            }
        }

        static bool SetSymbols(NamedBuildTarget target, bool core, bool dialogue, bool disableDialogue3)
        {
            PlayerSettings.GetScriptingDefineSymbols(target, out string[] current);
            List<string> symbols = new List<string>(current);
            bool changed = SetSymbol(symbols, Core2Symbol, core);
            changed |= SetSymbol(symbols, Dialogue2Symbol, dialogue);
            changed |= SetSymbol(symbols, DisableDialogue3Symbol, disableDialogue3);
            if (changed)
                PlayerSettings.SetScriptingDefineSymbols(target, symbols.ToArray());
            return changed;
        }

        static bool SetSymbol(List<string> symbols, string symbol, bool enabled)
        {
            if (symbols.Contains(symbol) == enabled)
                return false;
            if (enabled)
                symbols.Add(symbol);
            else
                symbols.Remove(symbol);
            return true;
        }
    }

    internal sealed class TextStudioGameCreatorTargetChange : IActiveBuildTargetChanged
    {
        public int callbackOrder => 0;
        public void OnActiveBuildTargetChanged(BuildTarget previousTarget, BuildTarget newTarget) =>
            TextStudioGameCreatorActivation.QueueSynchronization();
    }

    internal sealed class TextStudioGameCreatorAssetChanges : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom, bool didDomainReload)
        {
            if (didDomainReload || Array.Exists(imported, TextStudioGameCreatorActivation.RelevantAsset) ||
                Array.Exists(deleted, TextStudioGameCreatorActivation.RelevantAsset) ||
                Array.Exists(moved, TextStudioGameCreatorActivation.RelevantAsset) ||
                Array.Exists(movedFrom, TextStudioGameCreatorActivation.RelevantAsset))
                TextStudioGameCreatorActivation.QueueSynchronization();
        }
    }

    internal sealed class TextStudioGameCreatorAssetDeletion : AssetModificationProcessor
    {
        static AssetDeleteResult OnWillDeleteAsset(string path, RemoveAssetOptions options)
        {
            TextStudioGameCreatorActivation.BeforeDelete(path);
            return AssetDeleteResult.DidNotDelete;
        }
    }
}
