using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    /// <summary>
    /// Reusable station sampler for a road's horizontal alignment, elevation profile and fixed
    /// reference plane. Local evaluation is useful to mesh builders; Evaluate transforms the
    /// resulting frame into world space.
    /// </summary>
    public readonly struct RoadPathSampler
    {
        private const float StationTolerance = 0.0001f;
        private const int MaximumGradeValidationDepth = 24;

        private readonly float pathLength;
        private readonly bool usesCircularCurve;
        private readonly float curveRadius;
        private readonly float curveAngleRadians;
        private readonly RoadVerticalProfile verticalProfile;
        private readonly Vector3 localReferencePlaneNormal;
        private readonly RoadAlignment alignment;
        private readonly RoadCrossSectionProfile crossSection;

        /// <param name="referencePlaneNormalInLocalSpace">
        /// Upward plane normal expressed in the section's yaw-only local frame.
        /// </param>
        public RoadPathSampler(float pathLength, RoadSectionShape shape, float curveRadius,
            float curveAngleDegrees, RoadVerticalProfile verticalProfile,
            Vector3 referencePlaneNormalInLocalSpace, RoadAlignment alignment = null,
            RoadCrossSectionProfile crossSection = null)
        {
            this.pathLength = pathLength;
            this.alignment = alignment;
            this.crossSection = crossSection;
            usesCircularCurve = shape == RoadSectionShape.CircularCurve &&
                                Mathf.Abs(curveAngleDegrees) >= 0.1f;
            this.curveRadius = Mathf.Max(0.5f, curveRadius);
            curveAngleRadians = Mathf.Clamp(curveAngleDegrees, -170f, 170f) * Mathf.Deg2Rad;
            this.verticalProfile = verticalProfile;
            localReferencePlaneNormal = referencePlaneNormalInLocalSpace.sqrMagnitude > 0.000001f
                ? referencePlaneNormalInLocalSpace.normalized
                : Vector3.up;
        }

        public float PathLength => pathLength;

        /// <summary>Evaluates a local-space sample while preserving RoadSection station semantics.</summary>
        public RoadPathSample EvaluateLocal(float station)
        {
            EvaluateLocalFrame(station, out Vector3 position, out Vector3 tangent,
                out Vector3 lateral, out Vector3 normal, out float gradeRatio);
            return new RoadPathSample(Mathf.Clamp(station, 0f, pathLength), position,
                tangent, lateral, normal, gradeRatio * 100f);
        }

        public RoadPathSample Evaluate(Transform sectionTransform, float station)
        {
            RoadPathSample local = EvaluateLocal(station);
            Quaternion rotation = sectionTransform.rotation;
            return new RoadPathSample(local.Station, sectionTransform.TransformPoint(local.Position),
                rotation * local.Tangent, rotation * local.Lateral, rotation * local.Normal,
                local.GradePercent);
        }

        public void EvaluateLocalFrame(float station, out Vector3 position, out Vector3 tangent,
            out Vector3 lateral, out Vector3 normal, out float gradeRatio)
        {
            float clampedStation = Mathf.Clamp(station, 0f, pathLength);
            GetHorizontalPathFrame(clampedStation, out Vector3 horizontalPosition,
                out Quaternion horizontalRotation);
            EvaluateVertical(clampedStation, out float profileElevation, out float profileGrade);

            Vector2 gradient = GetReferencePlaneGradient();
            Vector3 heading = horizontalRotation * Vector3.forward;
            gradeRatio = Vector2.Dot(gradient, new Vector2(heading.x, heading.z)) + profileGrade;
            float planeElevation = gradient.x * horizontalPosition.x +
                                   gradient.y * horizontalPosition.z;
            position = horizontalPosition + Vector3.up * (planeElevation + profileElevation);
            tangent = new Vector3(heading.x, gradeRatio, heading.z).normalized;
            normal = new Vector3(
                -gradient.x - profileGrade * heading.x,
                1f,
                -gradient.y - profileGrade * heading.z).normalized;
            lateral = Vector3.Cross(normal, tangent).normalized;
            if (crossSection != null && crossSection.HasKeys)
            {
                float bank = crossSection.Evaluate(clampedStation, 1, 3f).BankDegrees;
                Quaternion roll = Quaternion.AngleAxis(bank, tangent);
                lateral = roll * lateral;
                normal = roll * normal;
            }
        }

        public void GetHorizontalPathFrame(float station, out Vector3 position, out Quaternion rotation)
        {
            float clampedDistance = Mathf.Clamp(station, 0f, pathLength);
            if (alignment != null)
            {
                alignment.Evaluate(clampedDistance, out position, out rotation);
                return;
            }
            if (!usesCircularCurve)
            {
                position = new Vector3(0f, 0f, clampedDistance);
                rotation = Quaternion.identity;
                return;
            }

            float direction = Mathf.Sign(curveAngleRadians);
            float progress = pathLength > 0.0001f ? clampedDistance / pathLength : 0f;
            float absoluteAngle = Mathf.Abs(curveAngleRadians) * progress;
            position = new Vector3(
                direction * curveRadius * (1f - Mathf.Cos(absoluteAngle)),
                0f,
                curveRadius * Mathf.Sin(absoluteAngle));
            rotation = Quaternion.Euler(0f, curveAngleRadians * progress * Mathf.Rad2Deg, 0f);
        }

        public int GetSampleCount(float start, float end)
        {
            float span = Mathf.Max(0f, end - start);
            int byDistance = usesCircularCurve || alignment != null || (crossSection != null && crossSection.HasKeys)
                ? Mathf.CeilToInt(span / 2f) : 1;
            int byAngle = usesCircularCurve
                ? Mathf.CeilToInt(span / curveRadius / (5f * Mathf.Deg2Rad))
                : 1;
            int byVerticalProfile = verticalProfile != null && !verticalProfile.IsFlat
                ? Mathf.CeilToInt(span)
                : 1;
            if (alignment != null)
            {
                // <=1 cm chord error at the largest curvature, shared by every consumer.
                float k = alignment.MaximumCurvature;
                if (k > 0f) byAngle = Mathf.CeilToInt(span / Mathf.Sqrt(0.08f / k));
            }
            return Mathf.Clamp(Mathf.Max(1, Mathf.Max(byVerticalProfile, Mathf.Max(byDistance, byAngle))),
                1, 8192);
        }

        public float[] GetSampleStations(float start, float end)
        {
            int intervals = GetSampleCount(start, end);
            var stations = new List<float>(intervals + 2);
            for (int i = 0; i <= intervals; i++)
                stations.Add(Mathf.Lerp(start, end, i / (float)intervals));

            if (verticalProfile != null && verticalProfile.keys != null)
            {
                foreach (RoadVerticalKey key in verticalProfile.keys)
                {
                    if (key != null && IsFinite(key.station) && key.station > start + StationTolerance &&
                        key.station < end - StationTolerance)
                        stations.Add(key.station);
                }
            }

            if (crossSection != null && crossSection.keys != null)
                foreach (var key in crossSection.keys)
                    if (key != null && key.station > start + StationTolerance && key.station < end - StationTolerance)
                        stations.Add(key.station);

            stations.Sort();
            var uniqueStations = new List<float>(stations.Count);
            foreach (float sampleStation in stations)
            {
                if (uniqueStations.Count == 0 ||
                    sampleStation - uniqueStations[uniqueStations.Count - 1] > StationTolerance)
                    uniqueStations.Add(sampleStation);
            }
            return uniqueStations.ToArray();
        }

        public float CalculateSpatialLength()
        {
            if (pathLength <= 0f)
                return 0f;
            Vector2 gradient = GetReferencePlaneGradient();
            if (gradient.sqrMagnitude <= 0.0000001f &&
                (verticalProfile == null || verticalProfile.IsFlat))
                return pathLength;

            var boundaries = new List<float> { 0f, pathLength };
            if (verticalProfile != null && verticalProfile.keys != null)
            {
                foreach (RoadVerticalKey key in verticalProfile.keys)
                {
                    if (key != null && IsFinite(key.station) && key.station > 0f && key.station < pathLength)
                        boundaries.Add(key.station);
                }
            }
            boundaries.Sort();

            float spatialLength = 0f;
            for (int boundary = 0; boundary + 1 < boundaries.Count; boundary++)
            {
                float start = boundaries[boundary];
                float end = boundaries[boundary + 1];
                float span = end - start;
                if (span <= StationTolerance)
                    continue;
                int intervals = Mathf.Max(2, Mathf.CeilToInt(span / 0.5f));
                if ((intervals & 1) != 0)
                    intervals++;
                float step = span / intervals;
                float weightedSum = 0f;
                for (int i = 0; i <= intervals; i++)
                {
                    EvaluateLocalFrame(start + step * i, out _, out _, out _, out _, out float grade);
                    float speed = Mathf.Sqrt(1f + grade * grade);
                    weightedSum += (i == 0 || i == intervals) ? speed : (i % 2 == 0 ? 2f : 4f) * speed;
                }
                spatialLength += weightedSum * step / 3f;
            }
            return spatialLength;
        }

        /// <summary>
        /// Ensures the combined reference-plane and profile grade stays within the section limit.
        /// The profile validator separately checks each Hermite segment's exact extrema.
        /// </summary>
        public bool TryValidateTotalGrade(float maximumGradePercent, out string error)
        {
            return TryValidateTotalGrade(maximumGradePercent, false, out error);
        }

        /// <summary>
        /// Ensures the combined grade stays below a limit. When rejectAtLimit is true, a sample
        /// that reaches the limit is rejected. RoadSection uses an inclusive 20% ceiling.
        /// </summary>
        public bool TryValidateTotalGrade(float maximumGradePercent, bool rejectAtLimit, out string error)
        {
            error = null;
            if (!IsFinite(pathLength) || pathLength <= 0f || !IsFinite(maximumGradePercent) ||
                maximumGradePercent <= 0f)
            {
                error = "The path sampler needs a finite path length and positive grade limit.";
                return false;
            }

            var boundaries = new List<float> { 0f, pathLength };
            if (verticalProfile != null && verticalProfile.keys != null)
            {
                foreach (RoadVerticalKey key in verticalProfile.keys)
                {
                    if (key != null && IsFinite(key.station) && key.station > 0f && key.station < pathLength)
                        boundaries.Add(key.station);
                }
            }
            boundaries.Sort();

            Vector2 gradient = GetReferencePlaneGradient();
            float curveGradeDerivativeBound = alignment != null
                ? gradient.magnitude * alignment.MaximumCurvature * 100f : usesCircularCurve
                ? gradient.magnitude / curveRadius * 100f
                : 0f;
            for (int i = 0; i + 1 < boundaries.Count; i++)
            {
                float profileGradeDerivativeBound = verticalProfile != null
                    ? verticalProfile.GetMaximumGradeDerivativePercent(
                        boundaries[i], boundaries[i + 1], pathLength)
                    : 0f;
                if (!TryValidateGradeInterval(boundaries[i], boundaries[i + 1], maximumGradePercent,
                        curveGradeDerivativeBound, profileGradeDerivativeBound, rejectAtLimit, 0, out error))
                    return false;
            }
            return true;
        }

        private bool TryValidateGradeInterval(float start, float end, float maximumGradePercent,
            float curveGradeDerivativeBound, float profileGradeDerivativeBound, bool rejectAtLimit, int depth,
            out string error)
        {
            float midpoint = (start + end) * 0.5f;
            float startGrade = GetGradePercent(start);
            float midpointGrade = GetGradePercent(midpoint);
            float endGrade = GetGradePercent(end);
            float sampledMaximum = Mathf.Max(Mathf.Abs(startGrade),
                Mathf.Max(Mathf.Abs(midpointGrade), Mathf.Abs(endGrade)));
            bool sampledLimitReached = rejectAtLimit
                ? sampledMaximum >= maximumGradePercent - 0.000001f
                : sampledMaximum > maximumGradePercent + 0.001f;
            if (sampledLimitReached)
            {
                float failingStation = Mathf.Abs(startGrade) >= Mathf.Abs(midpointGrade) &&
                                      Mathf.Abs(startGrade) >= Mathf.Abs(endGrade)
                    ? start
                    : Mathf.Abs(midpointGrade) >= Mathf.Abs(endGrade) ? midpoint : end;
                error = "Combined reference-plane and vertical-profile grade " +
                        (rejectAtLimit ? "reaches or exceeds " : "exceeds ") +
                        maximumGradePercent.ToString("0.#") + "% near station " +
                        failingStation.ToString("0.###") + " m.";
                return false;
            }

            float derivativeBound = profileGradeDerivativeBound + curveGradeDerivativeBound;
            float unsampledMaximumBound = sampledMaximum + derivativeBound * (end - start) * 0.25f;
            bool intervalCertified = rejectAtLimit
                ? unsampledMaximumBound < maximumGradePercent - 0.000001f
                : unsampledMaximumBound <= maximumGradePercent + 0.001f;
            if (intervalCertified)
            {
                error = null;
                return true;
            }

            if (depth >= MaximumGradeValidationDepth || end - start <= 0.000001f)
            {
                error = "Combined reference-plane and vertical-profile grade could not be certified " +
                        (rejectAtLimit ? "strictly below " : "within ") +
                        maximumGradePercent.ToString("0.#") + "% near station " +
                        midpoint.ToString("0.###") + " m.";
                return false;
            }

            return TryValidateGradeInterval(start, midpoint, maximumGradePercent,
                       curveGradeDerivativeBound, profileGradeDerivativeBound, rejectAtLimit, depth + 1, out error) &&
                   TryValidateGradeInterval(midpoint, end, maximumGradePercent,
                       curveGradeDerivativeBound, profileGradeDerivativeBound, rejectAtLimit, depth + 1, out error);
        }

        private float GetGradePercent(float station)
        {
            EvaluateLocalFrame(station, out _, out _, out _, out _, out float gradeRatio);
            return gradeRatio * 100f;
        }

        private Vector2 GetReferencePlaneGradient()
        {
            float up = localReferencePlaneNormal.y;
            if (up <= 0.0001f)
                return Vector2.zero;
            return new Vector2(-localReferencePlaneNormal.x / up, -localReferencePlaneNormal.z / up);
        }

        private void EvaluateVertical(float station, out float elevation, out float gradeRatio)
        {
            if (verticalProfile == null)
            {
                elevation = 0f;
                gradeRatio = 0f;
                return;
            }
            verticalProfile.Evaluate(station, pathLength, out elevation, out float gradePercent);
            gradeRatio = gradePercent * 0.01f;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
