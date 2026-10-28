using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    [Serializable]
    public sealed class RoadBakeSettings
    {
        [Min(32f)] public float sectorSize = 512f;
        [Range(0.01f,0.8f)] public float detailTransition = 0.25f;
        public bool includeColliders = true;
    }
    [Serializable]
    public sealed class RoadChunkDefinition
    {
        public string id, scenePath;
        public int x,z;
        public Vector3 origin;
        public Bounds bounds;
        public int vertices,triangles;
    }
    [CreateAssetMenu(menuName="Trama Roads/Baked World Manifest")]
    public sealed class RoadBakeManifest:ScriptableObject
    {
        public int schemaVersion=1;
        public string networkId;
        public float sectorSize=512f;
        public Vector3 authoringPosition;
        public Quaternion authoringRotation=Quaternion.identity;
        public List<RoadChunkDefinition> chunks=new List<RoadChunkDefinition>();
        public string laneGraphJson;
        public bool TryValidate(out string error)
        {
            error=null;
            if(string.IsNullOrWhiteSpace(networkId)){error="Manifest is missing its network ID.";return false;}
            if(!RoadAlignment.Finite(sectorSize)||sectorSize<32f){error="Manifest has an invalid sector size.";return false;}
            if(chunks==null){error="Manifest has no chunk list.";return false;}
            var ids=new HashSet<string>(StringComparer.Ordinal);var paths=new HashSet<string>(StringComparer.Ordinal);
            foreach(var chunk in chunks)
            {
                if(chunk==null||string.IsNullOrWhiteSpace(chunk.id)||string.IsNullOrWhiteSpace(chunk.scenePath)||!ids.Add(chunk.id)||!paths.Add(chunk.scenePath))
                {error="Manifest has a missing or duplicate chunk ID or scene path.";return false;}
                var b=chunk.bounds;var p=chunk.origin;
                if(!Finite(p)||!Finite(b.center)||!Finite(b.size)||b.size.x<0||b.size.y<0||b.size.z<0)
                {error="Manifest has invalid chunk bounds or origin: "+chunk.id;return false;}
            }
            return true;
        }
        private static bool Finite(Vector3 v)=>RoadAlignment.Finite(v.x)&&RoadAlignment.Finite(v.y)&&RoadAlignment.Finite(v.z);
        public RoadLaneGraph CreateLaneGraph(Transform anchor)
        {
            var graph=string.IsNullOrEmpty(laneGraphJson)?new RoadLaneGraph():JsonUtility.FromJson<RoadLaneGraph>(laneGraphJson);
            graph.Bind(anchor);foreach(var chunk in chunks)graph.SetChunkLoaded(chunk.id,false);return graph;
        }
    }
}
