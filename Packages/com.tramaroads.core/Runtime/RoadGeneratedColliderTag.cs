using UnityEngine;

namespace TramaRoads
{
    /// <summary>Marks a collider as owned by RoadColliderUtility so rebuilds leave custom physics untouched.</summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class RoadGeneratedColliderTag : MonoBehaviour
    {
        [SerializeField, HideInInspector] private MeshCollider generatedCollider;
        [SerializeField, HideInInspector] private bool pendingRemoval;

        public MeshCollider GeneratedCollider
        {
            get => generatedCollider;
            set => generatedCollider = value;
        }

        public bool PendingRemoval => pendingRemoval;

        public void MarkPendingRemoval()
        {
            pendingRemoval = true;
        }
    }
}
