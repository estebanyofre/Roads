using UnityEngine;

namespace TramaRoads
{
    public enum RoadTunnelStyle
    {
        Box,
        CutAndCover,
        Arched
    }

    public enum RoadTunnelTechnicalExitSide
    {
        Both,
        Left,
        Right
    }

    /// <summary>Procedural tunnel proportions and materials. Dimensions are metres.</summary>
    [CreateAssetMenu(menuName = "Trama Roads/Structures/Tunnel Kit", fileName = "RoadTunnelKit")]
    public sealed class RoadTunnelKit : ScriptableObject
    {
        public RoadTunnelStyle style = RoadTunnelStyle.Box;
        [Min(0.25f)] public float shellThickness = 0.55f;
        [Min(2f)] public float clearHeight = 5.2f;
        [Min(0f)] public float sideClearance = 0.7f;
        [Min(0.3f)] public float serviceWalkWidth = 0.8f;
        [Min(0.05f)] public float serviceWalkHeight = 0.22f;
        [Min(1f)] public float moduleLength = 6f;
        [Min(0f)] public float portalFrameDepth = 1.1f;
        [Min(0f)] public float lightSpacing = 9f;
        [Min(0.1f)] public float lightHousingWidth = 0.35f;
        [Min(2f)] public float ventSpacing = 30f;
        [Min(0.1f)] public float ventHousingWidth = 1.2f;
        [Min(0.1f)] public float ventHousingHeight = 0.8f;
        [Min(0.1f)] public float ventHousingDepth = 1.2f;
        [Min(0f)] public float ventMinimumHeadroom = 4.2f;
        [Min(2f)] public float technicalExitSpacing = 40f;
        [Tooltip("Left and right are viewed while travelling from station 0 toward increasing stations.")]
        public RoadTunnelTechnicalExitSide technicalExitSide = RoadTunnelTechnicalExitSide.Both;
        [Min(0.2f)] public float technicalExitWidth = 1.2f;
        [Min(0.2f)] public float technicalExitHeight = 2.2f;
        [Min(0.04f)] public float technicalExitDepth = 0.3f;
        [Min(0.04f)] public float technicalExitFrameWidth = 0.12f;
        [Tooltip("Screen-relative height where the detailed tunnel switches to its proxy; the proxy remains active until frustum culling.")]
        [Range(0.01f, 0.8f)] public float lod1ScreenRelativeHeight = 0.12f;
        [Header("Optional modular models")]
        public GameObject boxModulePrefab;
        public GameObject cutCoverModulePrefab;
        public GameObject archedModulePrefab;
        public GameObject serviceWalkPrefab;
        public GameObject lightHousingPrefab;
        public GameObject ventHousingPrefab;
        [Tooltip("Closed visual access panel only; it does not create an evacuation corridor.")]
        public GameObject technicalExitPrefab;
        public bool buildPortalFrames = true;
        public bool buildServiceWalks = true;
        public bool buildLightHousings = true;
        public bool buildVentHousings;
        public bool buildTechnicalExits;
        public Material concreteMaterial;
        public Material liningMaterial;
        public Material portalMaterial;
        public Material lightMaterial;

        public RoadTunnelKit ApplyPreset(RoadTunnelStyle preset)
        {
            RoadStructurePresets.Apply(this, preset);
            return this;
        }
    }
}
