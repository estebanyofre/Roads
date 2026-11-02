using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>
    /// The "Surface & weather" block shared by the street, junction, ramp and roundabout inspectors,
    /// plus the commands that give every piece of a network the same dirt, rain and VFX.
    /// </summary>
    public static class RoadSurfaceInspector
    {
        /// <summary>Serialized fields drawn by <see cref="Draw"/>; exclude them from the default inspector.</summary>
        public static readonly string[] Fields = { "wetness", "dirtAmount", "puddleCoverage", "surfaceProfile" };
        private const string FoldoutKey = "TramaRoads.SurfaceFoldout";

        /// <summary>Draws the block. Returns true when a surface field changed.</summary>
        public static bool Draw(SerializedObject serialized, Object[] targets)
        {
            EditorGUILayout.Space(6f);
            bool open = EditorGUILayout.Foldout(EditorPrefs.GetBool(FoldoutKey, true), RoadText.T("surface.title"), true,
                EditorStyles.foldoutHeader);
            EditorPrefs.SetBool(FoldoutKey, open);
            if (!open)
                return false;
            bool changed;
            using (new EditorGUI.IndentLevelScope())
            {
                serialized.Update();
                EditorGUI.BeginChangeCheck();
                EditorGUILayout.PropertyField(serialized.FindProperty("wetness"), RoadText.C("surface.wetness", "surface.wetness.tip"));
                EditorGUILayout.PropertyField(serialized.FindProperty("dirtAmount"), RoadText.C("surface.dirt", "surface.dirt.tip"));
                EditorGUILayout.PropertyField(serialized.FindProperty("puddleCoverage"), RoadText.C("surface.puddles", "surface.puddles.tip"));
                EditorGUILayout.PropertyField(serialized.FindProperty("surfaceProfile"), RoadText.C("surface.profile", "surface.profile.tip"));
                changed = EditorGUI.EndChangeCheck();
                serialized.ApplyModifiedProperties();
                if (targets.Length == 1 && targets[0] is Component host)
                    DrawVfx(host);
                if (targets.Length == 1 && targets[0] is Component source &&
                    GUILayout.Button(new GUIContent(RoadText.T("surface.copyToNetwork"), RoadText.T("surface.copyToNetwork.tip"))))
                {
                    var settings = new RoadSurfaceSettings();
                    settings.CopyFrom((IRoadSurfaceHost)source);
                    RoadVfxController vfx = source.GetComponent<RoadVfxController>();
                    settings.rainfall = vfx != null ? vfx.rainfall : 0f;
                    int count = ApplyToScene(source.gameObject.scene, settings, false, true, out string message);
                    if (count >= 0) RoadEditorFeedback.Info(message, source);
                    else RoadEditorFeedback.Warning(message, source);
                }
            }
            return changed;
        }

        private static void DrawVfx(Component host)
        {
            RoadVfxController controller = host.GetComponent<RoadVfxController>();
            if (controller == null)
            {
                if (GUILayout.Button(new GUIContent(RoadText.T("surface.addVfx"), RoadText.T("surface.addVfx.tip"))))
                {
                    if (!RoadVfxSetupUtility.TryAdd(host, out _, out string reason))
                        RoadEditorFeedback.Warning(reason, host);
                    GUIUtility.ExitGUI();
                }
                return;
            }
            EditorGUI.BeginChangeCheck();
            float rainfall = EditorGUILayout.Slider(RoadText.C("surface.rainfall", "surface.rainfall.tip"), controller.rainfall, 0f, 1f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(controller, "Change rainfall");
                controller.rainfall = rainfall;
                EditorUtility.SetDirty(controller);
            }
        }

        /// <summary>Every street, junction, ramp and roundabout in <paramref name="scene"/>.</summary>
        public static List<Component> SceneHosts(Scene scene) =>
            Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include)
                .Where(item => item is IRoadSurfaceHost && item.gameObject.scene == scene && !EditorUtility.IsPersistent(item))
                .Cast<Component>().ToList();

        /// <summary>
        /// Applies <paramref name="settings"/> to <paramref name="hosts"/> as one Undo step, refreshing the
        /// asphalt without rebuilding meshes. With <paramref name="addVfx"/> every piece gets a VFX controller.
        /// Returns the number of pieces changed, or -1 on failure.
        /// </summary>
        public static int ApplyTo(IEnumerable<Component> hosts, RoadSurfaceSettings settings, bool addVfx, out string message)
        {
            message = null;
            if (settings == null)
                return -1;
            const string undoName = "Apply road surface and weather";
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            int count = 0;
            string vfxFailure = null;
            var scenes = new HashSet<Scene>();
            try
            {
                foreach (Component item in hosts)
                {
                    if (!(item is IRoadSurfaceHost host))
                        continue;
                    Undo.RecordObject(item, undoName);
                    settings.ApplyTo(host);
                    EditorUtility.SetDirty(item);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(item);
                    host.RefreshSurfacePreview();
                    RoadVfxController vfx = item.GetComponent<RoadVfxController>();
                    if (vfx == null && addVfx && !RoadVfxSetupUtility.TryAdd(item, out vfx, out string reason))
                        vfxFailure = vfxFailure ?? reason;
                    if (vfx != null)
                    {
                        Undo.RecordObject(vfx, undoName);
                        vfx.rainfall = Mathf.Clamp01(settings.rainfall);
                        EditorUtility.SetDirty(vfx);
                    }
                    scenes.Add(item.gameObject.scene);
                    count++;
                }
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
            foreach (Scene scene in scenes)
                EditorSceneManager.MarkSceneDirty(scene);
            message = RoadText.T("surface.applied", count) + (vfxFailure != null ? " " + vfxFailure : string.Empty);
            return count;
        }

        /// <summary>Applies to the whole scene and, optionally, stores the values as the network's shared surface.</summary>
        public static int ApplyToScene(Scene scene, RoadSurfaceSettings settings, bool addVfx, bool storeOnNetwork, out string message)
        {
            int count = ApplyTo(SceneHosts(scene), settings, addVfx, out message);
            RoadNetwork network = storeOnNetwork ? RoadBuilderActions.FindSceneNetwork(scene) : null;
            if (network != null && count >= 0)
            {
                Undo.RecordObject(network, "Apply road surface and weather");
                bool keep = network.defaultSurface != null && network.defaultSurface.applyToNewPieces;
                network.defaultSurface = JsonUtility.FromJson<RoadSurfaceSettings>(JsonUtility.ToJson(settings));
                network.defaultSurface.applyToNewPieces = keep || settings.applyToNewPieces;
                EditorUtility.SetDirty(network);
            }
            return count;
        }

        /// <summary>
        /// Gives a piece created without a source road the network's shared surface, when the network
        /// asks for it. Call before the piece is first built.
        /// </summary>
        public static void ApplyNewPieceDefaults(Component piece)
        {
            if (!(piece is IRoadSurfaceHost host))
                return;
            RoadNetwork network = RoadBuilderActions.FindSceneNetwork(piece.gameObject.scene);
            if (network != null && network.defaultSurface != null && network.defaultSurface.applyToNewPieces)
                network.defaultSurface.ApplyTo(host);
        }
    }
}
