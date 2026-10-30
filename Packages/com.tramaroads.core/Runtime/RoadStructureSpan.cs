using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    public enum RoadStructureKind
    {
        Bridge,
        Tunnel
    }

    /// <summary>Which deck ends of a bridge span are cut (broken) instead of supported.</summary>
    public enum RoadBridgeCutEnds
    {
        None,
        Start,
        End,
        Both
    }

    /// <summary>
    /// Station-bounded bridge or tunnel attached to a RoadSection. Structure generation is an
    /// explicit editor action; this component never edits terrain from OnValidate.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Trama Roads/Road Structure (Bridge or Tunnel)")]
    public sealed class RoadStructureSpan : MonoBehaviour
    {
        private void OnValidate() => RoadEditorChangeNotifications.Notify(this);
        [Tooltip("Road carried by the structure. Empty uses the RoadSection on this GameObject.")]
        [SerializeField] private RoadSection section;
        [Tooltip("Bridge or tunnel.")]
        [SerializeField] private RoadStructureKind kind;
        [Tooltip("Station where the structure begins, in metres along the road.")]
        [SerializeField, Min(0f)] private float startStation;
        [Tooltip("Station where the structure ends, in metres along the road.")]
        [SerializeField, Min(0f)] private float endStation = 30f;
        [Tooltip("Reusable bridge kit (deck, piers, barriers and materials).")]
        [SerializeField] private RoadBridgeKit bridgeKit;
        [Tooltip("Reusable tunnel kit (portal, lining, lights and materials).")]
        [SerializeField] private RoadTunnelKit tunnelKit;
        [Tooltip("Optional reversible Terrain excavation. Applied only by an explicit Build / Update Structure.")]
        [SerializeField] private RoadTerrainExcavationSettings excavation = new RoadTerrainExcavationSettings();
        [Tooltip("Pier and abutment placement for bridges.")]
        [SerializeField] private RoadBridgeSupportSettings bridgeSupportSettings = new RoadBridgeSupportSettings();
        [Tooltip("Ends of a bridge that are broken off (destroyed bridge).")]
        [SerializeField] private RoadBridgeCutEnds bridgeCutEnds = RoadBridgeCutEnds.None;
        [SerializeField, HideInInspector] private string stableId;

        [SerializeField, HideInInspector] private GameObject generatedRoot;
        [SerializeField, HideInInspector] private RoadTerrainExcavationSnapshot excavationSnapshot;

        public RoadSection Section { get => section; set => section = value; }
        public RoadStructureKind Kind { get => kind; set => kind = value; }
        public float StartStation { get => startStation; set => startStation = Mathf.Max(0f, value); }
        public float EndStation { get => endStation; set => endStation = Mathf.Max(0f, value); }
        public RoadBridgeKit BridgeKit { get => bridgeKit; set => bridgeKit = value; }
        public RoadTunnelKit TunnelKit { get => tunnelKit; set => tunnelKit = value; }
        public RoadBridgeCutEnds BridgeCutEnds { get => bridgeCutEnds; set => bridgeCutEnds = value; }
        public string StableId => EnsureStableId();
        public RoadTerrainExcavationSettings Excavation => excavation ?? (excavation = new RoadTerrainExcavationSettings());
        public RoadBridgeSupportSettings BridgeSupportSettings => bridgeSupportSettings ?? (bridgeSupportSettings = new RoadBridgeSupportSettings());
        public GameObject GeneratedRoot => generatedRoot;
        public RoadTerrainExcavationSnapshot ExcavationSnapshot => excavationSnapshot;

        public RoadSection EffectiveSection => section != null ? section : GetComponent<RoadSection>();

        public bool TryGetEffectiveStations(out float start, out float end, out string reason)
        {
            start = 0f;
            end = 0f;
            if (!IsFinite(startStation) || !IsFinite(endStation))
            {
                reason = "Structure stations must be finite values.";
                return false;
            }
            if (!Enum.IsDefined(typeof(RoadStructureKind), kind))
            {
                reason = "Select a valid bridge or tunnel structure kind.";
                return false;
            }
            if (!Enum.IsDefined(typeof(RoadBridgeCutEnds), bridgeCutEnds))
            {
                reason = "Select a valid bridge cut ends value (None, Start, End or Both).";
                return false;
            }
            if (kind == RoadStructureKind.Tunnel && bridgeCutEnds != RoadBridgeCutEnds.None)
            {
                reason = "Cut ends only apply to bridge spans. Set Bridge Cut Ends to None or change the structure kind to Bridge.";
                return false;
            }
            RoadSection road = EffectiveSection;
            if (road == null)
            {
                reason = "Assign a RoadSection to this structure span.";
                return false;
            }

            float length = road.PathLength;
            if (!IsFinite(length) || length <= 0.001f)
            {
                reason = "The road path must have a finite, positive horizontal length.";
                return false;
            }

            start = Mathf.Clamp(startStation, 0f, length);
            end = Mathf.Clamp(endStation, 0f, length);
            if (end - start <= 0.1f)
            {
                reason = "The structure span must be at least 0.1 m long and fit inside the road path.";
                return false;
            }

            if (kind == RoadStructureKind.Bridge && bridgeKit == null)
            {
                reason = "Assign a RoadBridgeKit before building this bridge.";
                return false;
            }
            if (kind == RoadStructureKind.Tunnel && tunnelKit == null)
            {
                reason = "Assign a RoadTunnelKit before building this tunnel.";
                return false;
            }

            reason = null;
            return true;
        }

        /// <summary>Called only by editor build tooling after a successful build transaction.</summary>
        public void SetEditorBuildState(GameObject root, RoadTerrainExcavationSnapshot snapshot)
        {
            generatedRoot = root;
            excavationSnapshot = snapshot;
        }

        /// <summary>Called only by editor tooling when structure geometry is removed/restored.</summary>
        public void ClearEditorBuildState()
        {
            generatedRoot = null;
            excavationSnapshot = null;
        }

        private string EnsureStableId()
        {
            if (string.IsNullOrEmpty(stableId))
                stableId = Guid.NewGuid().ToString("N");
            return stableId;
        }

        internal string EnsureUniqueStableId(HashSet<string> usedIds)
        {
            string id = EnsureStableId();
            if (usedIds.Add(id))
                return id;

            do
            {
                stableId = Guid.NewGuid().ToString("N");
            }
            while (!usedIds.Add(stableId));
            return stableId;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
