using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TramaRoads.Editor
{
    [CustomEditor(typeof(RoadColliderSettings))]
    [CanEditMultipleObjects]
    public sealed class RoadColliderSettingsEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            RoadAutoRefresh.DrawControls(targets);
            if (DrawDefaultInspector())
                foreach (Object item in targets) RoadAutoRefresh.Request(item);
            EditorGUILayout.Space();

            if (GUILayout.Button("Rebuild road colliders"))
                RebuildSelected();
            if (GUILayout.Button("Clear generated road colliders"))
                ClearSelected();
        }

        private void RebuildSelected()
        {
            foreach (Object selected in targets)
            {
                RoadColliderSettings settings = (RoadColliderSettings)selected;
                Undo.RegisterFullObjectHierarchyUndo(settings.gameObject, "Rebuild road colliders");
                if (!RoadColliderUtility.TryRebuild(settings, out int count, out string message))
                {
                    Debug.LogWarning("Trama Roads: " + message, settings);
                    continue;
                }

                if (!string.IsNullOrEmpty(message))
                    Debug.LogWarning("Trama Roads generated " + count + " collider(s). " + message, settings);
                else
                    Debug.Log("Trama Roads generated " + count + " collider(s).", settings);
                EditorUtility.SetDirty(settings);
                EditorSceneManager.MarkSceneDirty(settings.gameObject.scene);
            }
        }

        private void ClearSelected()
        {
            foreach (Object selected in targets)
            {
                RoadColliderSettings settings = (RoadColliderSettings)selected;
                Undo.RegisterFullObjectHierarchyUndo(settings.gameObject, "Clear generated road colliders");
                int count = RoadColliderUtility.Clear(settings);
                EditorSceneManager.MarkSceneDirty(settings.gameObject.scene);
                Debug.Log("Trama Roads cleared " + count + " generated collider(s).", settings);
            }
        }
    }
}
