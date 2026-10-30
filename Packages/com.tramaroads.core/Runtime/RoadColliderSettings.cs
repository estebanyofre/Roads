using UnityEngine;

namespace TramaRoads
{
    /// <summary>
    /// Selects which generated road surfaces receive static MeshColliders.
    /// Add this component beside RoadSection, rebuild the section, then generate its colliders.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RoadSection))]
    [AddComponentMenu("Trama Roads/Road Collider Settings")]
    public sealed class RoadColliderSettings : MonoBehaviour
    {
        private void OnValidate() => RoadEditorChangeNotifications.Notify(this);
        [Header("Collision surfaces")]
        [Tooltip("Generate a non-convex MeshCollider for the road surface.")]
        public bool includeRoadSurface = true;
        [Tooltip("Generate separate MeshColliders for the left and right sidewalks when present.")]
        public bool includeSidewalks = true;
        [Tooltip("Generate MeshColliders for the left and right curbs when present.")]
        public bool includeCurbs = true;

        [Header("Physics")]
        [Tooltip("Optional shared physics material assigned to each generated collider.")]
        public PhysicsMaterial physicsMaterial;
        [Tooltip("Collision cooking settings used for the generated static meshes.")]
        public MeshColliderCookingOptions cookingOptions =
            MeshColliderCookingOptions.EnableMeshCleaning |
            MeshColliderCookingOptions.WeldColocatedVertices |
            MeshColliderCookingOptions.CookForFasterSimulation;

        [ContextMenu("Generate road colliders")]
        public void GenerateRoadColliders()
        {
            if (!RoadColliderUtility.TryRebuild(this, out int generatedCount, out string message))
            {
                Debug.LogWarning("Trama Roads: " + message, this);
                return;
            }

            if (!string.IsNullOrEmpty(message))
                Debug.LogWarning("Trama Roads generated " + generatedCount + " surface collider(s). " + message, this);
            else
                Debug.Log("Trama Roads generated " + generatedCount + " surface collider(s).", this);
        }

        [ContextMenu("Clear generated road colliders")]
        public void ClearGeneratedRoadColliders()
        {
            int removedCount = RoadColliderUtility.Clear(this);
            Debug.Log("Trama Roads cleared " + removedCount + " generated collider(s).", this);
        }
    }
}
