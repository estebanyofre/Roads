using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
        private const int LegacyBenchmarkWidth = 1280;
        private const int LegacyBenchmarkHeight = 720;
        private const int MinimumBenchmarkWidth = 320;
        private const int MaximumBenchmarkWidth = 7680;
        private const int MinimumBenchmarkHeight = 200;
        private const int MaximumBenchmarkHeight = 4320;
        private const long MaximumBenchmarkPixelCount = 33177600;
        private const double TargetGpuFrameBudgetMs = 16.667;

        [Serializable]
        private sealed class Result
        {
            public string unityVersion, graphicsDevice, graphicsApi, processor, utc, renderMode;
            public string renderCapturePath, renderProbeError;
            public string gpuFrameBudgetStatus = "unavailable";
            public int width, height, requestedWidth, requestedHeight, processorCount, systemMemoryMb, samples;
            public int endCameraRenderingCallbacks, visibleStreetMeshRendererCount;
            public int roadVfxControllers, roadVfxActiveParticles, roadVfxMaximumParticles;
            public int renderProbeSampledPixelCount, renderProbeNonUniformPixelCount;
            public int renderProbeRoadPixelDifferenceCount;
            public int drawCounterCurrentSampleCount, drawCounterCurrentPositiveSampleCount;
            public int drawCounterCurrentZeroSampleCount;
            public int submitRenderRequestCpuSamples;
            public long drawCounterCurrentLastValue = -1;
            public bool drawCallsAvailable, mainThreadTimingAvailable, gpuTimingAvailable, renderingObserved;
            public bool windowRenderingObserved, windowResolutionMatchesTarget;
            public bool gpuFrameBudgetAvailable, gpuFrameBudgetMet;
            public double meanFrameMs, p95FrameMs, meanMainThreadMs, meanGpuMs = -1, meanDrawCalls = -1;
            public double p95GpuMs = -1;
            public double meanSubmitRenderRequestCpuMs = -1, p95SubmitRenderRequestCpuMs = -1;
            public double gpuFrameBudgetMs = -1;
            public int gpuFrameBudgetSampleCount;
            public long allocatedMemoryBytes;
            public string limitation = "Stationary overview sample. A GPU-only frame-budget check is available only when the requested real-window resolution, camera render, and GPU timing are observed; it is not a full game FPS guarantee.";
        }

        private IEnumerator Start()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            if (Array.IndexOf(arguments, "-tramaBenchmark") < 0) yield break;

            if (!TryReadDimensionArgument(arguments, "-tramaWidth", LegacyBenchmarkWidth,
                    out int requestedWidth, out string dimensionError) ||
                !TryReadDimensionArgument(arguments, "-tramaHeight", LegacyBenchmarkHeight,
                    out int requestedHeight, out dimensionError) ||
                !ValidateDimensions(requestedWidth, requestedHeight, out dimensionError))
            {
                Debug.LogError("Invalid Trama benchmark dimensions: " + dimensionError);
                Application.Quit(2);
                yield break;
            }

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
            bool cameraStateModified = false;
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
                benchmarkCamera = Camera.main;
                if (offscreen)
                {
                    if (benchmarkCamera == null)
                        throw new InvalidOperationException("Benchmark requires the saved scene camera.");

                    originalCameraEnabled = benchmarkCamera.enabled;
                    originalCameraAspect = benchmarkCamera.aspect;
                    cameraStateModified = true;
                    benchmarkCamera.enabled = false;
                    benchmarkCamera.aspect = requestedWidth / (float)requestedHeight;
                    benchmarkTarget = new RenderTexture(requestedWidth, requestedHeight, 24,
                        RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    if (!benchmarkTarget.Create())
                        throw new InvalidOperationException("Benchmark could not create its render target.");

                    renderRequest = new RenderPipeline.StandardRequest {
                        destination = benchmarkTarget, mipLevel = 0, slice = 0, face = CubemapFace.Unknown
                    };
                    if (!RenderPipeline.SupportsRenderRequest(benchmarkCamera, renderRequest))
                        throw new InvalidOperationException("The configured pipeline does not support the benchmark render request.");

                }

                if (benchmarkCamera != null)
                {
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
                var gpuTimings = new List<double>(FrameSampleCount);
                var uniqueGpuTimestamps = new HashSet<ulong>();
                double drawSum = 0, mainSum = 0;
                int drawSamples = 0, mainSamples = 0;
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

                countRequestCallbacks = benchmarkCamera != null;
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
                        timings[0].gpuFrameTime > 0 && timings[0].frameStartTimestamp > 0 &&
                        uniqueGpuTimestamps.Add((ulong)timings[0].frameStartTimestamp))
                    {
                        gpuTimings.Add(timings[0].gpuFrameTime);
                    }
                }
                countRequestCallbacks = false;

                frames.Sort();
                submitCpuSamples.Sort();
                gpuTimings.Sort();
                double frameSum = 0;
                foreach (double value in frames) frameSum += value;

                bool drawCallsAvailable = drawSamples > 0 && drawSum > 0;
                bool windowResolutionMatchesTarget = !offscreen &&
                    Screen.width == requestedWidth && Screen.height == requestedHeight;
                bool windowRenderingObserved = !offscreen && benchmarkCamera != null &&
                    benchmarkCamera.targetTexture == null && benchmarkCamera.targetDisplay == 0 &&
                    windowResolutionMatchesTarget && endCameraRenderingCallbacks >= FrameSampleCount;
                bool gpuTimingAvailable = !offscreen && windowRenderingObserved && gpuTimings.Count > 0;
                bool gpuFrameBudgetAvailable = gpuTimingAvailable && windowResolutionMatchesTarget &&
                    gpuTimings.Count >= FrameSampleCount / 2;
                double meanGpuMs = gpuTimingAvailable ? Mean(gpuTimings) : -1;
                double p95GpuMs = gpuTimingAvailable ? Percentile95(gpuTimings) : -1;

                var result = new Result {
                    unityVersion = Application.unityVersion,
                    graphicsDevice = SystemInfo.graphicsDeviceName,
                    renderMode = offscreen ? "offscreen-standard-request" : "window",
                    graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                    processor = SystemInfo.processorType,
                    utc = DateTime.UtcNow.ToString("O"),
                    width = offscreen ? benchmarkTarget.width : Screen.width,
                    height = offscreen ? benchmarkTarget.height : Screen.height,
                    requestedWidth = requestedWidth,
                    requestedHeight = requestedHeight,
                    processorCount = SystemInfo.processorCount,
                    systemMemoryMb = SystemInfo.systemMemorySize,
                    samples = frames.Count,
                    drawCallsAvailable = drawCallsAvailable,
                    mainThreadTimingAvailable = mainSamples > 0,
                    gpuTimingAvailable = gpuTimingAvailable,
                    windowRenderingObserved = windowRenderingObserved,
                    windowResolutionMatchesTarget = windowResolutionMatchesTarget,
                    gpuFrameBudgetAvailable = gpuFrameBudgetAvailable,
                    gpuFrameBudgetMet = gpuFrameBudgetAvailable && p95GpuMs <= TargetGpuFrameBudgetMs,
                    gpuFrameBudgetStatus = gpuFrameBudgetAvailable
                        ? (p95GpuMs <= TargetGpuFrameBudgetMs ? "within" : "over")
                        : "unavailable",
                    gpuFrameBudgetMs = gpuFrameBudgetAvailable ? TargetGpuFrameBudgetMs : -1,
                    gpuFrameBudgetSampleCount = gpuFrameBudgetAvailable ? gpuTimings.Count : 0,
                    meanFrameMs = frames.Count > 0 ? frameSum / frames.Count : -1,
                    p95FrameMs = Percentile95(frames),
                    meanMainThreadMs = mainSamples > 0 ? mainSum / mainSamples : -1,
                    meanGpuMs = meanGpuMs,
                    p95GpuMs = p95GpuMs,
                    meanDrawCalls = drawCallsAvailable ? drawSum / drawSamples : -1,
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

                foreach (RoadVfxController effects in FindObjectsByType<RoadVfxController>(FindObjectsInactive.Exclude))
                {
                    result.roadVfxControllers++;
                    result.roadVfxActiveParticles += effects.ActiveParticleCount;
                    if (effects.profile != null) result.roadVfxMaximumParticles += effects.profile.maximumParticles;
                }
                if (result.gpuFrameBudgetAvailable)
                    result.limitation += " GPU p95 is compared with the 16.667 ms frame budget; this is a GPU-only signal, not a full game FPS guarantee.";

                if (offscreen)
                {
                    result.limitation += " Offscreen StandardRequest at " + requestedWidth + "x" +
                        requestedHeight + "; mean/p95 frame timings describe the player loop, not render-target GPU time or presentation. SubmitRenderRequest timings measure CPU wall time inside the call, not GPU execution/completion or window presentation; GPU timing and the frame-budget verdict are unavailable.";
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
                    result.renderingObserved = result.windowRenderingObserved;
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
                if (benchmarkCamera != null && cameraStateModified)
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

        private static bool TryReadDimensionArgument(string[] arguments, string argumentName, int fallback,
            out int value, out string error)
        {
            value = fallback;
            error = null;
            int index = Array.IndexOf(arguments, argumentName);
            if (index < 0)
                return true;
            if (index + 1 >= arguments.Length ||
                !int.TryParse(arguments[index + 1], NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out value))
            {
                error = argumentName + " must be followed by a positive integer.";
                return false;
            }
            return true;
        }

        private static bool ValidateDimensions(int width, int height, out string error)
        {
            error = null;
            if (width < MinimumBenchmarkWidth || width > MaximumBenchmarkWidth ||
                height < MinimumBenchmarkHeight || height > MaximumBenchmarkHeight ||
                (long)width * height > MaximumBenchmarkPixelCount)
            {
                error = "Dimensions must be between 320x200 and 7680x4320, with at most 33,177,600 pixels.";
                return false;
            }
            return true;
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
