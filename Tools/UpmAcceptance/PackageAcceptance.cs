using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using TramaRoads;
using TramaRoads.Editor;
using UnityEditor;
using UnityEditor.PackageManager;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TramaRoads.UpmAcceptance
{
    /// <summary>CLI smoke used only by the owned UPM consumer projects.</summary>
    public static class PackageAcceptance
    {
        private const int CaptureWidth = 1280;
        private const int CaptureHeight = 720;

        [Serializable]
        private sealed class Config
        {
            public int schemaVersion;
            public string pipeline;
            public string pipelinePackage;
            public string pipelineVersion;
            public bool visualsIncluded;
            public string corePackage;
            public string coreVersion;
            public string coreTarball;
            public string coreTarballSha256;
            public string visualPackage;
            public string visualVersion;
            public string visualTarball;
            public string visualTarballSha256;
            public VisualConfig visual;
        }

        [Serializable]
        private sealed class VisualConfig
        {
            public string shader;
            public string renderPipelineTag;
            public string profile;
            public string lightingProfile;
            public string pipelineAsset;
            public MaterialsConfig materials;
        }

        [Serializable]
        private sealed class MaterialsConfig
        {
            public string asphalt;
            public string sidewalk;
            public string curb;
            public string whiteMarking;
            public string yellowMarking;
            public string signBorder;
            public string signText;
        }

        [Serializable]
        private sealed class PackageJson
        {
            public string name;
            public string version;
        }

        [Serializable]
        private sealed class Proof
        {
            public string status;
            public string pipeline;
            public string unityVersion;
            public bool visualsIncluded;
            public string coreVersion;
            public string coreTarballSha256;
            public string visualVersion;
            public string visualTarballSha256;
            public int firstCreateSections;
            public int secondCreateSections;
            public int connectionsAfterSecondCreate;
            public int colliderCount;
            public int uniqueCollidersAfterRebuild;
            public int verifiedInstalledFiles;
            public bool emptyBaselineDirtyFlagChanged;
            public int generatedMeshCount;
            public int captureWidth;
            public int captureHeight;
            public int captureNonBackgroundPixels;
            public int roadContributionPixels;
            public string captureFile;
            public string errorType;
            public string[] checks;
        }

        private sealed class SectionSnapshot
        {
            public RoadSection Section;
            public string StableId;
            public RoadSection ConnectedFrom;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
            public Mesh[] Meshes;
        }

        private sealed class SceneSnapshot
        {
            public Scene Scene;
            public string Name;
            public string Path;
            public bool IsDirty;
            public GameObject[] Roots;
            public string SavedFileSha256;
        }

        private static readonly List<string> CompletedChecks = new List<string>();
        private static Config config;
        private static Proof proof;
        private static Scene qaScene;
        private static bool hasQaScene;

        public static void Run()
        {
            PrepareOwnedConsumerBaseline();
            CompletedChecks.Clear();
            proof = new Proof
            {
                status = "FAIL",
                pipeline = string.Empty,
                unityVersion = Application.unityVersion,
                checks = Array.Empty<string>()
            };
            Exception failure = null;
            bool previousAsyncShaderCompilation = ShaderUtil.allowAsyncCompilation;
            Scene activeSceneBefore = SceneManager.GetActiveScene();
            SceneSnapshot[] originalScenes = CaptureLoadedScenes();

            try
            {
                RunChecks();
            }
            catch (Exception exception)
            {
                failure = exception;
                proof.errorType = exception.GetType().Name;
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = previousAsyncShaderCompilation;
                if (hasQaScene && qaScene.IsValid() && qaScene.isLoaded)
                {
                    try { EditorSceneManager.CloseScene(qaScene, true); }
                    catch (Exception exception) { failure = failure ?? exception; }
                }
                if (activeSceneBefore.IsValid() && activeSceneBefore.isLoaded)
                    SceneManager.SetActiveScene(activeSceneBefore);
                try
                {
                    CheckOriginalScenesUnchanged(originalScenes);
                }
                catch (Exception exception)
                {
                    failure = failure ?? exception;
                    proof.errorType = exception.GetType().Name;
                }
            }

            proof.checks = CompletedChecks.ToArray();
            proof.status = failure == null ? "PASS" : "FAIL";
            try { WriteProof(); }
            catch (Exception exception)
            {
                failure = failure ?? exception;
                proof.status = "FAIL";
                proof.errorType = exception.GetType().Name;
                Debug.LogException(exception);
            }

            if (failure != null)
            {
                Debug.LogException(failure);
                Debug.LogError("Trama Roads UPM acceptance failed: " + failure.GetType().Name + ".");
                EditorApplication.Exit(1);
            }
            else
            {
                Debug.Log("Trama Roads UPM acceptance passed for " + config.pipeline + ".");
            }
        }

        private static void PrepareOwnedConsumerBaseline()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string marker = Path.Combine(projectRoot, ".tramaroads-upm-owned.json");
            if (!Application.isBatchMode || !File.Exists(marker) ||
                !HasJsonPair(File.ReadAllText(marker), "owner", "TramaRoads.UPMAcceptance"))
                throw new InvalidOperationException("Acceptance requires the owned CLI consumer project.");

            // Unity refuses an additive scene beside an unsaved untitled startup scene.
            // Save only the empty startup scene in the private QA consumer, before taking snapshots.
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (!scene.isLoaded || !string.IsNullOrEmpty(scene.path)) continue;
                if (scene.isDirty || scene.rootCount != 0)
                    throw new InvalidOperationException("Acceptance cannot bootstrap an unsaved scene containing edits.");
                const string folder = "Assets/TramaRoadsUpmQA";
                if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "TramaRoadsUpmQA");
                string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/AcceptanceBaseline.unity");
                if (!EditorSceneManager.SaveScene(scene, path))
                    throw new InvalidOperationException("Could not save the empty QA baseline scene.");
            }
        }

        private static void RunChecks()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string configPath = Path.Combine(Application.dataPath, "Editor", "TramaRoadsUpmAcceptance.json");
            config = JsonUtility.FromJson<Config>(File.ReadAllText(configPath));
            Require(config != null && config.schemaVersion == 1, "acceptance-config");
            Require(config.pipeline == "urp" || config.pipeline == "hdrp", "pipeline-config");
            proof.pipeline = config.pipeline;
            proof.visualsIncluded = config.visualsIncluded;
            proof.coreVersion = config.coreVersion;
            proof.visualVersion = config.visualVersion;
            proof.coreTarballSha256 = config.coreTarballSha256;
            proof.visualTarballSha256 = config.visualTarballSha256;

            ValidateActivePipeline();
            ValidateManifestAndTarballs(projectRoot);
            ValidateResolvedPackage(typeof(RoadSection).Assembly, config.corePackage, config.coreVersion,
                "Packages/" + config.corePackage + "/package.json", config.coreTarball,
                config.coreTarballSha256, projectRoot);
            if (config.visualsIncluded)
            {
                PackageInfo visualPackage = PackageInfo.FindForAssetPath(config.visual.profile);
                ValidateResolvedPackage(visualPackage, config.visualPackage, config.visualVersion,
                    config.visual.profile, config.visualTarball, config.visualTarballSha256, projectRoot);
                ValidateVisualAssets();
            }
            AddCheck("tarballs-resolved-from-package-cache");

            ValidateConsumerIsolation(projectRoot);
            qaScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            hasQaScene = true;
            Require(qaScene.IsValid(), "temporary-qa-scene-valid");
            Require(qaScene.isLoaded, "temporary-qa-scene-loaded");
            Require(SceneManager.GetActiveScene() == qaScene || EditorSceneManager.SetActiveScene(qaScene),
                "temporary-qa-scene-active");

            Require(RoadPackageStarter.TryCreateStarterRoads(out GameObject firstRoot, out string firstReason),
                "starter-create-first: " + (firstReason ?? string.Empty));
            RoadSection[] firstSections = GetQaSections(qaScene);
            Require(firstSections.Length == 2, "first-create-two-sections");
            RequireStarterNetwork(firstRoot, firstSections, 1);
            RequirePipelineMaterials(firstSections);
            RequireColliders(firstSections, out int firstColliderCount);
            SectionSnapshot[] firstSnapshot = CaptureSections(firstSections);
            string[] firstConnections = GetConnectionIds(firstRoot);
            proof.firstCreateSections = firstSections.Length;
            proof.colliderCount += firstColliderCount;

            Undo.PerformUndo();
            Require(GetQaSections(qaScene).Length == 0, "undo-first-create-empty");
            Undo.PerformRedo();
            RoadSection[] redoneSections = GetQaSections(qaScene);
            Require(redoneSections.Length == 2, "redo-first-create-count");
            RequireSnapshotsPreserved(firstSnapshot, redoneSections, compareMeshes: true, "redo-first-create");
            RequireStarterNetwork(GetQaRootForNetwork(redoneSections), redoneSections, 1);
            RequirePipelineMaterials(redoneSections);
            RequireColliders(redoneSections, out int redoColliderCount);
            proof.colliderCount += redoColliderCount;

            SectionSnapshot[] beforeSecondCreate = CaptureSections(redoneSections);
            RoadNetwork existingNetwork = FindQaNetwork(redoneSections);
            Dictionary<string, string> existingNodes = existingNetwork.Nodes.ToDictionary(
                node => node.Id, node => JsonUtility.ToJson(node), StringComparer.Ordinal);
            Dictionary<string, string> existingConnections = existingNetwork.Connections.ToDictionary(
                connection => connection.Id, connection => JsonUtility.ToJson(connection), StringComparer.Ordinal);
            string[] connectionsBeforeSecondCreate = GetConnectionIds(GetQaRootForNetwork(redoneSections));
            Require(RoadPackageStarter.TryCreateStarterRoads(out GameObject secondRoot, out string secondReason),
                "starter-create-second: " + (secondReason ?? string.Empty));
            RoadSection[] afterSecondCreate = GetQaSections(qaScene);
            Require(afterSecondCreate.Length == 4, "second-create-adds-two-sections");
            RequireSnapshotsPreserved(beforeSecondCreate, afterSecondCreate, compareMeshes: true,
                "second-create-preserves-first-network");
            RequireGraphPayloadsPreserved(existingNetwork, existingNodes, existingConnections);
            RequireStarterNetwork(GetQaRootForNetwork(afterSecondCreate), afterSecondCreate, 2);
            RequirePipelineMaterials(afterSecondCreate);
            proof.secondCreateSections = afterSecondCreate.Length;
            proof.connectionsAfterSecondCreate = GetConnectionIds(GetQaRootForNetwork(afterSecondCreate)).Length;
            Require(proof.connectionsAfterSecondCreate == 2, "second-create-two-connections");

            Undo.PerformUndo();
            RoadSection[] restoredSections = GetQaSections(qaScene);
            Require(restoredSections.Length == 2, "undo-second-create-restores-first-count");
            RequireSnapshotsPreserved(beforeSecondCreate, restoredSections, compareMeshes: true,
                "undo-second-create-restores-first-network");
            string[] restoredConnections = GetConnectionIds(GetQaRootForNetwork(restoredSections));
            Require(restoredConnections.SequenceEqual(connectionsBeforeSecondCreate),
                "undo-second-create-restores-connections");
            RequireGraphPayloadsPreserved(existingNetwork, existingNodes, existingConnections);
            Require(secondRoot == null, "undo-second-create-removes-new-root");

            Mesh[][] priorMeshes = restoredSections.Select(section => section.GetGeneratedMeshesSnapshot()).ToArray();
            Require(RoadSectionEditor.TryRebuildWithUndo(out string rebuildError, restoredSections),
                "rebuild-after-undo: " + (rebuildError ?? string.Empty));
            Require(restoredSections.All(section => section.GetGeneratedMeshesSnapshot().Length > 0),
                "rebuild-generates-meshes");
            Require(restoredSections.Select((section, index) =>
                    !SameMeshReferences(priorMeshes[index], section.GetGeneratedMeshesSnapshot())).All(changed => changed),
                "rebuild-replaces-generated-mesh-references");
            proof.generatedMeshCount = restoredSections.Sum(section => section.GetGeneratedMeshesSnapshot().Length);
            RequireColliders(restoredSections, out int rebuiltColliderCount);
            proof.colliderCount += rebuiltColliderCount;
            proof.uniqueCollidersAfterRebuild = rebuiltColliderCount;
            RequireStarterNetwork(GetQaRootForNetwork(restoredSections), restoredSections, 1);
            RequirePipelineMaterials(restoredSections);

            if (config.pipeline == "hdrp")
                ValidateHdrpLightingProfile();
            CaptureStarter(restoredSections, projectRoot);
        }

        private static void ValidateManifestAndTarballs(string projectRoot)
        {
            string manifestPath = Path.Combine(projectRoot, "Packages", "manifest.json");
            string manifest = File.ReadAllText(manifestPath);
            Require(HasJsonPair(manifest, config.corePackage,
                "file:../../../Releases/" + config.coreTarball), "manifest-core-tarball");
            Require(HasJsonPair(manifest, config.pipelinePackage, config.pipelineVersion), "manifest-srp-version");
            ValidateTarball(projectRoot, config.coreTarball, config.coreTarballSha256);
            if (config.visualsIncluded)
            {
                Require(HasJsonPair(manifest, config.visualPackage,
                    "file:../../../Releases/" + config.visualTarball), "manifest-visual-tarball");
                ValidateTarball(projectRoot, config.visualTarball, config.visualTarballSha256);
                if (config.pipeline == "urp")
                    Require(Regex.IsMatch(manifest, "\\\"testables\\\"\\s*:\\s*\\[[^]]*\\\"" +
                        Regex.Escape(config.corePackage) + "\\\"", RegexOptions.CultureInvariant), "urp-core-testable");
            }
            AddCheck("manifest-uses-local-release-tarballs");
        }

        private static bool HasJsonPair(string json, string name, string value)
        {
            string pattern = "\\\"" + Regex.Escape(name) + "\\\"\\s*:\\s*\\\"" +
                            Regex.Escape(value) + "\\\"";
            return Regex.IsMatch(json, pattern, RegexOptions.CultureInvariant);
        }

        private static void ValidateTarball(string projectRoot, string fileName, string expectedHash)
        {
            Require(!string.IsNullOrWhiteSpace(fileName) && Path.GetFileName(fileName) == fileName,
                "tarball-name-is-local-filename");
            string path = Path.GetFullPath(Path.Combine(projectRoot, "Packages", "../../../Releases", fileName));
            string releasesRoot = Path.GetFullPath(Path.Combine(projectRoot, "Packages", "../../../Releases"));
            Require(IsWithin(releasesRoot, path) && File.Exists(path), "release-tarball-exists");
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                string actualHash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                Require(string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase),
                    "release-tarball-sha256-matches-config");
            }
        }

        private static void ValidateResolvedPackage(Assembly assembly, string name, string version,
            string assetPath, string tarballName, string tarballHash, string projectRoot)
        {
            ValidateResolvedPackage(PackageInfo.FindForAssembly(assembly), name, version,
                assetPath, tarballName, tarballHash, projectRoot);
        }

        private static void ValidateResolvedPackage(PackageInfo package, string name, string version,
            string assetPath, string tarballName, string tarballHash, string projectRoot)
        {
            Require(package != null && package.name == name, "resolved-package-name");
            Require(package.version == version, "resolved-package-version-preview");
            Require(package.source == PackageSource.LocalTarball, "resolved-package-source-local-tarball");
            string packageCache = Path.GetFullPath(Path.Combine(projectRoot, "Library", "PackageCache"));
            string resolvedPath = Path.GetFullPath(package.resolvedPath);
            Require(IsWithin(packageCache, resolvedPath), "resolved-package-cache-path");
            string packageJsonPath = Path.Combine(resolvedPath, "package.json");
            PackageJson packageJson = JsonUtility.FromJson<PackageJson>(File.ReadAllText(packageJsonPath));
            Require(packageJson != null && packageJson.name == name && packageJson.version == version,
                "resolved-package-json-matches");
            proof.verifiedInstalledFiles += InstalledPackageIntegrity.VerifyInventory(name, resolvedPath, projectRoot);
            AddCheck("installed-package-files-match-release-inventory-" + name);
            Require(PackageInfo.FindForAssetPath(assetPath) != null, "package-asset-resolves");
            ValidateTarball(projectRoot, tarballName, tarballHash);
        }

        private static void ValidateConsumerIsolation(string projectRoot)
        {
            Require(!RoadPackagePaths.IsWorkspaceConsumer, "workspace-demo-gate-disabled");
            string output = RoadPackagePaths.GetOutputPath("Reports", "Validation");
            Require(IsWithin(projectRoot, Path.GetFullPath(output)), "output-path-confined-to-consumer");
            bool traversalRejected = false;
            try { RoadPackagePaths.GetOutputPath(".."); }
            catch (ArgumentException) { traversalRejected = true; }
            Require(traversalRejected, "output-path-traversal-rejected");

            bool workspaceCommandRejected = false;
            try { RoadPackagePaths.RequireWorkspaceDemo(); }
            catch (InvalidOperationException) { workspaceCommandRejected = true; }
            Require(workspaceCommandRejected, "workspace-demo-command-rejected");

            RequireMenuGate("TramaRoads.Editor.VisualDemoBuilder", "CanCreateVisualDemo");
            RequireMenuGate("TramaRoads.Editor.NetworkDemoBuilder", "CanCreateWorkspaceDemo");
            AddCheck("consumer-path-and-menu-isolation");
        }

        private static void RequireMenuGate(string typeName, string methodName)
        {
            Type type = typeof(RoadPackageStarter).Assembly.GetType(typeName, false);
            MethodInfo method = type == null ? null : type.GetMethod(methodName,
                BindingFlags.Static | BindingFlags.NonPublic);
            Require(method != null && !(bool)method.Invoke(null, null), "workspace-menu-disabled-" + methodName);
        }

        private static void ValidateVisualAssets()
        {
            Require(config.visual != null && !string.IsNullOrWhiteSpace(config.visual.shader), "visual-config-present");
            Shader shader = Shader.Find(config.visual.shader);
            Require(shader != null, "road-surface-shader-found");
            Require(HasPipelineTag(shader, config.visual.renderPipelineTag), "road-surface-shader-pipeline-tag");
            RoadSurfaceProfile profile = AssetDatabase.LoadAssetAtPath<RoadSurfaceProfile>(config.visual.profile);
            Require(profile != null && profile.TryValidate(out _), "surface-profile-valid");
            Material[] materials = LoadConfiguredMaterials();
            Require(materials.Length == 7 && materials.All(material => material != null), "all-seven-visual-materials-load");
            Require(materials[0].shader == shader, "asphalt-uses-road-surface-shader");
            Shader litShader = Shader.Find(config.pipeline == "hdrp" ? "HDRP/Lit" :
                "Universal Render Pipeline/Lit");
            Require(litShader != null && materials.Skip(1).All(material => material.shader == litShader),
                "support-materials-use-pipeline-lit-shader");
            Require(materials.All(material => HasPipelineTag(material.shader, config.visual.renderPipelineTag)),
                "visual-materials-match-render-pipeline");
            RenderPipelineAsset activePipeline = QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline;
            string pipelineType = activePipeline == null ? string.Empty : activePipeline.GetType().FullName;
            Require(pipelineType.IndexOf(config.pipeline == "hdrp" ? "HDRenderPipeline" : "UniversalRenderPipeline",
                StringComparison.OrdinalIgnoreCase) >= 0, "project-render-pipeline-active");
            AddCheck("visual-assets-and-pipeline-compatible");
        }

        private static void ValidateActivePipeline()
        {
            RenderPipelineAsset activePipeline = QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline;
            string typeName = activePipeline == null ? string.Empty : activePipeline.GetType().FullName;
            Require(typeName.IndexOf(config.pipeline == "hdrp" ? "HDRenderPipeline" : "UniversalRenderPipeline",
                StringComparison.OrdinalIgnoreCase) >= 0, "project-render-pipeline-active");
            string assetPath = AssetDatabase.GetAssetPath(activePipeline).Replace('\\', '/');
            if (config.pipeline == "hdrp")
            {
                RenderPipelineAsset expected = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(config.visual.pipelineAsset);
                Require(expected != null && activePipeline == expected, "hdrp-settings-pipeline-asset-active");
            }
            else
            {
                Require(assetPath.StartsWith("Assets/Settings/", StringComparison.Ordinal),
                    "urp-settings-pipeline-asset-active");
            }
            AddCheck("configured-render-pipeline-is-active");
        }

        private static void ValidateHdrpLightingProfile()
        {
            Require(!string.IsNullOrWhiteSpace(config.visual.lightingProfile), "hdrp-lighting-profile-configured");
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(config.visual.lightingProfile);
            Require(profile != null, "hdrp-volume-profile-loads");
            VolumeComponent exposure = profile.components.FirstOrDefault(component => component != null &&
                component.GetType().Name == "Exposure");
            Require(exposure != null && exposure.active, "hdrp-exposure-component-active");
            FieldInfo fixedExposure = exposure.GetType().GetField("fixedExposure",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            object parameter = fixedExposure == null ? null : fixedExposure.GetValue(exposure);
            PropertyInfo value = parameter == null ? null : parameter.GetType().GetProperty("value");
            Require(value != null && Mathf.Abs(Convert.ToSingle(value.GetValue(parameter)) - 14f) < 0.01f,
                "hdrp-exposure-fixed-14");
            AddCheck("hdrp-lighting-profile-exposure-14");
        }

        private static void RequireStarterNetwork(GameObject root, RoadSection[] sections, int expectedConnections)
        {
            Require(root != null && sections.Length >= 2, "starter-root-and-sections");
            Require(sections.Count(section => section.shape == RoadSectionShape.Straight) == sections.Length,
                "starter-sections-are-straight");
            Require(sections.Select(section => section.StableId).Distinct(StringComparer.Ordinal).Count() == sections.Length,
                "starter-stable-ids-unique");
            Require(sections.Count(section => section.ConnectedFrom != null) == expectedConnections,
                "starter-connected-sections-count");
            foreach (RoadSection section in sections)
            {
                Require(section.length > 0f && section.GetGeneratedMeshesSnapshot().Length > 0,
                    "starter-section-has-generated-meshes");
                Require(section.GetComponent<RoadColliderSettings>() != null, "starter-collider-settings-present");
            }
            RoadNetwork network = FindQaNetwork(sections);
            Require(network != null && network.Connections.Count == expectedConnections,
                "starter-network-connection-count");
            Require(network.TryValidateTopology(out _), "starter-network-topology-valid");
        }

        private static void RequirePipelineMaterials(RoadSection[] sections)
        {
            Material[] expected = config.visualsIncluded ? LoadConfiguredMaterials() : null;
            Shader fallback = config.pipeline == "hdrp" ? Shader.Find("HDRP/Lit") :
                Shader.Find("Universal Render Pipeline/Lit");
            foreach (RoadSection section in sections)
            {
                Material[] assigned = GetSectionMaterials(section);
                Require(assigned.All(material => material != null), "starter-materials-assigned");
                if (config.visualsIncluded)
                {
                    Require(assigned.SequenceEqual(expected), "starter-uses-packaged-visual-materials");
                    RoadSurfaceProfile profile = AssetDatabase.LoadAssetAtPath<RoadSurfaceProfile>(config.visual.profile);
                    Require(section.surfaceProfile == profile, "starter-uses-packaged-surface-profile");
                }
                else
                {
                    Require(assigned.All(material => material.shader == fallback && HasPipelineTag(material.shader,
                        config.pipeline == "hdrp" ? "HDRenderPipeline" : "UniversalPipeline")),
                        "starter-fallback-materials-match-pipeline");
                }
            }
        }

        private static bool HasPipelineTag(Shader shader, string expectedTag)
        {
            if (shader == null || string.IsNullOrEmpty(expectedTag)) return false;
            ShaderTagId renderPipelineTag = new ShaderTagId("RenderPipeline");
            for (int index = 0; index < shader.subshaderCount; index++)
            {
                if (shader.FindSubshaderTagValue(index, renderPipelineTag).name == expectedTag)
                    return true;
            }
            return false;
        }

        private static Material[] LoadConfiguredMaterials()
        {
            if (config.visual == null || config.visual.materials == null) return Array.Empty<Material>();
            string[] paths =
            {
                config.visual.materials.asphalt, config.visual.materials.sidewalk,
                config.visual.materials.curb, config.visual.materials.whiteMarking,
                config.visual.materials.yellowMarking, config.visual.materials.signBorder,
                config.visual.materials.signText
            };
            return paths.Select(path => AssetDatabase.LoadAssetAtPath<Material>(path)).ToArray();
        }

        private static Material[] GetSectionMaterials(RoadSection section)
        {
            return new[] { section.asphaltMaterial, section.sidewalkMaterial, section.curbMaterial,
                section.whiteMarkingMaterial, section.yellowMarkingMaterial,
                section.signBorderMaterial, section.signTextMaterial };
        }

        private static void RequireColliders(IEnumerable<RoadSection> sections, out int colliderCount)
        {
            colliderCount = 0;
            foreach (RoadSection section in sections)
            {
                RoadColliderSettings settings = section.GetComponent<RoadColliderSettings>();
                int generated = 0;
                Require(settings != null && RoadColliderUtility.TryRebuild(settings, out generated, out _),
                    "road-collider-generation-succeeds");
                MeshCollider[] colliders = section.GetComponentsInChildren<MeshCollider>(true)
                    .Where(collider => collider != null && collider.sharedMesh != null).ToArray();
                string[] expectedSurfaces = { "Asphalt", "Left sidewalk", "Right sidewalk", "Left curb", "Right curb" };
                Require(generated == expectedSurfaces.Length && colliders.Length == expectedSurfaces.Length,
                    "all-five-starter-surface-colliders-generated");
                Require(colliders.All(collider => !collider.convex && !collider.isTrigger),
                    "road-mesh-colliders-valid");
                foreach (string surface in expectedSurfaces)
                {
                    MeshCollider collider = colliders.SingleOrDefault(item => item.gameObject.name == surface);
                    MeshFilter filter = collider == null ? null : collider.GetComponent<MeshFilter>();
                    Require(filter != null && collider.sharedMesh == filter.sharedMesh,
                        "collider-matches-rendered-surface-" + surface);
                }
                colliderCount += colliders.Length;
            }
            AddCheck("road-colliders-generated");
        }

        private static void RequireGraphPayloadsPreserved(RoadNetwork network,
            Dictionary<string, string> nodes, Dictionary<string, string> connections)
        {
            foreach (RoadNode node in network.Nodes.Where(item => nodes.ContainsKey(item.Id)))
                Require(JsonUtility.ToJson(node) == nodes[node.Id], "existing-node-payload-preserved");
            foreach (RoadNetwork.Connection connection in network.Connections.Where(item => connections.ContainsKey(item.Id)))
                Require(JsonUtility.ToJson(connection) == connections[connection.Id], "existing-connection-endpoints-preserved");
            Require(nodes.Keys.All(id => network.Nodes.Any(node => node.Id == id)) &&
                    connections.Keys.All(id => network.Connections.Any(connection => connection.Id == id)),
                "existing-graph-elements-preserved");
        }

        private static RoadSection[] GetQaSections(Scene scene)
        {
            return UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Where(section => section != null && section.gameObject.scene == scene).ToArray();
        }

        private static RoadNetwork FindQaNetwork(IEnumerable<RoadSection> sections)
        {
            Scene scene = sections.First().gameObject.scene;
            return UnityEngine.Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .FirstOrDefault(network => network != null && network.gameObject.scene == scene);
        }

        private static GameObject GetQaRootForNetwork(IEnumerable<RoadSection> sections)
        {
            RoadNetwork network = FindQaNetwork(sections);
            return network == null ? null : network.gameObject;
        }

        private static string[] GetConnectionIds(GameObject networkObject)
        {
            RoadNetwork network = networkObject == null ? null : networkObject.GetComponent<RoadNetwork>();
            return network == null ? Array.Empty<string>() : network.Connections
                .Where(connection => connection != null).Select(connection => connection.Id)
                .OrderBy(id => id, StringComparer.Ordinal).ToArray();
        }

        private static SectionSnapshot[] CaptureSections(IEnumerable<RoadSection> sections)
        {
            return sections.OrderBy(section => section.StableId, StringComparer.Ordinal).Select(section => new SectionSnapshot
            {
                Section = section,
                StableId = section.StableId,
                ConnectedFrom = section.ConnectedFrom,
                Position = section.transform.position,
                Rotation = section.transform.rotation,
                Scale = section.transform.localScale,
                Meshes = section.GetGeneratedMeshesSnapshot()
            }).ToArray();
        }

        private static void RequireSnapshotsPreserved(SectionSnapshot[] snapshots, RoadSection[] current,
            bool compareMeshes, string checkName)
        {
            Dictionary<string, RoadSection> byId = current.Where(section => section != null)
                .ToDictionary(section => section.StableId, StringComparer.Ordinal);
            foreach (SectionSnapshot snapshot in snapshots)
            {
                Require(byId.TryGetValue(snapshot.StableId, out RoadSection section), checkName + "-id-retained");
                Require(section == snapshot.Section && section.ConnectedFrom == snapshot.ConnectedFrom &&
                        section.transform.position == snapshot.Position && section.transform.rotation == snapshot.Rotation &&
                        section.transform.localScale == snapshot.Scale,
                    checkName + "-identity-transform-and-links-retained");
                if (compareMeshes)
                    Require(SameMeshReferences(snapshot.Meshes, section.GetGeneratedMeshesSnapshot()),
                        checkName + "-mesh-references-retained");
            }
            AddCheck(checkName);
        }

        private static bool SameMeshReferences(Mesh[] left, Mesh[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            HashSet<Mesh> meshes = new HashSet<Mesh>(left.Where(mesh => mesh != null));
            HashSet<Mesh> current = new HashSet<Mesh>(right.Where(mesh => mesh != null));
            return meshes.Count == left.Length && current.Count == right.Length && meshes.SetEquals(current);
        }

        private static void CaptureStarter(RoadSection[] sections, string projectRoot)
        {
            ShaderUtil.allowAsyncCompilation = false;
            if (config.pipeline == "hdrp")
                AddHdrpLighting();
            else
                AddDirectionalLight(1.2f, false);

            GameObject cameraObject = new GameObject("UPM Acceptance Camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            AddOptionalComponent(cameraObject, config.pipeline == "hdrp"
                ? "UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData, Unity.RenderPipelines.HighDefinition.Runtime"
                : "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            Vector3 target = sections[0].transform.position + Vector3.forward * 20f;
            cameraObject.transform.position = target + new Vector3(20f, 30f, -55f);
            cameraObject.transform.LookAt(target);
            camera.fieldOfView = 48f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 300f;
            camera.enabled = false;

            RenderTexture linearTarget = new RenderTexture(CaptureWidth, CaptureHeight, 24,
                RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            linearTarget.name = "UPM Acceptance Linear Capture";
            RenderTexture encodedTarget = new RenderTexture(CaptureWidth, CaptureHeight, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            encodedTarget.name = "UPM Acceptance sRGB Capture";
            Texture2D image = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGB24, false);
            RenderTexture previousTarget = RenderTexture.active;
            RenderTexture previousCameraTarget = camera.targetTexture;
            bool previousSrgbWrite = GL.sRGBWrite;
            int nonBackgroundPixels = 0;
            int roadContributionPixels = 0;
            Renderer[] roadRenderers = sections.SelectMany(section => section.GetComponentsInChildren<Renderer>(true))
                .Where(renderer => renderer.enabled).ToArray();
            string captureName = "upm-" + config.pipeline + "-starter.png";
            string reportDirectory = RoadPackagePaths.GetOutputPath("Reports", "Validation");
            Require(IsWithin(projectRoot, Path.GetFullPath(reportDirectory)), "capture-output-confined");
            Directory.CreateDirectory(reportDirectory);
            try
            {
                linearTarget.Create();
                encodedTarget.Create();
                camera.aspect = (float)CaptureWidth / CaptureHeight;
                camera.targetTexture = linearTarget;
                for (int frame = 0; frame < 3; frame++)
                {
                    EditorApplication.QueuePlayerLoopUpdate();
                    camera.Render();
                }
                GL.sRGBWrite = true;
                Graphics.Blit(linearTarget, encodedTarget);
                RenderTexture.active = encodedTarget;
                image.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0);
                image.Apply();
                Color32[] pixels = image.GetPixels32();
                Color32 background = pixels[(CaptureHeight / 8) * CaptureWidth + CaptureWidth / 2];
                nonBackgroundPixels = pixels.Count(pixel => ColorDistance(pixel, background) > 36);
                Require(nonBackgroundPixels > 500, "render-capture-contains-scene-content");
                File.WriteAllBytes(Path.Combine(reportDirectory, captureName), image.EncodeToPNG());

                // A sky or background gradient alone must not satisfy capture acceptance.
                foreach (Renderer renderer in roadRenderers) renderer.enabled = false;
                for (int frame = 0; frame < 3; frame++) camera.Render();
                GL.sRGBWrite = true;
                Graphics.Blit(linearTarget, encodedTarget);
                RenderTexture.active = encodedTarget;
                image.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0);
                image.Apply();
                Color32[] withoutRoads = image.GetPixels32();
                for (int index = 0; index < pixels.Length; index++)
                    if (ColorDistance(pixels[index], withoutRoads[index]) > 36) roadContributionPixels++;
                Require(roadContributionPixels > 500, "render-capture-has-visible-road-contribution");
                ValidateCompiledRoadShader();
            }
            finally
            {
                foreach (Renderer renderer in roadRenderers)
                    if (renderer != null) renderer.enabled = true;
                RenderTexture.active = previousTarget;
                GL.sRGBWrite = previousSrgbWrite;
                camera.targetTexture = previousCameraTarget;
                UnityEngine.Object.DestroyImmediate(image);
                UnityEngine.Object.DestroyImmediate(linearTarget);
                UnityEngine.Object.DestroyImmediate(encodedTarget);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
            proof.captureWidth = CaptureWidth;
            proof.captureHeight = CaptureHeight;
            proof.captureNonBackgroundPixels = nonBackgroundPixels;
            proof.roadContributionPixels = roadContributionPixels;
            proof.captureFile = captureName;
            AddCheck("capture-1280x720-written-to-project-reports");
        }

        private static int ColorDistance(Color32 left, Color32 right)
        {
            return Mathf.Abs(left.r - right.r) + Mathf.Abs(left.g - right.g) + Mathf.Abs(left.b - right.b);
        }

        private static void AddHdrpLighting()
        {
            if (config.visual != null && !string.IsNullOrWhiteSpace(config.visual.lightingProfile))
            {
                GameObject volumeObject = new GameObject("UPM Acceptance HDRP Volume");
                Volume volume = volumeObject.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 100f;
                volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(config.visual.lightingProfile);
            }
            AddDirectionalLight(80000f, true);
        }

        private static void AddDirectionalLight(float intensity, bool hdrpLux)
        {
            GameObject lightObject = new GameObject("UPM Acceptance Sun");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.94f, 0.82f, 1f);
            light.intensity = intensity;
            light.shadows = LightShadows.Soft;
            lightObject.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            if (!hdrpLux) return;
            Component additionalLight = AddOptionalComponent(lightObject,
                "UnityEngine.Rendering.HighDefinition.HDAdditionalLightData, Unity.RenderPipelines.HighDefinition.Runtime");
            Require(additionalLight != null, "hdrp-additional-sun-component-present");
            if (additionalLight == null) return;
            PropertyInfo unit = additionalLight.GetType().GetProperty("lightUnit",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (unit != null && unit.CanWrite && unit.PropertyType.IsEnum)
                unit.SetValue(additionalLight, Enum.Parse(unit.PropertyType, "Lux", true));
            else
                Require(false, "hdrp-sun-lux-unit-configured");
            AddCheck("hdrp-sun-lux-unit-configured");
            MethodInfo setIntensity = additionalLight.GetType().GetMethod("SetIntensity",
                BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(float) }, null);
            PropertyInfo hdrpIntensity = additionalLight.GetType().GetProperty("intensity",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (hdrpIntensity != null && hdrpIntensity.CanWrite)
                hdrpIntensity.SetValue(additionalLight, intensity);
            else if (setIntensity != null)
                setIntensity.Invoke(additionalLight, new object[] { intensity });
            else
                Require(false, "hdrp-sun-intensity-configured");
            AddCheck("hdrp-sun-intensity-80000-lux");
        }

        private static Component AddOptionalComponent(GameObject owner, string assemblyQualifiedTypeName)
        {
            Type type = Type.GetType(assemblyQualifiedTypeName, false);
            return type == null ? null : owner.GetComponent(type) ?? owner.AddComponent(type);
        }

        private static void ValidateCompiledRoadShader()
        {
            Shader shader = config.visualsIncluded ? Shader.Find(config.visual.shader) :
                Shader.Find(config.pipeline == "hdrp" ? "HDRP/Lit" : "Universal Render Pipeline/Lit");
            Require(shader != null && shader.isSupported, "road-shader-supported");
            Require(!ShaderUtil.ShaderHasError(shader), "road-shader-has-no-compiler-errors");
            MethodInfo getMessages = typeof(ShaderUtil).GetMethod("GetShaderMessages",
                BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(Shader) }, null);
            Require(getMessages != null, "shader-compiler-diagnostics-api-available");
            Array messages = getMessages.Invoke(null, new object[] { shader }) as Array;
            Require(messages != null, "shader-compiler-diagnostics-returned");
            List<string> errors = new List<string>();
            foreach (object message in messages)
            {
                if (message == null) continue;
                Type messageType = message.GetType();
                MemberInfo severityMember = (MemberInfo)messageType.GetProperty("severity") ??
                                            messageType.GetField("severity");
                MemberInfo textMember = (MemberInfo)messageType.GetProperty("message") ??
                                        messageType.GetField("message");
                Require(severityMember != null && textMember != null, "shader-diagnostic-members-present");
                string severity = Convert.ToString(ReadMember(message, severityMember));
                if (!string.Equals(severity, "Error", StringComparison.OrdinalIgnoreCase)) continue;
                string text = Convert.ToString(ReadMember(message, textMember));
                errors.Add(string.IsNullOrWhiteSpace(text) ? "shader compiler error" : text);
            }
            Require(errors.Count == 0, "road-shader-compiles-without-errors: " + string.Join(" | ", errors));
            AddCheck("shader-compilation-has-no-errors");
        }

        private static object ReadMember(object instance, MemberInfo member)
        {
            PropertyInfo property = member as PropertyInfo;
            return property != null ? property.GetValue(instance) : ((FieldInfo)member).GetValue(instance);
        }

        private static SceneSnapshot[] CaptureLoadedScenes()
        {
            List<SceneSnapshot> scenes = new List<SceneSnapshot>();
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                scenes.Add(new SceneSnapshot
                {
                    Scene = scene,
                    Name = scene.name,
                    Path = scene.path,
                    IsDirty = scene.isDirty,
                    Roots = scene.GetRootGameObjects(),
                    SavedFileSha256 = string.IsNullOrEmpty(scene.path) ? null : InstalledPackageIntegrity.HashFile(scene.path)
                });
            }
            return scenes.ToArray();
        }

        private static void CheckOriginalScenesUnchanged(SceneSnapshot[] snapshots)
        {
            foreach (SceneSnapshot snapshot in snapshots)
            {
                Require(snapshot.Scene.IsValid() && snapshot.Scene.isLoaded, "original-scene-remains-loaded");
                GameObject[] currentRoots = snapshot.Scene.GetRootGameObjects();
                Require(snapshot.Scene.name == snapshot.Name, "original-scene-name-unchanged");
                Require(snapshot.Scene.path == snapshot.Path, "original-scene-path-unchanged");
                Require(currentRoots.SequenceEqual(snapshot.Roots), "original-scene-roots-unchanged");
                Require(snapshot.SavedFileSha256 == InstalledPackageIntegrity.HashFile(snapshot.Scene.path),
                    "original-scene-file-unchanged");
                if (snapshot.Scene.isDirty != snapshot.IsDirty)
                {
                    // Unity Undo marks all open scenes dirty. The empty, owned QA baseline
                    // has no editable roots, and its saved bytes are independently checked above.
                    Require(snapshot.Roots.Length == 0 && currentRoots.Length == 0 &&
                            snapshot.Path.StartsWith("Assets/TramaRoadsUpmQA/", StringComparison.Ordinal) &&
                            !snapshot.IsDirty && snapshot.Scene.isDirty,
                        "dirty-flag-change-is-confined-to-empty-owned-qa-baseline");
                    proof.emptyBaselineDirtyFlagChanged = true;
                    AddCheck("unity-undo-dirtied-empty-qa-baseline-without-content-change");
                }
                else AddCheck("original-scene-dirty-flag-unchanged");
            }
            AddCheck("original-scenes-unchanged");
        }

        private static void Require(bool condition, string check)
        {
            if (!condition) throw new InvalidOperationException("Failed acceptance check: " + check);
            AddCheck(check);
        }

        private static void AddCheck(string check)
        {
            if (!CompletedChecks.Contains(check)) CompletedChecks.Add(check);
        }

        private static bool IsWithin(string root, string path)
        {
            string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullPath = Path.GetFullPath(path);
            StringComparison comparison = Application.platform == RuntimePlatform.WindowsEditor
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(fullRoot, fullPath, comparison) ||
                   fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, comparison);
        }

        private static void WriteProof()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = RoadPackagePaths.GetOutputPath("Reports", "Validation");
            Require(IsWithin(projectRoot, directory), "proof-output-confined");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "upm-" + (string.IsNullOrEmpty(proof.pipeline) ? "unknown" : proof.pipeline) + "-proof.json");
            File.WriteAllText(path, JsonUtility.ToJson(proof, true) + "\n", new UTF8Encoding(false));
        }
    }
}
