using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TramaRoads;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TramaRoads.WorkspaceAcceptance
{
    // Candidate review only, outside the public package; never opens the user's scenes.
    public static class PbrVisualAcceptance
    {
        public static void Run()
        {
            string project = Directory.GetParent(Application.dataPath).FullName;
            if (!project.EndsWith("CleanAcceptance", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Use an isolated CleanAcceptance project.");
            EditorSignsAcceptance.Run();
            bool hdrp = (QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline).GetType().Name.Contains("HDRenderPipeline");
            string pipeline = hdrp ? "hdrp" : "urp";
            string root = Directory.GetParent(Directory.GetParent(project).FullName).FullName;
            string destination = "Assets/ProductionVisualQA";
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(Path.Combine(root, "ArtSource/Textures/ProductionCandidates/PBR-v1"), "*.png"))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (string file in Directory.GetFiles(destination, "*.png"))
            {
                string path = file.Replace('\\', '/');
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = path.Contains("-normal") ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = path.Contains("-albedo");
                importer.maxTextureSize = 2048; importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Repeat; importer.anisoLevel = 8;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            Texture2D Map(string kind, string channel) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{destination}/{kind}-{channel}.png");
            RoadSection road = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .First(item => item.name == "20 roadside / 30 pavement");
            road.GetComponent<RoadVfxController>().ClearEffects();
            road.GetComponent<RoadVfxController>().rainfall = 0;
            Material MakeMaterial(string kind)
            {
                var mat = new Material(road.asphaltMaterial) { name = kind + " candidate " + pipeline };
                mat.SetTexture(hdrp ? "_BaseColorMap" : "_BaseMap", Map(kind, "albedo"));
                mat.SetTexture(hdrp ? "_NormalMap" : "_BumpMap", Map(kind, "normal"));
                mat.SetTexture(hdrp ? "_MaskMap" : "_MetallicGlossMap", Map(kind, "mask"));
                if (!hdrp) mat.SetTexture("_OcclusionMap", Map(kind, "mask"));
                mat.SetFloat("_TramaPbrMaskEnabled", 1);
                float smoothness = kind == "galvanized-metal" ? .67f : kind == "asphalt" ? .2f : .2f;
                mat.SetFloat("_TramaPbrSmoothnessCenter", smoothness); mat.SetFloat("_Smoothness", smoothness);
                mat.SetFloat("_TramaPuddleCoverage", 0);
                mat.SetFloat("_Metallic", kind == "galvanized-metal" ? 1 : 0);
                mat.SetColor("_BaseColor", Color.white);
                foreach (string property in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap", "_BaseMap", "_BumpMap", "_OcclusionMap" })
                    if (mat.HasProperty(property)) mat.SetTextureScale(property, Vector2.one * 1.5f);
                mat.EnableKeyword("_MASKMAP"); mat.EnableKeyword("_NORMALMAP"); mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
                return mat;
            }
            road.asphaltMaterial = MakeMaterial("asphalt");
            road.sidewalkMaterial = MakeMaterial("sidewalk");
            road.curbMaterial = MakeMaterial("concrete");
            var surface = ScriptableObject.CreateInstance<RoadSurfaceProfile>();
            var data = new SerializedObject(surface);
            data.FindProperty("baseColorMap").objectReferenceValue = Map("asphalt", "albedo");
            data.FindProperty("normalMap").objectReferenceValue = Map("asphalt", "normal");
            data.FindProperty("maskMap").objectReferenceValue = Map("asphalt", "mask");
            data.FindProperty("tileSizeMeters").vector2Value = Vector2.one * 2;
            data.FindProperty("dryColor").colorValue = Color.white;
            data.FindProperty("drySmoothness").floatValue = .2f;
            string puddlePath = AssetDatabase.FindAssets("asphalt-puddle-mask t:Texture2D")
                .Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
            if (!string.IsNullOrEmpty(puddlePath))
                data.FindProperty("puddleMask").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(puddlePath);
            data.ApplyModifiedPropertiesWithoutUndo(); road.surfaceProfile = surface;
            road.wetness = road.dirtAmount = road.puddleCoverage = 0;
            if (!road.TryRebuild(out string reason)) throw new InvalidOperationException(reason);
            ShaderUtil.allowAsyncCompilation = false;
            Camera camera = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include)[0];
            string output = Path.Combine(root, "Reports/VisualQuality/PBR-v1"); Directory.CreateDirectory(output);
            MethodInfo capture = typeof(EditorSignsAcceptance).GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic);
            void Shot(string name, Vector3 from, Vector3 to) => capture.Invoke(null, new object[] { camera, from, to, Path.Combine(output, pipeline + "-" + name + ".png") });
            Shot("road-dry", new Vector3(5, 4, 19), new Vector3(1, 0, 27));
            Shot("asphalt-close", new Vector3(1.4f, 1.4f, 23), new Vector3(1.4f, 0, 25));
            Shot("sidewalk-curb", new Vector3(5, .8f, 21), new Vector3(4.2f, .12f, 23));
            road.wetness = .8f; road.puddleCoverage = .65f; road.RefreshSurfacePreview();
            Shot("road-wet", new Vector3(5, 4, 19), new Vector3(1, 0, 27));
            road.wetness = road.puddleCoverage = 0; road.RefreshSurfacePreview();
            // Native 2K maps over 3x3 repetitions, in actual Unity lighting, for all four sets.
            int index = 0;
            foreach (string kind in new[] { "asphalt", "sidewalk", "concrete", "galvanized-metal" })
            {
                var plane = GameObject.CreatePrimitive(PrimitiveType.Plane); plane.name = kind + " 3x3 repeats";
                plane.transform.position = new Vector3(-20 - index++ * 8, 0, 15);
                plane.transform.localScale = Vector3.one * .6f;
                Material mat = MakeMaterial(kind);
                foreach (string prop in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap", "_BaseMap", "_BumpMap", "_OcclusionMap", "_MetallicGlossMap" })
                    if (mat.HasProperty(prop)) mat.SetTextureScale(prop, Vector2.one * 3);
                plane.GetComponent<MeshRenderer>().sharedMaterial = mat;
                Shot(kind + "-repeats", plane.transform.position + new Vector3(4, 7, -7), plane.transform.position);
                if (ShaderUtil.ShaderHasError(mat.shader)) throw new InvalidOperationException("PBR shader failed: " + kind);
            }
            File.WriteAllText(Path.Combine(output, pipeline + "-review.md"), $"# PBR candidate review\n\n{pipeline}: native 2048px, 2m repeat, 8 captures. No shader errors.\n\nNot final approval: compression, day/night/probes, anti-repetition and hardware budget remain to be reviewed.\n");
            Debug.Log("Trama PBR candidate captures PASS: " + pipeline);
        }
    }
}
