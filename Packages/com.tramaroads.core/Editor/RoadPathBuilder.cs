using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads.Editor
{
    /// <summary>Input of <see cref="RoadPathBuilder.TryBuild"/>. Points are world positions.</summary>
    public sealed class RoadPathBuildInput
    {
        public readonly List<Vector3> Points = new List<Vector3>();
        /// <summary>Optional per-point radius override (same indices as <see cref="Points"/>; values &lt;= 0 use CornerRadius).</summary>
        public float[] PointRadii;
        public float CornerRadius = 40f;
        /// <summary>Clothoid length per side. Zero selects a short automatic easement.</summary>
        public float TransitionLength;
        /// <summary>Smallest radius that keeps the road and sidewalks from folding.</summary>
        public float MinimumRadius = 5f;
        public bool UseHeights = true;
        public Vector3? StartHeading;
        public Vector3? EndHeading;
        public float? StartGradePercent;
        public float? EndGradePercent;
    }

    public sealed class RoadPathBuildResult
    {
        public Vector3 Origin;
        public float YawDegrees;
        public RoadAlignment Alignment;
        public RoadVerticalProfile VerticalProfile;
        public float Length;
        public float SmallestRadius = float.PositiveInfinity;
        /// <summary>Horizontal distance between the generated end and the requested last point.</summary>
        public float EndError;
        public float MaximumGradePercent;

        public Quaternion Rotation => Quaternion.Euler(0f, YawDegrees, 0f);

        /// <summary>World position of the centreline at a horizontal station.</summary>
        public Vector3 Evaluate(float station)
        {
            Alignment.Evaluate(station, out Vector3 local, out _);
            float elevation = 0f;
            if (VerticalProfile != null && !VerticalProfile.IsFlat)
                VerticalProfile.Evaluate(station, Length, out elevation, out _);
            return Origin + Rotation * local + Vector3.up * elevation;
        }

        public Vector3 EvaluateRight(float station)
        {
            Alignment.Evaluate(station, out _, out Quaternion rotation);
            return Rotation * (rotation * Vector3.right);
        }
    }

    /// <summary>
    /// Converts a control polyline into a tangent-continuous line/clothoid/arc alignment. Every
    /// interior corner becomes a symmetric clothoid-arc-clothoid curve whose size is reduced
    /// when neighbouring curves would overlap.
    /// </summary>
    public static class RoadPathBuilder
    {
        private const float MinimumPointSpacing = 0.05f;
        private const float StraightThroughDegrees = 0.25f;
        private const float MaximumDeflectionDegrees = 170f;

        public static float MinimumRadiusFor(int laneCount, float laneWidth, float leftSidewalk, float rightSidewalk) =>
            Mathf.Clamp(laneCount, 1, 12) * Mathf.Max(2f, laneWidth) * 0.5f +
            Mathf.Max(0f, Mathf.Max(leftSidewalk, rightSidewalk)) + 0.5f;

        public static bool TryBuild(RoadPathBuildInput input, out RoadPathBuildResult result, out string error)
        {
            result = null;
            error = null;
            if (input == null || input.Points == null)
            {
                error = "No path points.";
                return false;
            }

            // Filter duplicate points and keep the original index for radius overrides.
            var points = new List<Vector3>();
            var radii = new List<float>();
            var isLead = new List<bool>();
            for (int i = 0; i < input.Points.Count; i++)
            {
                Vector3 point = input.Points[i];
                if (!Finite(point))
                {
                    error = "Path point " + i + " is not finite.";
                    return false;
                }
                if (points.Count > 0 && Flat(point - points[points.Count - 1]).magnitude < MinimumPointSpacing)
                    continue;
                points.Add(point);
                float pointRadius = input.PointRadii != null && i < input.PointRadii.Length && input.PointRadii[i] > 0f
                    ? input.PointRadii[i] : input.CornerRadius;
                radii.Add(pointRadius);
                isLead.Add(false);
            }
            if (points.Count < 2)
            {
                error = "Place at least two distinct points.";
                return false;
            }
            if (!input.UseHeights)
                for (int i = 1; i < points.Count; i++)
                    points[i] = new Vector3(points[i].x, points[0].y, points[i].z);

            float defaultRadius = Mathf.Max(0.5f, input.CornerRadius);
            if (input.StartHeading.HasValue && !TryInsertLead(points, radii, isLead, input.StartHeading.Value, true, defaultRadius, out error))
                return false;
            if (input.EndHeading.HasValue && !TryInsertLead(points, radii, isLead, input.EndHeading.Value, false, defaultRadius, out error))
                return false;

            int count = points.Count;
            Vector2 firstDirection = Flat(points[1] - points[0]).normalized;
            float yaw = Mathf.Atan2(firstDirection.x, firstDirection.y) * Mathf.Rad2Deg;
            Quaternion inverse = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f));
            var local = new Vector2[count];
            for (int i = 0; i < count; i++)
                local[i] = Flat(inverse * (points[i] - points[0]));

            var directions = new Vector2[count - 1];
            var lengths = new float[count - 1];
            var headings = new float[count - 1];
            for (int i = 0; i < count - 1; i++)
            {
                Vector2 segment = local[i + 1] - local[i];
                lengths[i] = segment.magnitude;
                directions[i] = segment / lengths[i];
                headings[i] = Mathf.Atan2(directions[i].x, directions[i].y);
            }

            var deflection = new float[count];
            var radius = new float[count];
            var transition = new float[count];
            var tangent = new float[count];
            for (int v = 1; v < count - 1; v++)
            {
                float delta = Mathf.DeltaAngle(headings[v - 1] * Mathf.Rad2Deg, headings[v] * Mathf.Rad2Deg);
                if (Mathf.Abs(delta) < StraightThroughDegrees)
                    continue;
                if (Mathf.Abs(delta) > MaximumDeflectionDegrees)
                {
                    error = "The path turns back on itself at point " + v + " (" + Mathf.Abs(delta).ToString("0") + "°).";
                    return false;
                }
                deflection[v] = delta * Mathf.Deg2Rad;
                radius[v] = Mathf.Max(0.5f, radii[v]);
                float turn = Mathf.Abs(deflection[v]);
                float easement = input.TransitionLength > 0.01f
                    ? input.TransitionLength
                    : Mathf.Max(0.5f, Mathf.Min(0.15f * radius[v], 10f));
                transition[v] = Mathf.Max(0.01f, Mathf.Min(easement, 0.8f * radius[v] * turn));
                tangent[v] = TangentLength(radius[v], transition[v], turn);
            }

            // Shrink curves that do not fit their segments. Scaling R and Ls together scales the
            // whole curve, so the tangent length scales by the same factor.
            var scale = new float[count];
            for (int v = 0; v < count; v++) scale[v] = 1f;
            for (int i = 0; i < count - 1; i++)
            {
                float demand = tangent[i] * scale[i] + tangent[i + 1] * scale[i + 1];
                float available = lengths[i] * 0.999f;
                if (demand <= available || demand <= 0f)
                    continue;
                float factor = available / demand;
                scale[i] *= factor;
                scale[i + 1] *= factor;
            }

            var built = new RoadPathBuildResult
            {
                Origin = points[0],
                YawDegrees = yaw,
                Alignment = new RoadAlignment()
            };
            for (int v = 1; v < count - 1; v++)
            {
                if (deflection[v] == 0f)
                    continue;
                radius[v] *= scale[v];
                transition[v] = Mathf.Max(0.01f, transition[v] * scale[v]);
                tangent[v] *= scale[v];
                if (radius[v] + 0.0001f < input.MinimumRadius)
                {
                    error = "Corner at point " + v + " is too tight: radius " + radius[v].ToString("0.#") +
                            " m is below the " + input.MinimumRadius.ToString("0.#") +
                            " m this road type needs. Move the points apart or reduce the turn.";
                    return false;
                }
                built.SmallestRadius = Mathf.Min(built.SmallestRadius, radius[v]);
            }

            var stations = new float[count];
            Vector2 current = Vector2.zero;
            float station = 0f;
            for (int v = 1; v < count - 1; v++)
            {
                Vector2 incoming = directions[v - 1];
                if (deflection[v] == 0f)
                {
                    float through = Vector2.Dot(local[v] - current, incoming);
                    if (through > 0.01f)
                    {
                        AddElement(built.Alignment, through, 0f, 0f);
                        station += through;
                        current = EndOf(built.Alignment);
                    }
                    stations[v] = station;
                    continue;
                }

                Vector2 tangentPoint = local[v] - incoming * tangent[v];
                float straight = Vector2.Dot(tangentPoint - current, incoming);
                if (straight > 0.01f)
                {
                    AddElement(built.Alignment, straight, 0f, 0f);
                    station += straight;
                }
                float k = Mathf.Sign(deflection[v]) / radius[v];
                float arc = radius[v] * Mathf.Abs(deflection[v]) - transition[v];
                AddElement(built.Alignment, transition[v], 0f, k);
                AddElement(built.Alignment, arc, k, k);
                AddElement(built.Alignment, transition[v], k, 0f);
                stations[v] = station + transition[v] + arc * 0.5f;
                station += 2f * transition[v] + arc;
                current = EndOf(built.Alignment);
            }

            Vector2 last = directions[count - 2];
            float tail = Vector2.Dot(local[count - 1] - current, last);
            if (tail > 0.01f || built.Alignment.elements.Count == 0)
            {
                AddElement(built.Alignment, Mathf.Max(0.01f, tail), 0f, 0f);
                station += Mathf.Max(0.01f, tail);
            }
            if (!built.Alignment.TryValidate(out error))
                return false;

            built.Length = built.Alignment.Length;
            stations[count - 1] = built.Length;
            Vector2 end = EndOf(built.Alignment);
            built.EndError = (end - local[count - 1]).magnitude;

            built.VerticalProfile = BuildVertical(points, isLead, stations, input, built.Length, out float maximumGrade);
            built.MaximumGradePercent = maximumGrade;
            result = built;
            return true;
        }

        /// <summary>Points of a parallel path offset to the left (negative = right) of travel.</summary>
        public static List<Vector3> OffsetPoints(IList<Vector3> points, float leftOffset, out float[] radiusDelta)
        {
            var result = new List<Vector3>(points.Count);
            radiusDelta = new float[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 incoming = i > 0 ? Flat(points[i] - points[i - 1]).normalized : Vector2.zero;
                Vector2 outgoing = i < points.Count - 1 ? Flat(points[i + 1] - points[i]).normalized : Vector2.zero;
                if (incoming == Vector2.zero) incoming = outgoing;
                if (outgoing == Vector2.zero) outgoing = incoming;
                Vector2 leftIn = new Vector2(-incoming.y, incoming.x);
                Vector2 leftOut = new Vector2(-outgoing.y, outgoing.x);
                Vector2 bisector = (leftIn + leftOut).normalized;
                float cosine = Mathf.Max(0.2f, Vector2.Dot(bisector, leftOut));
                Vector2 offset = bisector * (leftOffset / cosine);
                result.Add(points[i] + new Vector3(offset.x, 0f, offset.y));
                // A right turn has its centre on the right: the left side is outside the curve.
                float turn = Mathf.DeltaAngle(Mathf.Atan2(incoming.x, incoming.y) * Mathf.Rad2Deg,
                    Mathf.Atan2(outgoing.x, outgoing.y) * Mathf.Rad2Deg);
                radiusDelta[i] = Mathf.Abs(turn) < StraightThroughDegrees ? 0f : Mathf.Sign(turn) * leftOffset;
            }
            return result;
        }

        private static bool TryInsertLead(List<Vector3> points, List<float> radii, List<bool> isLead,
            Vector3 heading, bool atStart, float radius, out string error)
        {
            error = null;
            Vector2 direction = Flat(heading);
            if (direction.sqrMagnitude < 0.000001f)
                return true;
            direction.Normalize();
            int anchor = atStart ? 0 : points.Count - 1;
            int neighbour = atStart ? 1 : points.Count - 2;
            Vector2 toNeighbour = Flat(points[neighbour] - points[anchor]);
            float distance = toNeighbour.magnitude;
            Vector2 wanted = atStart ? direction : -direction;
            if (Vector2.Angle(wanted, toNeighbour) < 0.05f)
                return true;
            if (Vector2.Angle(wanted, toNeighbour) > MaximumDeflectionDegrees)
            {
                error = (atStart ? "The first" : "The last") + " point lies behind the connected road end.";
                return false;
            }
            float lead = Mathf.Min(0.45f * distance, Mathf.Max(5f, radius * 0.75f));
            Vector3 leadPoint = points[anchor] + new Vector3(wanted.x, 0f, wanted.y) * lead;
            leadPoint.y = Mathf.Lerp(points[anchor].y, points[neighbour].y, distance > 0f ? lead / distance : 0f);
            int insertAt = atStart ? 1 : points.Count - 1;
            points.Insert(insertAt, leadPoint);
            radii.Insert(insertAt, radius);
            isLead.Insert(insertAt, true);
            return true;
        }

        private static RoadVerticalProfile BuildVertical(List<Vector3> points, List<bool> isLead, float[] stations,
            RoadPathBuildInput input, float length, out float maximumGrade)
        {
            var profile = new RoadVerticalProfile();
            maximumGrade = 0f;
            float baseHeight = points[0].y;
            bool hasRelief = input.StartGradePercent.HasValue && Mathf.Abs(input.StartGradePercent.Value) > 0.0001f ||
                             input.EndGradePercent.HasValue && Mathf.Abs(input.EndGradePercent.Value) > 0.0001f;
            for (int i = 0; i < points.Count; i++)
                if (Mathf.Abs(points[i].y - baseHeight) > 0.001f) hasRelief = true;
            if (!hasRelief)
                return profile;

            float previousStation = -1f;
            float previousHeight = 0f;
            for (int i = 0; i < points.Count; i++)
            {
                bool first = i == 0, last = i == points.Count - 1;
                if (isLead[i] && !first && !last)
                    continue;
                float station = last ? length : stations[i];
                if (station <= previousStation + 0.01f)
                    continue;
                float elevation = points[i].y - baseHeight;
                var key = new RoadVerticalKey { station = Mathf.Clamp(station, 0f, length), elevation = elevation };
                if (first && input.StartGradePercent.HasValue)
                {
                    key.tangentMode = RoadVerticalTangentMode.Manual;
                    key.gradePercent = input.StartGradePercent.Value;
                }
                else if (last && input.EndGradePercent.HasValue)
                {
                    key.tangentMode = RoadVerticalTangentMode.Manual;
                    key.gradePercent = input.EndGradePercent.Value;
                }
                if (previousStation >= 0f)
                    maximumGrade = Mathf.Max(maximumGrade, Mathf.Abs(elevation - previousHeight) / (station - previousStation) * 100f);
                profile.keys.Add(key);
                previousStation = station;
                previousHeight = elevation;
            }
            return profile;
        }

        private static float TangentLength(float radius, float transition, float turn)
        {
            var curve = new RoadAlignment();
            float k = 1f / radius;
            float arc = Mathf.Max(0.01f, radius * turn - transition);
            AddElement(curve, transition, 0f, k);
            AddElement(curve, arc, k, k);
            AddElement(curve, transition, k, 0f);
            curve.Evaluate(curve.Length, out Vector3 end, out _);
            Vector2 sum = new Vector2(0f, 1f) + new Vector2(Mathf.Sin(turn), Mathf.Cos(turn));
            return Flat(end).magnitude / Mathf.Max(0.0001f, sum.magnitude);
        }

        private static void AddElement(RoadAlignment alignment, float length, float startCurvature, float endCurvature)
        {
            alignment.elements.Add(new RoadAlignmentElement
            {
                length = Mathf.Max(0.01f, length),
                startCurvature = startCurvature,
                endCurvature = endCurvature
            });
        }

        private static Vector2 EndOf(RoadAlignment alignment)
        {
            alignment.Evaluate(alignment.Length, out Vector3 position, out _);
            return Flat(position);
        }

        private static Vector2 Flat(Vector3 value) => new Vector2(value.x, value.z);

        private static bool Finite(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z) &&
            !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);
    }
}
