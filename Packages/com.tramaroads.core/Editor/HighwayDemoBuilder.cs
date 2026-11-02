using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>Editable highway fixture. Deliberately does not touch the current scene on disk.</summary>
    public static class HighwayDemoBuilder
    {
        private const string Root = "Assets/TramaRoadsHighway";
        private const string ScenePath = Root + "/Scenes/HighwayDemo.unity";
        private static bool Hdrp => GraphicsSettings.defaultRenderPipeline != null && GraphicsSettings.defaultRenderPipeline.GetType().Name.Contains("HDRenderPipeline");
        private static string Pipeline => Hdrp ? "hdrp" : "urp";

        [MenuItem("Tools/Trama Roads/Highway/Create Highway Example Scene", false, 39)]
        private static void CreateFromMenu()
        {
            if (!EditorUtility.DisplayDialog(RoadText.T("feedback.highwayConfirmTitle"), RoadText.T("feedback.highwayConfirm"),
                    RoadText.T("common.ok"), RoadText.T("common.cancel")))
                return;
            Create();
        }

        public static void Create()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureFolder("Assets", "TramaRoadsHighway"); EnsureFolder(Root, "Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            ConfigureLighting();
            var network = new GameObject("Highway network").AddComponent<RoadNetwork>();
            float loopLength = RoadAlignment.Loop(45f, 270f, 20f).Length;
            float mainLength = (10000f - 2f * loopLength - 16f * 100f - 2f * 150f) / 2f;
            var main = Road("Eastbound carriageway", Vector3.zero, mainLength, 2);
            var opposite = Road("Westbound carriageway", new Vector3(-25f, 0f, mainLength), mainLength, 2);
            opposite.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            opposite.crossSection.directions.Add(RoadLaneDirection.IncreasingStation);
            opposite.crossSection.directions.Add(RoadLaneDirection.IncreasingStation);
            main.crossSection.directions.Add(RoadLaneDirection.IncreasingStation);
            main.crossSection.directions.Add(RoadLaneDirection.IncreasingStation);
            for (int i = 0; i < 4; i++)
            {
                var ramp = new GameObject(i % 2 == 0 ? "Exit " + (i + 1) : "Entrance " + (i + 1)).AddComponent<RoadRamp>();
                ramp.source = i < 2 ? main : opposite; ramp.station = 700f + (i % 2) * 1800f;
                ramp.kind = i % 2 == 0 ? RoadRampKind.Exit : RoadRampKind.Entrance;
                ramp.travelDirection = RoadTravelDirection.IncreasingStation;
                ramp.asphaltMaterial = main.asphaltMaterial; ramp.markingMaterial = main.whiteMarkingMaterial; ramp.curbMaterial = main.curbMaterial;
                if (i < 2)
                {
                    var loop = Road("Loop " + (i + 1), Vector3.zero, 1f, 1);
                    loop.shape = RoadSectionShape.Composite; loop.alignment = RoadAlignment.Loop(45f, i == 0 ? 270f : -270f, 20f);
                    loop.crossSection.directions.Add(RoadLaneDirection.IncreasingStation);
                    var end = ramp.kind == RoadRampKind.Exit ? RoadConnectorEnd.Start : RoadConnectorEnd.End;
                    RoadAdvancedEditingUtility.AlignRoadPort(loop, end, ramp.GetPortConnector(ramp.BranchPortId));
                    ramp.branchSection = loop; ramp.branchEnd = end;
                }
                else
                {
                    var collector = Road("Collector " + (i + 1), Vector3.zero, 150f, 1);
                    collector.crossSection.directions.Add(RoadLaneDirection.IncreasingStation);
                    var end = ramp.kind == RoadRampKind.Exit ? RoadConnectorEnd.Start : RoadConnectorEnd.End;
                    RoadAdvancedEditingUtility.AlignRoadPort(collector, end, ramp.GetPortConnector(ramp.BranchPortId));
                    ramp.branchSection = collector; ramp.branchEnd = end;
                }
            }
            for (int i = 0; i < 4; i++)
            {
                var circle = new GameObject("Roundabout " + (i + 1) + " lanes").AddComponent<RoadRoundabout>();
                circle.transform.position = new Vector3(250f, 0f, 600f + i * 850f);
                circle.laneCount = i + 1; circle.islandRadius = 25f;
                circle.asphaltMaterial = main.asphaltMaterial; circle.markingMaterial = main.whiteMarkingMaterial;
                circle.curbMaterial = main.curbMaterial; circle.islandMaterial = main.sidewalkMaterial;
                foreach (var access in circle.accesses)
                {
                    var approach = Road("Approach " + (i + 1) + " / " + access.angleDegrees, Vector3.zero, 100f, 2);
                    // At a Start port, the first lane enters and the second exits the circle.
                    approach.crossSection.directions.Add(RoadLaneDirection.DecreasingStation);
                    approach.crossSection.directions.Add(RoadLaneDirection.IncreasingStation);
                    RoadAdvancedEditingUtility.AlignRoadPort(approach, RoadConnectorEnd.Start, circle.GetPortConnector(circle.AccessPortId(access)));
                    access.section = approach; access.end = RoadConnectorEnd.Start;
                }
            }
            var camera = Camera.main;
            if (camera == null) { var cameraObject = new GameObject("Main Camera"); cameraObject.tag = "MainCamera"; camera = cameraObject.AddComponent<Camera>(); }
            camera.transform.position = new Vector3(0f, 3f, 0f); camera.transform.rotation = Quaternion.Euler(2f, 0f, 0f);
            camera.farClipPlane = 1500f;
            var benchmark = camera.gameObject.AddComponent<HighwayBenchmark>(); benchmark.routeCamera = camera; benchmark.routeLength = mainLength;
            benchmark.sun = Object.FindAnyObjectByType<Light>();            if (!RoadNetworkEditor.TryRebuildWithUndo(network, false, out string error)) throw new InvalidOperationException(error);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save " + ScenePath);
            AssetDatabase.SaveAssets();
        }

        public static void Validate()
        {
            EditorSceneManager.OpenScene(ScenePath);
            var network = Object.FindAnyObjectByType<RoadNetwork>();
            if (network == null) throw new InvalidOperationException("Missing network");
            if (!network.TryValidateTopology(out string topology)) throw new InvalidOperationException(topology);
            if (!network.TryRebuildLaneGraph(out string graph)) throw new InvalidOperationException(graph);
            var roads = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include);
            var ramps = Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include);
            var circles = Object.FindObjectsByType<RoadRoundabout>(FindObjectsInactive.Include);
            if (ramps.Length != 4 || circles.Length != 4 || roads.Count(r => r.shape == RoadSectionShape.Composite) != 2 || Mathf.Abs(roads.Sum(r => r.PathLength) - 10000f) > 0.1f) throw new InvalidOperationException("Fixture counts or highway length are incorrect.");
            foreach (var road in roads) if (!road.TryValidateForRebuild(out string error, out _)) throw new InvalidOperationException(road.name + ": " + error);
            foreach (var piece in Object.FindObjectsByType<RoadNetworkPiece>(FindObjectsInactive.Include)) if (!piece.TryValidate(out string error)) throw new InvalidOperationException(piece.name + ": " + error);
            string path = RoadPackagePaths.GetOutputPath("Reports", "Validation", "highway-" + Pipeline + ".md");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "# Highway fixture " + Pipeline + "\n\nPASS: topology, lane graph, component validation and fixture counts. Visual quality and performance require separate player verification.\n");
        }

        public static void CreateValidateCapture() { Create(); Validate(); Capture(); }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(ScenePath);
            var camera = Camera.main;
            if (camera == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) throw new InvalidOperationException("Capture needs a graphics device and camera.");
            string folder = RoadPackagePaths.GetOutputPath("Reports", "VisualQA"); Directory.CreateDirectory(folder);
            foreach (var ramp in Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include))
            {
                Vector3 point = ramp.SurfacePoint(.75f, .5f);
                CaptureAt(camera, folder, "ramp-" + ramp.name.Replace(' ', '-'), point + new Vector3(45, 65, -45), point);
            }
            foreach (var road in Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include).Where(r => r.shape == RoadSectionShape.Composite))
            {
                Vector3 point = road.EvaluatePath(road.PathLength * .5f).Position;
                CaptureAt(camera, folder, road.name.Replace(' ', '-'), point + new Vector3(80, 100, -80), point);
            }
            foreach (var circle in Object.FindObjectsByType<RoadRoundabout>(FindObjectsInactive.Include))
            {
                Vector3 point = circle.transform.position;
                CaptureAt(camera, folder, circle.name.Replace(' ', '-'), point + new Vector3(65, 100, -65), point);
            }
            CaptureAt(camera, folder, "profile", new Vector3(25, 12, 600), new Vector3(0, 0, 700));
        }
        private static void CaptureAt(Camera camera, string folder, string name, Vector3 position, Vector3 look)
        {
            camera.transform.position = position; camera.transform.LookAt(look);
            var target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var encoded = new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            var oldTarget = camera.targetTexture; var active = RenderTexture.active; bool srgb = GL.sRGBWrite;
            try
            {
                camera.targetTexture = target; camera.aspect = 1920f / 1080f; camera.Render(); camera.Render(); camera.Render();
                GL.sRGBWrite = true; Graphics.Blit(target, encoded); RenderTexture.active = encoded;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
                File.WriteAllBytes(Path.Combine(folder, "highway-" + Pipeline + "-" + name + ".png"), image.EncodeToPNG());
            }
            finally { camera.targetTexture = oldTarget; RenderTexture.active = active; GL.sRGBWrite = srgb; Object.DestroyImmediate(target); Object.DestroyImmediate(encoded); Object.DestroyImmediate(image); }
        }
        public static void Bake()
        {
            EditorSceneManager.OpenScene(ScenePath);
            var network = Object.FindAnyObjectByType<RoadNetwork>();
            if (!RoadWorldBakeUtility.TryBake(network, Root, new RoadBakeSettings(), out var manifest, out string error)) throw new InvalidOperationException(error);
            string manifestPath = AssetDatabase.GetAssetPath(manifest);
            if (string.IsNullOrEmpty(manifestPath)) throw new InvalidOperationException("Baked manifest asset path is unavailable.");
            RoadWorldBakeUtility.IncludeInBuild(manifest);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            manifest = AssetDatabase.LoadAssetAtPath<RoadBakeManifest>(manifestPath);
            if (manifest == null) throw new InvalidOperationException("Baked manifest could not be reloaded: " + manifestPath);
            ConfigureLighting();
            var camera = Camera.main; camera.transform.position = new Vector3(0, 3, 0); camera.transform.rotation = Quaternion.Euler(2, 0, 0); camera.farClipPlane = 1500f;
            var driver = camera.gameObject.AddComponent<HighwayBenchmark>(); driver.routeCamera = camera; driver.sun = Object.FindAnyObjectByType<Light>();
            var host = new GameObject("Streamed highway"); host.AddComponent<RoadStreamingAcceptanceDriver>(); host.transform.SetPositionAndRotation(manifest.authoringPosition, manifest.authoringRotation); var streamer = host.AddComponent<RoadWorldStreamer>(); streamer.manifest = manifest; streamer.target = camera.transform;
            if (!EditorSceneManager.SaveScene(scene, Root + "/Scenes/HighwayStreamed.unity")) throw new IOException("Could not save streamed scene.");
            string manifestFile = RoadPackagePaths.GetOutputPath("Reports", "Validation", "highway-manifest-" + Pipeline + ".txt");
            Directory.CreateDirectory(Path.GetDirectoryName(manifestFile)); File.WriteAllText(manifestFile, manifestPath);
        }

        public static void Build()
        {
            string directory = RoadPackagePaths.GetOutputPath("Unity", "Builds", "highway-" + Pipeline);
            Directory.CreateDirectory(directory);
            var scenes = new System.Collections.Generic.List<string> { ScenePath };

            var options = new BuildPlayerOptions { scenes = scenes.ToArray(), locationPathName = Path.Combine(directory, "HighwayDemo.exe"), target = BuildTarget.StandaloneWindows64 };
            var report = BuildWindows(options);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new InvalidOperationException("Highway player build failed: " + report.summary.result);
        }
        public static void BuildStreamed()
        {
            string manifestFile = RoadPackagePaths.GetOutputPath("Reports", "Validation", "highway-manifest-" + Pipeline + ".txt");
            var manifest = AssetDatabase.LoadAssetAtPath<RoadBakeManifest>(File.ReadAllText(manifestFile).Trim());
            if (manifest == null) throw new InvalidOperationException("Bake the highway before building the streamed player.");
            string directory = RoadPackagePaths.GetOutputPath("Unity", "Builds", "highway-" + Pipeline);
            Directory.CreateDirectory(directory);
            var scenes = new System.Collections.Generic.List<string> { Root + "/Scenes/HighwayStreamed.unity" };
            scenes.AddRange(manifest.chunks.Select(c => c.scenePath).Distinct());
            var report = BuildWindows(new BuildPlayerOptions { scenes = scenes.ToArray(), locationPathName = Path.Combine(directory, "HighwayStreamed.exe"), target = BuildTarget.StandaloneWindows64 });
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new InvalidOperationException("Streamed build failed: " + report.summary.result);
        }
        public static void BakeAndBuildStreamed() { Bake(); BuildStreamed(); }
        public static void BakeAndBuildAll() { Bake(); BuildAll(); }
        public static void BuildAll() { WithRasterizedSettings(() => { BuildStreamed(); Build(); return true; }); }
        private static UnityEditor.Build.Reporting.BuildReport BuildWindows(BuildPlayerOptions options)
        { return WithRasterizedSettings(() => BuildPipeline.BuildPlayer(options)); }
        private static T WithRasterizedSettings<T>(Func<T> build)
        {
            const BuildTarget target = BuildTarget.StandaloneWindows64;
            bool timing = PlayerSettings.enableFrameTimingStats;
            bool automatic = PlayerSettings.GetUseDefaultGraphicsAPIs(target);
            var originalApis = PlayerSettings.GetGraphicsAPIs(target);
            try
            {
                PlayerSettings.enableFrameTimingStats = true;
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                PlayerSettings.SetGraphicsAPIs(target, new[] { GraphicsDeviceType.Direct3D11 });
                return build();
            }
            finally
            {
                PlayerSettings.SetGraphicsAPIs(target, originalApis);
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, automatic);
                PlayerSettings.enableFrameTimingStats = timing;
            }
        }
        internal static void ConfigureLighting()
        {
            if (!Hdrp) return;
            var sun = Object.FindAnyObjectByType<Light>();
            if (sun == null) sun = new GameObject("Highway sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.color = new Color(1f, .96f, .88f); sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            var lightData = Type.GetType("UnityEngine.Rendering.HighDefinition.HDAdditionalLightData, Unity.RenderPipelines.HighDefinition.Runtime");
            if (lightData != null && sun.GetComponent(lightData) == null) sun.gameObject.AddComponent(lightData);
            sun.lightUnit = LightUnit.Lux; sun.intensity = 80000f;
            var cameraData = Type.GetType("UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData, Unity.RenderPipelines.HighDefinition.Runtime");
            if (Camera.main != null && cameraData != null && Camera.main.GetComponent(cameraData) == null) Camera.main.gameObject.AddComponent(cameraData);
            var volumeType = Type.GetType("UnityEngine.Rendering.Volume, Unity.RenderPipelines.Core.Runtime");
            var profileType = Type.GetType("UnityEngine.Rendering.VolumeProfile, Unity.RenderPipelines.Core.Runtime");
            var exposureType = Type.GetType("UnityEngine.Rendering.HighDefinition.Exposure, Unity.RenderPipelines.HighDefinition.Runtime");
            if (volumeType == null || profileType == null || exposureType == null) throw new InvalidOperationException("HDRP volume types unavailable.");
            var profile = AssetDatabase.LoadAssetAtPath("Assets/TramaRoadsHDRP/Settings/TramaRoadsHDRPVolume.asset", profileType);
            if (profile == null)
            {
                EnsureFolder(Root, "Settings");
                string path = Root + "/Settings/HighwayHDRPVolume.asset";
                profile = AssetDatabase.LoadAssetAtPath(path, profileType);
                if (profile == null)
                {
                    profile = ScriptableObject.CreateInstance(profileType); AssetDatabase.CreateAsset(profile, path);
                    var add = profileType.GetMethod("Add", new[] { typeof(Type), typeof(bool) });
                    if (add == null) throw new InvalidOperationException("HDRP volume profile Add API unavailable.");
                    var exposure = (Object)add.Invoke(profile, new object[] { exposureType, true });
                    var mode = exposureType.GetField("mode").GetValue(exposure);
                    var modeOverride = mode.GetType().GetMethod("Override");
                    modeOverride.Invoke(mode, new[] { Enum.Parse(modeOverride.GetParameters()[0].ParameterType, "Fixed") });
                    var fixedExposure = exposureType.GetField("fixedExposure").GetValue(exposure);
                    fixedExposure.GetType().GetMethod("Override").Invoke(fixedExposure, new object[] { 14f });
                    AssetDatabase.AddObjectToAsset(exposure, profile); EditorUtility.SetDirty(profile);
                }
            }
            var volume = new GameObject("Highway HDRP volume").AddComponent(volumeType);
            volumeType.GetProperty("isGlobal").SetValue(volume, true);
            volumeType.GetField("sharedProfile").SetValue(volume, profile);
        }        private static RoadSection Road(string name, Vector3 position, float length, int lanes)
        {
            var road = new GameObject(name).AddComponent<RoadSection>(); road.gameObject.AddComponent<RoadColliderSettings>(); road.transform.position = position;
            road.length = length; road.laneCount = lanes; road.laneWidth = 3.5f;
            road.leftSidewalkWidth = road.rightSidewalkWidth = 0f; road.centerLine = CenterLineStyle.None; road.edgeLines = true;
            RoadHighwayMaterials.Apply(road);
            return road;
        }
        private static void EnsureFolder(string parent, string name)
        { if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name); }
    }
}
