using System;
using System.IO;
using System.Linq;
using TramaRoads;
using TramaRoads.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TramaRoads.WorkspaceAcceptance
{
    public static class VfxBenchmarkBuild
    {
        public static void Run()
        {
            string project = Directory.GetParent(Application.dataPath).FullName;
            if (!project.EndsWith("TramaRoadsURPCleanAcceptance", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("VFX benchmark build requires isolated URP QA.");
            string root = Directory.GetParent(Directory.GetParent(project).FullName).FullName;
            NetworkDemoBuilder.Create();
            RoadSection[] roads = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Exclude);
            RoadSurfaceProfile surface = AssetDatabase.LoadAssetAtPath<RoadSurfaceProfile>(
                "Assets/TramaRoads/Surfaces/AsphaltSurfaceProfile.asset");
            if (surface == null) throw new InvalidOperationException("Missing persistent surface profile.");
            Camera camera = Camera.main;
            var effects = new RoadVfxController[roads.Length];
            for (int i = 0; i < roads.Length; i++)
            {
                roads[i].surfaceProfile = surface;
                roads[i].wetness = .7f; roads[i].dirtAmount = .45f; roads[i].puddleCoverage = .6f;
                roads[i].RefreshSurfacePreview();
                if (!RoadVfxSetupUtility.TryAdd(roads[i], out effects[i], out string reason)) throw new InvalidOperationException(reason);
                effects[i].viewCamera = camera; effects[i].rainfall = .8f;
            }
            effects[0].profile.rainImpactsPerSecond = 24;
            effects[0].profile.visibilityDistance = 80;
            EditorUtility.SetDirty(effects[0].profile);
            Object.FindFirstObjectByType<RoadNetwork>().gameObject.AddComponent<RoadVfxBenchmarkDriver>().controllers = effects;
            RoadSection viewRoad = roads.OrderByDescending(item => item.PathLength).First();
            RoadPathSample view = viewRoad.EvaluatePath(12);
            camera.transform.position = view.Position + view.Lateral * 4 + view.Normal * 3 - view.Tangent * 8;
            camera.transform.LookAt(view.Position + view.Tangent * 24);
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
            const string scenePath = "Assets/ProductionVisualQA/NetworkVfx.unity";
            Directory.CreateDirectory("Assets/ProductionVisualQA");
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), scenePath);
            AssetDatabase.SaveAssets();
            string directory = Path.Combine(root, "Unity/Builds/urp-vfx"); Directory.CreateDirectory(directory);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { scenePath },
                locationPathName = Path.Combine(directory, "TramaRoadsDemo.exe"),
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development });
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new InvalidOperationException("VFX benchmark build failed: " + report.summary.result);
            File.WriteAllText(Path.Combine(root, "Reports/Validation/EditorSigns20261008/vfx-build-urp.md"),
                $"# Build URP VFX\n\nPASS: Unity {Application.unityVersion}, Windows64 Development/D3D11.\n\n{roads.Length} sections / {roads.Sum(item => item.PathLength):F1}m. Rain + synthetic wheel spray/dust.\n\nBytes: {report.summary.totalSize}; warnings: {report.summary.totalWarnings}; build time: {report.summary.totalTime}.\n\nPrototype materials; this workload does not validate final PBR GPU cost or game FPS.\n");
        }
    }
}
