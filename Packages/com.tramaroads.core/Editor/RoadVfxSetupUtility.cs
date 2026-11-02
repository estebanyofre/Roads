using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace TramaRoads.Editor
{
    public static class RoadVfxSetupUtility
    {
        private const string MenuPath = "Tools/Trama Roads/VFX/Add VFX to Selected Section";

        [MenuItem(MenuPath, true)]
        private static bool CanAddSelected() => SelectedHost() != null;

        /// <summary>The selected street, junction, ramp or roundabout.</summary>
        public static Component SelectedHost() =>
            Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<IRoadSurfaceHost>() as Component : null;

        [MenuItem(MenuPath, false, 50)]
        private static void AddSelected()
        {
            Component host = SelectedHost();
            if (!TryAdd(host, out _, out string reason)) RoadEditorFeedback.Warning(reason, host);
        }

        public static bool TryAdd(RoadSection section, out RoadVfxController controller, out string reason) =>
            TryAdd((Component)section, out controller, out reason);

        /// <summary>Adds or configures rain, spray and dust on any road piece: street, junction, ramp or roundabout.</summary>
        public static bool TryAdd(Component host, out RoadVfxController controller, out string reason)
        {
            controller = null;
            if (!(host is IRoadSurfaceHost) || EditorUtility.IsPersistent(host) || !host.gameObject.scene.IsValid() ||
                !host.gameObject.scene.isLoaded || EditorSceneManager.IsPreviewScene(host.gameObject.scene) ||
                PrefabStageUtility.GetPrefabStage(host.gameObject) != null)
            { reason = "Select a road piece in a loaded scene."; return false; }
            RenderPipelineAsset pipeline = QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline;
            bool hdrp = pipeline != null && pipeline.GetType().Name.Contains("HDRenderPipeline");
            string suffix = hdrp ? "HDRP" : "URP";
            Shader shader = Shader.Find("Trama Roads/" + suffix + "/Road VFX");
            if (shader == null && RoadPackagePaths.IsWorkspaceConsumer)
            {
                string source = RoadPackagePaths.GetOutputPath("Packages", "com.tramaroads." + suffix.ToLowerInvariant(),
                    "Runtime", "Shaders", "TramaRoadVfx" + suffix + ".shader");
                EnsureFolder("Assets/TramaRoadsUser/VFX/Shaders");
                string destination = "Assets/TramaRoadsUser/VFX/Shaders/TramaRoadVfx" + suffix + ".shader";
                if (File.Exists(source) && !File.Exists(destination)) File.Copy(source, destination);
                AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceSynchronousImport);
                shader = AssetDatabase.LoadAssetAtPath<Shader>(destination);
            }
            if (shader == null || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
            { reason = "Install the matching Trama Roads " + suffix + " visual package; its Road VFX shader must compile."; return false; }

            string folder = "Assets/TramaRoadsUser/VFX/" + suffix;
            EnsureFolder(folder);
            string profilePath = folder + "/RoadVfxProfile.asset";
            RoadVfxProfile profile = AssetDatabase.LoadAssetAtPath<RoadVfxProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<RoadVfxProfile>();
                profile.rippleMaterial = Material(folder, "Ripple", shader, 0f);
                profile.sprayMaterial = Material(folder, "Spray", shader, 1f);
                profile.dustMaterial = Material(folder, "Dust", shader, 2f);
                AssetDatabase.CreateAsset(profile, profilePath);
                AssetDatabase.SaveAssets();
            }
            if (!profile.TryValidate(out reason)) return false;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Add road VFX");
            controller = host.GetComponent<RoadVfxController>();
            if (controller == null) controller = Undo.AddComponent<RoadVfxController>(host.gameObject);
            Undo.RecordObject(controller, "Configure road VFX");
            controller.section = host as RoadSection;
            controller.surfaceHost = host is RoadSection ? null : host as MonoBehaviour;
            controller.profile = profile;
            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(group);
            EditorUtility.SetDirty(controller);
            EditorSceneManager.MarkSceneDirty(host.gameObject.scene);
            reason = null;
            return true;
        }

        private static Material Material(string folder, string name, Shader shader, float kind)
        {
            string path = folder + "/" + name + ".mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var material = new Material(shader) { name = "Trama " + name };
            material.SetFloat("_Effect", kind);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string parent = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                if (!AssetDatabase.IsValidFolder(parent + "/" + parts[i])) AssetDatabase.CreateFolder(parent, parts[i]);
                parent += "/" + parts[i];
            }
        }
    }
}
