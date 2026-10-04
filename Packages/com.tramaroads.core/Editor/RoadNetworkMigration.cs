using System.Linq;
using TramaRoads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TramaRoads.Editor
{
    /// <summary>
    /// Adds a graph component to saved legacy scenes when they are opened. The migration only
    /// imports serialized section links and IDs; generated road geometry and Terrain are untouched.
    /// </summary>
    [InitializeOnLoad]
    public static class RoadNetworkMigration
    {
        static RoadNetworkMigration()
        {
            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorApplication.delayCall -= MigrateAlreadyLoadedScenes;
            EditorApplication.delayCall += MigrateAlreadyLoadedScenes;
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            EditorApplication.delayCall += () => MigrateSavedSceneIfNeeded(scene);
        }

        private static void MigrateAlreadyLoadedScenes()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                MigrateSavedSceneIfNeeded(SceneManager.GetSceneAt(i));
        }

        /// <summary>Idempotently migrates one loaded, saved scene when it contains legacy roads.</summary>
        public static bool MigrateSavedSceneIfNeeded(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || string.IsNullOrEmpty(scene.path) ||
                EditorSceneManager.IsPreviewScene(scene))
                return false;

            RoadNetwork existing = Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .FirstOrDefault(network => network != null && network.gameObject.scene == scene);
            if (existing != null)
                return existing.MigrateLegacyConnectionsIfNeeded();

            bool containsRoads = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Any(section => section != null && section.gameObject.scene == scene);
            if (!containsRoads)
                return false;

            var host = new GameObject("Trama Road Network");
            SceneManager.MoveGameObjectToScene(host, scene);
            RoadNetwork network = host.AddComponent<RoadNetwork>();
            network.MigrateLegacyConnectionsIfNeeded();
            EditorUtility.SetDirty(host);
            EditorUtility.SetDirty(network);
            EditorSceneManager.MarkSceneDirty(scene);
            return true;
        }
    }
}
