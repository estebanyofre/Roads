using System.IO;
using TramaRoads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TramaRoads.Editor
{
    public static class VisualDemoBuilder
    {
        private const string DemoRoot = "Assets/TramaRoads";
        private const string AsphaltBaseColorPath = "Packages/com.tramaroads.core/Runtime/Art/Textures/asphalt-basecolor-v2.png";
        private const string AsphaltNormalPath = DemoRoot + "/Textures/Generated/asphalt-normal-v1.png";
        private const string AsphaltMaskPath = DemoRoot + "/Textures/Generated/asphalt-mask-v1.png";
        private const string AsphaltPuddleMaskPath = DemoRoot + "/Textures/Generated/asphalt-puddle-mask-v1.png";
        private const string SidewalkBaseColorPath = DemoRoot + "/Textures/Generated/sidewalk-basecolor-v1.png";
        private const string SidewalkNormalPath = DemoRoot + "/Textures/Generated/sidewalk-normal-v1.png";
        private const string SidewalkMaskPath = DemoRoot + "/Textures/Generated/sidewalk-mask-v1.png";
        private const string AsphaltSurfaceProfilePath = DemoRoot + "/Surfaces/AsphaltSurfaceProfile.asset";

        // CLI entry point: regenerate only the sample, verify its data, then capture it.
        public static void RefreshAndVerify()
        {
            CreateVisualDemo();
            PrototypeValidation.Run();
            CaptureVisualDemo();
        }

        [MenuItem("Tools/Trama Roads/Create Visual Demo")]
        public static void CreateVisualDemo()
        {
            RoadPackagePaths.RequireWorkspaceDemo();
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            EnsureFolder("Assets", "TramaRoads");
            EnsureFolder(DemoRoot, "Materials");
            EnsureFolder(DemoRoot, "Surfaces");
            EnsureFolder(DemoRoot, "Scenes");
            PrepareTexture(AsphaltBaseColorPath);
            PrepareTexture(AsphaltNormalPath);
            PrepareTexture(AsphaltMaskPath);
            PrepareTexture(AsphaltPuddleMaskPath);
            PrepareTexture(SidewalkBaseColorPath);
            PrepareTexture(SidewalkNormalPath);
            PrepareTexture(SidewalkMaskPath);

            Material asphalt = GetMaterial("Asphalt", new Color(0.16f, 0.17f, 0.18f));
            Material sidewalk = GetMaterial("Sidewalk", new Color(0.54f, 0.52f, 0.48f));
            Material curb = GetMaterial("Curb", new Color(0.38f, 0.37f, 0.34f));
            Material white = GetMaterial("PaintWhite", new Color(0.94f, 0.93f, 0.86f));
            Material yellow = GetMaterial("PaintYellow", new Color(0.96f, 0.68f, 0.10f));
            Material red = GetMaterial("SignRed", new Color(0.75f, 0.07f, 0.05f));
            Material black = GetMaterial("SignText", new Color(0.03f, 0.03f, 0.03f));
            Material ground = GetMaterial("ContextGround", new Color(0.22f, 0.20f, 0.17f));
            ConfigureAsphaltMaterial(asphalt);
            ConfigureSidewalkMaterial(sidewalk);
            RoadSurfaceProfile asphaltSurfaceProfile = GetAsphaltSurfaceProfile();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject network = new GameObject("Trama Roads Demo");

            RoadSection first = CreateSection(network.transform, "01 - Calle con sendas y límite",
                asphalt, sidewalk, curb, white, yellow, red, black, asphaltSurfaceProfile);
            first.length = 24f;
            first.crosswalks.Add(new CrosswalkFeature { distance = 7f });
            first.crosswalks.Add(new CrosswalkFeature { distance = 18f });
            first.speedLimits.Add(new SpeedLimitFeature { kilometersPerHour = 40, distance = 13f });
            first.Rebuild();

            RoadSection second = CreateSection(network.transform, "02 - Curva circular conectada",
                asphalt, sidewalk, curb, white, yellow, red, black, asphaltSurfaceProfile);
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
                asphalt, sidewalk, curb, white, yellow, red, black, asphaltSurfaceProfile);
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
            Object.DestroyImmediate(groundObject.GetComponent<Collider>());

            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 50f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 300f;
            cameraObject.transform.position = new Vector3(24f, 21f, -10f);
            cameraObject.transform.LookAt(new Vector3(5f, 0f, 27f));

            GameObject lightObject = new GameObject("Sun");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.96f, 0.88f);
            light.intensity = 1.4f;
            lightObject.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

            RenderSettings.ambientLight = new Color(0.45f, 0.48f, 0.54f);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, DemoRoot + "/Scenes/VisualDemo.unity");
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = first.gameObject;
            EditorGUIUtility.PingObject(first.gameObject);
            Debug.Log("Trama Roads visual demo saved to " + DemoRoot + "/Scenes/VisualDemo.unity");
        }

        [MenuItem("Tools/Trama Roads/Capture Visual Demo")]
        public static void CaptureVisualDemo()
        {
            RoadPackagePaths.RequireWorkspaceDemo();
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            EditorSceneManager.OpenScene(DemoRoot + "/Scenes/VisualDemo.unity", OpenSceneMode.Single);
            foreach (RoadSection section in Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
                section.RefreshSurfacePreview();
            Camera camera = Camera.main;
            if (camera == null)
                throw new System.InvalidOperationException("Visual demo has no Main Camera.");

            const int width = 1280;
            const int height = 720;
            RenderTexture output = new RenderTexture(width, height, 24);
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
            bool previousAsyncCompilation = ShaderUtil.allowAsyncCompilation;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                camera.targetTexture = output;
                Debug.Log("Trama capture pipeline: " + UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline);
                // Warm up the pipeline and its material buffers before reading back pixels.
                camera.Render();
                camera.Render();
                camera.Render();
                RenderTexture.active = output;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();

                string folder = RoadPackagePaths.GetOutputPath("Reports", "VisualQA");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "visual-demo-urp.png");
                File.WriteAllBytes(path, image.EncodeToPNG());
                Debug.Log("Trama Roads visual capture saved to " + path);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = previousAsyncCompilation;
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(output);
            }
        }

        private static RoadSection CreateSection(Transform parent, string name,
            Material asphalt, Material sidewalk, Material curb, Material white, Material yellow, Material red, Material black,
            RoadSurfaceProfile surfaceProfile)
        {
            GameObject gameObject = new GameObject(name);
            gameObject.transform.SetParent(parent, false);
            RoadSection section = gameObject.AddComponent<RoadSection>();
            gameObject.AddComponent<RoadColliderSettings>();
            section.length = 30f;
            section.laneCount = 2;
            section.laneWidth = 3f;
            section.leftSidewalkWidth = 2f;
            section.rightSidewalkWidth = 2f;
            section.asphaltMaterial = asphalt;
            section.sidewalkMaterial = sidewalk;
            section.curbMaterial = curb;
            section.whiteMarkingMaterial = white;
            section.yellowMarkingMaterial = yellow;
            section.signBorderMaterial = red;
            section.signTextMaterial = black;
            section.surfaceProfile = surfaceProfile;
            return section;
        }

        private static RoadSurfaceProfile GetAsphaltSurfaceProfile()
        {
            RoadSurfaceProfile profile = AssetDatabase.LoadAssetAtPath<RoadSurfaceProfile>(AsphaltSurfaceProfilePath);
            bool created = profile == null;
            if (created)
            {
                profile = ScriptableObject.CreateInstance<RoadSurfaceProfile>();
                profile.name = "AsphaltSurfaceProfile";
                AssetDatabase.CreateAsset(profile, AsphaltSurfaceProfilePath);
            }

            Texture2D baseColor = AssetDatabase.LoadAssetAtPath<Texture2D>(AsphaltBaseColorPath);
            Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(AsphaltNormalPath);
            Texture2D puddleMask = AssetDatabase.LoadAssetAtPath<Texture2D>(AsphaltPuddleMaskPath);
            var serializedProfile = new SerializedObject(profile);
            bool changed = false;
            if (created)
            {
                SetProfileProperty(serializedProfile, "tileSizeMeters", property => property.vector2Value = new Vector2(3f, 3f), ref changed);
                SetProfileProperty(serializedProfile, "dryColor", property => property.colorValue = new Color(0.72f, 0.72f, 0.72f, 1f), ref changed);
                SetProfileProperty(serializedProfile, "drySmoothness", property => property.floatValue = 0.18f, ref changed);
                SetProfileProperty(serializedProfile, "normalStrength", property => property.floatValue = 1f, ref changed);
                SetProfileProperty(serializedProfile, "wetColor", property => property.colorValue = new Color(0.52f, 0.55f, 0.62f, 1f), ref changed);
                SetProfileProperty(serializedProfile, "wetSmoothness", property => property.floatValue = 0.82f, ref changed);
                SetProfileProperty(serializedProfile, "wetEffectStrength", property => property.floatValue = 1f, ref changed);
                SetProfileProperty(serializedProfile, "dirtColor", property => property.colorValue = new Color(0.40f, 0.30f, 0.19f, 1f), ref changed);
                SetProfileProperty(serializedProfile, "dirtSmoothness", property => property.floatValue = 0.08f, ref changed);
                SetProfileProperty(serializedProfile, "dirtEffectStrength", property => property.floatValue = 0.7f, ref changed);
                SetProfileProperty(serializedProfile, "puddleDarkening", property => property.floatValue = 0.12f, ref changed);
                SetProfileProperty(serializedProfile, "puddleReflectionTint", property => property.colorValue = new Color(0.22f, 0.32f, 0.48f, 1f), ref changed);
                SetProfileProperty(serializedProfile, "puddleReflectionStrength", property => property.floatValue = 0.5f, ref changed);
            }
            if (baseColor != null)
            {
                SerializedProperty baseColorProperty = serializedProfile.FindProperty("baseColorMap");
                if (baseColorProperty == null)
                    throw new System.InvalidOperationException("RoadSurfaceProfile is missing serialized field 'baseColorMap'.");
                if (baseColorProperty.objectReferenceValue != baseColor)
                {
                    baseColorProperty.objectReferenceValue = baseColor;
                    SetProfileProperty(serializedProfile, "tileSizeMeters", property => property.vector2Value = new Vector2(2f, 2f), ref changed);
                    changed = true;
                }
            }
            if (normal != null)
            {
                SerializedProperty normalProperty = serializedProfile.FindProperty("normalMap");
                if (normalProperty == null)
                    throw new System.InvalidOperationException("RoadSurfaceProfile is missing serialized field 'normalMap'.");
                if (normalProperty.objectReferenceValue != normal)
                {
                    normalProperty.objectReferenceValue = normal;
                    changed = true;
                }
            }
            if (puddleMask != null)
            {
                SerializedProperty puddleMaskProperty = serializedProfile.FindProperty("puddleMask");
                if (puddleMaskProperty == null)
                    throw new System.InvalidOperationException("RoadSurfaceProfile is missing serialized field 'puddleMask'.");
                if (puddleMaskProperty.objectReferenceValue != puddleMask)
                {
                    puddleMaskProperty.objectReferenceValue = puddleMask;
                    changed = true;
                }
            }

            if (changed)
            {
                serializedProfile.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(profile);
            }
            return profile;
        }

        private static void SetProfileProperty(SerializedObject serializedObject, string propertyName,
            System.Action<SerializedProperty> setValue, ref bool changed)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property == null)
                throw new System.InvalidOperationException("RoadSurfaceProfile is missing serialized field '" + propertyName + "'.");

            setValue(property);
            changed = true;
        }

        private static void SnapOrThrow(RoadSection next, RoadSection previous)
        {
            if (!next.TryConnectStartTo(previous, out string reason))
                throw new System.InvalidOperationException("Visual demo connector failed: " + reason);
        }

        private static void EnsureFolder(string parent, string name)
        {
            string path = parent + "/" + name;
            if (!AssetDatabase.IsValidFolder(path))
                AssetDatabase.CreateFolder(parent, name);
        }

        [MenuItem("Tools/Trama Roads/Create Visual Demo", true)]
        private static bool CanCreateVisualDemo() => RoadPackagePaths.IsWorkspaceConsumer;

        [MenuItem("Tools/Trama Roads/Capture Visual Demo", true)]
        private static bool CanCaptureVisualDemo() => RoadPackagePaths.IsWorkspaceConsumer;

        private static Material GetMaterial(string name, Color color)
        {
            string path = DemoRoot + "/Materials/" + name + ".mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader preferredShader = name == "Asphalt"
                ? Shader.Find("Trama Roads/URP/Road Surface")
                : Shader.Find("Universal Render Pipeline/Lit");
            if (existing != null)
            {
                if (preferredShader != null && existing.shader != preferredShader)
                {
                    existing.shader = preferredShader;
                    EditorUtility.SetDirty(existing);
                }
                return existing;
            }

            Shader shader = preferredShader;
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");
            if (shader == null)
                throw new System.InvalidOperationException("No supported Lit shader found. Install URP before creating the demo.");

            Material material = new Material(shader) { name = name, color = color };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void ConfigureAsphaltMaterial(Material material)
        {
            Texture2D baseColor = AssetDatabase.LoadAssetAtPath<Texture2D>(AsphaltBaseColorPath);
            Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(AsphaltNormalPath);
            Texture2D mask = AssetDatabase.LoadAssetAtPath<Texture2D>(AsphaltMaskPath);
            if (baseColor == null)
            {
                Debug.LogWarning("Trama Roads asphalt test texture was not found at " + AsphaltBaseColorPath);
                return;
            }

            Color tint = new Color(0.72f, 0.72f, 0.72f, 1f);
            material.color = tint;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", tint);
            if (material.HasProperty("_BaseMap"))
            {
                material.SetTexture("_BaseMap", baseColor);
                material.SetTextureScale("_BaseMap", Vector2.one);
            }
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", 0.18f);
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", 0f);
            ConfigureUrpNormalAndOcclusion(material, normal, mask);
            EditorUtility.SetDirty(material);
        }

        private static void ConfigureSidewalkMaterial(Material material)
        {
            Texture2D baseColor = AssetDatabase.LoadAssetAtPath<Texture2D>(SidewalkBaseColorPath);
            Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(SidewalkNormalPath);
            Texture2D mask = AssetDatabase.LoadAssetAtPath<Texture2D>(SidewalkMaskPath);
            if (baseColor == null)
            {
                Debug.LogWarning("Trama Roads sidewalk test texture was not found at " + SidewalkBaseColorPath);
                return;
            }

            Color tint = new Color(0.78f, 0.78f, 0.78f, 1f);
            material.color = tint;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", tint);
            if (material.HasProperty("_BaseMap"))
            {
                material.SetTexture("_BaseMap", baseColor);
                material.SetTextureScale("_BaseMap", Vector2.one);
            }
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", 0.12f);
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", 0f);
            ConfigureUrpNormalAndOcclusion(material, normal, mask);
            EditorUtility.SetDirty(material);
        }

        private static void ConfigureUrpNormalAndOcclusion(Material material, Texture2D normal, Texture2D mask)
        {
            if (normal != null && material.HasProperty("_BumpMap"))
            {
                material.SetTexture("_BumpMap", normal);
                material.EnableKeyword("_NORMALMAP");
            }

            // URP reads AO from G. The canonical alpha contains an absolute prototype
            // smoothness value, while the Lit metallic map treats it as a multiplier.
            // Keep uniform smoothness owned by RoadSurfaceProfile until the per-pipeline
            // adapter is available, and consume only the portable AO channel here.
            if (mask != null && material.HasProperty("_OcclusionMap"))
            {
                material.SetTexture("_OcclusionMap", mask);
                material.SetFloat("_OcclusionStrength", 1f);
                material.EnableKeyword("_OCCLUSIONMAP");
            }
            if (material.HasProperty("_MetallicGlossMap"))
                material.SetTexture("_MetallicGlossMap", null);
            material.DisableKeyword("_METALLICSPECGLOSSMAP");
        }

        private static void PrepareTexture(string assetPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                return;

            bool changed = importer.wrapMode != TextureWrapMode.Repeat ||
                           importer.filterMode != FilterMode.Trilinear ||
                           importer.anisoLevel != 8 ||
                           importer.maxTextureSize != 2048 ||
                           importer.textureCompression != TextureImporterCompression.CompressedHQ;
            if (!changed)
                return;

            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
    }
}
