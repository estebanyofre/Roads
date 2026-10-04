using System;
using System.IO;
using System.Linq;
using TramaRoads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace TramaRoads.HDRP.Editor
{
    public static class HdrpVisualDemoBuilder
    {
        private const string Root = "Assets/TramaRoadsHDRP";
        private const string GeneratedTextures = Root + "/Textures/Generated";
        private const string ScenePath = Root + "/Scenes/VisualDemoHDRP.unity";
        private const string PipelineAssetPath = Root + "/Settings/TramaRoadsHDRP.asset";
        private const string VolumeProfilePath = Root + "/Settings/TramaRoadsHDRPVolume.asset";
        private const string SurfaceProfilePath = Root + "/Surfaces/AsphaltHDRPSurfaceProfile.asset";
        private const string RoadSurfaceShaderName = "Trama Roads/HDRP/Road Surface";
        private const int CaptureWidth = 1280;
        private const int CaptureHeight = 720;

        public static void BuildValidateAndCapture()
        {
            ShaderUtil.allowAsyncCompilation = false;
            CreateDemo();
            WarmHdrpPipeline();
            ValidateDemo();
            ValidateLocalizedPuddleResponse();
            CaptureDemo();
            Debug.Log("TRAMA HDRP VALIDATION: PASS");
        }

        private static void WarmHdrpPipeline()
        {
            Camera camera = Camera.main;
            if (camera == null)
                throw new InvalidOperationException("HDRP pipeline warm-up requires the demo Main Camera.");

            camera.Render();
            RenderPipelineAsset activePipeline = GraphicsSettings.currentRenderPipeline;
            Debug.Log("TRAMA HDRP pipeline warm-up: active render pipeline=" +
                      (activePipeline == null ? "null" : activePipeline.GetType().FullName));
            ValidateRoadSurfaceShaderCompilation();
        }

        private static void ValidateRoadSurfaceShaderCompilation()
        {
            Shader shader = Shader.Find(RoadSurfaceShaderName);
            if (shader == null)
                throw new InvalidOperationException("The Trama Roads HDRP road surface shader could not be found after pipeline warm-up.");

            var errors = ShaderUtil.GetShaderMessages(shader)
                .Where(message => message.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                .ToArray();
            Material probeMaterial = new Material(shader);
            try
            {
                ShaderTagId renderPipelineTag = (ShaderTagId)"RenderPipeline";
                ShaderTagId lightModeTag = (ShaderTagId)"LightMode";
                string declaredSubShaders = string.Join(" | ", Enumerable.Range(0, shader.subshaderCount)
                    .Select(subShaderIndex =>
                    {
                        int passCount = shader.GetPassCountInSubshader(subShaderIndex);
                        string declaredPasses = string.Join(", ", Enumerable.Range(0, passCount)
                            .Select(passIndex => passIndex + ":" +
                                shader.FindPassTagValue(subShaderIndex, passIndex, lightModeTag).name));
                        return "subshader " + subShaderIndex + " RenderPipeline=" +
                               shader.FindSubshaderTagValue(subShaderIndex, renderPipelineTag).name +
                               " declaredPassCount=" + passCount + " LightModes=[" + declaredPasses + "]";
                    }));
                string activePasses = string.Join(", ", Enumerable.Range(0, probeMaterial.passCount)
                    .Select(passIndex => passIndex + ":" + probeMaterial.GetPassName(passIndex)));
                Debug.Log("TRAMA HDRP shader pass diagnostics: isSupported=" + shader.isSupported +
                          "; activePassCount=" + probeMaterial.passCount + "; activePasses=[" + activePasses +
                          "]; FindPass(ForwardOnly)=" + probeMaterial.FindPass("ForwardOnly") +
                          "; declared=[" + declaredSubShaders + "]");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probeMaterial);
            }

            if (errors.Length > 0)
            {
                string diagnostics = string.Join("\n", errors.Select(message =>
                    message.platform + " " + message.file + ":" + message.line + " " + message.message));
                Debug.LogError("Trama Roads HDRP shader compilation failed after rendering:\n" + diagnostics);
                throw new InvalidOperationException("The Trama Roads HDRP shader has compiler errors; visual validation cannot pass.");
            }

            if (!shader.isSupported)
                throw new InvalidOperationException("The Trama Roads HDRP shader is unsupported on the active editor renderer.");
        }

        [MenuItem("Tools/Trama Roads HDRP/Create and validate demo")]
        public static void CreateDemo()
        {
            EnsureFolder("Assets", "TramaRoadsHDRP");
            EnsureFolder(Root, "Materials");
            EnsureFolder(Root, "Scenes");
            EnsureFolder(Root, "Settings");
            EnsureFolder(Root, "Surfaces");
            EnsureFolder(Root, "Shaders");

            EnsureHdrpPipeline();

            Texture2D asphaltBase = LoadCoreTexture("asphalt-basecolor-v2.png");
            Texture2D asphaltNormal = LoadTexture("asphalt-normal-v1.png");
            Texture2D asphaltMask = LoadTexture("asphalt-mask-v1.png");
            Texture2D puddleMask = LoadTexture("asphalt-puddle-mask-v1.png");
            Texture2D sidewalkBase = LoadTexture("sidewalk-basecolor-v1.png");
            Texture2D sidewalkNormal = LoadTexture("sidewalk-normal-v1.png");
            Texture2D sidewalkMask = LoadTexture("sidewalk-mask-v1.png");

            Material asphalt = GetRoadSurfaceMaterial("AsphaltHDRP", new Color(0.72f, 0.72f, 0.72f, 1f),
                asphaltBase, asphaltNormal, asphaltMask, 0.18f);
            Material sidewalk = GetLitMaterial("SidewalkHDRP", Color.white,
                sidewalkBase, sidewalkNormal, sidewalkMask, 0.28f);
            Material curb = GetLitMaterial("CurbHDRP", new Color(0.38f, 0.37f, 0.34f, 1f));
            Material white = GetLitMaterial("PaintWhiteHDRP", new Color(0.94f, 0.93f, 0.86f, 1f));
            Material yellow = GetLitMaterial("PaintYellowHDRP", new Color(0.96f, 0.68f, 0.10f, 1f));
            Material red = GetLitMaterial("SignRedHDRP", new Color(0.75f, 0.07f, 0.05f, 1f));
            Material black = GetLitMaterial("SignTextHDRP", new Color(0.03f, 0.03f, 0.03f, 1f));
            Material ground = GetLitMaterial("ContextGroundHDRP", new Color(0.22f, 0.20f, 0.17f, 1f));
            RoadSurfaceProfile surfaceProfile = GetSurfaceProfile(
                asphaltBase, asphaltNormal, asphaltMask, puddleMask);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject network = new GameObject("Trama Roads HDRP Demo");

            RoadSection first = CreateSection(network.transform, "01 - Calle con sendas y límite",
                asphalt, sidewalk, curb, white, yellow, red, black, surfaceProfile);
            first.length = 24f;
            first.crosswalks.Add(new CrosswalkFeature { distance = 7f });
            first.crosswalks.Add(new CrosswalkFeature { distance = 18f });
            first.speedLimits.Add(new SpeedLimitFeature { kilometersPerHour = 40, distance = 13f });
            first.Rebuild();

            RoadSection second = CreateSection(network.transform, "02 - Curva circular conectada",
                asphalt, sidewalk, curb, white, yellow, red, black, surfaceProfile);
            second.shape = RoadSectionShape.CircularCurve;
            second.curveRadius = 18f;
            second.curveAngleDegrees = 55f;
            second.centerLine = CenterLineStyle.DoubleSolid;
            second.wetness = 0.78f;
            second.dirtAmount = 0.08f;
            second.puddleCoverage = 0.72f;
            SnapOrThrow(second, first);
            second.Rebuild();

            RoadSection third = CreateSection(network.transform, "03 - Salida recta conectada",
                asphalt, sidewalk, curb, white, yellow, red, black, surfaceProfile);
            third.length = 18f;
            third.centerLine = CenterLineStyle.Dashed;
            third.centerLineColor = RoadLineColor.White;
            third.dirtAmount = 0.55f;
            SnapOrThrow(third, second);
            third.Rebuild();

            GameObject groundObject = GameObject.CreatePrimitive(PrimitiveType.Plane);
            groundObject.name = "Context ground";
            groundObject.transform.position = new Vector3(5f, -0.03f, 26f);
            groundObject.transform.localScale = new Vector3(40f, 1f, 40f);
            groundObject.GetComponent<MeshRenderer>().sharedMaterial = ground;
            UnityEngine.Object.DestroyImmediate(groundObject.GetComponent<Collider>());

            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            HDAdditionalCameraData cameraData = cameraObject.AddComponent<HDAdditionalCameraData>();
            cameraData.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
            camera.fieldOfView = 50f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 300f;
            camera.allowHDR = true;
            cameraObject.transform.position = new Vector3(24f, 21f, -10f);
            cameraObject.transform.LookAt(new Vector3(5f, 0f, 27f));

            GameObject sunObject = new GameObject("Sun");
            Light sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f, 1f);
            sun.intensity = 80000f;
            sun.shadows = LightShadows.Soft;
            sunObject.AddComponent<HDAdditionalLightData>();
            sun.lightUnit = LightUnit.Lux;
            sun.intensity = 80000f;
            sunObject.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

            CreateGlobalVolume();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save HDRP visual demo scene.");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static void ValidateDemo()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Require(GraphicsSettings.defaultRenderPipeline is HDRenderPipelineAsset,
                "Graphics Settings must reference an HDRenderPipelineAsset.");
            RoadSection[] sections = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<RoadSection>(true))
                .OrderBy(section => section.name)
                .ToArray();
            Require(sections.Length == 3, "HDRP demo must contain three road sections.");
            Require(sections.Sum(section => section.crosswalks.Count) == 2,
                "HDRP demo must preserve two crosswalk definitions.");
            Require(sections.Count(section => section.shape == RoadSectionShape.CircularCurve) == 1,
                "HDRP demo must preserve one circular curve.");
            Require(sections.Select(section => section.surfaceProfile).Distinct().Count() == 1,
                "HDRP sections must share one RoadSurfaceProfile.");
            Require(sections.All(section => section.asphaltMaterial != null &&
                    section.asphaltMaterial.shader != null &&
                    section.asphaltMaterial.shader.name == RoadSurfaceShaderName),
                "Every asphalt renderer must use the Trama Roads HDRP puddle shader; HDRP/Lit fallback does not validate localized puddles.");
            Material[] incompatibleSurfaceMaterials = sections
                .Select(section => section.asphaltMaterial)
                .Where(material => !RoadSurfaceHdrpAdapter.Supports(material))
                .Distinct()
                .ToArray();
            if (incompatibleSurfaceMaterials.Length > 0)
            {
                string diagnostics = string.Join("\n", incompatibleSurfaceMaterials
                    .Select(DescribeRoadSurfaceMaterial));
                Debug.LogError("Trama Roads HDRP surface adapter diagnostics:\n" + diagnostics);
            }
            Require(incompatibleSurfaceMaterials.Length == 0,
                "Trama Roads HDRP materials must expose the pipeline-neutral profile adapter contract; see shader diagnostics.");
            Require(sections.All(section => HasLocalizedPuddleContract(section.asphaltMaterial)),
                "The Trama Roads HDRP shader must expose its localized puddle parameters and enable HDRP clear coat.");
            Require(sections.All(section => section.GetComponentsInChildren<MeshRenderer>(true)
                    .All(renderer => renderer.sharedMaterial != null &&
                                     renderer.sharedMaterial.shader != null &&
                                     renderer.sharedMaterial.shader.name != "Hidden/InternalErrorShader")),
                "HDRP demo contains a missing or error shader.");

            RoadSection wet = sections[1];
            MeshRenderer wetAsphalt = wet.GetComponentsInChildren<MeshRenderer>(true)
                .Single(renderer => renderer.name == "Asphalt");
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            wetAsphalt.GetPropertyBlock(block);
            Require(block.GetTexture("_TramaPuddleMask") == wet.surfaceProfile.PuddleMask,
                "The wet asphalt renderer must receive the profile's localized puddle mask.");
            Require(Mathf.Abs(block.GetFloat("_TramaPuddleCoverage") -
                    wet.wetness * wet.puddleCoverage) < 0.001f,
                "Localized puddle coverage must combine the section wetness and coverage.");
            wet.surfaceProfile.Evaluate(new RoadSurfaceState(wet.wetness, wet.dirtAmount, wet.puddleCoverage),
                out _, out float expectedSmoothness, out _);
            Require(Mathf.Abs(block.GetFloat("_SmoothnessRemapMin") - expectedSmoothness) < 0.001f &&
                    Mathf.Abs(block.GetFloat("_SmoothnessRemapMax") - expectedSmoothness) < 0.001f,
                "HDRP adapter must pin MaskMap smoothness remap to the evaluated profile value.");
            Require(sections.All(section => section.GetComponentsInChildren<MeshRenderer>(true)
                    .Single(renderer => renderer.name == "Asphalt").HasPropertyBlock()),
                "Every HDRP asphalt renderer must have a surface property block.");
            for (int i = 1; i < sections.Length; i++)
            {
                Require(Vector3.Distance(sections[i].StartConnector.Position,
                    sections[i - 1].EndConnector.Position) < 0.001f,
                    "HDRP demo has a connector gap.");
            }

            string reports = GetRepositoryPath("Reports", "Validation");
            Directory.CreateDirectory(reports);
            File.WriteAllText(Path.Combine(reports, "hdrp-prototype-validation.md"),
                "# Verificación del prototipo HDRP\n\n" +
                "- Resultado estructural: PASS.\n" +
                "- Unity: " + Application.unityVersion + "\n" +
                "- UTC: " + DateTime.UtcNow.ToString("O") + "\n" +
                "- Pipeline: HDRP 17.6.0 con HDRenderPipelineAsset asignado.\n" +
                "- Paquete local: com.tramaroads.core.\n" +
                "- Escena: tres secciones conectadas, una curva, dos sendas y límite de 40 km/h.\n" +
                "- Materiales: shader HDRP propio de Trama Roads sin shader de error; perfil compartido aplicado por MaterialPropertyBlock.\n" +
                "- Charcos: máscara y propiedades locales configuradas por MaterialPropertyBlock; la comparación visual se registra en hdrp-puddle-localization.md.\n" +
                "- Adaptador: remapeo de suavidad HDRP verificado para MaskMap.\n");
        }

        public static void CaptureDemo()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Camera camera = Camera.main;
            if (camera == null)
                throw new InvalidOperationException("HDRP demo has no Main Camera.");

            RenderTexture previousTarget = camera.targetTexture;
            RenderTexture previousActive = RenderTexture.active;
            bool previousSrgb = GL.sRGBWrite;
            var encoded = new RenderTexture(CaptureWidth, CaptureHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var output = new RenderTexture(CaptureWidth, CaptureHeight, 24,
                RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                antiAliasing = 1,
                useMipMap = false,
                autoGenerateMips = false
            };
            if (!output.Create())
                throw new InvalidOperationException("Could not create the HDRP capture target.");

            try
            {
                camera.targetTexture = output;
                camera.aspect = CaptureWidth / (float)CaptureHeight;
                camera.Render();
                camera.Render();
                camera.Render();
                GL.sRGBWrite = true;
                Graphics.Blit(output, encoded);
                RenderTexture.active = encoded;
                Texture2D image = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGB24, false, false);
                try
                {
                    image.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0, false);
                    image.Apply(false, false);
                    string folder = GetRepositoryPath("Reports", "VisualQA");
                    Directory.CreateDirectory(folder);
                    File.WriteAllBytes(Path.Combine(folder, "visual-demo-hdrp.png"), image.EncodeToPNG());
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(image);
                }
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                GL.sRGBWrite = previousSrgb;
                output.Release();
                UnityEngine.Object.DestroyImmediate(output);
                UnityEngine.Object.DestroyImmediate(encoded);
            }
        }

        [MenuItem("Tools/Trama Roads HDRP/Validate localized puddles")]
        public static void ValidateLocalizedPuddleResponse()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            RoadSection[] sections = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<RoadSection>(true))
                .OrderBy(section => section.name)
                .ToArray();
            RoadSection wet = sections.Single(section => section.shape == RoadSectionShape.CircularCurve);
            MeshRenderer asphalt = wet.GetComponentsInChildren<MeshRenderer>(true)
                .Single(renderer => renderer.name == "Asphalt");
            Require(wet.asphaltMaterial != null && wet.asphaltMaterial.shader != null &&
                    wet.asphaltMaterial.shader.name == RoadSurfaceShaderName,
                "Localized puddle comparison requires the custom Trama Roads HDRP shader.");
            Require(wet.surfaceProfile != null && wet.surfaceProfile.PuddleMask != null,
                "Localized puddle comparison requires the authored puddle mask.");

            float wetCoverage = Mathf.Clamp01(wet.wetness * wet.puddleCoverage);
            Require(wetCoverage > 0f,
                "Localized puddle comparison requires a wet section with nonzero puddle coverage.");

            Camera camera = Camera.main;
            if (camera == null)
                throw new InvalidOperationException("HDRP puddle comparison has no Main Camera.");
            HDAdditionalCameraData cameraData = camera.GetComponent<HDAdditionalCameraData>();
            if (cameraData == null)
                throw new InvalidOperationException("HDRP puddle comparison camera has no HDAdditionalCameraData.");

            const byte channelDifferenceThreshold = 8;
            const int width = CaptureWidth;
            const int height = CaptureHeight;
            RenderTexture previousTarget = camera.targetTexture;
            RenderTexture previousActive = RenderTexture.active;
            float previousAspect = camera.aspect;
            HDAdditionalCameraData.AntialiasingMode previousAntialiasing = cameraData.antialiasing;
            var renderTarget = new RenderTexture(width, height, 24,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                antiAliasing = 1,
                useMipMap = false,
                autoGenerateMips = false
            };
            Texture2D readback = null;
            var originalBlock = new MaterialPropertyBlock();
            var comparisonBlock = new MaterialPropertyBlock();
            asphalt.GetPropertyBlock(originalBlock);
            string reportPath = GetRepositoryPath("Reports", "Validation", "hdrp-puddle-localization.md");

            try
            {
                if (!renderTarget.Create())
                    throw new InvalidOperationException("Could not create the HDRP puddle comparison target.");

                readback = new Texture2D(width, height, TextureFormat.RGB24, false, false);
                camera.targetTexture = renderTarget;
                camera.aspect = width / (float)height;
                cameraData.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;

                asphalt.GetPropertyBlock(comparisonBlock);
                comparisonBlock.SetFloat("_TramaPuddleCoverage", 0f);
                asphalt.SetPropertyBlock(comparisonBlock);
                Color32[] withoutPuddles = CaptureComparisonFrame(camera, renderTarget, readback);

                asphalt.GetPropertyBlock(comparisonBlock);
                comparisonBlock.SetFloat("_TramaPuddleCoverage", wetCoverage);
                asphalt.SetPropertyBlock(comparisonBlock);
                Color32[] withPuddles = CaptureComparisonFrame(camera, renderTarget, readback);

                RectInt roadPixels = ProjectBoundsToPixels(camera, asphalt.bounds, width, height, 2);
                CountPixelDifferences(withoutPuddles, withPuddles, width, height,
                    roadPixels, channelDifferenceThreshold, out int localizedPixels, out int outsidePixels,
                    out int localizedAnyPixels, out int localizedAboveTwoPixels,
                    out int outsideAnyPixels, out int outsideAboveTwoPixels,
                    out byte maximumChannelDifference);
                string reportsDirectory = Path.GetDirectoryName(reportPath);
                CaptureForcedPuddleDiagnostics(camera, asphalt, renderTarget, readback, reportsDirectory,
                    roadPixels, channelDifferenceThreshold);
                int roadPixelCount = roadPixels.width * roadPixels.height;
                float localizedPercent = roadPixelCount > 0 ? localizedPixels * 100f / roadPixelCount : 0f;
                bool localized = localizedPixels > 0 && outsidePixels == 0;

                Directory.CreateDirectory(reportsDirectory);
                File.WriteAllText(reportPath,
                    "# Comparación localizada de charcos HDRP\n\n" +
                    "- Resultado: " + (localized ? "PASS" : "FAIL") + ".\n" +
                    "- Shader: " + wet.asphaltMaterial.shader.name + ".\n" +
                    "- Cámara y sol: mismos objetos, transformaciones y parámetros en ambas capturas.\n" +
                    "- Estado de superficie: humedad " + wet.wetness.ToString("F3") +
                    ", tierra " + wet.dirtAmount.ToString("F3") +
                    "; solo cambió la cobertura localizada de " + wetCoverage.ToString("F3") + " a 0 y de vuelta.\n" +
                    "- Resolución: " + width + "×" + height + "; tolerancia por canal: " +
                    channelDifferenceThreshold + "/255.\n" +
                    "- Bounds proyectado del asfalto: " + roadPixelCount + " píxeles; cambio dentro (>0/>2/≥" +
                    channelDifferenceThreshold + "): " + localizedAnyPixels + "/" + localizedAboveTwoPixels +
                    "/" + localizedPixels + " píxeles; ≥" + channelDifferenceThreshold + " equivale a " +
                    localizedPercent.ToString("F2") + "%.\n" +
                    "- Cambio fuera (>0/>2/≥" + channelDifferenceThreshold + "): " + outsideAnyPixels + "/" +
                    outsideAboveTwoPixels + "/" + outsidePixels + " píxeles.\n" +
                    "- Máxima diferencia por canal en la imagen: " + maximumChannelDifference + "/255.\n" +
                    "- Capturas de extremo con máscara blanca, coverage 0/1 y darkening 1: hdrp-puddle-debug-coverage-0.png y hdrp-puddle-debug-coverage-1.png.\n");

                Require(localized,
                    "HDRP must change pixels inside the asphalt bounds when puddle coverage changes and leave pixels outside unchanged. See " + reportPath);
            }
            finally
            {
                asphalt.SetPropertyBlock(originalBlock);
                camera.targetTexture = previousTarget;
                camera.aspect = previousAspect;
                cameraData.antialiasing = previousAntialiasing;
                RenderTexture.active = previousActive;
                if (renderTarget.IsCreated()) renderTarget.Release();
                UnityEngine.Object.DestroyImmediate(renderTarget);
                if (readback != null) UnityEngine.Object.DestroyImmediate(readback);
            }
        }

        private static Color32[] CaptureComparisonFrame(Camera camera, RenderTexture target, Texture2D readback)
        {
            camera.Render();
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
            readback.Apply(false, false);
            return readback.GetPixels32();
        }

        private static RectInt ProjectBoundsToPixels(Camera camera, Bounds bounds,
            int width, int height, int padding)
        {
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            float minX = 1f;
            float minY = 1f;
            float maxX = 0f;
            float maxY = 0f;
            bool foundVisibleCorner = false;

            for (int x = 0; x <= 1; x++)
            for (int y = 0; y <= 1; y++)
            for (int z = 0; z <= 1; z++)
            {
                Vector3 corner = new Vector3(x == 0 ? min.x : max.x,
                    y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
                Vector3 viewport = camera.WorldToViewportPoint(corner);
                if (viewport.z <= camera.nearClipPlane)
                    continue;

                foundVisibleCorner = true;
                minX = Mathf.Min(minX, viewport.x);
                minY = Mathf.Min(minY, viewport.y);
                maxX = Mathf.Max(maxX, viewport.x);
                maxY = Mathf.Max(maxY, viewport.y);
            }

            if (!foundVisibleCorner)
                throw new InvalidOperationException("The asphalt renderer is outside the HDRP comparison camera.");

            int xMin = Mathf.Clamp(Mathf.FloorToInt(minX * width) - padding, 0, width - 1);
            int yMin = Mathf.Clamp(Mathf.FloorToInt(minY * height) - padding, 0, height - 1);
            int xMax = Mathf.Clamp(Mathf.CeilToInt(maxX * width) + padding, xMin + 1, width);
            int yMax = Mathf.Clamp(Mathf.CeilToInt(maxY * height) + padding, yMin + 1, height);
            return new RectInt(xMin, yMin, xMax - xMin, yMax - yMin);
        }

        private static void CountPixelDifferences(Color32[] first, Color32[] second,
            int width, int height, RectInt localizedBounds, byte channelThreshold,
            out int localizedPixels, out int outsidePixels, out int localizedAnyPixels,
            out int localizedAboveTwoPixels, out int outsideAnyPixels,
            out int outsideAboveTwoPixels, out byte maximumChannelDifference)
        {
            localizedPixels = 0;
            outsidePixels = 0;
            localizedAnyPixels = 0;
            localizedAboveTwoPixels = 0;
            outsideAnyPixels = 0;
            outsideAboveTwoPixels = 0;
            maximumChannelDifference = 0;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;
                byte delta = MaxChannelDifference(first[index], second[index]);
                maximumChannelDifference = Math.Max(maximumChannelDifference, delta);
                if (delta == 0)
                    continue;

                if (localizedBounds.Contains(new Vector2Int(x, y)))
                {
                    localizedAnyPixels++;
                    if (delta > 2)
                        localizedAboveTwoPixels++;
                    if (delta >= channelThreshold)
                        localizedPixels++;
                }
                else
                {
                    outsideAnyPixels++;
                    if (delta > 2)
                        outsideAboveTwoPixels++;
                    if (delta >= channelThreshold)
                        outsidePixels++;
                }
            }
        }

        private static void CaptureForcedPuddleDiagnostics(Camera camera, MeshRenderer asphalt,
            RenderTexture renderTarget, Texture2D readback, string reportsDirectory,
            RectInt roadPixels, byte channelThreshold)
        {
            Directory.CreateDirectory(reportsDirectory);
            var whitePuddleMask = new Texture2D(4, 4, TextureFormat.RGBA32, false, true)
            {
                name = "Temporary HDRP puddle diagnostic mask"
            };
            var originalBlock = new MaterialPropertyBlock();
            var diagnosticBlock = new MaterialPropertyBlock();
            asphalt.GetPropertyBlock(originalBlock);

            try
            {
                var whitePixels = new Color[16];
                for (int i = 0; i < whitePixels.Length; i++)
                    whitePixels[i] = Color.white;
                whitePuddleMask.SetPixels(whitePixels);
                whitePuddleMask.Apply(false, true);

                asphalt.GetPropertyBlock(diagnosticBlock);
                diagnosticBlock.SetTexture("_TramaPuddleMask", whitePuddleMask);
                diagnosticBlock.SetFloat("_TramaPuddleDarkening", 1f);
                diagnosticBlock.SetFloat("_TramaPuddleSmoothness", 1f);
                diagnosticBlock.SetFloat("_TramaPuddleCoverage", 0f);
                asphalt.SetPropertyBlock(diagnosticBlock);
                Color32[] noPuddles = CaptureComparisonFrame(camera, renderTarget, readback);
                File.WriteAllBytes(Path.Combine(reportsDirectory, "hdrp-puddle-debug-coverage-0.png"),
                    readback.EncodeToPNG());

                diagnosticBlock.SetFloat("_TramaPuddleCoverage", 1f);
                asphalt.SetPropertyBlock(diagnosticBlock);
                Color32[] fullPuddles = CaptureComparisonFrame(camera, renderTarget, readback);
                File.WriteAllBytes(Path.Combine(reportsDirectory, "hdrp-puddle-debug-coverage-1.png"),
                    readback.EncodeToPNG());

                CountPixelDifferences(noPuddles, fullPuddles, renderTarget.width, renderTarget.height,
                    roadPixels, channelThreshold, out int changedPixels, out int outsidePixels,
                    out int changedAnyPixels, out int changedAboveTwoPixels,
                    out int outsideAnyPixels, out int outsideAboveTwoPixels,
                    out byte maxDelta);
                Debug.Log("TRAMA HDRP forced puddle diagnostic: coverage 0 vs 1, white mask, darkening 1; " +
                          "pixels inside >0/>2/>threshold=" + changedAnyPixels + "/" + changedAboveTwoPixels +
                          "/" + changedPixels + "; outside=" + outsideAnyPixels + "/" +
                          outsideAboveTwoPixels + "/" + outsidePixels + "; maxDelta=" + maxDelta + "/255.");
            }
            finally
            {
                asphalt.SetPropertyBlock(originalBlock);
                UnityEngine.Object.DestroyImmediate(whitePuddleMask);
            }
        }

        private static byte MaxChannelDifference(Color32 first, Color32 second)
        {
            int delta = Mathf.Max(Mathf.Abs((int)first.r - second.r),
                Mathf.Max(Mathf.Abs((int)first.g - second.g), Mathf.Abs((int)first.b - second.b)));
            return (byte)delta;
        }

        private static void EnsureHdrpPipeline()
        {
            HDRenderPipelineAsset pipeline = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(PipelineAssetPath);
            if (pipeline == null)
            {
                pipeline = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
                pipeline.name = "Trama Roads HDRP";
                AssetDatabase.CreateAsset(pipeline, PipelineAssetPath);
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = null;
            EditorUtility.SetDirty(pipeline);
        }

        /// <summary>Temporary night capture settings; never mutates the saved volume asset.</summary>
        public static void ValidateLightingAfterReload()
        {
            Volume volume = UnityEngine.Object.FindAnyObjectByType<Volume>();
            if (volume == null || volume.sharedProfile == null || volume.sharedProfile.components.Count < 3 ||
                volume.sharedProfile.components.Any(component => component == null) ||
                !volume.sharedProfile.TryGet(out Exposure exposure) || Mathf.Abs(exposure.fixedExposure.value - 14f) > 0.001f)
                throw new InvalidOperationException("HDRP sky/exposure components did not survive scene reload.");
            Light sun = GameObject.Find("Sun").GetComponent<Light>();
            if (sun.lightUnit != LightUnit.Lux || Mathf.Abs(sun.intensity - 80000f) > 1f)
                throw new InvalidOperationException("HDRP sun must use 80000 lux.");
        }

        /// <summary>Keeps the network demo's volume independent of the legacy demo asset.</summary>
        public static void UseNetworkLightingProfile()
        {
            const string path = "Assets/TramaRoadsNetwork/Kits/HDRPNetworkVolume.asset";
            Volume volume = UnityEngine.Object.FindAnyObjectByType<Volume>();
            VolumeProfile source = volume.sharedProfile;
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source), path))
                    throw new InvalidOperationException("Could not create the independent network volume.");
                profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            }
            profile.components.RemoveAll(component => component == null);
            foreach (VolumeComponent sourceComponent in source.components)
            {
                VolumeComponent target = profile.components.FirstOrDefault(component =>
                    component.GetType() == sourceComponent.GetType());
                if (target == null)
                {
                    target = UnityEngine.Object.Instantiate(sourceComponent);
                    profile.components.Add(target);
                    AssetDatabase.AddObjectToAsset(target, profile);
                }
                else EditorUtility.CopySerialized(sourceComponent, target);
                EditorUtility.SetDirty(target);
            }
            volume.sharedProfile = profile;
            EditorUtility.SetDirty(profile);
        }

        /// <summary>Temporary night capture settings; never mutates the saved volume asset.</summary>
        public static void ConfigureNetworkNight()
        {
            Light sun = GameObject.Find("Sun").GetComponent<Light>();
            sun.lightUnit = LightUnit.Lux; sun.intensity = 0.2f;
            sun.color = new Color(0.45f, 0.56f, 0.9f);
            Volume volume = UnityEngine.Object.FindAnyObjectByType<Volume>();
            VolumeProfile profile = volume.profile;
            if (profile.TryGet(out Exposure exposure)) exposure.fixedExposure.Override(4.5f);
            if (profile.TryGet(out GradientSky sky))
            {
                sky.top.Override(new Color(0.001f, 0.002f, 0.005f));
                sky.middle.Override(new Color(0.002f, 0.003f, 0.006f));
                sky.bottom.Override(new Color(0.001f, 0.001f, 0.002f));
                sky.multiplier.Override(20f);
            }
        }

        private static void CreateGlobalVolume()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "Trama Roads HDRP Volume";
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }
            profile.components.RemoveAll(component => component == null);

            if (!profile.TryGet(out VisualEnvironment environment))
                environment = profile.Add<VisualEnvironment>(true);
            environment.skyType.Override((int)SkyType.Gradient);
            environment.skyAmbientMode.Override(SkyAmbientMode.Dynamic);

            if (!profile.TryGet(out GradientSky sky))
                sky = profile.Add<GradientSky>(true);
            sky.top.Override(new Color(0.22f, 0.42f, 0.72f, 1f));
            sky.middle.Override(new Color(0.62f, 0.72f, 0.82f, 1f));
            sky.bottom.Override(new Color(0.22f, 0.20f, 0.18f, 1f));
            sky.gradientDiffusion.Override(1.25f);
            sky.skyIntensityMode.Override(SkyIntensityMode.Multiplier);
            // The gradient must match the physical sun/exposure scale to light ambient areas.
            sky.multiplier.Override(10000f);

            if (!profile.TryGet(out Exposure exposure))
                exposure = profile.Add<Exposure>(true);
            exposure.mode.Override(ExposureMode.Fixed);
            // HDRP's fixed exposure is expressed as EV100. The directional light uses a
            // physically plausible clear-day illuminance, so an EV100 of 14 keeps the road
            // inside display range instead of clipping most of the scene to white.
            exposure.fixedExposure.Override(14f);

            GameObject volumeObject = new GameObject("Global HDRP Volume");
            Volume volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 0f;
            volume.sharedProfile = profile;
            // VolumeProfile.Add creates transient components. Persist them as subassets so
            // reopening the scene preserves exposure and sky instead of null references.
            foreach (VolumeComponent component in profile.components)
            {
                if (!AssetDatabase.Contains(component)) AssetDatabase.AddObjectToAsset(component, profile);
                EditorUtility.SetDirty(component);
            }
            EditorUtility.SetDirty(profile);
        }

        private static Material GetLitMaterial(string name, Color color,
            Texture2D baseMap = null, Texture2D normalMap = null, Texture2D maskMap = null,
            float smoothness = 0.25f, Shader shaderOverride = null)
        {
            string path = Root + "/Materials/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = shaderOverride != null ? shaderOverride : Shader.Find("HDRP/Lit");
            if (shader == null)
                throw new InvalidOperationException("HDRP/Lit shader is unavailable.");
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }

            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_SmoothnessRemapMin", smoothness);
            material.SetFloat("_SmoothnessRemapMax", smoothness);
            if (baseMap != null) material.SetTexture("_BaseColorMap", baseMap);
            if (normalMap != null)
            {
                material.SetTexture("_NormalMap", normalMap);
                material.SetFloat("_NormalScale", 1f);
                material.SetFloat("_NormalMapSpace", 0f);
                material.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
                material.EnableKeyword("_NORMALMAP");
            }
            else
            {
                material.DisableKeyword("_NORMALMAP_TANGENT_SPACE");
                material.DisableKeyword("_NORMALMAP");
            }
            if (maskMap != null)
            {
                material.SetTexture("_MaskMap", maskMap);
                material.EnableKeyword("_MASKMAP");
            }
            else
            {
                material.DisableKeyword("_MASKMAP");
            }
            if (shader.name == RoadSurfaceShaderName)
            {
                material.SetFloat("_CoatMask", 0f);
                material.EnableKeyword("_MATERIAL_FEATURE_CLEAR_COAT");
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material GetRoadSurfaceMaterial(string name, Color color,
            Texture2D baseMap, Texture2D normalMap, Texture2D maskMap, float smoothness)
        {
            const string shaderAssetPath = Root + "/Shaders/TramaRoadSurfaceHDRP.shader";
            AssetDatabase.ImportAsset(shaderAssetPath,
                ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderAssetPath);
            if (shader == null)
                shader = Shader.Find(RoadSurfaceShaderName);
            if (shader == null)
            {
                Debug.LogError("Trama Roads HDRP puddle shader is unavailable; using HDRP/Lit fallback. " +
                    "Visual demo validation will fail until the own shader compiles.");
                shader = Shader.Find("HDRP/Lit");
            }

            if (shader == null)
                throw new InvalidOperationException("Neither the Trama Roads HDRP shader nor HDRP/Lit is available.");

            return GetLitMaterial(name, color, baseMap, normalMap, maskMap, smoothness, shader);
        }

        private static string DescribeRoadSurfaceMaterial(Material material)
        {
            if (material == null || material.shader == null)
                return "Material or shader is null.";

            Shader shader = material.shader;
            string[] requiredProperties =
            {
                "_BaseColorMap", "_NormalMap", "_MaskMap", "_BaseColor", "_NormalScale",
                "_Smoothness", "_SmoothnessRemapMin", "_SmoothnessRemapMax"
            };
            string properties = string.Join(", ", requiredProperties
                .Select(property => property + "=" + material.HasProperty(property)));
            string pipelineTag = material.GetTag("RenderPipeline", false, string.Empty);
            ShaderTagId renderPipelineTagId = (ShaderTagId)"RenderPipeline";
            string declaredPipelineTags = string.Join(", ", Enumerable.Range(0, shader.subshaderCount)
                .Select(index => index + ":" + shader.FindSubshaderTagValue(index, renderPipelineTagId).name));
            var compilerMessages = ShaderUtil.GetShaderMessages(shader);
            string messages = compilerMessages.Length == 0
                ? "none"
                : string.Join(" | ", compilerMessages.Select(message =>
                    message.severity + " " + message.platform + " " + message.file + ":" +
                    message.line + " " + message.message));

            return "Shader=" + shader.name + "; isSupported=" + shader.isSupported +
                   "; RenderPipelineTag=" + pipelineTag + "; declaredSubShaderPipelineTags=[" +
                   declaredPipelineTags + "]; properties=[" + properties +
                   "]; compilerMessages=[" + messages + "]";
        }

        private static bool HasLocalizedPuddleContract(Material material)
        {
            return material != null && material.shader != null &&
                   material.HasProperty("_TramaPuddleMask") &&
                   material.HasProperty("_TramaPuddleCoverage") &&
                   material.HasProperty("_TramaPuddleSmoothness") &&
                   material.HasProperty("_TramaPuddleDarkening") &&
                   material.HasProperty("_TramaPuddleEdgeSoftness") &&
                   material.HasProperty("_TramaPuddleReflectionTint") &&
                   material.HasProperty("_TramaPuddleReflectionStrength") &&
                   material.IsKeywordEnabled("_MATERIAL_FEATURE_CLEAR_COAT");
        }

        private static RoadSurfaceProfile GetSurfaceProfile(Texture2D baseMap, Texture2D normalMap,
            Texture2D maskMap, Texture2D puddleMask)
        {
            RoadSurfaceProfile profile = AssetDatabase.LoadAssetAtPath<RoadSurfaceProfile>(SurfaceProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<RoadSurfaceProfile>();
                profile.name = "Asphalt HDRP Surface Profile";
                AssetDatabase.CreateAsset(profile, SurfaceProfilePath);
            }

            SerializedObject serialized = new SerializedObject(profile);
            SetObject(serialized, "baseColorMap", baseMap);
            SetObject(serialized, "normalMap", normalMap);
            SetObject(serialized, "maskMap", maskMap);
            SetObject(serialized, "puddleMask", puddleMask);
            serialized.FindProperty("tileSizeMeters").vector2Value = new Vector2(2f, 2f);
            serialized.FindProperty("dryColor").colorValue = new Color(0.72f, 0.72f, 0.72f, 1f);
            serialized.FindProperty("wetColor").colorValue = new Color(0.52f, 0.55f, 0.62f, 1f);
            serialized.FindProperty("dirtColor").colorValue = new Color(0.40f, 0.30f, 0.19f, 1f);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static void SetObject(SerializedObject target, string name, UnityEngine.Object value)
        {
            SerializedProperty property = target.FindProperty(name);
            if (property == null)
                throw new InvalidOperationException("RoadSurfaceProfile is missing field: " + name);
            property.objectReferenceValue = value;
        }

        private static Texture2D LoadTexture(string fileName)
        {
            string path = GeneratedTextures + "/" + fileName;
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
                throw new FileNotFoundException("Missing HDRP demo texture asset.", path);
            return texture;
        }

        private static Texture2D LoadCoreTexture(string fileName)
        {
            string path = "Packages/com.tramaroads.core/Runtime/Art/Textures/" + fileName;
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
                throw new FileNotFoundException("Missing shared Trama Roads texture asset.", path);
            return texture;
        }

        private static RoadSection CreateSection(Transform parent, string name, Material asphalt,
            Material sidewalk, Material curb, Material white, Material yellow, Material red,
            Material black, RoadSurfaceProfile profile)
        {
            GameObject gameObject = new GameObject(name);
            gameObject.transform.SetParent(parent, false);
            RoadSection section = gameObject.AddComponent<RoadSection>();
            gameObject.AddComponent<RoadColliderSettings>();
            section.asphaltMaterial = asphalt;
            section.sidewalkMaterial = sidewalk;
            section.curbMaterial = curb;
            section.whiteMarkingMaterial = white;
            section.yellowMarkingMaterial = yellow;
            section.signBorderMaterial = red;
            section.signTextMaterial = black;
            section.surfaceProfile = profile;
            return section;
        }

        private static void SnapOrThrow(RoadSection section, RoadSection previous)
        {
            if (!section.TryConnectStartTo(previous, out string reason))
                throw new InvalidOperationException("Could not connect HDRP demo section: " + reason);
        }

        private static void EnsureFolder(string parent, string name)
        {
            string path = parent + "/" + name;
            if (!AssetDatabase.IsValidFolder(path))
                AssetDatabase.CreateFolder(parent, name);
        }

        private static string GetRepositoryPath(params string[] parts)
        {
            DirectoryInfo project = Directory.GetParent(Application.dataPath);
            if (project == null || project.Parent == null || project.Parent.Parent == null)
                throw new InvalidOperationException("Cannot locate repository root.");
            string path = project.Parent.Parent.FullName;
            foreach (string part in parts)
                path = Path.Combine(path, part);
            return path;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
