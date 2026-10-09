using TramaRoads;
using UnityEngine;

namespace TramaRoads.WorkspaceAcceptance
{
    // Synthetic wheel input for controlled QA, not a vehicle physics integration.
    public sealed class RoadVfxBenchmarkDriver : MonoBehaviour
    {
        public RoadVfxController[] controllers;
        private void Update()
        {
            if (controllers == null) return;
            foreach (RoadVfxController controller in controllers)
            {
                if (controller == null || controller.section == null) continue;
                RoadSection road = controller.section;
                float station = 3f + (Time.time * 12f) % Mathf.Max(1f, road.PathLength - 6f);
                RoadPathSample sample = road.EvaluatePath(station);
                controller.EmitWheelContact(0, station, road.RoadWidth * .22f, sample.Tangent * 12f);
                controller.EmitWheelContact(1, station, road.RoadWidth * -.22f, sample.Tangent * 12f);
            }
        }
    }
}
