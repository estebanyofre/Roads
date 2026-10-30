using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    /// <summary>
    /// Editor authoring data for a drawn road: the control polyline that generates the section's
    /// composite alignment and vertical profile. It has no runtime behaviour; the generated
    /// alignment on <see cref="RoadSection"/> remains the source of geometry.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RoadSection))]
    [AddComponentMenu("Trama Roads/Road Path Authoring")]
    public sealed class RoadPathAuthoring : MonoBehaviour
    {
        [Tooltip("Control points in this object's local space. The road passes through the first and last points and rounds every interior corner.")]
        public List<Vector3> localPoints = new List<Vector3>();
        [Tooltip("Requested radius of the arc at each interior corner, in metres. Tight corners reduce it so consecutive curves fit.")]
        [Min(1f)] public float cornerRadius = 40f;
        [Tooltip("Clothoid easement length on each side of every arc, in metres. Zero uses a short automatic transition.")]
        [Min(0f)] public float transitionLength;
        [Tooltip("When enabled, point heights follow the stored Y values. Otherwise the road stays level with the first point.")]
        public bool useHeights = true;
        [Tooltip("Optional fixed direction of travel at the first point (world space). Zero leaves it free.")]
        public Vector3 startHeading;
        [Tooltip("Optional fixed direction of travel at the last point (world space). Zero leaves it free.")]
        public Vector3 endHeading;
        [Tooltip("Grade at the first point, in percent, used when Start Heading is fixed.")]
        public float startGradePercent;
        [Tooltip("Grade at the last point, in percent, used when End Heading is fixed.")]
        public float endGradePercent;

        public RoadSection Section => GetComponent<RoadSection>();

        public Vector3 GetWorldPoint(int index) => transform.TransformPoint(localPoints[index]);

        public List<Vector3> GetWorldPoints()
        {
            var points = new List<Vector3>(localPoints.Count);
            foreach (Vector3 point in localPoints)
                points.Add(transform.TransformPoint(point));
            return points;
        }

        public void SetWorldPoints(IList<Vector3> worldPoints)
        {
            localPoints.Clear();
            foreach (Vector3 point in worldPoints)
                localPoints.Add(transform.InverseTransformPoint(point));
        }
    }
}
