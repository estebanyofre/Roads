using UnityEngine;

namespace TramaRoads
{
    /// <summary>
    /// Immutable sample of a road centreline. RoadSection.EvaluatePath returns world-space
    /// samples; RoadPathSampler.EvaluateLocal returns the matching local-space frame for mesh
    /// builders. Tangent, lateral and normal are orthonormal. Station is measured along the
    /// horizontal reference path; GradePercent is signed in the direction of increasing station.
    /// </summary>
    public readonly struct RoadPathSample
    {
        public float Station { get; }
        public Vector3 Position { get; }
        public Vector3 Tangent { get; }
        public Vector3 Lateral { get; }
        public Vector3 Normal { get; }
        public float GradePercent { get; }
        public Quaternion Rotation { get; }

        internal RoadPathSample(float station, Vector3 position, Vector3 tangent,
            Vector3 lateral, Vector3 normal, float gradePercent)
        {
            Station = station;
            Position = position;
            Tangent = tangent.normalized;
            Lateral = lateral.normalized;
            Normal = normal.normalized;
            GradePercent = gradePercent;
            Rotation = Quaternion.LookRotation(Tangent, Normal);
        }
    }
}
