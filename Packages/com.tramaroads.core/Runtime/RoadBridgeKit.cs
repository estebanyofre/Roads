using UnityEngine;

namespace TramaRoads
{
    public enum RoadBridgeStyle
    {
        Slab,
        PrecastGirder,
        SteelThrough,
        Viaduct
    }

    /// <summary>Procedural bridge proportions and materials. Dimensions are metres.</summary>
    [CreateAssetMenu(menuName = "Trama Roads/Structures/Bridge Kit", fileName = "RoadBridgeKit")]
    public sealed class RoadBridgeKit : ScriptableObject
    {
        public RoadBridgeStyle style = RoadBridgeStyle.Slab;
        [Min(0.2f)] public float deckThickness = 0.8f;
        [Min(0f)] public float deckOverhang = 0.55f;
        [Min(1f)] public float moduleLength = 8f;
        [Min(0f)] public float expansionJointSpacing = 24f;
        [Min(0.1f)] public float barrierHeight = 1.05f;
        [Min(0.08f)] public float barrierWidth = 0.28f;
        [Min(0f)] public float supportSpacing = 18f;
        [Min(0.15f)] public float pierWidth = 1.2f;
        [Min(0.1f)] public float pierDepth = 1.1f;
        [Min(0f)] public float bearingHeight = 0.25f;
        [Min(0f)] public float abutmentLength = 2.5f;
        [Min(0f)] public float drainSpacing = 8f;
        [Min(0f)] public float minimumPierLength = 1.5f;
        [Tooltip("Screen-relative height where the detailed bridge switches to its proxy; the proxy remains active until frustum culling.")]
        [Range(0.01f, 0.8f)] public float lod1ScreenRelativeHeight = 0.12f;
        [Header("Optional modular models")]
        public GameObject deckModulePrefab;
        public GameObject barrierModulePrefab;
        public GameObject railingModulePrefab;
        public GameObject precastGirderPrefab;
        public GameObject steelGirderPrefab;
        public GameObject abutmentPrefab;
        public GameObject pierCapPrefab;
        public GameObject pierPrefab;
        public GameObject bearingPrefab;
        public GameObject expansionJointPrefab;
        public Material concreteMaterial;
        public Material steelMaterial;
        public Material deckMaterial;
        public Material jointMaterial;
        public Material drainMaterial;

        public RoadBridgeKit ApplyPreset(RoadBridgeStyle preset)
        {
            RoadStructurePresets.Apply(this, preset);
            return this;
        }
    }
}
