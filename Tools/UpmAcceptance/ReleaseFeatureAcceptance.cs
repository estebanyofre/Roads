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
using UnityEditor.Build.Reporting;
using UnityEditor.PackageManager;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TramaRoads.UpmAcceptance
{
    /// <summary>Release-only feature QA for the owned, tarball-installed UPM consumers.</summary>
    public static class ReleaseFeatureAcceptance
    {
        private const string ExpectedCoreVersion = "0.2.0-preview.1";
        private const string ExpectedUnityVersion = "6000.6.4f1";
        private const string ExpectedPipelineVersion = "17.6.0";
        private const string ExpectedOwner = "TramaRoads.UPMAcceptance";
        private const string ConfigAssetPath = "Assets/Editor/TramaRoadsUpmAcceptance.json";
        private const string QaSceneAssetPath = "Assets/TramaRoadsGenerated/ReleaseAcceptance.unity";
        private const int PaintedSpeedLimit = 30;
        private const int CircularSignSpeedLimit = 20;
        private const int RainParticleBudget = 128;
        private const float RainImpactRate = 200f;
        private const float RainLifetime = 0.8f;

        [Serializable]
        private sealed class OwnerMarker
        {
            public string owner;
        }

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
        private sealed class Proof
        {
            public string status;
            public string pipeline;
            public string unityVersion;
            public string coreVersion;
            public string coreSource;
            public string coreTarballSha256;
            public string visualVersion;
            public string visualSource;
            public string visualTarballSha256;
            public int roadSectionCount;
            public int colliderCount;
            public int circularSignCount;
            public int paintedSpeedMarkingCount;
            public int paintedLanes;
            public int sidewalkLeftRendererCount;
            public int sidewalkRightRendererCount;
            public float effectiveRainImpactsPerSecond;
            public int activeRainParticlesAfterOneSecond;
            public int rainParticleBudget;
            public float elevationAtFreeEndMeters;
            public int endCapCount;
            public string buildStatus;
            public int buildWarnings;
            public long buildBytes;
            public string buildOutputPath;
            public string errorType;
            public string errorMessage;
            public string[] checks;
            public string[] rules;
            public string[] limitations;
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
        private static bool qaSceneWasAlreadyLoaded;
        private static bool reusedEmptyStartupScene;

        /// <summary>Runs the release feature checks and saves the QA scene for BuildPlayer.</summary>
        public static void Run()
        {
            RequireBatchMode();
            CompletedChecks.Clear();
            proof = null;
            qaScene = default;
            qaSceneWasAlreadyLoaded = false;
            reusedEmptyStartupScene = false;

            string projectRoot = null;
            Scene activeSceneBefore = default;
            UnityEngine.Object selectedObjectBefore = Selection.activeObject;
            SceneSnapshot[] originalScenes = Array.Empty<SceneSnapshot>();
            Exception failure = null;

            try
            {
                projectRoot = ValidateOwnedConsumer();
                config = LoadAndValidateConfig(projectRoot);
                proof = CreateProof();
                ValidateInstalledPackages(projectRoot);

                activeSceneBefore = SceneManager.GetActiveScene();
                qaScene = PrepareQaScene(out reusedEmptyStartupScene, out qaSceneWasAlreadyLoaded);
                originalScenes = CaptureLoadedScenes(qaScene);
                Require(qaScene.IsValid() && qaScene.isLoaded, "release-qa-scene-valid-and-loaded");
                Require(SceneManager.GetActiveScene() == qaScene || EditorSceneManager.SetActiveScene(qaScene),
                    "release-qa-scene-active");

                CreatePipelineCameraAndLighting();
                CreateAndValidateRoadFeatures(out RoadSection[] sections);
                ValidateSidewalkMaterials(sections[0]);
                ValidateVfx(sections[0]);
                ValidateElevationAndEndCap(sections[1]);

                RoadSection[] finalSections = GetQaSections(qaScene);
                proof.roadSectionCount = finalSections.Length;
                proof.colliderCount = ValidateColliders(finalSections);
                proof.endCapCount = FindComponentsInScene<RoadEndCap>(qaScene).Length;
                Require(proof.roadSectionCount == 3, "starter-plus-elevation-has-three-road-sections");
                Require(proof.colliderCount >= 15, "generated-road-colliders-cover-road-sidewalks-and-curbs");

                EnsureFolder("Assets/TramaRoadsGenerated");
                Require(EditorSceneManager.SaveScene(qaScene, QaSceneAssetPath), "release-qa-scene-saved");
                AssetDatabase.SaveAssets();
                AddCheck("qa-scene-saved-for-windows-build");
            }
            catch (Exception exception)
            {
                failure = exception;
                if (proof != null)
                {
                    proof.errorType = exception.GetType().Name;
                    proof.errorMessage = exception.Message;
                }
            }
            finally
            {
                if (projectRoot != null)
                {
                    try
                    {
                        if (qaScene.IsValid() && qaScene.isLoaded &&
                            !qaSceneWasAlreadyLoaded && !reusedEmptyStartupScene)
                            EditorSceneManager.CloseScene(qaScene, true);
                    }
                    catch (Exception exception)
                    {
                        failure = failure ?? exception;
                        if (proof != null && string.IsNullOrEmpty(proof.errorType))
                        {
                            proof.errorType = exception.GetType().Name;
                            proof.errorMessage = exception.Message;
                        }
                    }

                    if (activeSceneBefore.IsValid() && activeSceneBefore.isLoaded &&
                        activeSceneBefore != qaScene)
                        SceneManager.SetActiveScene(activeSceneBefore);

                    try
                    {
                        CheckOriginalScenesUnchanged(originalScenes);
                    }
                    catch (Exception exception)
                    {
                        failure = failure ?? exception;
                        if (proof != null && string.IsNullOrEmpty(proof.errorType))
                        {
                            proof.errorType = exception.GetType().Name;
                            proof.errorMessage = exception.Message;
                        }
                    }
                }

                Selection.activeObject = selectedObjectBefore;
            }

            if (proof == null)
            {
                Debug.LogException(failure ?? new InvalidOperationException("Release acceptance did not initialize."));
                EditorApplication.Exit(1);
                return;
            }

            proof.checks = CompletedChecks.ToArray();
            proof.status = failure == null ? "PASS" : "FAIL";
            try
            {
                WriteProof(projectRoot);
            }
            catch (Exception exception)
            {
                failure = failure ?? exception;
                proof.status = "FAIL";
                proof.errorType = exception.GetType().Name;
                proof.errorMessage = exception.Message;
                Debug.LogException(exception);
            }

            if (failure != null)
            {
                Debug.LogException(failure);
                Debug.LogError("Trama Roads release feature acceptance failed: " + failure.GetType().Name + ".");
                EditorApplication.Exit(1);
            }
            else
            {
                Debug.Log("Trama Roads release feature acceptance passed for " + config.pipeline + ".");
            }
        }

        /// <summary>Builds only ReleaseAcceptance.unity as a Windows 64-bit development player.</summary>
        public static void BuildPlayer()
        {
            RequireBatchMode();
            CompletedChecks.Clear();
            proof = null;

            string projectRoot = null;
            Exception failure = null;
            BuildReport buildReport = null;
            BuildTarget target = BuildTarget.StandaloneWindows64;
            bool oldUseDefaultGraphicsApis = true;
            GraphicsDeviceType[] oldGraphicsApis = Array.Empty<GraphicsDeviceType>();
            bool graphicsSettingsCaptured = false;

            try
            {
                projectRoot = ValidateOwnedConsumer();
                config = LoadAndValidateConfig(projectRoot);
                proof = ReadProof(projectRoot) ?? CreateProof();
                Require(proof.status == "PASS", "release-feature-run-passed-before-build");
                Require(proof.pipeline == config.pipeline, "proof-pipeline-matches-current-consumer");
                ValidateInstalledPackages(projectRoot);

                string sceneAbsolutePath = Path.GetFullPath(Path.Combine(projectRoot,
                    QaSceneAssetPath.Replace('/', Path.DirectorySeparatorChar)));
                Require(IsWithin(projectRoot, sceneAbsolutePath) && File.Exists(sceneAbsolutePath),
                    "saved-qa-scene-exists-inside-consumer");
                Require(AssetDatabase.LoadAssetAtPath<SceneAsset>(QaSceneAssetPath) != null,
                    "saved-qa-scene-is-a-unity-scene-asset");

                string outputDirectory = Path.GetFullPath(Path.Combine(projectRoot, "Builds", "ReleaseAcceptance"));
                string outputPath = Path.Combine(outputDirectory, "TramaRoadsDemo.exe");
                Require(IsWithin(projectRoot, outputDirectory) && IsWithin(projectRoot, outputPath),
                    "player-output-confined-to-consumer");
                Directory.CreateDirectory(outputDirectory);

                oldUseDefaultGraphicsApis = PlayerSettings.GetUseDefaultGraphicsAPIs(target);
                oldGraphicsApis = PlayerSettings.GetGraphicsAPIs(target);
                graphicsSettingsCaptured = true;
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                PlayerSettings.SetGraphicsAPIs(target, new[] { GraphicsDeviceType.Direct3D11 });
                Require(PlayerSettings.GetGraphicsAPIs(target).SequenceEqual(
                    new[] { GraphicsDeviceType.Direct3D11 }), "windows-player-uses-direct3d11");

                var options = new BuildPlayerOptions
                {
                    scenes = new[] { QaSceneAssetPath },
                    locationPathName = outputPath,
                    target = target,
                    options = BuildOptions.Development
                };
                buildReport = BuildPipeline.BuildPlayer(options);
                proof.buildStatus = buildReport != null ? buildReport.summary.result.ToString() : "NoReport";
                if (buildReport != null)
                {
                    proof.buildWarnings = (int)buildReport.summary.totalWarnings;
                    proof.buildBytes = (long)buildReport.summary.totalSize;
                    proof.buildOutputPath = buildReport.summary.outputPath;
                }
                Require(buildReport != null && buildReport.summary.result == BuildResult.Succeeded,
                    "windows-development-player-build-succeeded");
                AddCheck("build-includes-only-release-acceptance-scene");
                AddCheck("build-is-windows-64-development-player");
            }
            catch (Exception exception)
            {
                failure = exception;
                if (proof == null && projectRoot != null)
                {
                    try
                    {
                        config = config ?? LoadAndValidateConfig(projectRoot);
                        proof = CreateProof();
                    }
                    catch { }
                }
                if (proof != null)
                {
                    proof.errorType = exception.GetType().Name;
                    proof.errorMessage = exception.Message;
                }
            }
            finally
            {
                if (graphicsSettingsCaptured)
                {
                    try
                    {
                        if (oldUseDefaultGraphicsApis || oldGraphicsApis == null || oldGraphicsApis.Length == 0)
                            PlayerSettings.SetUseDefaultGraphicsAPIs(target, true);
                        else
                        {
                            PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                            PlayerSettings.SetGraphicsAPIs(target, oldGraphicsApis);
                        }
                    }
                    catch (Exception exception)
                    {
                        failure = failure ?? exception;
                        if (proof != null && string.IsNullOrEmpty(proof.errorType))
                        {
                            proof.errorType = exception.GetType().Name;
                            proof.errorMessage = exception.Message;
                        }
                    }
                }
            }

            if (proof == null)
            {
                Debug.LogException(failure ?? new InvalidOperationException("Release player build did not initialize."));
                EditorApplication.Exit(1);
                return;
            }

            if (buildReport == null || buildReport.summary.result != BuildResult.Succeeded)
                failure = failure ?? new InvalidOperationException("The Windows development player build did not succeed.");
            proof.checks = MergeChecks(proof.checks, CompletedChecks);
            if (failure != null)
            {
                proof.status = "FAIL";
                if (string.IsNullOrEmpty(proof.errorType))
                {
                    proof.errorType = failure.GetType().Name;
                    proof.errorMessage = failure.Message;
                }
            }

            try
            {
                WriteProof(projectRoot);
            }
            catch (Exception exception)
            {
                failure = failure ?? exception;
                proof.status = "FAIL";
                proof.errorType = exception.GetType().Name;
                proof.errorMessage = exception.Message;
                Debug.LogException(exception);
            }

            if (failure != null)
            {
                Debug.LogException(failure);
                Debug.LogError("Trama Roads release player build failed: " + failure.GetType().Name + ".");
                EditorApplication.Exit(1);
            }
            else
            {
                proof.status = "PASS";
                Debug.Log("Trama Roads Windows 64-bit development player built at " + proof.buildOutputPath + ".");
            }
        }

        private static void RequireBatchMode()
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Release feature acceptance is available only through Unity batch mode.");
        }

        private static string ValidateOwnedConsumer()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string projectName = new DirectoryInfo(projectRoot).Name;
            string markerPath = Path.Combine(projectRoot, ".tramaroads-upm-owned.json");
            Require(projectName.StartsWith("TramaRoadsUPM", StringComparison.OrdinalIgnoreCase),
                "consumer-directory-is-tramaroads-upm");
            Require(File.Exists(markerPath), "owned-consumer-marker-exists");
            OwnerMarker marker = JsonUtility.FromJson<OwnerMarker>(File.ReadAllText(markerPath));
            Require(marker != null && marker.owner == ExpectedOwner, "owned-consumer-marker-owner-matches");
            Require(!RoadPackagePaths.IsWorkspaceConsumer, "package-is-not-loaded-from-development-workspace");
            return projectRoot;
        }

        private static Config LoadAndValidateConfig(string projectRoot)
        {
            string configAbsolutePath = Path.GetFullPath(Path.Combine(projectRoot,
                ConfigAssetPath.Replace('/', Path.DirectorySeparatorChar)));
            Require(IsWithin(projectRoot, configAbsolutePath) && File.Exists(configAbsolutePath),
                "acceptance-config-exists-inside-consumer");
            Config loaded = JsonUtility.FromJson<Config>(File.ReadAllText(configAbsolutePath));
            Require(loaded != null && loaded.schemaVersion == 1, "acceptance-config-schema-v1");
            Require(loaded.pipeline == "urp" || loaded.pipeline == "hdrp", "pipeline-config-is-urp-or-hdrp");
            Require(loaded.visualsIncluded && loaded.visual != null, "matching-visual-package-is-configured");
            Require(loaded.corePackage == "com.tramaroads.core" && loaded.coreVersion == ExpectedCoreVersion,
                "core-config-is-release-0.2.0-preview.1");
            Require(loaded.coreTarball == "com.tramaroads.core-" + ExpectedCoreVersion + ".tgz",
                "core-config-names-release-tarball");
            Require(loaded.visualPackage == "com.tramaroads." + loaded.pipeline &&
                    loaded.visualVersion == ExpectedCoreVersion,
                "matching-visual-config-is-release-0.2.0-preview.1");
            Require(loaded.visualTarball == loaded.visualPackage + "-" + ExpectedCoreVersion + ".tgz",
                "visual-config-names-release-tarball");
            Require(loaded.pipelinePackage == "com.unity.render-pipelines." +
                    (loaded.pipeline == "hdrp" ? "high-definition" : "universal") &&
                    loaded.pipelineVersion == ExpectedPipelineVersion,
                "render-pipeline-config-is-version-17.6.0");
            Require(!string.IsNullOrWhiteSpace(loaded.visual.profile) &&
                    loaded.visual.materials != null && !string.IsNullOrWhiteSpace(loaded.visual.materials.sidewalk),
                "visual-surface-profile-and-sidewalk-material-configured");
            Require(Application.unityVersion == ExpectedUnityVersion, "unity-editor-is-6000.6.4f1");
            config = loaded;
            return loaded;
        }

        private static Proof CreateProof()
        {
            return new Proof
            {
                status = "FAIL",
                pipeline = config != null ? config.pipeline : string.Empty,
                unityVersion = Application.unityVersion,
                coreVersion = config != null ? config.coreVersion : string.Empty,
                coreTarballSha256 = config != null ? config.coreTarballSha256 : string.Empty,
                visualVersion = config != null ? config.visualVersion : string.Empty,
                visualTarballSha256 = config != null ? config.visualTarballSha256 : string.Empty,
                rainParticleBudget = RainParticleBudget,
                rules = new[]
                {
                    "Core and the matching visual package must be 0.2.0-preview.1 LocalTarball installs.",
                    "The active URP or HDRP package must be 17.6.0; Unity Editor must be 6000.6.4f1.",
                    "Starter QA uses a circular 20 km/h sign and a circular 30 km/h pavement marking in every lane.",
                    "Rain uses 200 impacts/s, 0.8 s lifetime, a 128-particle budget, rainfall 1, wetness 0.8, and puddle coverage 0.6."
                },
                limitations = new[]
                {
                    "Rain is advanced in ten explicit 0.1-second editor simulation steps; roof occlusion is disabled for deterministic emission.",
                    "The saved release scene is the isolated QA scene and contains no package-install or source-workspace operations."
                }
            };
        }

        private static void ValidateInstalledPackages(string projectRoot)
        {
            Require(config != null, "acceptance-config-loaded");
            string manifestPath = Path.Combine(projectRoot, "Packages", "manifest.json");
            Require(File.Exists(manifestPath), "consumer-manifest-exists");
            string manifest = File.ReadAllText(manifestPath);
            string coreManifestValue = "file:../../../Releases/" + config.coreTarball;
            Require(HasJsonPair(manifest, config.corePackage, coreManifestValue), "manifest-points-to-core-release-tarball");
            Require(HasJsonPair(manifest, config.visualPackage,
                "file:../../../Releases/" + config.visualTarball), "manifest-points-to-matching-visual-release-tarball");
            Require(HasJsonPair(manifest, config.pipelinePackage, ExpectedPipelineVersion),
                "manifest-pins-render-pipeline-17.6.0");

            ValidateTarball(projectRoot, config.coreTarball, config.coreTarballSha256,
                "core-release-tarball-sha256-matches-config");
            ValidateTarball(projectRoot, config.visualTarball, config.visualTarballSha256,
                "visual-release-tarball-sha256-matches-config");

            PackageInfo core = PackageInfo.FindForAssembly(typeof(RoadSection).Assembly);
            ValidateResolvedPackage(core, config.corePackage, config.coreVersion, projectRoot, "core");
            proof.coreSource = core.source.ToString();
            PackageInfo visual = PackageInfo.FindForAssetPath(config.visual.profile);
            ValidateResolvedPackage(visual, config.visualPackage, config.visualVersion, projectRoot, "visual");
            proof.visualSource = visual.source.ToString();

            RenderPipelineAsset activePipeline = QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline;
            Require(activePipeline != null, "configured-render-pipeline-active");
            string expectedType = config.pipeline == "hdrp" ? "HDRenderPipeline" : "UniversalRenderPipeline";
            Require(activePipeline.GetType().FullName.IndexOf(expectedType, StringComparison.OrdinalIgnoreCase) >= 0,
                "active-render-pipeline-matches-config");
            PackageInfo pipeline = PackageInfo.FindForAssembly(activePipeline.GetType().Assembly);
            Require(pipeline != null && pipeline.name == config.pipelinePackage &&
                    pipeline.version == ExpectedPipelineVersion,
                "active-render-pipeline-package-is-17.6.0");

            VolumeProfile hdrpProfile = config.pipeline == "hdrp"
                ? AssetDatabase.LoadAssetAtPath<VolumeProfile>(config.visual.lightingProfile)
                : null;
            if (config.pipeline == "hdrp")
                Require(hdrpProfile != null, "hdrp-volume-profile-asset-loads");
            Material sidewalk = AssetDatabase.LoadAssetAtPath<Material>(config.visual.materials.sidewalk);
            Require(sidewalk != null && sidewalk.shader != null && sidewalk.shader.isSupported,
                "visual-sidewalk-fallback-material-loads");
            AddCheck("core-visual-tarballs-resolved-from-package-cache");
        }

        private static void ValidateResolvedPackage(PackageInfo package, string name, string version,
            string projectRoot, string label)
        {
            Require(package != null && package.name == name, label + "-resolved-package-name");
            Require(package.version == version && version == ExpectedCoreVersion,
                label + "-resolved-package-version-0.2.0-preview.1");
            Require(package.source == PackageSource.LocalTarball,
                label + "-resolved-package-source-local-tarball");
            string packageCache = Path.GetFullPath(Path.Combine(projectRoot, "Library", "PackageCache"));
            string resolvedPath = Path.GetFullPath(package.resolvedPath);
            Require(IsWithin(packageCache, resolvedPath), label + "-resolved-path-is-consumer-package-cache");
            string packageJsonPath = Path.Combine(resolvedPath, "package.json");
            Require(File.Exists(packageJsonPath), label + "-resolved-package-json-exists");
            string packageJson = File.ReadAllText(packageJsonPath);
            Require(HasJsonPair(packageJson, "name", name) && HasJsonPair(packageJson, "version", version),
                label + "-resolved-package-json-matches");
            AddCheck(label + "-package-installed-as-local-tarball");
        }

        private static void ValidateTarball(string projectRoot, string fileName, string expectedHash, string check)
        {
            Require(!string.IsNullOrWhiteSpace(fileName) && Path.GetFileName(fileName) == fileName,
                check + "-filename-only");
            Require(Regex.IsMatch(expectedHash ?? string.Empty, "^[0-9a-fA-F]{64}$"), check + "-hash-configured");
            string releaseRoot = Path.GetFullPath(Path.Combine(projectRoot, "Packages", "../../../Releases"));
            string tarballPath = Path.GetFullPath(Path.Combine(releaseRoot, fileName));
            Require(IsWithin(releaseRoot, tarballPath) && File.Exists(tarballPath), check + "-file-exists");
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(tarballPath))
            {
                string actualHash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                Require(string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase), check);
            }
        }

        private static bool HasJsonPair(string json, string name, string value)
        {
            string pattern = "\\\"" + Regex.Escape(name) + "\\\"\\s*:\\s*\\\"" +
                            Regex.Escape(value) + "\\\"";
            return Regex.IsMatch(json ?? string.Empty, pattern, RegexOptions.CultureInvariant);
        }

        private static Scene PrepareQaScene(out bool reusedEmptyStartup, out bool wasAlreadyLoaded)
        {
            reusedEmptyStartup = false;
            wasAlreadyLoaded = false;
            Scene savedQa = SceneManager.GetSceneByPath(QaSceneAssetPath);
            if (savedQa.IsValid() && savedQa.isLoaded)
            {
                foreach (GameObject root in savedQa.GetRootGameObjects())
                    UnityEngine.Object.DestroyImmediate(root);
                wasAlreadyLoaded = true;
                Require(SceneManager.GetActiveScene() == savedQa || EditorSceneManager.SetActiveScene(savedQa),
                    "loaded-release-qa-scene-active");
                return savedQa;
            }

            Scene unnamed = default;
            int unnamedCount = 0;
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (!scene.isLoaded || !string.IsNullOrEmpty(scene.path))
                    continue;
                unnamed = scene;
                unnamedCount++;
                Require(!scene.isDirty && scene.rootCount == 0,
                    "unsaved-startup-scene-is-empty-before-qa");
            }

            if (unnamedCount > 1)
                throw new InvalidOperationException("Release acceptance cannot choose among multiple unsaved scenes.");
            if (unnamedCount == 1)
            {
                // The batch editor's startup placeholder is empty but Unity can
                // refuse SetActiveScene on it. Replace only that checked empty
                // placeholder; normal loaded scenes use the additive path below.
                reusedEmptyStartup = true;
                Scene startupQa = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Require(startupQa.IsValid() && startupQa.isLoaded && SceneManager.GetActiveScene() == startupQa,
                    "empty-startup-replaced-by-active-qa-scene");
                return startupQa;
            }

            Scene qa = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            Require(qa.IsValid() && qa.isLoaded, "new-additive-release-qa-scene-created");
            Require(SceneManager.GetActiveScene() == qa || EditorSceneManager.SetActiveScene(qa),
                "new-release-qa-scene-active");
            return qa;
        }

        private static void CreatePipelineCameraAndLighting()
        {
            GameObject cameraObject = new GameObject("Release Acceptance Camera");
            SceneManager.MoveGameObjectToScene(cameraObject, qaScene);
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 8f, -12f), Quaternion.Euler(20f, 0f, 0f));
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.enabled = true;
            camera.allowHDR = true;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 500f;
            camera.fieldOfView = 60f;

            if (config.pipeline == "hdrp")
            {
                Component additionalCamera = AddOptionalComponent(cameraObject,
                    "UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData, Unity.RenderPipelines.HighDefinition.Runtime");
                Require(additionalCamera != null, "hdrp-camera-data-component-present");
                GameObject volumeObject = new GameObject("Release Acceptance HDRP Volume");
                SceneManager.MoveGameObjectToScene(volumeObject, qaScene);
                Volume volume = volumeObject.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 100f;
                volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(config.visual.lightingProfile);
                Require(volume.sharedProfile != null, "hdrp-global-volume-uses-configured-profile");
            }
            else
            {
                Component additionalCamera = AddOptionalComponent(cameraObject,
                    "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
                Require(additionalCamera != null, "urp-camera-data-component-present");
            }
            AddCheck("pipeline-compatible-qa-camera-created");

            GameObject lightObject = new GameObject("Release Acceptance Sun");
            SceneManager.MoveGameObjectToScene(lightObject, qaScene);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.94f, 0.82f, 1f);
            light.intensity = config.pipeline == "hdrp" ? 80000f : 1.2f;
            light.shadows = LightShadows.Soft;
            lightObject.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            if (config.pipeline == "hdrp")
            {
                Component additionalLight = AddOptionalComponent(lightObject,
                    "UnityEngine.Rendering.HighDefinition.HDAdditionalLightData, Unity.RenderPipelines.HighDefinition.Runtime");
                Require(additionalLight != null, "hdrp-additional-sun-component-present");
                SetHdrpLuxIntensity(additionalLight, light, 80000f);
                AddCheck("hdrp-sun-configured-to-80000-lux");
            }
            else
            {
                Component additionalLight = AddOptionalComponent(lightObject,
                    "UnityEngine.Rendering.Universal.UniversalAdditionalLightData, Unity.RenderPipelines.Universal.Runtime");
                Require(additionalLight != null, "urp-additional-sun-component-present");
            }
            AddCheck("pipeline-compatible-directional-light-created");
        }

        private static void SetHdrpLuxIntensity(Component additionalLight, Light light, float intensity)
        {
            Type type = additionalLight.GetType();
            PropertyInfo unit = type.GetProperty("lightUnit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Require(unit != null && unit.CanWrite && unit.PropertyType.IsEnum, "hdrp-light-unit-property-available");
            if (unit != null && unit.CanWrite && unit.PropertyType.IsEnum)
                unit.SetValue(additionalLight, Enum.Parse(unit.PropertyType, "Lux", true));

            MethodInfo setIntensity = type.GetMethod("SetIntensity", BindingFlags.Instance | BindingFlags.Public,
                null, new[] { typeof(float) }, null);
            PropertyInfo hdrpIntensity = type.GetProperty("intensity",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (hdrpIntensity != null && hdrpIntensity.CanWrite)
                hdrpIntensity.SetValue(additionalLight, intensity);
            else if (setIntensity != null)
                setIntensity.Invoke(additionalLight, new object[] { intensity });
            else
                Require(false, "hdrp-intensity-api-available");
            light.intensity = intensity;
        }

        private static void CreateAndValidateRoadFeatures(out RoadSection[] starterSections)
        {
            Require(RoadPackageStarter.TryCreateStarterRoads(out GameObject starterRoot, out string reason),
                "starter-road-creation-succeeds: " + (reason ?? string.Empty));
            Require(starterRoot != null && starterRoot.scene == qaScene, "starter-road-root-is-in-qa-scene");
            starterSections = starterRoot.GetComponentsInChildren<RoadSection>(true)
                .OrderBy(item => item.name, StringComparer.Ordinal).ToArray();
            Require(starterSections.Length == 2, "starter-creates-two-road-sections");
            RoadSection section = starterSections.OrderBy(item => item.name, StringComparer.Ordinal).First();
            Require(section.EffectiveLaneCount >= 1, "starter-has-at-least-one-lane");

            section.speedLimits = new List<SpeedLimitFeature>
            {
                new SpeedLimitFeature
                {
                    kilometersPerHour = CircularSignSpeedLimit,
                    distance = 14f,
                    signEnabled = true,
                    signSide = RoadSectionSide.Right,
                    signDiameter = 1.05f,
                    signCenterHeight = 2.2f,
                    roadMarkingEnabled = false
                }
            };
            for (int lane = 0; lane < section.EffectiveLaneCount; lane++)
            {
                section.speedLimits.Add(new SpeedLimitFeature
                {
                    kilometersPerHour = PaintedSpeedLimit,
                    distance = 13.5f,
                    signEnabled = false,
                    roadMarkingEnabled = true,
                    laneIndex = lane,
                    markingDirection = RoadTravelDirection.IncreasingStation,
                    markingDiameter = 1.6f
                });
            }

            Require(section.TryRebuild(out string rebuildReason), "starter-rebuild-with-release-markings: " +
                (rebuildReason ?? string.Empty));
            EditorUtility.SetDirty(section);
            ValidateSpeedSignAndMarkings(section);
            ValidateColliders(starterSections);
            AddCheck("starter-colliders-generated-for-road-sidewalks-and-curbs");
        }

        private static void ValidateSpeedSignAndMarkings(RoadSection section)
        {
            int signFeatureCount = section.speedLimits.Count(feature => feature != null && feature.enabled &&
                feature.signEnabled && feature.kilometersPerHour == CircularSignSpeedLimit);
            int[] markedLanes = section.speedLimits.Where(feature => feature != null && feature.enabled &&
                    feature.roadMarkingEnabled && feature.kilometersPerHour == PaintedSpeedLimit)
                .Select(feature => feature.laneIndex).OrderBy(lane => lane).ToArray();
            Require(signFeatureCount == 1, "one-circular-20-kmh-sign-configured");
            Require(markedLanes.SequenceEqual(Enumerable.Range(0, section.EffectiveLaneCount)),
                "30-kmh-circular-marking-configured-in-every-lane");

            MeshFilter[] filters = section.GetComponentsInChildren<MeshFilter>(true);
            MeshFilter signBorder = filters.FirstOrDefault(filter => filter.name == "Red border" &&
                HasAncestorPrefix(filter.transform, section.transform, "Speed limit "));
            Require(signBorder != null && signBorder.sharedMesh != null, "20-kmh-sign-round-border-mesh-generated");
            if (signBorder != null && signBorder.sharedMesh != null)
            {
                Vector3 size = signBorder.sharedMesh.bounds.size;
                Require(Mathf.Abs(size.x - 1.05f) <= 0.02f && Mathf.Abs(size.y - 1.05f) <= 0.02f,
                    "20-kmh-sign-border-is-circular-1.05m");
            }
            Require(filters.Any(filter => filter.name == "Digit 2" &&
                HasAncestorPrefix(filter.transform, section.transform, "Speed limit ")) &&
                filters.Any(filter => filter.name == "Digit 0" &&
                HasAncestorPrefix(filter.transform, section.transform, "Speed limit ")),
                "20-kmh-sign-digits-generated");

            int circleCount = 0;
            foreach (int lane in markedLanes)
            {
                int featureIndex = section.speedLimits.FindIndex(feature => feature != null && feature.enabled &&
                    feature.roadMarkingEnabled && feature.kilometersPerHour == PaintedSpeedLimit && feature.laneIndex == lane);
                string markingPrefix = "Speed marking " + featureIndex + " ";
                MeshFilter circle = filters.FirstOrDefault(filter => filter.name == "Circle" &&
                    HasAncestorPrefix(filter.transform, section.transform, markingPrefix));
                Require(circle != null && circle.sharedMesh != null && circle.sharedMesh.vertexCount >= 48,
                    "30-kmh-lane-" + lane + "-circle-mesh-generated");
                if (circle != null && circle.sharedMesh != null)
                    circleCount++;
                Require(filters.Any(filter => filter.name == "Digit 3" &&
                    HasAncestorPrefix(filter.transform, section.transform, markingPrefix)) &&
                    filters.Any(filter => filter.name == "Digit 0" &&
                    HasAncestorPrefix(filter.transform, section.transform, markingPrefix)),
                    "30-kmh-lane-" + lane + "-digits-generated");
            }
            proof.circularSignCount = signFeatureCount;
            proof.paintedSpeedMarkingCount = circleCount;
            proof.paintedLanes = markedLanes.Length;
            AddCheck("round-20-kmh-sign-and-round-30-kmh-lane-markings-validated");
        }

        private static int ValidateColliders(IEnumerable<RoadSection> sections)
        {
            int total = 0;
            string[] expectedSurfaceNames = { "Asphalt", "Left sidewalk", "Right sidewalk", "Left curb", "Right curb" };
            foreach (RoadSection section in sections)
            {
                Require(section != null, "collider-section-is-valid");
                RoadColliderSettings settings = section.GetComponent<RoadColliderSettings>();
                Require(settings != null && settings.includeRoadSurface && settings.includeSidewalks && settings.includeCurbs,
                    "road-collider-settings-enable-all-road-surfaces");
                MeshCollider[] colliders = section.GetComponentsInChildren<MeshCollider>(true)
                    .Where(collider => collider != null && collider.enabled && collider.sharedMesh != null).ToArray();
                foreach (string surfaceName in expectedSurfaceNames)
                {
                    MeshCollider collider = colliders.FirstOrDefault(item => item.gameObject.name == surfaceName);
                    MeshFilter filter = collider != null ? collider.GetComponent<MeshFilter>() : null;
                    Require(collider != null && !collider.convex && !collider.isTrigger && filter != null &&
                            filter.sharedMesh == collider.sharedMesh,
                        "road-surface-collider-matches-" + surfaceName.Replace(" ", "-").ToLowerInvariant());
                }
                total += colliders.Length;
            }
            Require(total >= sections.Count() * expectedSurfaceNames.Length,
                "expected-collider-count-present-on-every-road-section");
            AddCheck("road-collider-count-validated");
            return total;
        }

        private static void ValidateSidewalkMaterials(RoadSection section)
        {
            Material fallback = AssetDatabase.LoadAssetAtPath<Material>(config.visual.materials.sidewalk);
            Require(fallback != null, "package-sidewalk-material-is-fallback");
            Material left = CreateQaMaterial("ReleaseAcceptanceSidewalkLeft_" + config.pipeline,
                new Color(0.95f, 0.08f, 0.62f, 1f));
            Material right = CreateQaMaterial("ReleaseAcceptanceSidewalkRight_" + config.pipeline,
                new Color(0.04f, 0.82f, 0.92f, 1f));
            section.sidewalkMaterial = fallback;
            section.leftSidewalkMaterial = left;
            section.rightSidewalkMaterial = right;
            Require(section.GetSidewalkMaterial(RoadSectionSide.Left) == left,
                "left-sidewalk-material-override-resolves");
            Require(section.GetSidewalkMaterial(RoadSectionSide.Right) == right,
                "right-sidewalk-material-override-resolves");

            section.leftSidewalkMaterial = null;
            section.rightSidewalkMaterial = null;
            Require(section.GetSidewalkMaterial(RoadSectionSide.Left) == fallback &&
                    section.GetSidewalkMaterial(RoadSectionSide.Right) == fallback,
                "both-sidewalk-overrides-fall-back-to-shared-material");
            section.leftSidewalkMaterial = left;
            section.rightSidewalkMaterial = right;

            Require(section.TryRebuild(out string reason), "sidewalk-override-road-rebuild: " + (reason ?? string.Empty));
            MeshRenderer[] generatedRenderers = section.GetComponentsInChildren<MeshRenderer>(true)
                .Where(renderer => renderer.enabled).ToArray();
            proof.sidewalkLeftRendererCount = generatedRenderers.Count(renderer => renderer.sharedMaterials.Contains(left));
            proof.sidewalkRightRendererCount = generatedRenderers.Count(renderer => renderer.sharedMaterials.Contains(right));
            Require(proof.sidewalkLeftRendererCount > 0, "left-sidewalk-material-reaches-generated-renderer");
            Require(proof.sidewalkRightRendererCount > 0, "right-sidewalk-material-reaches-generated-renderer");
            EditorUtility.SetDirty(section);
            AddCheck("left-right-sidewalk-materials-survive-rebuild-and-batching");
        }

        private static Material CreateQaMaterial(string materialName, Color color)
        {
            EnsureFolder("Assets/TramaRoadsGenerated/Materials");
            Shader shader = Shader.Find(config.pipeline == "hdrp" ? "HDRP/Lit" : "Universal Render Pipeline/Lit");
            Require(shader != null && shader.isSupported && !ShaderUtil.ShaderHasError(shader),
                "qa-sidewalk-lit-shader-supported-and-error-free");
            string assetPath = "Assets/TramaRoadsGenerated/Materials/" + materialName + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (material == null)
            {
                string absolutePath = Path.GetFullPath(Path.Combine(RoadPackagePaths.ProjectRoot,
                    assetPath.Replace('/', Path.DirectorySeparatorChar)));
                Require(AssetDatabase.LoadMainAssetAtPath(assetPath) == null && !File.Exists(absolutePath),
                    "qa-sidewalk-material-path-is-unused-" + materialName);
                material = new Material(shader) { name = materialName };
                AssetDatabase.CreateAsset(material, assetPath);
            }
            else
            {
                material.shader = shader;
            }

            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            Require(EditorUtility.IsPersistent(material), "qa-sidewalk-material-is-persistent-" + materialName);
            return material;
        }

        private static void ValidateVfx(RoadSection section)
        {
            string vfxShaderName = "Trama Roads/" + (config.pipeline == "hdrp" ? "HDRP" : "URP") + "/Road VFX";
            Shader shader = Shader.Find(vfxShaderName);
            Require(shader != null && shader.isSupported, "visual-road-vfx-shader-supported");
            Require(shader != null && !ShaderUtil.ShaderHasError(shader), "visual-road-vfx-shader-has-no-errors");
            Require(ReadShaderCompilerErrors(shader).Length == 0, "visual-road-vfx-shader-diagnostics-have-no-errors");

            Require(RoadVfxSetupUtility.TryAdd(section, out RoadVfxController controller, out string setupReason),
                "vfx-setup-utility-adds-component: " + (setupReason ?? string.Empty));
            Require(controller != null && controller.profile != null, "vfx-controller-and-profile-created");
            RoadVfxProfile profile = controller.profile;
            profile.rainRipples = true;
            profile.vehicleSpray = false;
            profile.vehicleDust = false;
            profile.maximumParticles = RainParticleBudget;
            profile.rainImpactsPerSecond = RainImpactRate;
            profile.rippleLifetime = RainLifetime;
            profile.checkRainOcclusion = false;
            section.wetness = 0.8f;
            section.puddleCoverage = 0.6f;
            controller.rainfall = 1f;
            controller.viewCamera = FindQaCamera();
            EditorUtility.SetDirty(profile);
            EditorUtility.SetDirty(controller);
            EditorUtility.SetDirty(section);
            AssetDatabase.SaveAssets();

            Require(controller.viewCamera != null, "vfx-camera-assigned");
            Require(profile.maximumParticles == RainParticleBudget &&
                    Mathf.Approximately(profile.rainImpactsPerSecond, RainImpactRate) &&
                    Mathf.Approximately(profile.rippleLifetime, RainLifetime),
                "vfx-rate-lifetime-and-budget-configured");
            Require(Mathf.Approximately(controller.rainfall, 1f) && Mathf.Approximately(section.wetness, 0.8f) &&
                    Mathf.Approximately(section.puddleCoverage, 0.6f),
                "vfx-rainfall-wetness-and-puddle-coverage-configured");
            Require(controller.TryInitialize(out string initializeReason),
                "vfx-controller-initializes: " + (initializeReason ?? string.Empty));
            proof.effectiveRainImpactsPerSecond = controller.EffectiveRainImpactsPerSecond;
            Require(Mathf.Abs(proof.effectiveRainImpactsPerSecond - 96f) <= 0.01f,
                "vfx-effective-rain-rate-is-96-per-second");
            for (int step = 0; step < 10; step++)
                controller.Simulate(0.1f, controller.viewCamera);
            proof.activeRainParticlesAfterOneSecond = controller.ActiveRainParticleCount;
            Require(proof.activeRainParticlesAfterOneSecond > 20 &&
                    proof.activeRainParticlesAfterOneSecond <= RainParticleBudget,
                "vfx-one-second-simulation-produces-more-than-20-ripples-within-budget");
            AddCheck("road-vfx-explicit-one-second-simulation-validated");
        }

        private static void ValidateElevationAndEndCap(RoadSection source)
        {
            Require(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                    RoadConnectionCreationType.Straight, out GameObject elevatedObject, out string reason,
                    RoadConnectionVerticalPreset.Elevation),
                "road-connection-utility-creates-elevation-plus-3m: " + (reason ?? string.Empty));
            RoadSection elevated = elevatedObject != null ? elevatedObject.GetComponent<RoadSection>() : null;
            Require(elevated != null && elevated.verticalProfile != null,
                "elevation-connection-returns-road-section");
            Require(Vector3.Distance(elevated.StartConnector.Position, source.EndConnector.Position) <= 0.001f,
                "elevation-section-connects-to-starter-free-end");
            proof.elevationAtFreeEndMeters = elevated.verticalProfile.EvaluateElevation(
                elevated.PathLength, elevated.PathLength);
            Require(Mathf.Abs(proof.elevationAtFreeEndMeters - 3f) <= 0.01f,
                "elevation-profile-ends-three-meters-above-source");

            Require(RoadConnectionCreationUtility.TryCreate(elevated, RoadConnectorEnd.End,
                    RoadConnectionCreationType.EndCap, out GameObject capObject, out string capReason),
                "optional-end-cap-created-at-elevated-free-end: " + (capReason ?? string.Empty));
            RoadEndCap cap = capObject != null ? capObject.GetComponent<RoadEndCap>() : null;
            Require(cap != null && cap.Section == elevated && cap.End == RoadConnectorEnd.End &&
                    cap.GetGeneratedMeshesSnapshot().Length > 0,
                "elevated-end-cap-has-generated-geometry");
            RoadNetwork network = FindComponentsInScene<RoadNetwork>(qaScene).FirstOrDefault();
            string topologyReason = network == null ? "No road network was generated." : null;
            Require(network != null && network.TryValidateTopology(out topologyReason),
                "starter-and-elevation-network-topology-valid: " + (topologyReason ?? string.Empty));
            AddCheck("connection-utility-elevation-and-optional-end-cap-validated");
        }

        private static Camera FindQaCamera()
        {
            return FindComponentsInScene<Camera>(qaScene).FirstOrDefault(camera => camera.name == "Release Acceptance Camera");
        }

        private static string[] ReadShaderCompilerErrors(Shader shader)
        {
            if (shader == null)
                return new[] { "shader is missing" };
            MethodInfo getMessages = typeof(ShaderUtil).GetMethod("GetShaderMessages", BindingFlags.Static | BindingFlags.Public,
                null, new[] { typeof(Shader) }, null);
            Require(getMessages != null, "shader-compiler-diagnostics-api-available");
            if (getMessages == null)
                return new[] { "ShaderUtil.GetShaderMessages is unavailable" };
            Array messages = getMessages.Invoke(null, new object[] { shader }) as Array;
            Require(messages != null, "shader-compiler-diagnostics-returned");
            if (messages == null)
                return new[] { "ShaderUtil returned no diagnostic array" };
            var errors = new List<string>();
            foreach (object message in messages)
            {
                if (message == null) continue;
                Type messageType = message.GetType();
                MemberInfo severityMember = (MemberInfo)messageType.GetProperty("severity") ?? messageType.GetField("severity");
                MemberInfo textMember = (MemberInfo)messageType.GetProperty("message") ?? messageType.GetField("message");
                Require(severityMember != null && textMember != null, "shader-diagnostic-members-present");
                if (severityMember == null || textMember == null) continue;
                string severity = Convert.ToString(ReadMember(message, severityMember));
                if (!string.Equals(severity, "Error", StringComparison.OrdinalIgnoreCase)) continue;
                errors.Add(Convert.ToString(ReadMember(message, textMember)) ?? "shader compiler error");
            }
            return errors.ToArray();
        }

        private static object ReadMember(object instance, MemberInfo member)
        {
            PropertyInfo property = member as PropertyInfo;
            return property != null ? property.GetValue(instance) : ((FieldInfo)member).GetValue(instance);
        }

        private static bool HasAncestorPrefix(Transform candidate, Transform stopBefore, string prefix)
        {
            for (Transform current = candidate; current != null && current != stopBefore; current = current.parent)
                if (current.name.StartsWith(prefix, StringComparison.Ordinal))
                    return true;
            return false;
        }

        private static T[] FindComponentsInScene<T>(Scene scene) where T : Component
        {
            return UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include)
                .Where(component => component != null && component.gameObject.scene == scene)
                .ToArray();
        }

        private static RoadSection[] GetQaSections(Scene scene)
        {
            return FindComponentsInScene<RoadSection>(scene);
        }

        private static Component AddOptionalComponent(GameObject owner, string assemblyQualifiedTypeName)
        {
            Type type = Type.GetType(assemblyQualifiedTypeName, false);
            return type == null ? null : owner.GetComponent(type) ?? owner.AddComponent(type);
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            UnityEngine.Object existing = AssetDatabase.LoadMainAssetAtPath(folder);
            Require(existing == null, "qa-folder-path-is-not-occupied-by-another-asset");
            int separator = folder.LastIndexOf('/');
            string parent = folder.Substring(0, separator);
            string name = folder.Substring(separator + 1);
            if (!AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            string guid = AssetDatabase.CreateFolder(parent, name);
            Require(!string.IsNullOrEmpty(guid) && AssetDatabase.IsValidFolder(folder), "qa-folder-created");
        }

        private static void CheckOriginalScenesUnchanged(SceneSnapshot[] snapshots)
        {
            foreach (SceneSnapshot snapshot in snapshots ?? Array.Empty<SceneSnapshot>())
            {
                Require(snapshot.Scene.IsValid() && snapshot.Scene.isLoaded, "original-loaded-scene-remains-loaded");
                Require(snapshot.Scene.name == snapshot.Name, "original-loaded-scene-name-unchanged");
                Require(snapshot.Scene.path == snapshot.Path, "original-loaded-scene-path-unchanged");
                Require(snapshot.Scene.GetRootGameObjects().SequenceEqual(snapshot.Roots),
                    "original-loaded-scene-roots-unchanged");
                Require(snapshot.Scene.isDirty == snapshot.IsDirty, "original-loaded-scene-dirty-state-unchanged");
                if (!string.IsNullOrEmpty(snapshot.SavedFileSha256))
                    Require(snapshot.SavedFileSha256 == HashFile(Path.GetFullPath(Path.Combine(
                        Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
                        snapshot.Path.Replace('/', Path.DirectorySeparatorChar)))),
                        "original-loaded-scene-file-unchanged");
            }
            AddCheck("user-loaded-scenes-left-unchanged");
        }

        private static SceneSnapshot[] CaptureLoadedScenes(Scene exclude)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scenes = new List<SceneSnapshot>();
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (!scene.isLoaded || scene == exclude || scene.path == QaSceneAssetPath)
                    continue;
                string savedFile = string.IsNullOrEmpty(scene.path)
                    ? null
                    : Path.GetFullPath(Path.Combine(projectRoot, scene.path.Replace('/', Path.DirectorySeparatorChar)));
                scenes.Add(new SceneSnapshot
                {
                    Scene = scene,
                    Name = scene.name,
                    Path = scene.path,
                    IsDirty = scene.isDirty,
                    Roots = scene.GetRootGameObjects(),
                    SavedFileSha256 = savedFile != null && File.Exists(savedFile) ? HashFile(savedFile) : null
                });
            }
            return scenes.ToArray();
        }

        private static string HashFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return null;
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private static Proof ReadProof(string projectRoot)
        {
            string path = GetProofPath(projectRoot, config.pipeline);
            if (!File.Exists(path))
                return null;
            try { return JsonUtility.FromJson<Proof>(File.ReadAllText(path)); }
            catch (Exception exception)
            {
                throw new InvalidOperationException("The release feature proof cannot be read: " + exception.Message);
            }
        }

        private static void WriteProof(string projectRoot)
        {
            proof.checks = MergeChecks(proof.checks, CompletedChecks);
            string path = GetProofPath(projectRoot, config.pipeline);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(proof, true) + "\n", new UTF8Encoding(false));
        }

        private static string GetProofPath(string projectRoot, string pipeline)
        {
            string reportDirectory = RoadPackagePaths.GetOutputPath("Reports", "Validation");
            Require(IsWithin(projectRoot, Path.GetFullPath(reportDirectory)), "proof-output-confined-to-consumer");
            return Path.Combine(reportDirectory, "release-features-" + pipeline + ".json");
        }

        private static string[] MergeChecks(IEnumerable<string> existing, IEnumerable<string> additional)
        {
            return (existing ?? Array.Empty<string>()).Concat(additional ?? Array.Empty<string>())
                .Where(check => !string.IsNullOrWhiteSpace(check)).Distinct(StringComparer.Ordinal).ToArray();
        }

        private static void Require(bool condition, string check)
        {
            if (!condition)
                throw new InvalidOperationException("Failed release acceptance check: " + check);
            AddCheck(check);
        }

        private static void AddCheck(string check)
        {
            if (!CompletedChecks.Contains(check))
                CompletedChecks.Add(check);
        }

        private static bool IsWithin(string root, string path)
        {
            string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullPath = Path.GetFullPath(path);
            StringComparison comparison = Application.platform == RuntimePlatform.WindowsEditor
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            return string.Equals(fullRoot, fullPath, comparison) ||
                   fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, comparison);
        }
    }
}
