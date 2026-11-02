using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>Weather buttons in Edit mode: one Undo step that changes every road piece of the scene.</summary>
    [CustomEditor(typeof(RoadWeatherPresets))]
    public sealed class RoadWeatherPresetsEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var presets = (RoadWeatherPresets)target;
            EditorGUILayout.HelpBox(RoadText.T("weather.help"), MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (RoadWeatherPreset preset in (RoadWeatherPreset[])Enum.GetValues(typeof(RoadWeatherPreset)))
                {
                    GUI.enabled = preset != presets.current;
                    if (GUILayout.Button(presets.Look(preset).label, GUILayout.Height(28f)))
                        Apply(presets, preset);
                }
                GUI.enabled = true;
            }
            EditorGUILayout.Space();
            DrawDefaultInspector();
        }

        /// <summary>Applies a preset with Undo, marking pieces and the scene dirty outside Play mode.</summary>
        public static int Apply(RoadWeatherPresets presets, RoadWeatherPreset preset)
        {
            if (Application.isPlaying)
            {
                presets.Apply(preset);
                return presets.LastAppliedCount;
            }
            const string undoName = "Apply weather preset";
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            List<MonoBehaviour> hosts = presets.FindHosts();
            var recorded = new List<Object> { presets };
            recorded.AddRange(hosts);
            recorded.AddRange(hosts.Select(host => host.GetComponent<RoadVfxController>()).Where(vfx => vfx != null));
            if (presets.sun != null)
                recorded.Add(presets.sun);
            Undo.RecordObjects(recorded.ToArray(), undoName);
            presets.Apply(preset);
            foreach (Object item in recorded)
            {
                EditorUtility.SetDirty(item);
                PrefabUtility.RecordPrefabInstancePropertyModifications(item);
            }
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(presets.gameObject.scene);
            SceneView.RepaintAll();
            return presets.LastAppliedCount;
        }
    }
}
