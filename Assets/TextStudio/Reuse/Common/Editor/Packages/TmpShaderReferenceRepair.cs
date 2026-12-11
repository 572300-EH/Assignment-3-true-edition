using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ImpossibleRobert.Common.Editor.Packages
{
    /// <summary>
    /// Rebinds TextMesh Pro materials in first-party packages whose saved shader reference does not resolve. TMP Essential
    /// Resources, earlier TextMesh Pro releases and uGUI 7, which ships the TMP shaders inside its package, store each TMP
    /// shader under a different GUID, so a shipped material resolves in only some Unity versions. The GUID the material
    /// stores names the TMP shader, which is then found by its stable shader name.
    /// </summary>
    /// <remarks>
    /// Package editor initializers register the GUIDs of the actual shipped assets that use these shaders.
    /// Repairs are saved only where <see cref="PackageAssetOwnership.IsProjectOwned"/> allows. Other repairs
    /// stay in memory and are applied again after domain reloads and scene loads, which can unload the assets.
    /// </remarks>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class TmpShaderReferenceRepair
    {
        const string ErrorShaderName = "Hidden/InternalErrorShader";
        const string ProbeShaderName = "TextMeshPro/Mobile/Distance Field";
        const string CacheKey = "ImpossibleRobert.Common.TmpShaderReferenceRepair.Asset.";
        const string MemoryPrefix = "memory:";

        // Shader name, then its GUIDs in earlier TextMesh Pro releases, TMP Essential Resources and uGUI 7, as listed in
        // uGUI 7's PackageConversionData.json. The Surface shaders have no uGUI 7 counterpart.
        static readonly string[][] s_shaderGuids =
        {
            new[] { "TextMeshPro/Bitmap", "edfcf888cd11d9245b91d2883049a57e", "128e987d567d4e2c824d754223b3f3b0", "95ccbecb7cf14cc2bbd06888665ae1cc" },
            new[] { "TextMeshPro/Bitmap Custom Atlas", "48bb5f55d8670e349b6e614913f9d910", "9b353cff71f94293aa3a1b84ec7726a8" },
            new[] { "TextMeshPro/Mobile/Bitmap", "d1cf17907700cb647aa3ea423ba38f2e", "1e3b057af24249748ff873be7fafee47", "8e65cc65e85c4c1f80405a3bcc6b004b" },
            new[] { "TextMeshPro/Distance Field", "dca26082f9cb439469295791d9f76fe5", "68e6db2ebdc24f95958faec2be5558d6", "abcf10cc92e843dd8530c741953ac8fd" },
            new[] { "TextMeshPro/Distance Field Overlay", "4a7755d6b5b67874f89c85f56f95fe97", "dd89cf5b9246416f84610a006f916af7", "90037dd8d748477399c1be07e85eb288" },
            new[] { "TextMeshPro/Distance Field SSD", "14eb328de4b8eb245bb7cea29e4ac00b", "ab4ae7a015a441e79ffd42ca1c8ecf10" },
            new[] { "TextMeshPro/Distance Field - SpaceWarp", "b5ab6cb89ffa7004ca59c01dddd06493", "3cede5ba99c240c288e2fc02b961c7d4" },
            new[] { "TextMeshPro/Distance Field SSD - SpaceWarp", "5c6f31a5a80ebc04f8bcfdeed8327fe1", "0557482ffe6241d584b7ad91cfd7ad49" },
            new[] { "TextMeshPro/Distance Field (Surface)", "f7ada0af4f174f0694ca6a487b8f543d" },
            new[] { "TextMeshPro/Mobile/Distance Field", "cafd18099dfc0114896e0a8b277b81b6", "fe393ace9b354375a9cb14cdbbc28be4", "f99637934d35413090e376899561717a" },
            new[] { "TextMeshPro/Mobile/Distance Field - Masking", "afc255f7c2be52e41973a3d10a2e632d", "bc1ede39bf3643ee8e493720e4259791", "7d48a8a963564c8babfa426684695bb8" },
            new[] { "TextMeshPro/Mobile/Distance Field Overlay", "9ecb3fe313cb5f7478141eba4a2d54ed", "a02a7d8c237544f1962732b55a9aebf1", "2dbab6ddeacf4399a9d621920215cec0" },
            new[] { "TextMeshPro/Mobile/Distance Field SSD", "c8d12adcee749c344b8117cf7c7eb912", "37f0765cde2f40f8bec87d141295c99c" },
            new[] { "TextMeshPro/Mobile/Distance Field - SpaceWarp", "2ae3f84ba70f31a448850bf95ca45125", "082483ce6e2c49e58894bcef425c54ea" },
            new[] { "TextMeshPro/Mobile/Distance Field SSD - SpaceWarp", "2f52e8cb070aaf94289b130df84e2882", "3dbce2c8fcef47d6b790c168260e4ca4" },
            new[] { "TextMeshPro/Mobile/Distance Field - 2 Pass", "0178fcb869bafef4690d177d31d17db8", "92552ea265b64b9d80e770ea1d0dbd5b" },
            new[] { "TextMeshPro/Mobile/Distance Field (Surface)", "85187c2149c549c5b33f0cdb02836b17" },
            new[] { "TextMeshPro/Sprite", "3a1c68c8292caf046bd21158886c5e40", "cf81c85f95fe47e1a27f6ae460cf182c", "c13dbb07723c428a869261a1220bd4a2" },
            new[] { "TextMeshPro/SRP/TMP_SDF-URP Lit", "a3d800b099a06e0478fb790c5e79057a", "e29e7355e8f14ae2a18b9218039b72e2" },
            new[] { "TextMeshPro/SRP/TMP_SDF-URP Unlit", "124c112a6e8f1a54e8b0870e881b56d8", "3233e7968f094bc2b7cd2f93841bac91" },
            new[] { "TextMeshPro/SRP/TMP_SDF-HDRP LIT", "ca2ed216f98028c4dae6c5224a952b3c", "9b2782d4f28245a28a30830493625044" },
            new[] { "TextMeshPro/SRP/TMP_SDF-HDRP UNLIT", "f63d574838ccfb44f84acc05fed0af48", "f22099489d7f4a14a13a8e2fdb12691c" }
        };

        static readonly Dictionary<string, string> s_shaderNamesByGuid = CreateShaderNamesByGuid();
        static readonly HashSet<string> s_shaderNames = CreateShaderNames();
        static readonly Dictionary<string, List<string>> s_authoredShaders = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> s_registeredPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> s_missingAssets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> s_memoryBindings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> s_shaderPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> s_knownFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> s_missingShaderNames = new HashSet<string>(StringComparer.Ordinal);
        static readonly Queue<string> s_work = new Queue<string>();
        static readonly HashSet<string> s_pendingGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> s_forcedGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static bool s_shaderPathsResolved;
        static bool s_waitingForShaders;
        static bool s_queued;

        /// <summary>Raised for each repaired material so editors that know TextMesh Pro can rebuild text rendered with it.</summary>
        public static event Action<Material> MaterialRepaired;

        /// <summary>Registers shipped material or font/sprite asset GUIDs that reference this authored TMP shader GUID.
        /// Register an asset for each distinct TMP shader it stores.</summary>
        public static void RegisterAssets(string authoredShaderGuid, params string[] assetGuids)
        {
            if (!IsKnownShaderGuid(authoredShaderGuid) || assetGuids == null) return;
            authoredShaderGuid = authoredShaderGuid.ToLowerInvariant();
            foreach (string assetGuid in assetGuids)
            {
                if (string.IsNullOrEmpty(assetGuid)) continue;
                string guid = assetGuid.ToLowerInvariant();
                if (!s_authoredShaders.TryGetValue(guid, out List<string> shaders))
                {
                    shaders = new List<string>();
                    s_authoredShaders.Add(guid, shaders);
                }
                if (shaders.Contains(authoredShaderGuid)) continue;
                shaders.Add(authoredShaderGuid);
                shaders.Sort(StringComparer.Ordinal);
                Enqueue(guid);
            }
            Schedule();
        }

        /// <summary>True for serialized shader GUIDs with a known equivalent in other TextMesh Pro resource versions.</summary>
        public static bool IsKnownShaderGuid(string guid) => !string.IsNullOrEmpty(guid) && s_shaderNamesByGuid.ContainsKey(guid);

        /// <summary>
        /// Assigns the TextMesh Pro shader that the material's saved, unresolved shader reference names. Returns false when
        /// the shader resolves, the reference is not a TMP shader, or that shader is not available in this project.
        /// </summary>
        public static bool RepairMaterial(Material material)
        {
            return RepairMaterial(material, out _);
        }

        static bool RepairMaterial(Material material, out string missingShaderName)
        {
            missingShaderName = null;
            if (material == null || !IsShaderMissing(material)) return false;
            if (!TryGetSavedShaderName(material, out string shaderName)) return false;

            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                missingShaderName = shaderName;
                return false;
            }

            // The material keeps its saved properties and keywords while the shader is missing, so it renders as authored.
            material.shader = shader;
            return true;
        }

        internal static bool TryGetSavedShaderName(Material material, out string shaderName)
        {
            shaderName = null;
            using (SerializedObject serializedMaterial = new SerializedObject(material))
            {
                SerializedProperty shaderProperty = serializedMaterial.FindProperty("m_Shader");
                return shaderProperty != null &&
                       UnityEditorCompat.TryGetReferencedAssetGuid(shaderProperty, out string guid) &&
                       s_shaderNamesByGuid.TryGetValue(guid, out shaderName);
            }
        }

        internal static void HandleAssetChanges(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths = null)
        {
            if (s_authoredShaders.Count == 0) return;

            bool shaderChanged = ForgetPaths(deletedAssets);
            shaderChanged |= ForgetPaths(movedFromAssetPaths);
            bool shaderImported = false;
            bool candidateImported = false;
            int changedCount = (importedAssets?.Length ?? 0) + (movedAssets?.Length ?? 0);
            // An optional font may be absent indefinitely. Use the smaller set for GUID lookups.
            bool lookupIncoming = changedCount <= s_missingAssets.Count;
            shaderChanged |= CollectPaths(importedAssets, false, lookupIncoming, ref shaderImported, ref candidateImported);
            shaderChanged |= CollectPaths(movedAssets, true, lookupIncoming, ref shaderImported, ref candidateImported);
            if (candidateImported && !lookupIncoming)
            {
                foreach (string guid in s_missingAssets)
                    if (GetCandidatePath(guid) != null) Enqueue(guid, true);
            }

            // A project may supply a shader with a familiar TMP name and its own GUID.
            if (shaderImported && !shaderChanged)
            {
                if (s_waitingForShaders)
                    shaderChanged = HasAvailableShader();
                else
                {
                    foreach (string name in s_missingShaderNames)
                    {
                        if (Shader.Find(name) == null) continue;
                        shaderChanged = true;
                        break;
                    }
                }
            }

            if (shaderChanged)
            {
                s_waitingForShaders = false;
                s_shaderPathsResolved = false;
                s_missingShaderNames.Clear();
                foreach (string guid in s_authoredShaders.Keys) Enqueue(guid, true);
            }
            Schedule();
        }

        static bool CollectPaths(string[] paths, bool moved, bool lookupIncoming, ref bool shaderImported, ref bool candidateImported)
        {
            if (paths == null) return false;
            bool shaderChanged = false;
            foreach (string path in paths)
            {
                if (string.IsNullOrEmpty(path)) continue;
                if (IsCandidatePath(path))
                {
                    candidateImported = true;
                    if (s_registeredPaths.TryGetValue(path, out string guid))
                        Enqueue(guid, true);
                    else if (lookupIncoming)
                    {
                        guid = AssetDatabase.AssetPathToGUID(path);
                        if (s_missingAssets.Contains(guid)) Enqueue(guid, true);
                    }
                }
                else if (IsShaderPath(path))
                {
                    shaderImported = true;
                    shaderChanged |= s_shaderPaths.Contains(path) || IsKnownShaderGuid(AssetDatabase.AssetPathToGUID(path));
                }
                else if (moved && AssetDatabase.IsValidFolder(path))
                {
                    // Unity can report only the folder move. Re-resolve registered identities, including its children.
                    foreach (string guid in s_authoredShaders.Keys)
                        if (IsUnder(AssetDatabase.GUIDToAssetPath(guid), path)) Enqueue(guid, true);
                }
            }
            return shaderChanged;
        }

        static bool ForgetPaths(string[] paths)
        {
            if (paths == null || paths.Length == 0) return false;
            bool shaderChanged = false;
            foreach (string path in paths)
            {
                if (string.IsNullOrEmpty(path)) continue;
                if (s_registeredPaths.TryGetValue(path, out string guid))
                {
                    s_registeredPaths.Remove(path);
                    s_missingAssets.Add(guid);
                    ForgetResult(guid);
                }
                if (IsShaderPath(path))
                    shaderChanged |= s_shaderPaths.Remove(path) || IsKnownShaderGuid(AssetDatabase.AssetPathToGUID(path));
                if (s_knownFolders.Remove(path))
                {
                    s_knownFolders.RemoveWhere(oldFolder => IsUnder(oldFolder, path));
                    foreach (string oldPath in new List<string>(s_registeredPaths.Keys))
                    {
                        if (!IsUnder(oldPath, path)) continue;
                        string oldGuid = s_registeredPaths[oldPath];
                        s_registeredPaths.Remove(oldPath);
                        s_missingAssets.Add(oldGuid);
                        ForgetResult(oldGuid);
                    }
                    shaderChanged |= s_shaderPaths.RemoveWhere(oldPath => IsUnder(oldPath, path)) > 0;
                }
            }
            return shaderChanged;
        }

        // A folder move or deletion may be Unity's only notification about all of its children.
        static void RememberFolders(string path)
        {
            int slash = path.LastIndexOf('/');
            while (slash > 0)
            {
                path = path.Substring(0, slash);
                if (!s_knownFolders.Add(path)) break;
                slash = path.LastIndexOf('/');
            }
        }

        static bool IsUnder(string path, string folder) =>
            !string.IsNullOrEmpty(path) && path.Length > folder.Length && path[folder.Length] == '/' &&
            path.StartsWith(folder, StringComparison.OrdinalIgnoreCase);

        static bool IsCandidatePath(string path) =>
            path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase);

        static string GetCandidatePath(string guid)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || !IsCandidatePath(path)) return null;
            string existingGuid = AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets);
            return string.Equals(existingGuid, guid, StringComparison.OrdinalIgnoreCase) ? path : null;
        }

        static bool IsShaderPath(string path) =>
            path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase);

        static void HandleSceneOpened(Scene scene, OpenSceneMode mode)
        {
            foreach (string guid in s_memoryBindings) Enqueue(guid);
            Schedule();
        }

        static void Enqueue(string guid, bool force = false)
        {
            if (string.IsNullOrEmpty(guid)) return;
            if (force) s_forcedGuids.Add(guid);
            if (s_pendingGuids.Add(guid)) s_work.Enqueue(guid);
        }

        static void Schedule()
        {
            if (s_queued || s_waitingForShaders || s_work.Count == 0) return;
            s_queued = true;
            EditorApplication.delayCall += Run;
        }

        static void Run()
        {
            EditorApplication.delayCall -= Run;
            s_queued = false;
            if (!EditorApplication.isCompiling && !EditorApplication.isUpdating)
                RepairPending(EditorApplication.timeSinceStartup + 0.008);
            Schedule();
        }

        /// <summary>Checks queued assets until the deadline, returning the number of files repaired.</summary>
        internal static int RepairPending(double deadline = double.PositiveInfinity)
        {
            if (s_work.Count == 0) return 0;
            if (!HasAvailableShader())
            {
                s_waitingForShaders = true;
                return 0;
            }

            s_waitingForShaders = false;
            if (!s_shaderPathsResolved)
            {
                foreach (string shaderGuid in s_shaderNamesByGuid.Keys)
                {
                    string shaderPath = AssetDatabase.GUIDToAssetPath(shaderGuid);
                    if (!string.IsNullOrEmpty(shaderPath)) RememberShader(shaderPath);
                }
                s_shaderPathsResolved = true;
            }
            int repaired = 0;
            while (s_work.Count > 0)
            {
                string guid = s_work.Dequeue();
                s_pendingGuids.Remove(guid);
                try
                {
                    if (CheckAsset(guid, s_forcedGuids.Remove(guid))) repaired++;
                }
                catch (Exception exception)
                {
                    SessionState.EraseString(CacheKey + guid);
                    Debug.LogException(new InvalidOperationException("Could not check the registered TextMesh Pro asset " + guid + ".", exception));
                }
                if (EditorApplication.timeSinceStartup >= deadline) break;
            }
            VerificationCache.Flush();
            if (repaired > 0) InternalEditorUtility.RepaintAllViews();
            return repaired;
        }

        static bool HasAvailableShader()
        {
            if (Shader.Find(ProbeShaderName) != null) return true;
            // Individual shader variants can be installed independently of the usual mobile SDF shader.
            foreach (string[] entry in s_shaderGuids)
                if (Shader.Find(entry[0]) != null) return true;
            return false;
        }

        static bool CheckAsset(string guid, bool force)
        {
            string path = GetCandidatePath(guid);
            if (path == null)
            {
                s_missingAssets.Add(guid);
                ForgetResult(guid);
                return false;
            }
            s_registeredPaths[path] = guid;
            s_missingAssets.Remove(guid);
            RememberFolders(path);

            string key = CacheKey + guid;
            List<string> authored = s_authoredShaders[guid];
            string declaration = string.Join(",", authored);
            string hash = AssetDatabase.GetAssetDependencyHash(path) + declaration;
            string prior = SessionState.GetString(key, string.Empty);
            if (!force && prior == hash) return false;

            // On a normal install every declared shader is a direct dependency. Prove that each actual GUID
            // resolves before loading the font's embedded atlas. Changed assets and prior in-memory repairs need
            // inspection of the individual materials, including user edits beyond the shipped declaration.
            string[] dependencies = null;
            if (prior.Length == 0 || prior == hash)
            {
                dependencies = AssetDatabase.GetDependencies(path, false);
                if (AuthoredShadersResolve(authored, dependencies))
                {
                    SessionState.SetString(key, hash);
                    SetMemoryBinding(guid, false);
                    return false;
                }
            }

            bool projectOwned = PackageAssetOwnership.IsProjectOwned(path);
            // A saved repair has a different shader GUID from its original registration. The same project-owned
            // file can reuse a previous full verification after restart, including files with mixed submaterials.
            if (projectOwned && !prior.StartsWith(MemoryPrefix, StringComparison.Ordinal) &&
                VerificationCache.Matches(guid, hash, path))
            {
                SessionState.SetString(key, hash);
                SetMemoryBinding(guid, false);
                return false;
            }
            bool repaired = false;
            bool needsBinding = false;
            bool unavailable = false;
            bool hasTmpMaterial = false;
            bool allMaterialsHealthy = true;
            bool hasAlternateShader = false;
            bool dirtyMaterial = false;
            HashSet<string> boundShaderPaths = projectOwned ? new HashSet<string>(StringComparer.Ordinal) : null;
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(asset is Material material)) continue;
                if (RepairMaterial(material, out string missingShaderName))
                {
                    if (projectOwned) EditorUtility.SetDirty(material);
                    else EditorUtility.ClearDirty(material);
                    repaired = true;
                    needsBinding = true;
                    NotifyMaterialRepaired(material);
                }
                else if (missingShaderName != null)
                {
                    s_missingShaderNames.Add(missingShaderName);
                    unavailable = true;
                    allMaterialsHealthy = false;
                    continue;
                }
                if (IsShaderMissing(material)) allMaterialsHealthy = false;
                if (projectOwned && EditorUtility.IsDirty(material)) dirtyMaterial = true;
                Shader bound = material.shader;
                if (bound == null || !s_shaderNames.Contains(bound.name)) continue;
                hasTmpMaterial = true;
                string shaderPath = AssetDatabase.GetAssetPath(bound);
                if (string.IsNullOrEmpty(shaderPath)) continue;
                RememberShader(shaderPath);
                if (projectOwned && boundShaderPaths.Add(shaderPath) && !authored.Contains(AssetDatabase.AssetPathToGUID(shaderPath)))
                    hasAlternateShader = true;
                if (needsBinding) continue;

                // Another editor callback may already have bound this material in memory. Check its actual shader,
                // after inspecting each material, so a healthy sibling cannot hide a missing reference.
                if (dependencies == null) dependencies = AssetDatabase.GetDependencies(path, false);
                needsBinding = Array.IndexOf(dependencies, shaderPath) < 0;
            }

            bool memoryOnly = !projectOwned && (needsBinding || (hasTmpMaterial && prior == MemoryPrefix + hash));
            SetMemoryBinding(guid, memoryOnly);
            if (needsBinding && projectOwned)
            {
                Object main = AssetDatabase.LoadMainAssetAtPath(path);
                EditorUtility.SetDirty(main);
                AssetDatabase.SaveAssetIfDirty(main);
                hash = AssetDatabase.GetAssetDependencyHash(path) + declaration;
                dirtyMaterial = EditorUtility.IsDirty(main);
                dependencies = null;
            }
            if (projectOwned && allMaterialsHealthy && !dirtyMaterial && hasTmpMaterial && (repaired || hasAlternateShader))
            {
                if (dependencies == null) dependencies = AssetDatabase.GetDependencies(path, false);
                if (boundShaderPaths.IsSubsetOf(dependencies)) VerificationCache.Record(guid, hash, path);
            }
            if (unavailable && !memoryOnly) SessionState.EraseString(key);
            else SessionState.SetString(key, memoryOnly ? MemoryPrefix + hash : hash);
            return repaired;
        }

        static bool AuthoredShadersResolve(List<string> authored, string[] dependencies)
        {
            foreach (string shaderGuid in authored)
            {
                string shaderPath = AssetDatabase.GUIDToAssetPath(shaderGuid);
                if (string.IsNullOrEmpty(shaderPath) || !IsShaderPath(shaderPath) || Array.IndexOf(dependencies, shaderPath) < 0)
                    return false;
            }
            return true;
        }

        static void NotifyMaterialRepaired(Material material)
        {
            Action<Material> listeners = MaterialRepaired;
            if (listeners == null) return;
            foreach (Action<Material> listener in listeners.GetInvocationList())
            {
                try
                {
                    listener(material);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, material);
                }
            }
        }

        static void SetMemoryBinding(string guid, bool needed)
        {
            if (needed)
            {
                if (s_memoryBindings.Add(guid) && s_memoryBindings.Count == 1)
                    EditorSceneManager.sceneOpened += HandleSceneOpened;
            }
            else if (s_memoryBindings.Remove(guid) && s_memoryBindings.Count == 0)
            {
                EditorSceneManager.sceneOpened -= HandleSceneOpened;
            }
        }

        static void RememberShader(string path)
        {
            if (s_shaderPaths.Add(path)) RememberFolders(path);
        }

        static void ForgetResult(string guid)
        {
            SessionState.EraseString(CacheKey + guid);
            SetMemoryBinding(guid, false);
        }

        // Only persisted conversions need cross-session storage. Healthy authored assets use their normal direct
        // dependencies and read-only packages must always re-establish their bindings in memory.
        [Serializable]
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        sealed class VerificationCache
        {
            const string FileName = "Library/Wetzold.TmpShaderBindings.cache";
            static VerificationCache s_instance;
            static bool s_dirty;

            [Serializable]
            sealed class Entry
            {
                public string guid;
                public string signature;
            }

            [SerializeField] string version;
            [SerializeField] List<Entry> entries = new List<Entry>();

            static VerificationCache Load()
            {
                if (s_instance != null) return s_instance;
                string currentVersion = "1/" + Application.unityVersion;
                try
                {
                    if (File.Exists(FileName))
                    {
                        VerificationCache loaded = JsonUtility.FromJson<VerificationCache>(File.ReadAllText(FileName));
                        if (loaded != null && loaded.version == currentVersion && loaded.entries != null)
                        {
                            loaded.entries.RemoveAll(entry => entry == null || string.IsNullOrEmpty(entry.guid));
                            return s_instance = loaded;
                        }
                    }
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException)
                {
                    Debug.LogWarning("Could not read the TMP shader verification cache. " + exception.Message);
                }
                return s_instance = new VerificationCache { version = currentVersion };
            }

            public static bool Matches(string guid, string hash, string path)
            {
                Entry entry = Load().entries.Find(item => item.guid == guid);
                return entry != null && entry.signature == hash + "|" + path;
            }

            public static void Record(string guid, string hash, string path)
            {
                VerificationCache cache = Load();
                Entry entry = cache.entries.Find(item => item.guid == guid);
                string signature = hash + "|" + path;
                if (entry != null && entry.signature == signature) return;
                if (entry == null)
                {
                    entry = new Entry { guid = guid };
                    cache.entries.Add(entry);
                }
                entry.signature = signature;
                s_dirty = true;
            }

            public static void Flush()
            {
                if (!s_dirty) return;
                s_dirty = false;
                s_instance.entries.RemoveAll(entry => !s_authoredShaders.ContainsKey(entry.guid));
                try
                {
                    string temporary = FileName + ".tmp";
                    File.WriteAllText(temporary, JsonUtility.ToJson(s_instance));
                    if (File.Exists(FileName)) File.Replace(temporary, FileName, null);
                    else File.Move(temporary, FileName);
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    Debug.LogWarning("Could not write the TMP shader verification cache. " + exception.Message);
                }
            }
        }

        static bool IsShaderMissing(Material material)
        {
            Shader shader = material.shader;
            return shader == null || string.Equals(shader.name, ErrorShaderName, StringComparison.Ordinal);
        }

        static HashSet<string> CreateShaderNames()
        {
            const string tmpPrefix = "TextMeshPro/";
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (string[] entry in s_shaderGuids)
            {
                string name = entry[0];
                names.Add(name);
                // uGUI 7 retains the old lookup aliases, while Shader.name reports the packaged name.
                names.Add(name.Insert(tmpPrefix.Length, "Default/"));
            }
            return names;
        }

        static Dictionary<string, string> CreateShaderNamesByGuid()
        {
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < s_shaderGuids.Length; i++)
            {
                for (int j = 1; j < s_shaderGuids[i].Length; j++)
                    names.Add(s_shaderGuids[i][j], s_shaderGuids[i][0]);
            }

            return names;
        }

    }

    sealed class TmpShaderReferenceRepairPostprocessor : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            TmpShaderReferenceRepair.HandleAssetChanges(importedAssets, deletedAssets, movedAssets, movedFromAssetPaths);
        }
    }
}
