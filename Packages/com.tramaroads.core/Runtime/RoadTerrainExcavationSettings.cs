using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    /// <summary>
    /// Opt-in terrain changes for an explicit structure Build action. All changed TerrainData is
    /// snapshotted before mutation and can be restored from the structure inspector.
    /// </summary>
    [Serializable]
    public sealed class RoadTerrainExcavationSettings
    {
        public bool enabled;
        [Min(0f)] public float clearanceWidth;
        [Min(0.5f)] public float pathSampleSpacing = 4f;
        public bool lowerHeightmap;
        [Min(0f)] public float excavationDepth = 2f;
        [Min(0f), Tooltip("Lowering tapers to zero at tunnel portals over this station distance.")]
        public float accessRampLength = 8f;
        public bool cutTerrainHoles;
        [Tooltip("Cut Terrain holes only near tunnel portals. cutTerrainHoles cuts along the complete span instead.")]
        public bool cutPortalHoles = true;
        [Min(0f)] public float portalExcavationLength = 8f;
        public bool removeTrees = true;
        public bool clearDetails = true;
    }

    /// <summary>Serializable, editor-owned rollback data for one or more terrains.</summary>
    [Serializable]
    public sealed class RoadTerrainExcavationSnapshot
    {
        [SerializeField, HideInInspector] private List<RoadTerrainExcavationTerrainSnapshot> terrains =
            new List<RoadTerrainExcavationTerrainSnapshot>();
        [SerializeField, HideInInspector] private bool restored;

        public int TerrainCount => terrains == null ? 0 : terrains.Count;
        public bool IsRestored => restored;

        public List<RoadTerrainExcavationTerrainSnapshot> Terrains => terrains ?? (terrains = new List<RoadTerrainExcavationTerrainSnapshot>());
        public void SetRestored(bool value) => restored = value;
    }

    [Serializable]
    public sealed class RoadTerrainExcavationTerrainSnapshot
    {
        public Terrain terrain;
        public TerrainData terrainData;
        public int heightX;
        public int heightZ;
        public int heightWidth;
        public int heightHeight;
        public float[] originalHeights;
        public float[] appliedHeights;
        public bool capturesHeights;
        public bool capturesHoles;
        public bool capturesDetails;
        public bool capturesTrees;
        public int savedHeightmapResolution;
        public int savedHolesResolution;
        public int savedDetailResolution;
        public int savedDetailPrototypeCount;
        public int savedTreePrototypeCount;
        public int prototypeIdentityVersion;
        public List<RoadTerrainPrototypeIdentity> savedDetailPrototypeIdentities =
            new List<RoadTerrainPrototypeIdentity>();
        public List<RoadTerrainPrototypeIdentity> savedTreePrototypeIdentities =
            new List<RoadTerrainPrototypeIdentity>();
        public int savedTreeCount;
        public int holesX;
        public int holesZ;
        public int holesWidth;
        public int holesHeight;
        public bool[] originalHoles;
        public bool[] appliedHoles;
        public List<RoadTerrainDetailLayerSnapshot> detailLayers = new List<RoadTerrainDetailLayerSnapshot>();
        public RoadTerrainTreeSnapshot[] originalTrees;
        public RoadTerrainTreeSnapshot[] appliedTrees;
        public string originalHash;
        public string appliedHash;
    }

    /// <summary>
    /// Stable identity for a Terrain prototype slot. Asset GUID/local-file IDs survive editor
    /// restarts; the serialized object references support scene-local or transient prototypes.
    /// The identity never uses Unity instance IDs.
    /// </summary>
    [Serializable]
    public sealed class RoadTerrainPrototypeIdentity
    {
        public UnityEngine.Object primaryReference;
        public UnityEngine.Object secondaryReference;
        public string primaryStableId;
        public string secondaryStableId;
        public string configuration;
    }

    [Serializable]
    public sealed class RoadTerrainDetailLayerSnapshot
    {
        public int layer;
        public int x;
        public int z;
        public int width;
        public int height;
        public int[] original;
        public int[] applied;
    }

    /// <summary>Unity-serializable copy of every TreeInstance field used by TerrainData.</summary>
    [Serializable]
    public struct RoadTerrainTreeSnapshot
    {
        public Vector3 position;
        public float widthScale;
        public float heightScale;
        public float rotation;
        public Color color;
        public Color lightmapColor;
        public int prototypeIndex;

        public static RoadTerrainTreeSnapshot Capture(TreeInstance tree)
        {
            return new RoadTerrainTreeSnapshot
            {
                position = tree.position,
                widthScale = tree.widthScale,
                heightScale = tree.heightScale,
                rotation = tree.rotation,
                color = tree.color,
                lightmapColor = tree.lightmapColor,
                prototypeIndex = tree.prototypeIndex
            };
        }

        public TreeInstance ToTreeInstance()
        {
            return new TreeInstance
            {
                position = position,
                widthScale = widthScale,
                heightScale = heightScale,
                rotation = rotation,
                color = color,
                lightmapColor = lightmapColor,
                prototypeIndex = prototypeIndex
            };
        }
    }
}
