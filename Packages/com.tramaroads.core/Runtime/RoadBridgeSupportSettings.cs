using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    /// <summary>Scene-level support placement and clearance controls for one bridge span.</summary>
    [Serializable]
    public sealed class RoadBridgeSupportSettings
    {
        [Tooltip("Empty uses the bridge kit's automatic support spacing. Values are road stations in metres.")]
        public List<float> manualStations = new List<float>();
        [Tooltip("Any support whose centre falls inside one of these world-space bounds is omitted.")]
        public List<Bounds> worldExclusionZones = new List<Bounds>();
        [Tooltip("Optional scene collider used as the support base and lower-surface clearance reference.")]
        public Collider baseSurface;
        [Tooltip("World-space base elevation used when neither the selected collider nor a terrain is available.")]
        public float fallbackBaseElevation;
        [Min(0f), Tooltip("Warn when the measured vertical gap from bridge soffit to base surface is smaller.")]
        public float minimumClearance = 5.5f;
    }
}
