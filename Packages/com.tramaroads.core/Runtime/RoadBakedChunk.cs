using UnityEngine;

namespace TramaRoads
{
    /// <summary>Identity only. Baked scenes contain no authoring generators or retained source hierarchy.</summary>
    public sealed class RoadBakedChunk:MonoBehaviour
    {
        public string chunkId,networkId;
        public Vector3 sectorOrigin;
    }
}
