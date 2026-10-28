using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    public enum RoadLaneDirection { Unspecified, IncreasingStation, DecreasingStation }

    [Serializable]
    public sealed class RoadCrossSectionKey
    {
        [Min(0f)] public float station;
        [Min(2f)] public float laneWidth = 3.5f;
        [Min(0f)] public float leftShoulder;
        [Min(0f)] public float rightShoulder;
        [Range(-12f, 12f)] public float bankDegrees;
    }

    public readonly struct RoadCrossSectionSample
    {
        public readonly int LaneCount;
        public readonly float LaneWidth, LeftShoulder, RightShoulder, BankDegrees;
        public float CarriagewayWidth => LaneCount * LaneWidth;
        public float LeftEdge => -CarriagewayWidth * 0.5f - LeftShoulder;
        public float RightEdge => CarriagewayWidth * 0.5f + RightShoulder;
        public RoadCrossSectionSample(int lanes, float width, float left, float right, float bank)
        { LaneCount = lanes; LaneWidth = width; LeftShoulder = left; RightShoulder = right; BankDegrees = bank; }
    }

    [Serializable]
    public sealed class RoadCrossSectionProfile
    {
        public List<RoadCrossSectionKey> keys = new List<RoadCrossSectionKey>();
        [Tooltip("Left to right looking toward increasing station. Empty keeps legacy lane directions unspecified.")]
        public List<RoadLaneDirection> directions = new List<RoadLaneDirection>();
        public bool HasKeys => keys != null && keys.Count > 0;
        public RoadCrossSectionSample Evaluate(float station, int lanes, float nominalWidth)
        {
            if (!HasKeys) return new RoadCrossSectionSample(lanes, nominalWidth, 0, 0, 0);
            RoadCrossSectionKey a = keys[0], b = a;
            for (int i = 1; i < keys.Count; i++) { b = keys[i]; if (station <= b.station) break; a = b; }
            float t = a == b ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.station, b.station, station));
            return new RoadCrossSectionSample(lanes, Mathf.Lerp(a.laneWidth, b.laneWidth, t),
                Mathf.Lerp(a.leftShoulder, b.leftShoulder, t), Mathf.Lerp(a.rightShoulder, b.rightShoulder, t),
                Mathf.Lerp(a.bankDegrees, b.bankDegrees, t));
        }
        public bool TryValidate(float length, int laneCount, out string error)
        {
            error = null;
            if (directions != null && directions.Count != 0 && directions.Count != laneCount)
            { error = "Configure a direction for every lane, or leave all directions unspecified."; return false; }
            if (directions != null) foreach (var direction in directions)
                if (!Enum.IsDefined(typeof(RoadLaneDirection), direction)) { error = "Invalid lane direction."; return false; }
            float previous = -1f;
            if (keys != null) foreach (var k in keys)
            {
                if (k == null || !RoadAlignment.Finite(k.station) || k.station <= previous || k.station > length ||
                    !RoadAlignment.Finite(k.laneWidth) || k.laneWidth < 2f || !RoadAlignment.Finite(k.leftShoulder) ||
                    k.leftShoulder < 0 || !RoadAlignment.Finite(k.rightShoulder) || k.rightShoulder < 0 ||
                    !RoadAlignment.Finite(k.bankDegrees) || Mathf.Abs(k.bankDegrees) > 12f)
                { error = "Cross-section keys need increasing stations inside the section, lane width >= 2 m and bank within +/-12 degrees."; return false; }
                previous = k.station;
            }
            return true;
        }
    }
}
