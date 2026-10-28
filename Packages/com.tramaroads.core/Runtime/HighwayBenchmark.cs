using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

namespace TramaRoads
{
    /// <summary>Opt-in, real-window comparison; never substitutes CPU timing for GPU timing.</summary>
    public sealed class HighwayBenchmark : MonoBehaviour
    {
        public Camera routeCamera;
        public Light sun;
        public float routeLength = 3800f;
        [Serializable] private sealed class Measurement
        {
            public string scenario, state, status;
            public int frames, gpuSamples, renderedFrames, stallsOver50ms, roadPixelDifferences;
            public float p95FrameMs, p95CpuMs, p95GpuMs, meanDrawCalls;
            public long allocatedBytes;
        }
        [Serializable] private sealed class Comparison
        {
            public string scenario, status, qualificationReason;
            public float separateRunCpuP95DifferenceMs, separateRunGpuP95DifferenceMs, fullFrameP95Ms;
            public bool cpuDifferenceWithinTarget, gpuDifferenceWithinTarget, frameWithinTarget;
        }
        [Serializable] private sealed class Report
        {
            public string unityVersion, device, graphicsApi, limitation;
            public int width, height;
            public float routeDistanceMeters;
            public Measurement[] measurements;
            public Comparison[] comparisons;
        }
        private int callbacks;
        private bool sampling;
        private void Rendered(ScriptableRenderContext context, Camera camera) { if (sampling && camera == routeCamera) callbacks++; }
        private static float P95(List<float> values)
        { if (values.Count == 0) return -1f; values.Sort(); return values[Mathf.Clamp(Mathf.CeilToInt(values.Count * .95f) - 1, 0, values.Count - 1)]; }
        private static readonly Vector3[] RoutePoints = { new Vector3(0, 12, 700), new Vector3(0, 12, 2500), new Vector3(75, 45, 780), new Vector3(250, 65, 600), new Vector3(250, 65, 1450), new Vector3(250, 65, 2300), new Vector3(250, 65, 3150) };
        // Accelerated stress route, including mainline, first ramp/loop area and each roundabout.
        private void Route(float t, out Vector3 position, out Vector3 look)
        {

            float scaled = Mathf.Clamp01(t) * (RoutePoints.Length - 1); int index = Mathf.Min(RoutePoints.Length - 2, Mathf.FloorToInt(scaled));
            position = Vector3.Lerp(RoutePoints[index], RoutePoints[index + 1], scaled - index);
            look = position + new Vector3(0, -10, 30);
        }
        private IEnumerator Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-highwayBenchmark") < 0) yield break;
            int outputIndex = Array.IndexOf(args, "-highwayReport");
            string output = outputIndex >= 0 && outputIndex + 1 < args.Length ? args[outputIndex + 1] : Path.Combine(Application.persistentDataPath, "highway-benchmark.json");
            Application.runInBackground = true; Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            yield return null;
            var roadRenderers = new List<Renderer>();
            foreach (var road in FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
            { var root = road.transform.Find("__TramaGenerated"); if (root != null) roadRenderers.AddRange(root.GetComponentsInChildren<Renderer>(true)); }
            foreach (var piece in FindObjectsByType<RoadNetworkPiece>(FindObjectsInactive.Include))
            { var root = piece.transform.Find(RoadNetworkPiece.GeneratedName); if (root != null) roadRenderers.AddRange(root.GetComponentsInChildren<Renderer>(true)); }
            var originalEnabled = new Dictionary<Renderer, bool>();
            var originalBlocks = new Dictionary<Renderer, MaterialPropertyBlock>();
            var originalMaterials = new Dictionary<Renderer, Material>();
            var variants = new Dictionary<Material, Dictionary<string, Material>>();
            Action<Renderer> remember = renderer => { if (renderer == null || originalEnabled.ContainsKey(renderer)) return; originalEnabled.Add(renderer, renderer.enabled); originalMaterials.Add(renderer, renderer.sharedMaterial); var block = new MaterialPropertyBlock(); renderer.GetPropertyBlock(block); originalBlocks.Add(renderer, block); };
            foreach (var renderer in roadRenderers) remember(renderer);
            var initialPosition = routeCamera.transform.position; var initialRotation = routeCamera.transform.rotation;
            float initialLight = sun != null ? sun.intensity : 0f;
            Action<Renderer, bool> applyWeather = (renderer, wet) =>
            {
                if (renderer == null) return;
                Material source = originalMaterials[renderer];
                if (!RoadNetworkPiece.IsWeatherMaterial(source)) return;
                var block = originalBlocks[renderer]; var key = new System.Text.StringBuilder(wet ? "wet" : "dry");
                var shader = source.shader;
                for (int i = 0; i < shader.GetPropertyCount(); i++)
                {
                    string name = shader.GetPropertyName(i); int id = Shader.PropertyToID(name);
                    if (!block.HasProperty(id) || name == "_Wetness" || name == "_PuddleCoverage") continue;
                    var type = shader.GetPropertyType(i); key.Append('|').Append(id).Append(':');
                    if (type == ShaderPropertyType.Color) key.Append(block.GetColor(id).ToString("R"));
                    else if (type == ShaderPropertyType.Vector) key.Append(block.GetVector(id).ToString("R"));
                    else if (type == ShaderPropertyType.Float || type == ShaderPropertyType.Range) key.Append(block.GetFloat(id).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                    else if (type == ShaderPropertyType.Int) key.Append(block.GetInt(id));
                    else if (type == ShaderPropertyType.Texture) { var texture = block.GetTexture(id); key.Append(texture != null ? texture.GetEntityId().ToString() : "null"); }
                }
                if (!variants.TryGetValue(source, out var byState)) { byState = new Dictionary<string, Material>(); variants.Add(source, byState); }
                string keyText = key.ToString();
                if (!byState.TryGetValue(keyText, out var variant))
                {
                    variant = new Material(source); byState.Add(keyText, variant);
                    for (int i = 0; i < shader.GetPropertyCount(); i++)
                    {
                        string name = shader.GetPropertyName(i); int id = Shader.PropertyToID(name);
                        if (!block.HasProperty(id)) continue;
                        var type = shader.GetPropertyType(i);
                        if (type == ShaderPropertyType.Color) variant.SetColor(id, block.GetColor(id));
                        else if (type == ShaderPropertyType.Vector) variant.SetVector(id, block.GetVector(id));
                        else if (type == ShaderPropertyType.Float || type == ShaderPropertyType.Range) variant.SetFloat(id, block.GetFloat(id));
                        else if (type == ShaderPropertyType.Int) variant.SetInt(id, block.GetInt(id));
                        else if (type == ShaderPropertyType.Texture) variant.SetTexture(id, block.GetTexture(id));
                    }
                    var weather = new MaterialPropertyBlock();
                    RoadNetworkPiece.ApplyWeather(variant, weather, wet ? 1f : 0f, wet ? .7f : 0f);
                    foreach (string property in new[] { "_Wetness", "_PuddleCoverage", "_TramaPuddleCoverage", "_Smoothness", "_SmoothnessRemapMin", "_SmoothnessRemapMax" })
                        if (variant.HasProperty(property) && weather.HasProperty(Shader.PropertyToID(property))) variant.SetFloat(property, weather.GetFloat(property));
                    if (variant.HasProperty("_BaseColor") && weather.HasProperty(Shader.PropertyToID("_BaseColor"))) variant.SetColor("_BaseColor", weather.GetColor("_BaseColor"));
                }
                renderer.sharedMaterial = variant; renderer.SetPropertyBlock(null);
            };            bool activePass = true, wetPass = false;
            var seen = new HashSet<Renderer>(roadRenderers);
            Action<string, bool> onChunk = (id, loaded) =>
            {
                if (!loaded) return;
                foreach (var chunk in FindObjectsByType<RoadBakedChunk>(FindObjectsInactive.Include))
                    foreach (var renderer in chunk.GetComponentsInChildren<Renderer>(true))
                        if (seen.Add(renderer))
                        {
                            roadRenderers.Add(renderer); remember(renderer); renderer.enabled = activePass && originalEnabled[renderer];
                            applyWeather(renderer, wetPass);
                        }
            };
            var streamer = FindAnyObjectByType<RoadWorldStreamer>();
            if (streamer != null) streamer.ChunkAvailabilityChanged += onChunk;
            var measurements = new List<Measurement>();
            RenderPipelineManager.endCameraRendering += Rendered;
            var draw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
            var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            var endOfFrame = new WaitForEndOfFrame();
            try
            {
                for (int scenario = 0; scenario < 4; scenario++)
                {
                    bool night = (scenario & 2) != 0, wet = (scenario & 1) != 0;
                    wetPass = wet;
                    if (sun != null) sun.intensity = night ? initialLight * .0000025f : initialLight;
                    foreach (var renderer in roadRenderers)
                    { if (renderer != null) applyWeather(renderer, wet); }
                    Color32[] baselineProbe = null;
                    int roadPixelDifferences = 0;
                    for (int pass = 0; pass < 2; pass++)
                    {
                        activePass = pass == 1;
                        foreach (var renderer in roadRenderers) if (renderer != null) renderer.enabled = activePass && originalEnabled[renderer];
                        callbacks = 0; var frame = new List<float>(600); var cpu = new List<float>(600); var gpu = new List<float>(600);
                        var timestamps = new HashSet<ulong>(600); var timing = new FrameTiming[1]; double draws = 0; int drawCount = 0, stalls = 0;
                        const int warmup = 120, count = 600;
                        for (int i = 0; i < warmup + count; i++)
                        {
                            float progress = i < warmup ? 0f : (i - warmup) / (float)count;
                            Route(progress, out Vector3 position, out Vector3 look);
                            routeCamera.transform.position = position; routeCamera.transform.LookAt(look);
                            sampling = i >= warmup;
                            FrameTimingManager.CaptureFrameTimings(); yield return endOfFrame;
                            if (i == warmup - 1)
                            {
                                yield return endOfFrame;
                                var screenshot = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                                var previousTarget = RenderTexture.active; RenderTexture.active = null;
                                screenshot.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); screenshot.Apply();
                                RenderTexture.active = previousTarget;
                                if (screenshot != null)
                                {
                                    var pixels = screenshot.GetPixels32();
                                    if (pass == 0) baselineProbe = pixels;
                                    else if (baselineProbe != null && baselineProbe.Length == pixels.Length)
                                        for (int p = 0; p < pixels.Length; p += 256)
                                        { var a = baselineProbe[p]; var b = pixels[p]; if (Mathf.Abs(a.r-b.r)+Mathf.Abs(a.g-b.g)+Mathf.Abs(a.b-b.b) > 24) roadPixelDifferences++; }
                                    Destroy(screenshot);
                                }
                            }
                            if (i < warmup) continue;
                            float elapsed = Time.unscaledDeltaTime * 1000f; frame.Add(elapsed); if (elapsed > 50f) stalls++;
                            if (main.Valid && main.LastValue > 0) cpu.Add(main.LastValue / 1000000f);
                            if (draw.Valid && draw.LastValue > 0) { draws += draw.LastValue; drawCount++; }
                            if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0 && timing[0].frameStartTimestamp > 0 && timestamps.Add((ulong)timing[0].frameStartTimestamp)) gpu.Add((float)timing[0].gpuFrameTime);
                        }
                        sampling = false;
                        bool native = !Application.isBatchMode && routeCamera.enabled && Screen.width == 1920 && Screen.height == 1080 && routeCamera.targetTexture == null && routeCamera.targetDisplay == 0 && callbacks >= count && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
                        measurements.Add(new Measurement { scenario = (night ? "night" : "day") + "-" + (wet ? "wet" : "dry"), state = pass == 0 ? "road-off" : "road-on", frames = frame.Count, renderedFrames = callbacks, gpuSamples = gpu.Count, roadPixelDifferences = roadPixelDifferences, stallsOver50ms = stalls, p95FrameMs = P95(frame), p95CpuMs = P95(cpu), p95GpuMs = P95(gpu), meanDrawCalls = drawCount > 0 ? (float)(draws / drawCount) : -1, allocatedBytes = Profiler.GetTotalAllocatedMemoryLong(), status = native && gpu.Count >= count / 2 && cpu.Count >= count / 2 && roadRenderers.Exists(r => r != null) && (streamer == null || string.IsNullOrEmpty(streamer.LastError)) && (pass == 0 || roadPixelDifferences >= 16) && (!wet || roadRenderers.Exists(r => r != null && r.sharedMaterial != null && RoadNetworkPiece.IsWeatherMaterial(r.sharedMaterial))) ? "measured" : "pending" });
                    }
                }
            }
            finally { sampling = false; if (streamer != null) streamer.ChunkAvailabilityChanged -= onChunk; draw.Dispose(); main.Dispose(); RenderPipelineManager.endCameraRendering -= Rendered; foreach (var renderer in roadRenderers) if (renderer != null) { renderer.enabled = originalEnabled[renderer]; renderer.sharedMaterial = originalMaterials[renderer]; renderer.SetPropertyBlock(originalBlocks[renderer]); } foreach (var group in variants.Values) foreach (var material in group.Values) Destroy(material); if (sun != null) sun.intensity = initialLight; routeCamera.transform.SetPositionAndRotation(initialPosition, initialRotation); }
            var comparisons = new List<Comparison>();
            for (int i = 0; i + 1 < measurements.Count; i += 2)
            {
                var baseline = measurements[i]; var enabled = measurements[i + 1];
                bool measured = baseline.status == "measured" && enabled.status == "measured";
                float cpuDelta = measured ? enabled.p95CpuMs - baseline.p95CpuMs : -1f;
                float gpuDelta = measured ? enabled.p95GpuMs - baseline.p95GpuMs : -1f;
                bool cpuOk = measured && cpuDelta <= 2f, gpuOk = measured && gpuDelta <= 4f, frameOk = measured && enabled.p95FrameMs <= 16.667f;
                comparisons.Add(new Comparison { scenario = enabled.scenario, status = "pending", qualificationReason = !measured ? "Native rendering or required timing/road evidence is unavailable. Paired replay, consistent streamed residency and visual verification of wet and night states are also required." : "Separate-run p95 differences do not establish incremental p95. Paired replay, consistent streamed residency and visual verification of wet and night states are required.", separateRunCpuP95DifferenceMs = cpuDelta, separateRunGpuP95DifferenceMs = gpuDelta, fullFrameP95Ms = enabled.p95FrameMs, cpuDifferenceWithinTarget = cpuOk, gpuDifferenceWithinTarget = gpuOk, frameWithinTarget = frameOk });
            }            float routeDistance = 0f; for (int i = 1; i < RoutePoints.Length; i++) routeDistance += Vector3.Distance(RoutePoints[i - 1], RoutePoints[i]);
            var report = new Report { unityVersion = Application.unityVersion, device = SystemInfo.graphicsDeviceName, graphicsApi = SystemInfo.graphicsDeviceType.ToString(), width = Screen.width, height = Screen.height, routeDistanceMeters = routeDistance, measurements = measurements.ToArray(), comparisons = comparisons.ToArray(), limitation = "Performance qualification is pending: separately sampled p95 differences are diagnostic only and cannot certify incremental cost. Paired replay, consistent streamed residency and visual verification of wet and night states are required. Native rendering and sufficient unique GPU timing samples are also required. The accelerated viewpoint path is a stress traversal, not a realistic driving-speed test. Wetness depends on the installed material shader." };
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))); File.WriteAllText(output, JsonUtility.ToJson(report, true));
            Application.Quit();
        }
    }
}
