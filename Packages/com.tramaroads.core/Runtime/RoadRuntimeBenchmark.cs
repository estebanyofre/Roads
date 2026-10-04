using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace TramaRoads
{
    /// <summary>Opt-in sample benchmark; activated only by the -tramaBenchmark player argument.</summary>
    public sealed class RoadRuntimeBenchmark : MonoBehaviour
    {
        private const int WarmupSampleCount = 90;
        private const int FrameSampleCount = 240;
        private const int ProbePixelStep = 8;
        private const byte ProbeColorDifferenceThreshold = 8;

        [Serializable]
        private sealed class Result
        {
            public string unityVersion, graphicsDevice, graphicsApi, processor, utc, renderMode;
            public string renderCapturePath, renderProbeError;
            public int width, height, processorCount, systemMemoryMb, samples;
            public int endCameraRenderingCallbacks, visibleStreetMeshRendererCount;
            public int renderProbeSampledPixelCount, renderProbeNonUniformPixelCount;
            public int renderProbeRoadPixelDifferenceCount;
            public int drawCounterCurrentSampleCount, drawCounterCurrentPositiveSampleCount;
            public int drawCounterCurrentZeroSampleCount;
            public int submitRenderRequestCpuSamples;
            public long drawCounterCurrentLastValue = -1;
            public bool drawCallsAvailable, mainThreadTimingAvailable, gpuTimingAvailable, renderingObserved;
            public double meanFrameMs, p95FrameMs, meanMainThreadMs, meanGpuMs = -1, meanDrawCalls = -1;
            public double meanSubmitRenderRequestCpuMs = -1, p95SubmitRenderRequestCpuMs = -1;
            public long allocatedMemoryBytes;
            public string limitation = "Standalone stationary overview sample; includes pipeline and scene. No AAA performance budget established.";
        }

        private IEnumerator Start()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            if (Array.IndexOf(arguments, "-tramaBenchmark") < 0) yield break;

            string output = Path.Combine(Application.persistentDataPath, "trama-road-benchmark.json");
            int reportIndex = Array.IndexOf(arguments, "-tramaReport");
            if (reportIndex >= 0 && reportIndex + 1 < arguments.Length) output = arguments[reportIndex + 1];
            string fullOutputPath = Path.GetFullPath(output);
            string outputDirectory = Path.GetDirectoryName(fullOutputPath);
            Directory.CreateDirectory(outputDirectory);
            string capturePath = Path.ChangeExtension(fullOutputPath, ".render.png");
            if (File.Exists(capturePath)) File.Delete(capturePath);

            QualitySettings.vSyncCount = 0;
            Application.runInBackground = true;
            Application.targetFrameRate = -1;

            bool offscreen = Array.IndexOf(arguments, "-tramaOffscreen") >= 0;
            Camera benchmarkCamera = null;
            RenderTexture benchmarkTarget = null;
            RenderPipeline.StandardRequest renderRequest = null;
            bool originalCameraEnabled = false;
            float originalCameraAspect = 0f;
            ProfilerRecorder draw = default;
            ProfilerRecorder main = default;
            bool drawRecorderStarted = false;
            bool mainRecorderStarted = false;
            bool cameraCallbackSubscribed = false;
            bool countRequestCallbacks = false;
            int endCameraRenderingCallbacks = 0;
            Action<ScriptableRenderContext, Camera> endCameraCallback = null;

            try
            {
                if (offscreen)
                {
                    benchmarkCamera = Camera.main;
                    if (benchmarkCamera == null)
                        throw new InvalidOperationException("Benchmark requires the saved scene camera.");

                    originalCameraEnabled = benchmarkCamera.enabled;
                    originalCameraAspect = benchmarkCamera.aspect;
                    benchmarkCamera.enabled = false;
                    benchmarkCamera.aspect = 1280f / 720f;
                    benchmarkTarget = new RenderTexture(1280, 720, 24,
                        RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    if (!benchmarkTarget.Create())
                        throw new InvalidOperationException("Benchmark could not create its render target.");

                    renderRequest = new RenderPipeline.StandardRequest {
                        destination = benchmarkTarget, mipLevel = 0, slice = 0, face = CubemapFace.Unknown
                    };
                    if (!RenderPipeline.SupportsRenderRequest(benchmarkCamera, renderRequest))
                        throw new InvalidOperationException("The configured pipeline does not support the benchmark render request.");

                    endCameraCallback = (context, renderedCamera) =>
                    {
                        if (countRequestCallbacks && renderedCamera == benchmarkCamera)
                            endCameraRenderingCallbacks++;
                    };
                    RenderPipelineManager.endCameraRendering += endCameraCallback;
                    cameraCallbackSubscribed = true;
                }

                draw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
                drawRecorderStarted = true;
                main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
                mainRecorderStarted = true;

                var frames = new List<double>(FrameSampleCount);
                var submitCpuSamples = new List<double>(FrameSampleCount);
                double drawSum = 0, mainSum = 0, gpuSum = 0;
                int drawSamples = 0, mainSamples = 0, gpuSamples = 0;
                int currentDrawSamples = 0, currentDrawPositiveSamples = 0, currentDrawZeroSamples = 0;
                long currentDrawLastValue = -1;
                var timings = new FrameTiming[1];

                // Warm up shaders, culling and pipeline histories outside the fixed sample window.
                for (int i = 0; i < WarmupSampleCount; i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    if (offscreen)
                        RenderPipeline.SubmitRenderRequest(benchmarkCamera, renderRequest);
                    yield return null;
                }

                countRequestCallbacks = offscreen;
                for (int i = 0; i < FrameSampleCount; i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    if (offscreen)
                    {
                        long submitStarted = Stopwatch.GetTimestamp();
                        RenderPipeline.SubmitRenderRequest(benchmarkCamera, renderRequest);
                        long submitFinished = Stopwatch.GetTimestamp();
                        submitCpuSamples.Add((submitFinished - submitStarted) * 1000.0 / Stopwatch.Frequency);

                        // This immediate recorder read is diagnostic only. Zero values never make
                        // drawCallsAvailable true and are not included in meanDrawCalls.
                        if (draw.Valid)
                        {
                            currentDrawLastValue = draw.CurrentValue;
                            currentDrawSamples++;
                            if (currentDrawLastValue > 0) currentDrawPositiveSamples++;
                            else if (currentDrawLastValue == 0) currentDrawZeroSamples++;
                        }
                    }

                    yield return null;
                    frames.Add(Time.unscaledDeltaTime * 1000.0);

                    if (draw.Valid)
                    {
                        drawSum += draw.LastValue;
                        drawSamples++;
                    }
                    if (main.Valid && main.LastValue > 0)
                    {
                        mainSum += main.LastValue / 1000000.0;
                        mainSamples++;
                    }
                    if (!offscreen && FrameTimingManager.GetLatestTimings(1, timings) > 0 &&
                        timings[0].gpuFrameTime > 0)
                    {
                        gpuSum += timings[0].gpuFrameTime;
                        gpuSamples++;
                    }
                }
                countRequestCallbacks = false;

                frames.Sort();
                submitCpuSamples.Sort();
                double frameSum = 0;
                foreach (double value in frames) frameSum += value;

                var result = new Result {
                    unityVersion = Application.unityVersion,
                    graphicsDevice = SystemInfo.graphicsDeviceName,
                    renderMode = offscreen ? "offscreen-standard-request" : "window",
                    graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                    processor = SystemInfo.processorType,
                    utc = DateTime.UtcNow.ToString("O"),
                    width = offscreen ? 1280 : Screen.width,
                    height = offscreen ? 720 : Screen.height,
                    processorCount = SystemInfo.processorCount,
                    systemMemoryMb = SystemInfo.systemMemorySize,
                    samples = frames.Count,
                    drawCallsAvailable = drawSamples > 0 && drawSum > 0,
                    mainThreadTimingAvailable = mainSamples > 0,
                    gpuTimingAvailable = !offscreen && gpuSamples > 0,
                    meanFrameMs = frames.Count > 0 ? frameSum / frames.Count : -1,
                    p95FrameMs = Percentile95(frames),
                    meanMainThreadMs = mainSamples > 0 ? mainSum / mainSamples : -1,
                    meanGpuMs = !offscreen && gpuSamples > 0 ? gpuSum / gpuSamples : -1,
                    meanDrawCalls = drawSamples > 0 && drawSum > 0 ? drawSum / drawSamples : -1,
                    submitRenderRequestCpuSamples = submitCpuSamples.Count,
                    meanSubmitRenderRequestCpuMs = Mean(submitCpuSamples),
                    p95SubmitRenderRequestCpuMs = Percentile95(submitCpuSamples),
                    endCameraRenderingCallbacks = endCameraRenderingCallbacks,
                    drawCounterCurrentSampleCount = currentDrawSamples,
                    drawCounterCurrentPositiveSampleCount = currentDrawPositiveSamples,
                    drawCounterCurrentZeroSampleCount = currentDrawZeroSamples,
                    drawCounterCurrentLastValue = currentDrawLastValue,
                    allocatedMemoryBytes = Profiler.GetTotalAllocatedMemoryLong()
                };

                if (offscreen)
                {
                    result.limitation += " Offscreen StandardRequest at 1280x720; mean/p95 frame timings describe the player loop, not render-target GPU time or presentation. SubmitRenderRequest timings measure CPU wall time inside the call, not GPU execution/completion or window presentation; GPU timing is unavailable.";
                    result.renderCapturePath = capturePath;
                    try
                    {
                        CaptureOffscreenRenderProbe(benchmarkCamera, renderRequest, benchmarkTarget,
                            capturePath, result);
                    }
                    catch (Exception exception)
                    {
                        result.renderProbeError = exception.ToString();
                        Debug.LogException(exception);
                    }

                    result.renderingObserved =
                        result.endCameraRenderingCallbacks >= FrameSampleCount &&
                        result.renderProbeSampledPixelCount > 0 &&
                        result.renderProbeNonUniformPixelCount > 0 &&
                        result.visibleStreetMeshRendererCount > 0 &&
                        result.renderProbeRoadPixelDifferenceCount > 0 &&
                        File.Exists(capturePath);
                }
                else
                {
                    result.renderingObserved = result.drawCallsAvailable;
                }

                File.WriteAllText(fullOutputPath, JsonUtility.ToJson(result, true));
                Debug.Log("TRAMA STANDALONE BENCHMARK: " + fullOutputPath);
            }
            finally
            {
                countRequestCallbacks = false;
                if (cameraCallbackSubscribed)
                    RenderPipelineManager.endCameraRendering -= endCameraCallback;
                if (drawRecorderStarted) draw.Dispose();
                if (mainRecorderStarted) main.Dispose();
                if (benchmarkTarget != null)
                {
                    if (benchmarkTarget.IsCreated()) benchmarkTarget.Release();
                    Destroy(benchmarkTarget);
                }
                if (benchmarkCamera != null)
                {
                    benchmarkCamera.enabled = originalCameraEnabled;
                    benchmarkCamera.aspect = originalCameraAspect;
                }
            }

            Application.Quit(0);
        }

        private static void CaptureOffscreenRenderProbe(Camera camera,
            RenderPipeline.StandardRequest renderRequest, RenderTexture target,
            string capturePath, Result result)
        {
            // This request and both readbacks run after the 240 timed submits.
            RenderPipeline.SubmitRenderRequest(camera, renderRequest);
            byte[] capturePng = ReadRenderTarget(target, out Color32[] renderedPixels);
            File.WriteAllBytes(capturePath, capturePng);
            CountNonUniformProbePixels(renderedPixels, target.width, target.height,
                out int sampledPixels, out int nonUniformPixels);
            result.renderProbeSampledPixelCount = sampledPixels;
            result.renderProbeNonUniformPixelCount = nonUniformPixels;

            List<MeshRenderer> visibleStreetRenderers = FindVisibleStreetMeshRenderers(camera);
            result.visibleStreetMeshRendererCount = visibleStreetRenderers.Count;
            if (visibleStreetRenderers.Count == 0)
                return;

            foreach (MeshRenderer renderer in visibleStreetRenderers)
                renderer.enabled = false;
            try
            {
                // A second untimed capture checks that visible road-section renderers contribute pixels.
                RenderPipeline.SubmitRenderRequest(camera, renderRequest);
                ReadRenderTarget(target, out Color32[] withoutStreetPixels);
                result.renderProbeRoadPixelDifferenceCount =
                    CountPixelDifferences(renderedPixels, withoutStreetPixels, target.width, target.height);
            }
            finally
            {
                foreach (MeshRenderer renderer in visibleStreetRenderers)
                    if (renderer != null) renderer.enabled = true;
            }
        }

        private static List<MeshRenderer> FindVisibleStreetMeshRenderers(Camera camera)
        {
            Plane[] frustumPlanes = GeometryUtility.CalculateFrustumPlanes(camera);
            var matches = new HashSet<MeshRenderer>();
            RoadSection[] sections = UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Exclude);
            foreach (RoadSection section in sections)
            {
                foreach (MeshRenderer renderer in section.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                        continue;
                    if (!renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                        continue;
                    if (GeometryUtility.TestPlanesAABB(frustumPlanes, renderer.bounds))
                        matches.Add(renderer);
                }
            }
            return new List<MeshRenderer>(matches);
        }

        private static byte[] ReadRenderTarget(RenderTexture target, out Color32[] pixels)
        {
            RenderTexture previousActive = RenderTexture.active;
            var capture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false, false);
            try
            {
                RenderTexture.active = target;
                capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                capture.Apply(false, false);
                pixels = capture.GetPixels32();
                return capture.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = previousActive;
                Destroy(capture);
            }
        }

        private static void CountNonUniformProbePixels(Color32[] pixels, int width, int height,
            out int sampledPixels, out int nonUniformPixels)
        {
            sampledPixels = 0;
            nonUniformPixels = 0;
            if (pixels == null || pixels.Length == 0) return;

            Color32 reference = pixels[0];
            for (int y = 0; y < height; y += ProbePixelStep)
            {
                int row = y * width;
                for (int x = 0; x < width; x += ProbePixelStep)
                {
                    sampledPixels++;
                    if (HasVisibleColorDifference(reference, pixels[row + x]))
                        nonUniformPixels++;
                }
            }
        }

        private static int CountPixelDifferences(Color32[] first, Color32[] second, int width, int height)
        {
            if (first == null || second == null || first.Length != second.Length) return 0;

            int differences = 0;
            for (int y = 0; y < height; y += ProbePixelStep)
            {
                int row = y * width;
                for (int x = 0; x < width; x += ProbePixelStep)
                {
                    int index = row + x;
                    if (HasVisibleColorDifference(first[index], second[index]))
                        differences++;
                }
            }
            return differences;
        }

        private static bool HasVisibleColorDifference(Color32 a, Color32 b)
        {
            return Math.Abs(a.r - b.r) > ProbeColorDifferenceThreshold ||
                   Math.Abs(a.g - b.g) > ProbeColorDifferenceThreshold ||
                   Math.Abs(a.b - b.b) > ProbeColorDifferenceThreshold;
        }

        private static double Mean(List<double> samples)
        {
            if (samples == null || samples.Count == 0) return -1;
            double sum = 0;
            foreach (double value in samples) sum += value;
            return sum / samples.Count;
        }

        private static double Percentile95(List<double> sortedSamples)
        {
            if (sortedSamples == null || sortedSamples.Count == 0) return -1;
            int index = Mathf.Clamp(Mathf.CeilToInt(sortedSamples.Count * 0.95f) - 1,
                0, sortedSamples.Count - 1);
            return sortedSamples[index];
        }
    }
}
