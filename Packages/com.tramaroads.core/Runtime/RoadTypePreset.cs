using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    public enum RoadTrafficLayout
    {
        [Tooltip("Lane directions stay unspecified, as in roads created before lane graphs.")]
        TwoWayUnspecified,
        [Tooltip("Every lane travels toward increasing station (one carriageway of a highway).")]
        OneWay
    }

    /// <summary>
    /// Reusable road type: lanes, sidewalks, markings and optional materials. Applying it never
    /// changes a section's alignment, transform, features or identity.
    /// </summary>
    [CreateAssetMenu(menuName = "Trama Roads/Road Type Preset", fileName = "RoadTypePreset")]
    public sealed class RoadTypePreset : ScriptableObject
    {
        [Tooltip("Name shown in the Road Builder.")]
        public string displayName = "Road type";
        [Range(1, 12)] public int laneCount = 2;
        [Min(2f)] public float laneWidth = 3.2f;
        [Min(0f)] public float leftSidewalkWidth = 2f;
        [Min(0f)] public float rightSidewalkWidth = 2f;
        public RoadTrafficLayout trafficLayout = RoadTrafficLayout.TwoWayUnspecified;
        public CenterLineStyle centerLine = CenterLineStyle.Dashed;
        public RoadLineColor centerLineColor = RoadLineColor.Yellow;
        public bool laneDividerLines = true;
        public bool edgeLines;
        [Tooltip("Dirt tint applied to the asphalt preview (0 = clean).")]
        [Range(0f, 1f)] public float dirtAmount;
        [Tooltip("Generate colliders for carriageway, sidewalks and curbs.")]
        public bool generateColliders = true;

        [Header("Optional materials (empty keeps the current or default material)")]
        public Material asphaltMaterial;
        public Material sidewalkMaterial;
        public Material curbMaterial;
        public Material whiteMarkingMaterial;
        public Material yellowMarkingMaterial;
        public RoadSurfaceProfile surfaceProfile;

        public float CarriagewayWidth => Mathf.Clamp(laneCount, 1, 12) * Mathf.Max(2f, laneWidth);
        public float TotalWidth => CarriagewayWidth + Mathf.Max(0f, leftSidewalkWidth) + Mathf.Max(0f, rightSidewalkWidth);

        /// <summary>Copies the cross-section and markings into <paramref name="section"/>.</summary>
        public void ApplyTo(RoadSection section)
        {
            if (section == null)
                return;
            section.laneCount = Mathf.Clamp(laneCount, 1, 12);
            section.laneWidth = Mathf.Max(2f, laneWidth);
            section.leftSidewalkWidth = Mathf.Max(0f, leftSidewalkWidth);
            section.rightSidewalkWidth = Mathf.Max(0f, rightSidewalkWidth);
            section.centerLine = centerLine;
            section.centerLineColor = centerLineColor;
            section.laneDividerLines = laneDividerLines;
            section.edgeLines = edgeLines;
            section.dirtAmount = dirtAmount;
            if (section.crossSection == null)
                section.crossSection = new RoadCrossSectionProfile();
            section.crossSection.directions = BuildDirections(section.laneCount, RoadLaneDirection.IncreasingStation);
            if (section.crossSection.keys != null)
                foreach (RoadCrossSectionKey key in section.crossSection.keys)
                    if (key != null) key.laneWidth = section.laneWidth;
            if (asphaltMaterial != null) section.asphaltMaterial = asphaltMaterial;
            if (sidewalkMaterial != null) section.sidewalkMaterial = sidewalkMaterial;
            if (curbMaterial != null) section.curbMaterial = curbMaterial;
            if (whiteMarkingMaterial != null) section.whiteMarkingMaterial = whiteMarkingMaterial;
            if (yellowMarkingMaterial != null) section.yellowMarkingMaterial = yellowMarkingMaterial;
            if (surfaceProfile != null) section.surfaceProfile = surfaceProfile;
        }

        /// <summary>Lane directions for this layout; empty for two-way roads with unspecified lanes.</summary>
        public List<RoadLaneDirection> BuildDirections(int lanes, RoadLaneDirection oneWayDirection)
        {
            var directions = new List<RoadLaneDirection>();
            if (trafficLayout == RoadTrafficLayout.OneWay)
                for (int i = 0; i < lanes; i++)
                    directions.Add(oneWayDirection);
            return directions;
        }

        public void CopyFrom(RoadTypePreset other)
        {
            if (other == null)
                return;
            displayName = other.displayName;
            laneCount = other.laneCount;
            laneWidth = other.laneWidth;
            leftSidewalkWidth = other.leftSidewalkWidth;
            rightSidewalkWidth = other.rightSidewalkWidth;
            trafficLayout = other.trafficLayout;
            centerLine = other.centerLine;
            centerLineColor = other.centerLineColor;
            laneDividerLines = other.laneDividerLines;
            edgeLines = other.edgeLines;
            dirtAmount = other.dirtAmount;
            generateColliders = other.generateColliders;
            asphaltMaterial = other.asphaltMaterial;
            sidewalkMaterial = other.sidewalkMaterial;
            curbMaterial = other.curbMaterial;
            whiteMarkingMaterial = other.whiteMarkingMaterial;
            yellowMarkingMaterial = other.yellowMarkingMaterial;
            surfaceProfile = other.surfaceProfile;
        }
    }
}
