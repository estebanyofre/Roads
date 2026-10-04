using TramaRoads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>Editor action for snapping an active section to another selected section.</summary>
    public static class RoadSectionConnectorMenu
    {
        private const string MenuPath = "Tools/Trama Roads/Connect Active Road Start To Other Selected Road End";
        private const string DisconnectMenuPath = "Tools/Trama Roads/Disconnect Active Road Start";

        [MenuItem(MenuPath, true)]
        private static bool ValidateSnapSelected()
        {
            return TryGetPair(out RoadSection next, out RoadSection previous) &&
                   next.CanConnectStartTo(previous, out _);
        }

        [MenuItem(MenuPath)]
        private static void SnapSelected()
        {
            if (!TryGetPair(out RoadSection next, out RoadSection previous))
                return;
            if (!next.CanConnectStartTo(previous, out string reason))
            {
                Debug.LogWarning("Trama Roads: " + reason, next);
                return;
            }

            Undo.RecordObjects(new Object[] { next, next.transform }, "Connect road sections");
            if (!next.TryConnectStartTo(previous, out reason))
            {
                Debug.LogWarning("Trama Roads: " + reason, next);
                return;
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(next.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(next);
            EditorUtility.SetDirty(next.transform);
            EditorUtility.SetDirty(next);
            EditorSceneManager.MarkSceneDirty(next.gameObject.scene);
            SceneView.RepaintAll();
        }

        private static bool TryGetPair(out RoadSection next, out RoadSection previous)
        {
            next = Selection.activeGameObject != null
                ? Selection.activeGameObject.GetComponent<RoadSection>()
                : null;
            previous = null;
            if (next == null)
                return false;

            RoadSection[] selected = Selection.GetFiltered<RoadSection>(
                SelectionMode.Editable | SelectionMode.ExcludePrefab);
            if (selected.Length != 2)
                return false;

            foreach (RoadSection section in selected)
            {
                if (section == null || section == next)
                    continue;
                previous = section;
                break;
            }

            return previous != null;
        }

        [MenuItem(DisconnectMenuPath, true)]
        private static bool ValidateDisconnectSelected()
        {
            RoadSection active = Selection.activeGameObject != null
                ? Selection.activeGameObject.GetComponent<RoadSection>()
                : null;
            return active != null && active.ConnectedFrom != null;
        }

        [MenuItem(DisconnectMenuPath)]
        private static void DisconnectSelected()
        {
            RoadSection active = Selection.activeGameObject != null
                ? Selection.activeGameObject.GetComponent<RoadSection>()
                : null;
            if (active == null || active.ConnectedFrom == null)
                return;

            Undo.RecordObject(active, "Disconnect road section");
            active.DisconnectStart();
            PrefabUtility.RecordPrefabInstancePropertyModifications(active);
            EditorUtility.SetDirty(active);
            EditorSceneManager.MarkSceneDirty(active.gameObject.scene);
        }
    }
}
