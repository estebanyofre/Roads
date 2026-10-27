using UnityEngine;

namespace TramaRoads
{
    /// <summary>Named, conservative low-poly starting points for the procedural kits.</summary>
    public static class RoadStructurePresets
    {
        public static RoadBridgeKit CreateBridge(RoadBridgeStyle style)
        {
            RoadBridgeKit kit = ScriptableObject.CreateInstance<RoadBridgeKit>();
            kit.name = style + " Road Bridge Kit";
            return Apply(kit, style);
        }

        public static RoadTunnelKit CreateTunnel(RoadTunnelStyle style)
        {
            RoadTunnelKit kit = ScriptableObject.CreateInstance<RoadTunnelKit>();
            kit.name = style + " Road Tunnel Kit";
            return Apply(kit, style);
        }

        public static RoadBridgeKit Apply(RoadBridgeKit kit, RoadBridgeStyle style)
        {
            if (kit == null) return null;
            kit.style = style;
            kit.deckThickness = 0.8f;
            kit.deckOverhang = 0.55f;
            kit.moduleLength = 8f;
            kit.expansionJointSpacing = 24f;
            kit.barrierHeight = 1.05f;
            kit.barrierWidth = 0.28f;
            kit.supportSpacing = 18f;
            kit.pierWidth = 1.2f;
            kit.pierDepth = 1.1f;
            kit.bearingHeight = 0.25f;
            kit.abutmentLength = 2.5f;
            kit.drainSpacing = 8f;
            kit.minimumPierLength = 1.5f;
            kit.lod1ScreenRelativeHeight = 0.12f;
            kit.rubbleMaterial = null;
            kit.rebarMaterial = null;
            kit.cutRubbleAmount = 0.6f;

            switch (style)
            {
                case RoadBridgeStyle.PrecastGirder:
                    kit.deckThickness = 0.55f;
                    kit.moduleLength = 12f;
                    kit.supportSpacing = 24f;
                    kit.pierDepth = 1.35f;
                    break;
                case RoadBridgeStyle.SteelThrough:
                    kit.deckThickness = 0.35f;
                    kit.deckOverhang = 0.35f;
                    kit.barrierHeight = 1.25f;
                    kit.moduleLength = 10f;
                    kit.supportSpacing = 30f;
                    break;
                case RoadBridgeStyle.Viaduct:
                    kit.deckThickness = 0.7f;
                    kit.moduleLength = 7f;
                    kit.supportSpacing = 14f;
                    kit.pierWidth = 1.45f;
                    kit.minimumPierLength = 2f;
                    break;
            }
            return kit;
        }

        public static RoadTunnelKit Apply(RoadTunnelKit kit, RoadTunnelStyle style)
        {
            if (kit == null) return null;
            kit.style = style;
            kit.shellThickness = 0.55f;
            kit.clearHeight = 5.2f;
            kit.sideClearance = 0.7f;
            kit.serviceWalkWidth = 0.8f;
            kit.serviceWalkHeight = 0.22f;
            kit.moduleLength = 6f;
            kit.portalFrameDepth = 1.1f;
            kit.lightSpacing = 9f;
            kit.lightHousingWidth = 0.35f;
            kit.technicalExitSpacing = 40f;
            kit.technicalExitSide = RoadTunnelTechnicalExitSide.Both;
            kit.technicalExitWidth = 1.2f;
            kit.technicalExitHeight = 2.2f;
            kit.technicalExitDepth = 0.3f;
            kit.technicalExitFrameWidth = 0.12f;
            kit.lod1ScreenRelativeHeight = 0.12f;
            kit.buildPortalFrames = true;
            kit.buildServiceWalks = true;
            kit.buildLightHousings = true;
            kit.buildTechnicalExits = false;

            switch (style)
            {
                case RoadTunnelStyle.CutAndCover:
                    kit.shellThickness = 0.75f;
                    kit.moduleLength = 5f;
                    kit.clearHeight = 5.5f;
                    break;
                case RoadTunnelStyle.Arched:
                    kit.shellThickness = 0.65f;
                    kit.clearHeight = 5.8f;
                    kit.moduleLength = 4f;
                    kit.sideClearance = 0.85f;
                    break;
            }
            return kit;
        }
    }
}
