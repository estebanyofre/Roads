using UnityEngine;

namespace TramaRoads
{
    /// <summary>Restores collider settings Unity does not serialize in scene files.</summary>
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(MeshCollider))]
    public sealed class RoadBakedColliderSettings:MonoBehaviour
    {
        [SerializeField] private float contactOffset=0.01f;
        public void Configure(float value)
        { contactOffset=value;Apply(); }
        private void OnEnable()=>Apply();
        private void Apply()
        {
            var collider=GetComponent<MeshCollider>();
            if(collider!=null)collider.contactOffset=contactOffset;
        }
    }
}
