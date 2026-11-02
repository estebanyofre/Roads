using UnityEngine;

namespace TramaRoads
{
    public enum RoadHierarchyKind
    {
        Roads,
        Junctions,
        Highways,
        Roundabouts,
        EndCaps
    }

    /// <summary>
    /// Marks a folder object under the road network that holds pieces of one kind. Editor tools
    /// find the folder by this component, so renaming it or switching the editor language is safe.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class RoadHierarchyGroup : MonoBehaviour
    {
        public RoadHierarchyKind kind;
    }
}
