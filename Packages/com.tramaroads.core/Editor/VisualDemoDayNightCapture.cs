using System;
using System.IO;
using TramaRoads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TramaRoads.Editor
{
    /// <summary>Captures repeatable day and night views of the saved visual demo.</summary>
    public static class VisualDemoDayNightCapture
    {
        private const string DemoScenePath = "Assets/TramaRoads/Scenes/VisualDemo.unity";
        private const int CaptureWidth = 1280;
        private const int CaptureHeight = 720;

        [MenuItem("Tools/Trama Roads/Capture Day and Night")]
        public static void CaptureDayAndNight()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            SceneSetup[] previousSceneSetup = EditorSceneManager.GetSceneManagerSetup();
            bool previousAsyncCompilation = ShaderUtil.allowAsyncCompilation;
            RenderTexture previousActive = RenderTexture.active;
            Camera camera = null;
            Light sun = null;
            Light puddleInspectionLight = null;
            Cubemap puddleReflection = null;
            CameraState cameraState = null;
            LightState sunState = null;
            RenderSettingsState renderSettingsState = null;
            Scene demoScene = default;
            bool demoSceneWasDirty = false;
            bool stateCaptured = false;
            RenderTexture output = null;

            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Single);
                demoScene = SceneManager.GetActiveScene();
                demoSceneWasDirty = demoScene.isDirty;

                camera = Camera.main;
                if (camera == null)
                    throw new InvalidOperationException("Visual demo has no Main Camera.");

                sun = FindDemoSun();
                if (sun == null)
                    throw new InvalidOperationException("Visual demo has no directional Sun light.");

                cameraState = new CameraState(camera);
                sunState = new LightState(sun);
                renderSettingsState = new RenderSettingsState();
                stateCaptured = true;

                foreach (RoadSection section in UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
                    section.RefreshSurfacePreview();

                output = new RenderTexture(CaptureWidth, CaptureHeight, 24,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    antiAliasing = 1,
                    useMipMap = false,
                    autoGenerateMips = false
                };
                if (!output.Create())
                    throw new InvalidOperationException("Could not create the day/night capture render texture.");

                string outputFolder = GetOutputFolder();
                Directory.CreateDirectory(outputFolder);

                ConfigureCamera(camera, output);
                ConfigureDay(camera, sun);
                Capture(camera, output, Path.Combine(outputFolder, "visual-demo-urp-day.png"));

                ConfigureNight(camera, sun);
                Capture(camera, output, Path.Combine(outputFolder, "visual-demo-urp-night.png"));

                ConfigurePuddleCloseup(camera, sun);
                puddleReflection = CreatePuddleReflection();
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = puddleReflection;
                RenderSettings.reflectionIntensity = 1f;
                DynamicGI.UpdateEnvironment();
                puddleInspectionLight = CreatePuddleInspectionLight();
                Capture(camera, output, Path.Combine(outputFolder, "visual-demo-urp-puddles.png"));

                Debug.Log("Trama Roads day/night captures saved to " + outputFolder);
            }
            finally
            {
                try
                {
                    if (stateCaptured)
                    {
                        cameraState.Restore(camera);
                        sunState.Restore(sun);
                        renderSettingsState.Restore();
                        if (demoSceneWasDirty && demoScene.IsValid() && demoScene.isLoaded)
                            EditorSceneManager.MarkSceneDirty(demoScene);
                    }
                }
                finally
                {
                    RenderTexture.active = previousActive;
                    ShaderUtil.allowAsyncCompilation = previousAsyncCompilation;
                    if (puddleInspectionLight != null)
                        UnityEngine.Object.DestroyImmediate(puddleInspectionLight.gameObject);
                    if (puddleReflection != null)
                        UnityEngine.Object.DestroyImmediate(puddleReflection);
                    if (output != null)
                    {
                        output.Release();
                        UnityEngine.Object.DestroyImmediate(output);
                    }

                    if (Array.Exists(previousSceneSetup, setup => setup.isLoaded))
                        EditorSceneManager.RestoreSceneManagerSetup(previousSceneSetup);
                }
            }
        }

        private static Light FindDemoSun()
        {
            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
            foreach (Light light in lights)
            {
                if (light.type == LightType.Directional && light.name == "Sun")
                    return light;
            }

            foreach (Light light in lights)
            {
                if (light.type == LightType.Directional)
                    return light;
            }
            return null;
        }

        private static void ConfigureCamera(Camera camera, RenderTexture output)
        {
            camera.transform.SetPositionAndRotation(new Vector3(24f, 21f, -10f), Quaternion.identity);
            camera.transform.LookAt(new Vector3(5f, 0f, 27f));
            camera.usePhysicalProperties = false;
            camera.orthographic = false;
            camera.fieldOfView = 50f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 300f;
            camera.aspect = CaptureWidth / (float)CaptureHeight;
            camera.rect = new Rect(0f, 0f, 1f, 1f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.allowDynamicResolution = false;
            camera.targetTexture = output;
        }

        private static void ConfigureDay(Camera camera, Light sun)
        {
            camera.backgroundColor = new Color(0.43f, 0.65f, 0.88f, 1f);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.56f, 0.59f, 0.64f, 1f);
            RenderSettings.ambientSkyColor = new Color(0.56f, 0.59f, 0.64f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.44f, 0.47f, 0.52f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.27f, 0.25f, 0.22f, 1f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0f;

            sun.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(42f, -35f, 0f));
            sun.enabled = true;
            sun.useColorTemperature = false;
            sun.color = new Color(1f, 0.95f, 0.84f, 1f);
            sun.intensity = 1.4f;
            sun.shadows = LightShadows.None;
        }

        private static void ConfigureNight(Camera camera, Light sun)
        {
            camera.backgroundColor = new Color(0.012f, 0.019f, 0.045f, 1f);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Flat;
            // A controlled moonlit setup keeps markings and surface-state differences readable
            // without depending on a skybox, post exposure, or temporary scene lights.
            RenderSettings.ambientLight = new Color(0.085f, 0.105f, 0.17f, 1f);
            RenderSettings.ambientSkyColor = new Color(0.085f, 0.105f, 0.17f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.055f, 0.072f, 0.13f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.028f, 0.034f, 0.065f, 1f);
            RenderSettings.ambientIntensity = 1.15f;
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0f;

            sun.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(42f, -35f, 0f));
            sun.enabled = true;
            sun.useColorTemperature = false;
            sun.color = new Color(0.36f, 0.48f, 0.78f, 1f);
            sun.intensity = 0.22f;
            sun.shadows = LightShadows.None;
        }

        private static void ConfigurePuddleCloseup(Camera camera, Light sun)
        {
            camera.transform.SetPositionAndRotation(new Vector3(10f, 3.6f, 25f), Quaternion.identity);
            camera.transform.LookAt(new Vector3(3.2f, 0f, 33f));
            camera.fieldOfView = 42f;
            camera.backgroundColor = new Color(0.33f, 0.47f, 0.62f, 1f);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.22f, 0.24f, 0.28f, 1f);
            RenderSettings.ambientIntensity = 0.8f;
            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0f;

            // Align the guaranteed main directional light with the camera reflection vector.
            // This remains deterministic even when the active URP renderer disables extra lights.
            Vector3 grazingLightRays = new Vector3(6.8f, -3.6f, -8f).normalized;
            sun.transform.SetPositionAndRotation(Vector3.zero,
                Quaternion.LookRotation(grazingLightRays, Vector3.up));
            sun.enabled = true;
            sun.useColorTemperature = false;
            sun.color = new Color(1f, 0.91f, 0.78f, 1f);
            sun.intensity = 2.8f;
            sun.shadows = LightShadows.None;
        }

        private static Light CreatePuddleInspectionLight()
        {
            GameObject lightObject = new GameObject("Temporary puddle inspection light");
            // Position the source near the mirror direction of the close-up camera so the
            // smooth masked areas produce a readable highlight without tinting the whole road.
            lightObject.transform.position = new Vector3(-4.5f, 5.5f, 42f);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.82f, 0.62f, 1f);
            light.intensity = 220f;
            light.range = 26f;
            light.shadows = LightShadows.None;
            return light;
        }

        private static Cubemap CreatePuddleReflection()
        {
            const int size = 32;
            Cubemap cubemap = new Cubemap(size, TextureFormat.RGBA32, true)
            {
                name = "Temporary overcast puddle reflection",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear
            };

            foreach (CubemapFace face in new[]
                     {
                         CubemapFace.PositiveX, CubemapFace.NegativeX,
                         CubemapFace.PositiveY, CubemapFace.NegativeY,
                         CubemapFace.PositiveZ, CubemapFace.NegativeZ
                     })
            {
                Color[] pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                {
                    float vertical = y / (size - 1f);
                    Color horizon = new Color(0.32f, 0.39f, 0.48f, 1f);
                    Color zenith = new Color(0.78f, 0.86f, 0.96f, 1f);
                    Color ground = new Color(0.09f, 0.08f, 0.07f, 1f);
                    Color row = face == CubemapFace.PositiveY
                        ? zenith
                        : face == CubemapFace.NegativeY
                            ? ground
                            : Color.Lerp(horizon, zenith, Mathf.SmoothStep(0f, 1f, vertical));
                    for (int x = 0; x < size; x++)
                        pixels[y * size + x] = row;
                }
                cubemap.SetPixels(pixels, face, 0);
            }

            cubemap.Apply(true, false);
            return cubemap;
        }

        private static void Capture(Camera camera, RenderTexture output, string outputPath)
        {
            // The saved demo has no post-processing Volume. LDR camera output, fixed flat ambient
            // light, and a fixed background keep exposure and color response stable in URP.
            camera.Render();
            camera.Render();
            camera.Render();

            RenderTexture.active = output;
            Texture2D image = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGB24, false);
            try
            {
                image.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0, false);
                image.Apply(false, false);
                File.WriteAllBytes(outputPath, image.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        private static string GetOutputFolder()
        {
            DirectoryInfo project = Directory.GetParent(Application.dataPath);
            if (project == null || project.Parent == null || project.Parent.Parent == null)
                throw new InvalidOperationException("Cannot locate repository root for visual captures.");
            return Path.Combine(project.Parent.Parent.FullName, "Reports", "VisualQA");
        }

        private sealed class CameraState
        {
            private readonly Vector3 position;
            private readonly Quaternion rotation;
            private readonly RenderTexture targetTexture;
            private readonly CameraClearFlags clearFlags;
            private readonly Color backgroundColor;
            private readonly Rect rect;
            private readonly float aspect;
            private readonly float fieldOfView;
            private readonly float nearClipPlane;
            private readonly float farClipPlane;
            private readonly float orthographicSize;
            private readonly bool orthographic;
            private readonly bool usePhysicalProperties;
            private readonly bool allowHdr;
            private readonly bool allowMsaa;
            private readonly bool allowDynamicResolution;
            private readonly float focalLength;
            private readonly Vector2 sensorSize;
            private readonly Vector2 lensShift;

            public CameraState(Camera camera)
            {
                position = camera.transform.position;
                rotation = camera.transform.rotation;
                targetTexture = camera.targetTexture;
                clearFlags = camera.clearFlags;
                backgroundColor = camera.backgroundColor;
                rect = camera.rect;
                aspect = camera.aspect;
                fieldOfView = camera.fieldOfView;
                nearClipPlane = camera.nearClipPlane;
                farClipPlane = camera.farClipPlane;
                orthographicSize = camera.orthographicSize;
                orthographic = camera.orthographic;
                usePhysicalProperties = camera.usePhysicalProperties;
                allowHdr = camera.allowHDR;
                allowMsaa = camera.allowMSAA;
                allowDynamicResolution = camera.allowDynamicResolution;
                focalLength = camera.focalLength;
                sensorSize = camera.sensorSize;
                lensShift = camera.lensShift;
            }

            public void Restore(Camera camera)
            {
                camera.transform.SetPositionAndRotation(position, rotation);
                camera.targetTexture = targetTexture;
                camera.clearFlags = clearFlags;
                camera.backgroundColor = backgroundColor;
                camera.rect = rect;
                camera.aspect = aspect;
                camera.nearClipPlane = nearClipPlane;
                camera.farClipPlane = farClipPlane;
                camera.orthographic = orthographic;
                camera.usePhysicalProperties = usePhysicalProperties;
                camera.allowHDR = allowHdr;
                camera.allowMSAA = allowMsaa;
                camera.allowDynamicResolution = allowDynamicResolution;
                camera.orthographicSize = orthographicSize;
                if (usePhysicalProperties)
                {
                    camera.sensorSize = sensorSize;
                    camera.focalLength = focalLength;
                    camera.lensShift = lensShift;
                }
                else
                {
                    camera.fieldOfView = fieldOfView;
                }
            }
        }

        private sealed class LightState
        {
            private readonly Vector3 position;
            private readonly Quaternion rotation;
            private readonly bool enabled;
            private readonly Color color;
            private readonly float intensity;
            private readonly LightShadows shadows;
            private readonly float shadowStrength;
            private readonly bool useColorTemperature;
            private readonly float colorTemperature;

            public LightState(Light light)
            {
                position = light.transform.position;
                rotation = light.transform.rotation;
                enabled = light.enabled;
                color = light.color;
                intensity = light.intensity;
                shadows = light.shadows;
                shadowStrength = light.shadowStrength;
                useColorTemperature = light.useColorTemperature;
                colorTemperature = light.colorTemperature;
            }

            public void Restore(Light light)
            {
                light.transform.SetPositionAndRotation(position, rotation);
                light.enabled = enabled;
                light.color = color;
                light.intensity = intensity;
                light.shadows = shadows;
                light.shadowStrength = shadowStrength;
                light.useColorTemperature = useColorTemperature;
                light.colorTemperature = colorTemperature;
            }
        }

        private sealed class RenderSettingsState
        {
            private readonly AmbientMode ambientMode = RenderSettings.ambientMode;
            private readonly Color ambientLight = RenderSettings.ambientLight;
            private readonly Color ambientSkyColor = RenderSettings.ambientSkyColor;
            private readonly Color ambientEquatorColor = RenderSettings.ambientEquatorColor;
            private readonly Color ambientGroundColor = RenderSettings.ambientGroundColor;
            private readonly float ambientIntensity = RenderSettings.ambientIntensity;
            private readonly bool fog = RenderSettings.fog;
            private readonly Color fogColor = RenderSettings.fogColor;
            private readonly FogMode fogMode = RenderSettings.fogMode;
            private readonly float fogDensity = RenderSettings.fogDensity;
            private readonly float fogStartDistance = RenderSettings.fogStartDistance;
            private readonly float fogEndDistance = RenderSettings.fogEndDistance;
            private readonly Material skybox = RenderSettings.skybox;
            private readonly Light sun = RenderSettings.sun;
            private readonly float reflectionIntensity = RenderSettings.reflectionIntensity;
            private readonly DefaultReflectionMode defaultReflectionMode = RenderSettings.defaultReflectionMode;
            private readonly Texture customReflection;

            public RenderSettingsState()
            {
                // Unity throws when this getter is read while the scene is using a skybox
                // reference that is not a Cubemap. Only preserve it in explicit Custom mode.
                if (defaultReflectionMode == DefaultReflectionMode.Custom)
                    customReflection = RenderSettings.customReflectionTexture;
            }

            public void Restore()
            {
                RenderSettings.ambientMode = ambientMode;
                RenderSettings.ambientLight = ambientLight;
                RenderSettings.ambientSkyColor = ambientSkyColor;
                RenderSettings.ambientEquatorColor = ambientEquatorColor;
                RenderSettings.ambientGroundColor = ambientGroundColor;
                RenderSettings.ambientIntensity = ambientIntensity;
                RenderSettings.fog = fog;
                RenderSettings.fogColor = fogColor;
                RenderSettings.fogMode = fogMode;
                RenderSettings.fogDensity = fogDensity;
                RenderSettings.fogStartDistance = fogStartDistance;
                RenderSettings.fogEndDistance = fogEndDistance;
                RenderSettings.skybox = skybox;
                RenderSettings.sun = sun;
                RenderSettings.reflectionIntensity = reflectionIntensity;
                RenderSettings.defaultReflectionMode = defaultReflectionMode;
                if (defaultReflectionMode == DefaultReflectionMode.Custom)
                    RenderSettings.customReflectionTexture = customReflection;
            }
        }
    }
}
