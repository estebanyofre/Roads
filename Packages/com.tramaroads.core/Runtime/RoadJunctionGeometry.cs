using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    public enum RoadJunctionShape
    {
        Tee,
        Cross
    }

    /// <summary>Cardinal access direction, measured from the junction centre toward its road section.</summary>
    public enum RoadJunctionDirection
    {
        North,
        East,
        South,
        West
    }

    /// <summary>One road section attached to a generated T or four-way junction.</summary>
    [Serializable]
    public sealed class RoadJunctionAccess
    {
        [SerializeField, HideInInspector] private string stableId;
        public RoadSection section;
        public RoadConnectorEnd end = RoadConnectorEnd.End;
        public RoadJunctionDirection direction = RoadJunctionDirection.North;
        [Tooltip("Negative values inherit the junction corner radius.")]
        [Min(-1f)] public float cornerRadiusOverride = -1f;
        [Tooltip("Negative values inherit the junction sidewalk return setting. This is the inside radius of the clear sidewalk area behind the curb return.")]
        [Min(-1f)] public float sidewalkCornerRadiusOverride = -1f;

        [Header("Crosswalk")]
        public bool crosswalkEnabled = true;
        [Min(0f)] public float crosswalkOffsetFromMouth = 0.8f;
        [Min(0.5f)] public float crosswalkDepth = 2.5f;
        [Min(0.1f)] public float crosswalkStripeDepth = 0.4f;
        [Min(0.1f)] public float crosswalkGap = 0.4f;

        [Header("Stop line")]
        public bool stopLineEnabled = true;
        [Min(0.1f)] public float stopLineDistanceFromMouth = 3.5f;
        [Min(0.05f)] public float stopLineDepth = 0.16f;

        public string StableId
        {
            get
            {
                EnsureStableId();
                return stableId;
            }
            set => stableId = value;
        }

        internal void EnsureStableId()
        {
            if (string.IsNullOrWhiteSpace(stableId))
                stableId = Guid.NewGuid().ToString("N");
        }
    }

    /// <summary>Pipeline-neutral input for deterministic junction layout and mesh generation.</summary>
    public readonly struct RoadJunctionAccessProfile
    {
        public RoadJunctionDirection Direction { get; }
        public int LaneCount { get; }
        public float LaneWidth { get; }
        public float LeftSidewalkWidth { get; }
        public float RightSidewalkWidth { get; }
        public float CornerRadius { get; }
        public float SidewalkCornerRadius { get; }
        public float MouthDistance { get; }
        public bool CrosswalkEnabled { get; }
        public float CrosswalkOffsetFromMouth { get; }
        public float CrosswalkDepth { get; }
        public float CrosswalkStripeDepth { get; }
        public float CrosswalkGap { get; }
        public bool StopLineEnabled { get; }
        public float StopLineDistanceFromMouth { get; }
        public float StopLineDepth { get; }
        public float RoadWidth => LaneCount * LaneWidth;
        public float HalfRoadWidth => RoadWidth * 0.5f;

        public RoadJunctionAccessProfile(
            RoadJunctionDirection direction,
            int laneCount,
            float laneWidth,
            float leftSidewalkWidth,
            float rightSidewalkWidth,
            float cornerRadius = -1f,
            float mouthDistance = float.NaN,
            bool crosswalkEnabled = false,
            float crosswalkOffsetFromMouth = 0.8f,
            float crosswalkDepth = 2.5f,
            float crosswalkStripeDepth = 0.4f,
            float crosswalkGap = 0.4f,
            bool stopLineEnabled = false,
            float stopLineDistanceFromMouth = 3.5f,
            float stopLineDepth = 0.16f,
            float sidewalkCornerRadius = -1f)
        {
            Direction = direction;
            LaneCount = laneCount;
            LaneWidth = laneWidth;
            LeftSidewalkWidth = leftSidewalkWidth;
            RightSidewalkWidth = rightSidewalkWidth;
            CornerRadius = cornerRadius;
            SidewalkCornerRadius = sidewalkCornerRadius;
            MouthDistance = mouthDistance;
            CrosswalkEnabled = crosswalkEnabled;
            CrosswalkOffsetFromMouth = crosswalkOffsetFromMouth;
            CrosswalkDepth = crosswalkDepth;
            CrosswalkStripeDepth = crosswalkStripeDepth;
            CrosswalkGap = crosswalkGap;
            StopLineEnabled = stopLineEnabled;
            StopLineDistanceFromMouth = stopLineDistanceFromMouth;
            StopLineDepth = stopLineDepth;
        }
    }

    public readonly struct RoadJunctionAccessGeometry
    {
        public RoadJunctionDirection Direction { get; }
        public Vector3 MouthLocalPosition { get; }
        public float MouthDistance { get; }
        public float RoadWidth { get; }

        internal RoadJunctionAccessGeometry(RoadJunctionDirection direction, float mouthDistance, float roadWidth)
        {
            Direction = direction;
            MouthDistance = mouthDistance;
            RoadWidth = roadWidth;
            Vector2 axis = RoadJunctionGeometry.DirectionVector(direction);
            MouthLocalPosition = new Vector3(axis.x * mouthDistance, 0f, axis.y * mouthDistance);
        }
    }

    /// <summary>Vertices and triangle indices for one junction surface.</summary>
    public sealed class RoadJunctionMeshData
    {
        public Vector3[] Vertices { get; }
        public Vector2[] Uv { get; }
        public int[] Triangles { get; }
        public Vector3[] Normals { get; }
        public bool IsEmpty => Vertices == null || Vertices.Length == 0 || Triangles == null || Triangles.Length == 0;

        internal RoadJunctionMeshData(List<Vector3> vertices, List<Vector2> uv, List<int> triangles,
            List<Vector3> normals = null)
        {
            Vertices = vertices.ToArray();
            Uv = uv.ToArray();
            Triangles = triangles.ToArray();
            Normals = normals?.ToArray();
        }
    }

    /// <summary>Immutable result of a junction build, suitable for validation before committing generated objects.</summary>
    public sealed class RoadJunctionGeometryData
    {
        public RoadJunctionAccessGeometry[] Accesses { get; }
        public float EffectiveCornerRadius { get; }
        public float EffectiveSidewalkCornerRadius { get; }
        public RoadJunctionMeshData Asphalt { get; }
        public RoadJunctionMeshData Sidewalks { get; }
        public RoadJunctionMeshData Curbs { get; }
        public RoadJunctionMeshData Crosswalks { get; }
        public RoadJunctionMeshData StopLines { get; }

        internal RoadJunctionGeometryData(RoadJunctionAccessGeometry[] accesses, float effectiveCornerRadius,
            float effectiveSidewalkCornerRadius,
            RoadJunctionMeshData asphalt, RoadJunctionMeshData sidewalks, RoadJunctionMeshData curbs,
            RoadJunctionMeshData crosswalks, RoadJunctionMeshData stopLines)
        {
            Accesses = accesses;
            EffectiveCornerRadius = effectiveCornerRadius;
            EffectiveSidewalkCornerRadius = effectiveSidewalkCornerRadius;
            Asphalt = asphalt;
            Sidewalks = sidewalks;
            Curbs = curbs;
            Crosswalks = crosswalks;
            StopLines = stopLines;
        }
    }

    /// <summary>
    /// Deterministic double-precision contour geometry for orthogonal T and X junctions. Shared
    /// rounded-return contours partition asphalt, curb bands, and sidewalks without surface overlap.
    /// </summary>
    public static class RoadJunctionGeometry
    {
        public const float ConnectorPositionTolerance = 0.001f;
        private const float MinimumLaneWidth = 0.5f;
        private const float MaximumCornerRadius = 50f;
        private const float CoordinateEpsilon = 0.0001f;
        private const float CurbWidth = 0.16f;
        private const float CurbHeight = 0.12f;
        private const float WalkSurfaceHeight = 0.12f;
        private const float MarkingHeight = 0.018f;
        // The generated mesh stores single-precision vertices, but all contour, intersection,
        // and triangulation decisions are made in double precision. This tolerance keeps arcs
        // visually smooth even on the largest supported junction radius.
        private const double MaximumArcChordError = 0.00025d;
        private const double GeometryEpsilon = 1e-9d;

        private readonly struct Point2D
        {
            public readonly double X;
            public readonly double Z;

            public Point2D(double x, double z) { X = x; Z = z; }
        }

        private sealed class Polygon2D
        {
            public readonly List<Point2D> Points;
            public Polygon2D(List<Point2D> points) { Points = points; }
        }

        private readonly struct SweepCrossing
        {
            public readonly double ZAtMiddle;
            public readonly double ZAtLeft;
            public readonly double ZAtRight;

            public SweepCrossing(double zAtMiddle, double zAtLeft, double zAtRight)
            {
                ZAtMiddle = zAtMiddle;
                ZAtLeft = zAtLeft;
                ZAtRight = zAtRight;
            }
        }

        private readonly struct SweepCell
        {
            public readonly Point2D LowerLeft;
            public readonly Point2D LowerRight;
            public readonly Point2D UpperLeft;
            public readonly Point2D UpperRight;

            public SweepCell(double x0, double x1, double lowerLeft, double lowerRight,
                double upperLeft, double upperRight)
            {
                LowerLeft = new Point2D(x0, lowerLeft);
                LowerRight = new Point2D(x1, lowerRight);
                UpperLeft = new Point2D(x0, upperLeft);
                UpperRight = new Point2D(x1, upperRight);
            }
        }

        private readonly struct RectXZ
        {
            public readonly float MinX;
            public readonly float MaxX;
            public readonly float MinZ;
            public readonly float MaxZ;

            public RectXZ(float minX, float maxX, float minZ, float maxZ)
            {
                MinX = minX;
                MaxX = maxX;
                MinZ = minZ;
                MaxZ = maxZ;
            }

        }

        private readonly struct RoundedCorner
        {
            public readonly float X;
            public readonly float Z;
            public readonly int SignX;
            public readonly int SignZ;
            public readonly float Radius;
            public readonly float SidewalkInnerRadius;
            public readonly float SidewalkInnerURadius;
            public readonly float SidewalkInnerVRadius;

            public RoundedCorner(float x, float z, int signX, int signZ, float radius,
                float sidewalkInnerURadius, float sidewalkInnerVRadius)
            {
                X = x;
                Z = z;
                SignX = signX;
                SignZ = signZ;
                Radius = radius;
                SidewalkInnerURadius = sidewalkInnerURadius;
                SidewalkInnerVRadius = sidewalkInnerVRadius;
                SidewalkInnerRadius = Mathf.Max(sidewalkInnerURadius, sidewalkInnerVRadius);
            }

        }

        /// <summary>
        /// Builds surfaces for three or four cardinal approaches. A finite MouthDistance is
        /// accepted only when it matches the profile-derived value; callers can pass connector
        /// distances to make each generated mouth land on its exact connector position.
        /// </summary>
        public static bool TryBuild(RoadJunctionShape shape, IReadOnlyList<RoadJunctionAccessProfile> profiles,
            float cornerRadius, out RoadJunctionGeometryData data, out string reason)
        {
            return TryBuild(shape, profiles, cornerRadius, -1f, out data, out reason);
        }

        /// <summary>
        /// Builds surfaces with a separately configurable sidewalk turn radius. A negative sidewalk
        /// radius derives a return from the adjacent sidewalk widths and the road curb radius.
        /// </summary>
        public static bool TryBuild(RoadJunctionShape shape, IReadOnlyList<RoadJunctionAccessProfile> profiles,
            float cornerRadius, float sidewalkCornerRadius, out RoadJunctionGeometryData data, out string reason)
        {
            data = null;
            reason = null;
            if (!IsFinite(cornerRadius) || cornerRadius < 0f || cornerRadius > MaximumCornerRadius)
            {
                reason = "Corner radius must be between 0 and " + MaximumCornerRadius.ToString("0") + " metres.";
                return false;
            }
            if (!IsFinite(sidewalkCornerRadius) || sidewalkCornerRadius < -1f || sidewalkCornerRadius > MaximumCornerRadius)
            {
                reason = "Sidewalk corner radius must be -1 (automatic) or between 0 and " + MaximumCornerRadius.ToString("0") + " metres.";
                return false;
            }
            if (profiles == null)
            {
                reason = "At least three junction access profiles are required.";
                return false;
            }
            int expectedCount = shape == RoadJunctionShape.Tee ? 3 : shape == RoadJunctionShape.Cross ? 4 : -1;
            if (expectedCount < 0 || profiles.Count != expectedCount)
            {
                reason = shape == RoadJunctionShape.Tee
                    ? "A T junction requires exactly three accesses."
                    : shape == RoadJunctionShape.Cross
                        ? "A four-way junction requires exactly four accesses."
                        : "The junction shape is invalid.";
                return false;
            }

            var byDirection = new RoadJunctionAccessProfile?[4];
            var resolvedRadii = new float[byDirection.Length];
            var resolvedSidewalkRadii = new float[byDirection.Length];
            for (int i = 0; i < profiles.Count; i++)
            {
                RoadJunctionAccessProfile profile = profiles[i];
                int directionIndex = (int)profile.Direction;
                if (directionIndex < 0 || directionIndex >= byDirection.Length)
                {
                    reason = "Access " + i + " has an invalid cardinal direction.";
                    return false;
                }
                if (byDirection[directionIndex].HasValue)
                {
                    reason = "Only one access may use each cardinal direction.";
                    return false;
                }
                byDirection[directionIndex] = profile;

                if (profile.LaneCount < 1 || profile.LaneCount > 12)
                {
                    reason = "Access " + i + " must contain between one and twelve lanes.";
                    return false;
                }
                if (!IsFinite(profile.LaneWidth) || profile.LaneWidth < MinimumLaneWidth)
                {
                    reason = "Access " + i + " has an invalid lane width.";
                    return false;
                }
                if (!IsFinite(profile.LeftSidewalkWidth) || profile.LeftSidewalkWidth < 0f ||
                    !IsFinite(profile.RightSidewalkWidth) || profile.RightSidewalkWidth < 0f)
                {
                    reason = "Access " + i + " has an invalid sidewalk width.";
                    return false;
                }

                float radius = profile.CornerRadius < 0f ? cornerRadius : profile.CornerRadius;
                if (!IsFinite(radius) || radius < 0f || radius > MaximumCornerRadius)
                {
                    reason = "Access " + i + " has an invalid corner radius.";
                    return false;
                }
                resolvedRadii[directionIndex] = radius;

                if (!IsFinite(profile.SidewalkCornerRadius) || profile.SidewalkCornerRadius < -1f)
                {
                    reason = "Access " + i + " has an invalid sidewalk corner radius.";
                    return false;
                }
                float sidewalkRadius = profile.SidewalkCornerRadius >= 0f
                    ? profile.SidewalkCornerRadius
                    : sidewalkCornerRadius;
                if (sidewalkRadius < -1f || !IsFinite(sidewalkRadius) || sidewalkRadius > MaximumCornerRadius)
                {
                    reason = "Access " + i + " has an invalid sidewalk corner radius.";
                    return false;
                }
                resolvedSidewalkRadii[directionIndex] = sidewalkRadius;

                if (profile.CrosswalkEnabled &&
                    (!IsFinite(profile.CrosswalkOffsetFromMouth) || profile.CrosswalkOffsetFromMouth < 0f ||
                     !IsFinite(profile.CrosswalkDepth) || profile.CrosswalkDepth < 0.5f ||
                     !IsFinite(profile.CrosswalkStripeDepth) || profile.CrosswalkStripeDepth < 0.1f ||
                     !IsFinite(profile.CrosswalkGap) || profile.CrosswalkGap < 0.1f))
                {
                    reason = "Access " + i + " has invalid crosswalk dimensions.";
                    return false;
                }
                if (profile.StopLineEnabled &&
                    (!IsFinite(profile.StopLineDistanceFromMouth) || profile.StopLineDistanceFromMouth <= 0f ||
                     !IsFinite(profile.StopLineDepth) || profile.StopLineDepth < 0.05f))
                {
                    reason = "Access " + i + " has invalid stop-line dimensions.";
                    return false;
                }
            }

            if (shape == RoadJunctionShape.Tee && !HasOpposingPair(byDirection))
            {
                reason = "A T junction needs one opposing pair and one perpendicular access.";
                return false;
            }

            var accessGeometry = new RoadJunctionAccessGeometry[profiles.Count];
            var roadRectangles = new RectXZ[profiles.Count];
            var sidewalkRectangles = new RectXZ[profiles.Count];
            for (int i = 0; i < profiles.Count; i++)
            {
                RoadJunctionAccessProfile profile = profiles[i];
                float expectedMouthDistance = GetExpectedMouthDistance(profile.Direction, byDirection,
                    resolvedRadii, resolvedSidewalkRadii);
                float mouthDistance = IsFinite(profile.MouthDistance) ? profile.MouthDistance : expectedMouthDistance;
                if (!IsFinite(mouthDistance) || mouthDistance <= CoordinateEpsilon ||
                    Mathf.Abs(mouthDistance - expectedMouthDistance) > ConnectorPositionTolerance)
                {
                    reason = "Access " + i + " mouth is not at the matching perpendicular road edge and corner radius.";
                    return false;
                }
                if (profile.CrosswalkEnabled && profile.CrosswalkOffsetFromMouth + profile.CrosswalkDepth >= mouthDistance)
                {
                    reason = "Access " + i + " crosswalk falls outside its approach surface.";
                    return false;
                }
                if (profile.StopLineEnabled && profile.StopLineDistanceFromMouth >= mouthDistance)
                {
                    reason = "Access " + i + " stop line falls outside its approach surface.";
                    return false;
                }

                profile = WithMouthDistance(profile, mouthDistance);
                accessGeometry[i] = new RoadJunctionAccessGeometry(profile.Direction, mouthDistance, profile.RoadWidth);
                roadRectangles[i] = GetArmRectangle(profile, mouthDistance, 0f, 0f);
                sidewalkRectangles[i] = GetArmRectangle(profile, mouthDistance,
                    profile.LeftSidewalkWidth, profile.RightSidewalkWidth);
            }

            if (!TryBuildRoundedCorners(byDirection, resolvedRadii, resolvedSidewalkRadii,
                    out List<RoundedCorner> corners, out reason))
                return false;
            BuildSurfaces(profiles, accessGeometry, roadRectangles, sidewalkRectangles, corners,
                out RoadJunctionMeshData asphalt,
                out RoadJunctionMeshData sidewalks,
                out RoadJunctionMeshData curbs);
            BuildMarkings(profiles, accessGeometry, out RoadJunctionMeshData crosswalks,
                out RoadJunctionMeshData stopLines);

            float effectiveRadius = 0f;
            float effectiveSidewalkRadius = 0f;
            foreach (RoundedCorner corner in corners)
            {
                effectiveRadius = Mathf.Max(effectiveRadius, corner.Radius);
                effectiveSidewalkRadius = Mathf.Max(effectiveSidewalkRadius, corner.SidewalkInnerRadius);
            }
            data = new RoadJunctionGeometryData(accessGeometry, effectiveRadius, effectiveSidewalkRadius,
                asphalt, sidewalks, curbs, crosswalks, stopLines);
            return true;
        }

        public static Vector2 DirectionVector(RoadJunctionDirection direction)
        {
            switch (direction)
            {
                case RoadJunctionDirection.North: return Vector2.up;
                case RoadJunctionDirection.East: return Vector2.right;
                case RoadJunctionDirection.South: return Vector2.down;
                case RoadJunctionDirection.West: return Vector2.left;
                default: return Vector2.zero;
            }
        }

        public static RoadJunctionDirection ClosestDirection(Vector3 localDirection)
        {
            if (Mathf.Abs(localDirection.x) > Mathf.Abs(localDirection.z))
                return localDirection.x >= 0f ? RoadJunctionDirection.East : RoadJunctionDirection.West;
            return localDirection.z >= 0f ? RoadJunctionDirection.North : RoadJunctionDirection.South;
        }

        private static RoadJunctionAccessProfile WithMouthDistance(RoadJunctionAccessProfile profile, float mouthDistance)
        {
            return new RoadJunctionAccessProfile(profile.Direction, profile.LaneCount, profile.LaneWidth,
                profile.LeftSidewalkWidth, profile.RightSidewalkWidth, profile.CornerRadius, mouthDistance,
                profile.CrosswalkEnabled, profile.CrosswalkOffsetFromMouth, profile.CrosswalkDepth,
                profile.CrosswalkStripeDepth, profile.CrosswalkGap, profile.StopLineEnabled,
                profile.StopLineDistanceFromMouth, profile.StopLineDepth, profile.SidewalkCornerRadius);
        }

        private static bool HasOpposingPair(RoadJunctionAccessProfile?[] byDirection)
        {
            return (byDirection[(int)RoadJunctionDirection.North].HasValue &&
                    byDirection[(int)RoadJunctionDirection.South].HasValue) ||
                   (byDirection[(int)RoadJunctionDirection.East].HasValue &&
                    byDirection[(int)RoadJunctionDirection.West].HasValue);
        }

        private static float GetExpectedMouthDistance(RoadJunctionDirection direction,
            RoadJunctionAccessProfile?[] byDirection, float[] resolvedRadii, float[] resolvedSidewalkRadii)
        {
            bool verticalApproach = direction == RoadJunctionDirection.North || direction == RoadJunctionDirection.South;
            RoadJunctionDirection firstCrossDirection = verticalApproach
                ? RoadJunctionDirection.East
                : RoadJunctionDirection.North;
            RoadJunctionDirection secondCrossDirection = verticalApproach
                ? RoadJunctionDirection.West
                : RoadJunctionDirection.South;
            int ownIndex = FindProfileIndex(byDirection, direction);
            float ownRadius = ownIndex >= 0 ? resolvedRadii[ownIndex] : 0f;
            float max = 0f;
            foreach (RoadJunctionDirection perpendicular in new[] { firstCrossDirection, secondCrossDirection })
            {
                int otherIndex = FindProfileIndex(byDirection, perpendicular);
                if (otherIndex < 0)
                    continue;
                RoadJunctionAccessProfile other = byDirection[(int)perpendicular].Value;
                float radius = Mathf.Min(ownRadius, resolvedRadii[otherIndex]);
                float sidewalkTowardCurrent = verticalApproach
                    ? SidewalkWidthFacing(other, 0, direction == RoadJunctionDirection.North ? 1 : -1)
                    : SidewalkWidthFacing(other, direction == RoadJunctionDirection.East ? 1 : -1, 0);
                RoadJunctionAccessProfile current = byDirection[(int)direction].Value;
                float currentWalk = verticalApproach
                    ? SidewalkWidthFacing(current, perpendicular == RoadJunctionDirection.East ? 1 : -1, 0)
                    : SidewalkWidthFacing(current, 0, perpendicular == RoadJunctionDirection.North ? 1 : -1);
                float otherWalk = sidewalkTowardCurrent;
                float horizontalWalk = verticalApproach ? otherWalk : currentWalk;
                float verticalWalk = verticalApproach ? currentWalk : otherWalk;
                float horizontalOverride = resolvedSidewalkRadii[verticalApproach ? otherIndex : FindProfileIndex(byDirection, direction)];
                float verticalOverride = resolvedSidewalkRadii[verticalApproach ? FindProfileIndex(byDirection, direction) : otherIndex];
                float innerU = Mathf.Max(0f, radius - verticalWalk);
                float innerV = Mathf.Max(0f, radius - horizontalWalk);
                if (horizontalOverride >= 0f || verticalOverride >= 0f)
                {
                    float automaticRadius = Mathf.Max(0f, radius - Mathf.Min(horizontalWalk, verticalWalk));
                    float horizontalRadius = horizontalOverride < 0f ? automaticRadius : horizontalOverride;
                    float verticalRadius = verticalOverride < 0f ? automaticRadius : verticalOverride;
                    innerU = innerV = Mathf.Min(horizontalRadius, verticalRadius);
                }
                float currentInnerAxis = verticalApproach ? innerU : innerV;
                float returnAdjustedReach = radius + Mathf.Abs(currentWalk - (radius - currentInnerAxis));
                max = Mathf.Max(max, other.HalfRoadWidth + Mathf.Max(radius, sidewalkTowardCurrent),
                    other.HalfRoadWidth + returnAdjustedReach);
            }
            return max;
        }

        private static int FindProfileIndex(RoadJunctionAccessProfile?[] byDirection, RoadJunctionDirection direction)
        {
            // The profile array order is preserved by the caller; this temporary map is populated below.
            for (int i = 0; i < byDirection.Length; i++)
            {
                if (byDirection[i].HasValue && byDirection[i].Value.Direction == direction)
                    return i;
            }
            return -1;
        }

        private static RectXZ GetArmRectangle(RoadJunctionAccessProfile profile, float reach,
            float leftExpansion, float rightExpansion)
        {
            Vector2 direction = DirectionVector(profile.Direction);
            Vector2 right = new Vector2(direction.y, -direction.x);
            float lateralMin = -profile.HalfRoadWidth - leftExpansion;
            float lateralMax = profile.HalfRoadWidth + rightExpansion;
            Vector2 a = direction * 0f + right * lateralMin;
            Vector2 b = direction * 0f + right * lateralMax;
            Vector2 c = direction * reach + right * lateralMin;
            Vector2 d = direction * reach + right * lateralMax;
            return new RectXZ(
                Mathf.Min(a.x, b.x, c.x, d.x), Mathf.Max(a.x, b.x, c.x, d.x),
                Mathf.Min(a.y, b.y, c.y, d.y), Mathf.Max(a.y, b.y, c.y, d.y));
        }

        private static bool TryBuildRoundedCorners(RoadJunctionAccessProfile?[] byDirection,
            float[] resolvedRadii, float[] resolvedSidewalkRadii, out List<RoundedCorner> corners, out string reason)
        {
            reason = null;
            corners = new List<RoundedCorner>(4);
            RoadJunctionDirection[] horizontal = { RoadJunctionDirection.East, RoadJunctionDirection.West };
            RoadJunctionDirection[] vertical = { RoadJunctionDirection.North, RoadJunctionDirection.South };
            foreach (RoadJunctionDirection h in horizontal)
            {
                foreach (RoadJunctionDirection v in vertical)
                {
                    int horizontalIndex = FindProfileIndex(byDirection, h);
                    int verticalIndex = FindProfileIndex(byDirection, v);
                    if (horizontalIndex < 0 || verticalIndex < 0)
                        continue;
                    RoadJunctionAccessProfile horizontalProfile = byDirection[(int)h].Value;
                    RoadJunctionAccessProfile verticalProfile = byDirection[(int)v].Value;
                    int signX = h == RoadJunctionDirection.East ? 1 : -1;
                    int signZ = v == RoadJunctionDirection.North ? 1 : -1;
                    float radius = Mathf.Min(resolvedRadii[horizontalIndex], resolvedRadii[verticalIndex]);
                    float horizontalWalk = SidewalkWidthFacing(horizontalProfile, 0, signZ);
                    float verticalWalk = SidewalkWidthFacing(verticalProfile, signX, 0);
                    float sidewalkInnerU = 0f;
                    float sidewalkInnerV = 0f;
                    if (radius > 0f && horizontalWalk > CoordinateEpsilon && verticalWalk > CoordinateEpsilon)
                    {
                        float horizontalBand = Mathf.Min(CurbWidth, horizontalWalk);
                        float verticalBand = Mathf.Min(CurbWidth, verticalWalk);
                        float requiredCurbBand = Mathf.Max(horizontalBand, verticalBand);
                        if (radius + CoordinateEpsilon < requiredCurbBand)
                        {
                            reason = "A rounded corner radius must be at least as wide as its exclusive curb band; use radius 0 for a square corner.";
                            return false;
                        }
                        sidewalkInnerU = Mathf.Max(0f, radius - verticalWalk);
                        sidewalkInnerV = Mathf.Max(0f, radius - horizontalWalk);

                        // Per-access and junction-wide overrides retain the legacy circular
                        // return. Automatic returns use an ellipse so each mouth keeps its own
                        // sidewalk width at the exact connector plane.
                        float horizontalOverride = resolvedSidewalkRadii[horizontalIndex];
                        float verticalOverride = resolvedSidewalkRadii[verticalIndex];
                        if (horizontalOverride >= 0f || verticalOverride >= 0f)
                        {
                            float automaticRadius = Mathf.Max(0f, radius - Mathf.Min(horizontalWalk, verticalWalk));
                            float horizontalRadius = horizontalOverride < 0f ? automaticRadius : horizontalOverride;
                            float verticalRadius = verticalOverride < 0f ? automaticRadius : verticalOverride;
                            sidewalkInnerU = sidewalkInnerV = Mathf.Min(horizontalRadius, verticalRadius);
                        }

                        float maximumInnerU = Mathf.Max(0f, radius - verticalBand);
                        float maximumInnerV = Mathf.Max(0f, radius - horizontalBand);
                        if (sidewalkInnerU > maximumInnerU + CoordinateEpsilon ||
                            sidewalkInnerV > maximumInnerV + CoordinateEpsilon)
                        {
                            reason = "The sidewalk corner radius must leave room for the sidewalk beside the curb band.";
                            return false;
                        }
                    }
                    corners.Add(new RoundedCorner(
                        signX * verticalProfile.HalfRoadWidth,
                        signZ * horizontalProfile.HalfRoadWidth,
                        signX, signZ, radius, sidewalkInnerU, sidewalkInnerV));
                }
            }
            return true;
        }

        private static float SidewalkWidthFacing(RoadJunctionAccessProfile profile, int xSign, int zSign)
        {
            Vector2 direction = DirectionVector(profile.Direction);
            Vector2 right = new Vector2(direction.y, -direction.x);
            float lateralDot = right.x * xSign + right.y * zSign;
            return lateralDot >= 0f ? profile.RightSidewalkWidth : profile.LeftSidewalkWidth;
        }

        private static void BuildSurfaces(IReadOnlyList<RoadJunctionAccessProfile> profiles,
            RoadJunctionAccessGeometry[] accesses, RectXZ[] roadRectangles,
            RectXZ[] sidewalkRectangles, List<RoundedCorner> corners,
            out RoadJunctionMeshData asphalt, out RoadJunctionMeshData sidewalks, out RoadJunctionMeshData curbs)
        {
            var roadPolygons = RectanglesToPolygons(roadRectangles);
            var sidewalkPolygons = RectanglesToPolygons(sidewalkRectangles);
            var curbPolygons = new List<Polygon2D>();
            var sidewalkCutouts = new List<Polygon2D>();

            foreach (RoundedCorner corner in corners)
            {
                if (corner.Radius <= 0f)
                    continue;

                roadPolygons.Add(BuildRoadCornerPolygon(corner));
                RoadJunctionAccessProfile horizontal;
                RoadJunctionAccessProfile vertical;
                if (!TryGetCornerProfiles(profiles, corner, out horizontal, out vertical))
                    continue;
                float horizontalWalk = SidewalkWidthFacing(horizontal, 0, corner.SignZ);
                float verticalWalk = SidewalkWidthFacing(vertical, corner.SignX, 0);
                float horizontalBand = Mathf.Min(CurbWidth, horizontalWalk);
                float verticalBand = Mathf.Min(CurbWidth, verticalWalk);
                if (horizontalWalk > CoordinateEpsilon && verticalWalk > CoordinateEpsilon)
                {
                    List<Polygon2D> sidewalkReturn = BuildCornerSidewalkBands(corner,
                        profiles, accesses, horizontalWalk, verticalWalk,
                        horizontalBand, verticalBand);
                    sidewalkPolygons.AddRange(sidewalkReturn);
                }
                if (corner.SidewalkInnerURadius > CoordinateEpsilon &&
                    corner.SidewalkInnerVRadius > CoordinateEpsilon)
                    sidewalkCutouts.Add(BuildCornerCutout(corner, profiles, accesses, horizontalWalk, verticalWalk));

                if (horizontalBand > CoordinateEpsilon && verticalBand > CoordinateEpsilon)
                    curbPolygons.Add(BuildCornerCurbBand(corner, horizontalBand, verticalBand));
            }

            AddStraightCurbBands(profiles, accesses, corners, curbPolygons);

            var arrangementPolygons = new List<Polygon2D>(roadPolygons.Count + sidewalkPolygons.Count +
                                                          curbPolygons.Count + sidewalkCutouts.Count);
            arrangementPolygons.AddRange(roadPolygons);
            arrangementPolygons.AddRange(sidewalkPolygons);
            arrangementPolygons.AddRange(curbPolygons);
            arrangementPolygons.AddRange(sidewalkCutouts);

            List<Segment2D> segments = BuildSegments(arrangementPolygons);
            List<double> xBreaks = BuildSweepBreaks(segments);

            List<SweepCell> asphaltCells = BuildSweepCells(xBreaks, segments,
                point => ContainsAnyPolygon(roadPolygons, point));
            List<SweepCell> curbCells = BuildSweepCells(xBreaks, segments,
                point => ContainsAnyPolygon(curbPolygons, point) && !ContainsAnyPolygon(roadPolygons, point));
            List<SweepCell> sidewalkCells = BuildSweepCells(xBreaks, segments,
                point => ContainsAnyPolygon(sidewalkPolygons, point) &&
                         !ContainsAnyPolygon(roadPolygons, point) &&
                         !ContainsAnyPolygon(curbPolygons, point) &&
                         !ContainsAnyPolygon(sidewalkCutouts, point));

            asphalt = BuildFlatMesh(asphaltCells, 0f);
            sidewalks = BuildFlatMesh(sidewalkCells, WalkSurfaceHeight);
            curbs = BuildCurbMesh(curbCells,
                point => ContainsAnyPolygon(curbPolygons, point) && !ContainsAnyPolygon(roadPolygons, point),
                corners, profiles);
        }

        private readonly struct Segment2D
        {
            public readonly Point2D A;
            public readonly Point2D B;
            public Segment2D(Point2D a, Point2D b) { A = a; B = b; }
        }

        private static List<Polygon2D> RectanglesToPolygons(RectXZ[] rectangles)
        {
            var result = new List<Polygon2D>(rectangles.Length);
            foreach (RectXZ rect in rectangles)
            {
                result.Add(new Polygon2D(new List<Point2D>
                {
                    new Point2D(rect.MinX, rect.MinZ), new Point2D(rect.MaxX, rect.MinZ),
                    new Point2D(rect.MaxX, rect.MaxZ), new Point2D(rect.MinX, rect.MaxZ)
                }));
            }
            return result;
        }

        private static bool TryGetCornerProfiles(IReadOnlyList<RoadJunctionAccessProfile> profiles,
            RoundedCorner corner, out RoadJunctionAccessProfile horizontal, out RoadJunctionAccessProfile vertical)
        {
            RoadJunctionDirection h = corner.SignX > 0 ? RoadJunctionDirection.East : RoadJunctionDirection.West;
            RoadJunctionDirection v = corner.SignZ > 0 ? RoadJunctionDirection.North : RoadJunctionDirection.South;
            horizontal = default;
            vertical = default;
            bool hasHorizontal = false;
            bool hasVertical = false;
            foreach (RoadJunctionAccessProfile profile in profiles)
            {
                if (profile.Direction == h) { horizontal = profile; hasHorizontal = true; }
                if (profile.Direction == v) { vertical = profile; hasVertical = true; }
            }
            return hasHorizontal && hasVertical;
        }

        private static Polygon2D BuildRoadCornerPolygon(RoundedCorner corner)
        {
            var points = new List<Point2D> { CornerPoint(corner, 0d, 0d) };
            AppendCornerArc(points, corner, corner.Radius, false);
            return new Polygon2D(points);
        }

        private static Polygon2D BuildCornerCurbBand(RoundedCorner corner, double horizontalBand,
            double verticalBand)
        {
            double innerU = Math.Max(0d, corner.Radius - verticalBand);
            double innerV = Math.Max(0d, corner.Radius - horizontalBand);
            var points = new List<Point2D>();
            AppendCornerArc(points, corner, corner.Radius, false);
            if (Math.Max(innerU, innerV) > GeometryEpsilon)
                AppendCornerEllipseArc(points, corner, innerU, innerV, true);
            else
                points.Add(CornerPoint(corner, corner.Radius, corner.Radius));
            return new Polygon2D(points);
        }

        private static List<Polygon2D> BuildCornerSidewalkBands(RoundedCorner corner,
            IReadOnlyList<RoadJunctionAccessProfile> profiles, RoadJunctionAccessGeometry[] accesses,
            double horizontalWalk, double verticalWalk, double horizontalBand, double verticalBand)
        {
            var result = new List<Polygon2D>(3);
            double curbInnerU = Math.Max(0d, corner.Radius - verticalBand);
            double curbInnerV = Math.Max(0d, corner.Radius - horizontalBand);
            if (!TryGetCornerMouthCoordinates(corner, profiles, accesses,
                    out double mouthU, out double mouthV))
                return result;

            int segments = GetArcSegmentCount(Math.Max(corner.SidewalkInnerURadius,
                corner.SidewalkInnerVRadius));
            Point2D northArc = CornerEllipsePoint(corner, corner.SidewalkInnerURadius,
                corner.SidewalkInnerVRadius, segments, segments);
            Point2D northMouth = CornerPoint(corner, verticalWalk, mouthV);
            Point2D eastMouth = CornerPoint(corner, mouthU, horizontalWalk);
            Point2D eastArc = CornerEllipsePoint(corner, corner.SidewalkInnerURadius,
                corner.SidewalkInnerVRadius, 0, segments);

            // The curved corner band is its own ring. Keeping it separate from the return
            // bridges lets the bridge wedges stay on the sidewalk side of the cutout contour.
            if (Math.Abs(curbInnerU - corner.SidewalkInnerURadius) > GeometryEpsilon ||
                Math.Abs(curbInnerV - corner.SidewalkInnerVRadius) > GeometryEpsilon)
            {
                var ring = new List<Point2D>();
                AppendCornerEllipseArc(ring, corner, curbInnerU, curbInnerV, false);
                AppendCornerEllipseArc(ring, corner, corner.SidewalkInnerURadius,
                    corner.SidewalkInnerVRadius, true);
                result.Add(new Polygon2D(ring));
            }

            // Each arm rectangle already reaches its unchanged sidewalk width. These two
            // wedges fill only the space between that profile edge and the smooth bridge,
            // sharing the bridge vertices exactly with the corresponding cutout.
            double eastArcAcross = corner.Radius - corner.SidewalkInnerVRadius;
            if (Math.Abs(eastArcAcross - horizontalWalk) > GeometryEpsilon &&
                mouthU > corner.Radius + GeometryEpsilon)
            {
                var eastBridge = new List<Point2D>
                {
                    CornerPoint(corner, corner.Radius, horizontalWalk),
                    eastMouth
                };
                AppendCornerBridge(eastBridge, corner, eastArc, eastMouth, true, true);
                result.Add(new Polygon2D(eastBridge));
            }

            double northArcAcross = corner.Radius - corner.SidewalkInnerURadius;
            if (Math.Abs(northArcAcross - verticalWalk) > GeometryEpsilon &&
                mouthV > corner.Radius + GeometryEpsilon)
            {
                var northBridge = new List<Point2D>
                {
                    CornerPoint(corner, verticalWalk, corner.Radius),
                    northMouth
                };
                AppendCornerBridge(northBridge, corner, northArc, northMouth, false, true);
                result.Add(new Polygon2D(northBridge));
            }
            return result;
        }

        private static Polygon2D BuildCornerCutout(RoundedCorner corner,
            IReadOnlyList<RoadJunctionAccessProfile> profiles, RoadJunctionAccessGeometry[] accesses,
            double horizontalWalk, double verticalWalk)
        {
            if (!TryGetCornerMouthCoordinates(corner, profiles, accesses,
                    out double mouthU, out double mouthV))
                return new Polygon2D(new List<Point2D>());

            var points = new List<Point2D>();
            points.Add(CornerPoint(corner, mouthU, mouthV));
            Point2D eastMouth = CornerPoint(corner, mouthU, horizontalWalk);
            points.Add(eastMouth);
            Point2D eastArc = CornerEllipsePoint(corner, corner.SidewalkInnerURadius,
                corner.SidewalkInnerVRadius, 0, GetArcSegmentCount(Math.Max(
                    corner.SidewalkInnerURadius, corner.SidewalkInnerVRadius)));
            AppendCornerBridge(points, corner, eastArc, eastMouth, true, true);

            int segments = GetArcSegmentCount(Math.Max(corner.SidewalkInnerURadius,
                corner.SidewalkInnerVRadius));
            for (int i = 1; i <= segments; i++)
                points.Add(CornerEllipsePoint(corner, corner.SidewalkInnerURadius,
                    corner.SidewalkInnerVRadius, i, segments));

            Point2D northArc = CornerEllipsePoint(corner, corner.SidewalkInnerURadius,
                corner.SidewalkInnerVRadius, segments, segments);
            Point2D northMouth = CornerPoint(corner, verticalWalk, mouthV);
            AppendCornerBridge(points, corner, northArc, northMouth, false, false);
            return new Polygon2D(points);
        }

        private static bool TryGetCornerMouthCoordinates(RoundedCorner corner,
            IReadOnlyList<RoadJunctionAccessProfile> profiles, RoadJunctionAccessGeometry[] accesses,
            out double mouthU, out double mouthV)
        {
            mouthU = mouthV = 0d;
            if (!TryGetCornerProfiles(profiles, corner, out RoadJunctionAccessProfile horizontal,
                    out RoadJunctionAccessProfile vertical))
                return false;
            float horizontalMouth = 0f;
            float verticalMouth = 0f;
            bool foundHorizontal = false;
            bool foundVertical = false;
            foreach (RoadJunctionAccessGeometry access in accesses)
            {
                if (access.Direction == horizontal.Direction)
                {
                    horizontalMouth = access.MouthDistance;
                    foundHorizontal = true;
                }
                else if (access.Direction == vertical.Direction)
                {
                    verticalMouth = access.MouthDistance;
                    foundVertical = true;
                }
            }
            if (!foundHorizontal || !foundVertical)
                return false;

            mouthU = horizontalMouth - vertical.HalfRoadWidth;
            mouthV = verticalMouth - horizontal.HalfRoadWidth;
            return mouthU >= corner.Radius - CoordinateEpsilon &&
                   mouthV >= corner.Radius - CoordinateEpsilon;
        }

        private static void AppendCornerBridge(List<Point2D> points, RoundedCorner corner,
            Point2D arcPoint, Point2D mouthPoint, bool longitudinalU, bool reverse)
        {
            double arcU = corner.SignX * (arcPoint.X - corner.X);
            double arcV = corner.SignZ * (arcPoint.Z - corner.Z);
            double mouthU = corner.SignX * (mouthPoint.X - corner.X);
            double mouthV = corner.SignZ * (mouthPoint.Z - corner.Z);
            double arcAlong = longitudinalU ? arcU : arcV;
            double mouthAlong = longitudinalU ? mouthU : mouthV;
            double arcAcross = longitudinalU ? arcV : arcU;
            double mouthAcross = longitudinalU ? mouthV : mouthU;
            int segments = GetBridgeSegmentCount(Math.Abs(mouthAcross - arcAcross));
            if (reverse)
            {
                for (int i = segments - 1; i >= 0; i--)
                    points.Add(BridgePoint(corner, arcAlong, mouthAlong, arcAcross, mouthAcross,
                        i / (double)segments, longitudinalU));
            }
            else
            {
                for (int i = 1; i <= segments; i++)
                    points.Add(BridgePoint(corner, arcAlong, mouthAlong, arcAcross, mouthAcross,
                        i / (double)segments, longitudinalU));
            }
        }

        private static Point2D BridgePoint(RoundedCorner corner, double startAlong, double endAlong,
            double startAcross, double endAcross, double t, bool longitudinalU)
        {
            double smooth = t * t * (3d - 2d * t);
            double along = startAlong + (endAlong - startAlong) * t;
            double across = startAcross + (endAcross - startAcross) * smooth;
            return longitudinalU
                ? CornerPoint(corner, along, across)
                : CornerPoint(corner, across, along);
        }

        private static int GetBridgeSegmentCount(double transverseDistance)
        {
            if (transverseDistance <= GeometryEpsilon)
                return 1;
            double secondDerivativeBound = 6d * transverseDistance;
            int count = (int)Math.Ceiling(Math.Sqrt(secondDerivativeBound /
                (8d * MaximumArcChordError)));
            return Math.Max(2, Math.Min(4096, count));
        }

        private static void AppendCornerEllipseArc(List<Point2D> points, RoundedCorner corner,
            double radiusU, double radiusV, bool reverse)
        {
            int segments = GetArcSegmentCount(Math.Max(radiusU, radiusV));
            if (!reverse)
            {
                for (int i = 0; i <= segments; i++)
                    points.Add(CornerEllipsePoint(corner, radiusU, radiusV, i, segments));
            }
            else
            {
                for (int i = segments; i >= 0; i--)
                    points.Add(CornerEllipsePoint(corner, radiusU, radiusV, i, segments));
            }
        }

        private static Point2D CornerEllipsePoint(RoundedCorner corner, double radiusU, double radiusV,
            int index, int segments)
        {
            double angle = -Math.PI * 0.5d - Math.PI * 0.5d * index / segments;
            double u = corner.Radius + Math.Cos(angle) * radiusU;
            double v = corner.Radius + Math.Sin(angle) * radiusV;
            return CornerPoint(corner, u, v);
        }

        private static void AppendCornerArc(List<Point2D> points, RoundedCorner corner, double radius,
            bool reverse)
        {
            if (radius <= GeometryEpsilon)
            {
                points.Add(CornerPoint(corner, corner.Radius, corner.Radius));
                return;
            }
            int segments = GetArcSegmentCount(radius);
            if (!reverse)
            {
                for (int i = 0; i <= segments; i++)
                    points.Add(CornerArcPoint(corner, radius, i, segments));
            }
            else
            {
                for (int i = segments; i >= 0; i--)
                    points.Add(CornerArcPoint(corner, radius, i, segments));
            }
        }

        private static Point2D CornerArcPoint(RoundedCorner corner, double radius, int index, int segments)
        {
            double angle = -Math.PI * 0.5d - Math.PI * 0.5d * index / segments;
            double u = corner.Radius + Math.Cos(angle) * radius;
            double v = corner.Radius + Math.Sin(angle) * radius;
            return CornerPoint(corner, u, v);
        }

        private static Point2D CornerPoint(RoundedCorner corner, double u, double v)
        {
            return new Point2D(corner.X + corner.SignX * u, corner.Z + corner.SignZ * v);
        }

        private static int GetArcSegmentCount(double radius)
        {
            if (radius <= MaximumArcChordError)
                return 2;
            double cosine = Math.Max(-1d, Math.Min(1d, 1d - MaximumArcChordError / radius));
            double maximumAngle = 2d * Math.Acos(cosine);
            if (maximumAngle <= GeometryEpsilon)
                return 4096;
            return Math.Max(2, Math.Min(4096, (int)Math.Ceiling((Math.PI * 0.5d) / maximumAngle)));
        }

        private static void AddStraightCurbBands(IReadOnlyList<RoadJunctionAccessProfile> profiles,
            RoadJunctionAccessGeometry[] accesses, List<RoundedCorner> corners, List<Polygon2D> curbPolygons)
        {
            for (int i = 0; i < profiles.Count; i++)
            {
                RoadJunctionAccessProfile profile = profiles[i];
                Vector2 direction = DirectionVector(profile.Direction);
                Vector2 right = new Vector2(direction.y, -direction.x);
                for (int side = -1; side <= 1; side += 2)
                {
                    float sidewalkWidth = side > 0 ? profile.RightSidewalkWidth : profile.LeftSidewalkWidth;
                    float bandWidth = Mathf.Min(CurbWidth, sidewalkWidth);
                    if (bandWidth <= CoordinateEpsilon)
                        continue;

                    float start = 0f;
                    foreach (RoundedCorner corner in corners)
                    {
                        if (corner.Radius <= 0f || !CornerHasCurbWidth(profiles, corner))
                            continue;
                        if (IsAccessCornerSide(profile.Direction, side, corner))
                            start = Mathf.Max(start, GetCornerLongitudinalStart(profiles, corner, profile.Direction) + corner.Radius);
                    }
                    float end = accesses[i].MouthDistance;
                    if (end - start <= CoordinateEpsilon)
                        continue;

                    float lateralCenter = side * profile.HalfRoadWidth;
                    float lateralOuter = lateralCenter + side * bandWidth;
                    var points = new List<Point2D>(4)
                    {
                        AccessPoint(direction, right, start, lateralCenter),
                        AccessPoint(direction, right, end, lateralCenter),
                        AccessPoint(direction, right, end, lateralOuter),
                        AccessPoint(direction, right, start, lateralOuter)
                    };
                    curbPolygons.Add(new Polygon2D(points));
                }
            }
        }

        private static Point2D AccessPoint(Vector2 direction, Vector2 right, double longitudinal, double lateral)
        {
            return new Point2D(direction.x * longitudinal + right.x * lateral,
                direction.y * longitudinal + right.y * lateral);
        }

        private static bool CornerHasCurbWidth(IReadOnlyList<RoadJunctionAccessProfile> profiles, RoundedCorner corner)
        {
            if (!TryGetCornerProfiles(profiles, corner, out RoadJunctionAccessProfile horizontal,
                    out RoadJunctionAccessProfile vertical))
                return false;
            return Mathf.Min(SidewalkWidthFacing(horizontal, 0, corner.SignZ),
                       SidewalkWidthFacing(vertical, corner.SignX, 0)) > CoordinateEpsilon;
        }

        private static bool IsAccessCornerSide(RoadJunctionDirection direction, int side, RoundedCorner corner)
        {
            bool horizontalAccess = direction == RoadJunctionDirection.East || direction == RoadJunctionDirection.West;
            RoadJunctionDirection horizontal = corner.SignX > 0 ? RoadJunctionDirection.East : RoadJunctionDirection.West;
            RoadJunctionDirection vertical = corner.SignZ > 0 ? RoadJunctionDirection.North : RoadJunctionDirection.South;
            if (horizontalAccess && direction == horizontal)
                return side == -corner.SignX * corner.SignZ;
            if (!horizontalAccess && direction == vertical)
                return side == corner.SignX * corner.SignZ;
            return false;
        }

        private static float GetCornerLongitudinalStart(IReadOnlyList<RoadJunctionAccessProfile> profiles,
            RoundedCorner corner, RoadJunctionDirection direction)
        {
            if (!TryGetCornerProfiles(profiles, corner, out RoadJunctionAccessProfile horizontal,
                    out RoadJunctionAccessProfile vertical))
                return 0f;
            bool isHorizontal = direction == (corner.SignX > 0 ? RoadJunctionDirection.East : RoadJunctionDirection.West);
            return isHorizontal ? vertical.HalfRoadWidth : horizontal.HalfRoadWidth;
        }

        private static List<Segment2D> BuildSegments(List<Polygon2D> polygons)
        {
            var segments = new List<Segment2D>();
            foreach (Polygon2D polygon in polygons)
            {
                for (int i = 0; i < polygon.Points.Count; i++)
                {
                    Point2D a = polygon.Points[i];
                    Point2D b = polygon.Points[(i + 1) % polygon.Points.Count];
                    if (SquaredDistance(a, b) > GeometryEpsilon * GeometryEpsilon)
                        segments.Add(new Segment2D(a, b));
                }
            }
            return segments;
        }

        private static List<double> BuildSweepBreaks(List<Segment2D> segments)
        {
            var values = new List<double>(segments.Count * 2);
            foreach (Segment2D segment in segments)
            {
                values.Add(segment.A.X);
                values.Add(segment.B.X);
            }
            for (int i = 0; i < segments.Count; i++)
            {
                Segment2D a = segments[i];
                double minAX = Math.Min(a.A.X, a.B.X);
                double maxAX = Math.Max(a.A.X, a.B.X);
                double minAZ = Math.Min(a.A.Z, a.B.Z);
                double maxAZ = Math.Max(a.A.Z, a.B.Z);
                for (int j = i + 1; j < segments.Count; j++)
                {
                    Segment2D b = segments[j];
                    if (Math.Max(b.A.X, b.B.X) <= minAX + GeometryEpsilon ||
                        Math.Min(b.A.X, b.B.X) >= maxAX - GeometryEpsilon ||
                        Math.Max(b.A.Z, b.B.Z) < minAZ - GeometryEpsilon ||
                        Math.Min(b.A.Z, b.B.Z) > maxAZ + GeometryEpsilon)
                        continue;
                    if (TrySegmentIntersectionX(a, b, out double x))
                        values.Add(x);
                }
            }
            values.Sort();
            var unique = new List<double>(values.Count);
            foreach (double value in values)
            {
                if (unique.Count == 0 || value - unique[unique.Count - 1] > GeometryEpsilon)
                    unique.Add(value);
            }
            return unique;
        }

        private static bool TrySegmentIntersectionX(Segment2D a, Segment2D b, out double x)
        {
            x = 0d;
            double rx = a.B.X - a.A.X;
            double rz = a.B.Z - a.A.Z;
            double sx = b.B.X - b.A.X;
            double sz = b.B.Z - b.A.Z;
            double denominator = Cross(rx, rz, sx, sz);
            if (Math.Abs(denominator) <= GeometryEpsilon)
                return false;
            double qx = b.A.X - a.A.X;
            double qz = b.A.Z - a.A.Z;
            double t = Cross(qx, qz, sx, sz) / denominator;
            double u = Cross(qx, qz, rx, rz) / denominator;
            if (t <= GeometryEpsilon || t >= 1d - GeometryEpsilon ||
                u <= GeometryEpsilon || u >= 1d - GeometryEpsilon)
                return false;
            x = a.A.X + t * rx;
            return true;
        }

        private static double Cross(double ax, double az, double bx, double bz) => ax * bz - az * bx;
        private static double SquaredDistance(Point2D a, Point2D b)
        {
            double x = a.X - b.X;
            double z = a.Z - b.Z;
            return x * x + z * z;
        }

        private static List<SweepCell> BuildSweepCells(List<double> xBreaks, List<Segment2D> segments,
            Func<Point2D, bool> contains)
        {
            var cells = new List<SweepCell>();
            for (int xIndex = 0; xIndex + 1 < xBreaks.Count; xIndex++)
            {
                double x0 = xBreaks[xIndex];
                double x1 = xBreaks[xIndex + 1];
                double width = x1 - x0;
                if (width <= GeometryEpsilon)
                    continue;
                double middleX = (x0 + x1) * 0.5d;
                var crossings = new List<SweepCrossing>();
                foreach (Segment2D segment in segments)
                {
                    double dx = segment.B.X - segment.A.X;
                    if (Math.Abs(dx) <= GeometryEpsilon)
                        continue;
                    double minX = Math.Min(segment.A.X, segment.B.X);
                    double maxX = Math.Max(segment.A.X, segment.B.X);
                    if (middleX <= minX || middleX >= maxX)
                        continue;
                    double slope = (segment.B.Z - segment.A.Z) / dx;
                    double zMiddle = segment.A.Z + slope * (middleX - segment.A.X);
                    double z0 = segment.A.Z + slope * (x0 - segment.A.X);
                    double z1 = segment.A.Z + slope * (x1 - segment.A.X);
                    crossings.Add(new SweepCrossing(zMiddle, z0, z1));
                }
                crossings.Sort((a, b) => a.ZAtMiddle.CompareTo(b.ZAtMiddle));
                var uniqueCrossings = new List<SweepCrossing>(crossings.Count);
                foreach (SweepCrossing crossing in crossings)
                {
                    if (uniqueCrossings.Count == 0 ||
                        crossing.ZAtMiddle - uniqueCrossings[uniqueCrossings.Count - 1].ZAtMiddle > GeometryEpsilon)
                        uniqueCrossings.Add(crossing);
                }

                for (int i = 0; i + 1 < uniqueCrossings.Count; i++)
                {
                    SweepCrossing lower = uniqueCrossings[i];
                    SweepCrossing upper = uniqueCrossings[i + 1];
                    if (upper.ZAtMiddle - lower.ZAtMiddle <= GeometryEpsilon)
                        continue;
                    if (!contains(new Point2D(middleX, (lower.ZAtMiddle + upper.ZAtMiddle) * 0.5d)))
                        continue;

                    double low0 = lower.ZAtLeft;
                    double low1 = lower.ZAtRight;
                    double high0 = upper.ZAtLeft;
                    double high1 = upper.ZAtRight;
                    if (high0 < low0 && low0 - high0 < 1e-7d) high0 = low0;
                    if (high1 < low1 && low1 - high1 < 1e-7d) high1 = low1;
                    if (high0 < low0 || high1 < low1)
                        continue;
                    SweepCell cell = new SweepCell(x0, x1, low0, low1, high0, high1);
                    if (HasNonZeroArea(cell))
                        cells.Add(cell);
                }
            }
            return cells;
        }

        private static bool HasNonZeroArea(SweepCell cell)
        {
            double area = (cell.LowerLeft.X * cell.LowerRight.Z - cell.LowerRight.X * cell.LowerLeft.Z) +
                          (cell.LowerRight.X * cell.UpperRight.Z - cell.UpperRight.X * cell.LowerRight.Z) +
                          (cell.UpperRight.X * cell.UpperLeft.Z - cell.UpperLeft.X * cell.UpperRight.Z) +
                          (cell.UpperLeft.X * cell.LowerLeft.Z - cell.LowerLeft.X * cell.UpperLeft.Z);
            return Math.Abs(area) > 1e-12d;
        }

        private static bool ContainsAnyPolygon(List<Polygon2D> polygons, Point2D point)
        {
            foreach (Polygon2D polygon in polygons)
            {
                bool inside = false;
                for (int i = 0, j = polygon.Points.Count - 1; i < polygon.Points.Count; j = i++)
                {
                    Point2D a = polygon.Points[i];
                    Point2D b = polygon.Points[j];
                    bool crosses = (a.Z > point.Z) != (b.Z > point.Z) &&
                                   point.X < (b.X - a.X) * (point.Z - a.Z) / (b.Z - a.Z) + a.X;
                    if (crosses)
                        inside = !inside;
                }
                if (inside)
                    return true;
            }
            return false;
        }

        private static RoadJunctionMeshData BuildFlatMesh(List<SweepCell> cells, float y)
        {
            var vertices = new List<Vector3>(cells.Count * 4);
            var uv = new List<Vector2>(cells.Count * 4);
            var triangles = new List<int>(cells.Count * 6);
            foreach (SweepCell cell in cells)
            {
                Vector3 ll = ToVertex(cell.LowerLeft, y);
                Vector3 lr = ToVertex(cell.LowerRight, y);
                Vector3 ul = ToVertex(cell.UpperLeft, y);
                Vector3 ur = ToVertex(cell.UpperRight, y);
                AddTopQuad(vertices, uv, triangles, ll, lr, ul, ur);
            }
            return new RoadJunctionMeshData(vertices, uv, triangles);
        }

        private static Vector3 ToVertex(Point2D point, float y) => new Vector3((float)point.X, y, (float)point.Z);

        private static void AddTopQuad(List<Vector3> vertices, List<Vector2> uv, List<int> triangles,
            Vector3 lowerLeft, Vector3 lowerRight, Vector3 upperLeft, Vector3 upperRight)
        {
            int start = vertices.Count;
            vertices.Add(lowerLeft); vertices.Add(lowerRight); vertices.Add(upperLeft); vertices.Add(upperRight);
            uv.Add(new Vector2(lowerLeft.x / 3f, lowerLeft.z / 3f));
            uv.Add(new Vector2(lowerRight.x / 3f, lowerRight.z / 3f));
            uv.Add(new Vector2(upperLeft.x / 3f, upperLeft.z / 3f));
            uv.Add(new Vector2(upperRight.x / 3f, upperRight.z / 3f));
            AddTriangleUp(triangles, vertices, start, start + 2, start + 1);
            AddTriangleUp(triangles, vertices, start + 1, start + 2, start + 3);
        }

        private static RoadJunctionMeshData BuildCurbMesh(List<SweepCell> cells, Func<Point2D, bool> containsCurb,
            List<RoundedCorner> corners, IReadOnlyList<RoadJunctionAccessProfile> profiles)
        {
            var vertices = new List<Vector3>(cells.Count * 24);
            var uv = new List<Vector2>(cells.Count * 24);
            var triangles = new List<int>(cells.Count * 36);
            var normals = new List<Vector3>(cells.Count * 24);
            foreach (SweepCell cell in cells)
            {
                Vector3 ll = ToVertex(cell.LowerLeft, CurbHeight);
                Vector3 lr = ToVertex(cell.LowerRight, CurbHeight);
                Vector3 ul = ToVertex(cell.UpperLeft, CurbHeight);
                Vector3 ur = ToVertex(cell.UpperRight, CurbHeight);
                AddTopQuad(vertices, uv, triangles, ll, lr, ul, ur);
                normals.Add(Vector3.up); normals.Add(Vector3.up); normals.Add(Vector3.up); normals.Add(Vector3.up);

                Vector3 bll = ToVertex(cell.LowerLeft, 0f);
                Vector3 blr = ToVertex(cell.LowerRight, 0f);
                Vector3 bul = ToVertex(cell.UpperLeft, 0f);
                Vector3 bur = ToVertex(cell.UpperRight, 0f);
                AddTriangleWithNormal(vertices, uv, normals, triangles, bll, blr, bul, false);
                AddTriangleWithNormal(vertices, uv, normals, triangles, blr, bur, bul, false);
                AddWallIfBoundary(vertices, uv, normals, triangles, ll, lr, bll, blr, containsCurb, corners, profiles);
                AddWallIfBoundary(vertices, uv, normals, triangles, lr, ur, blr, bur, containsCurb, corners, profiles);
                AddWallIfBoundary(vertices, uv, normals, triangles, ur, ul, bur, bul, containsCurb, corners, profiles);
                AddWallIfBoundary(vertices, uv, normals, triangles, ul, ll, bul, bll, containsCurb, corners, profiles);
            }
            return new RoadJunctionMeshData(vertices, uv, triangles, normals);
        }

        private static void AddTriangleUp(List<int> triangles, List<Vector3> vertices, int a, int b, int c)
        {
            Vector3 cross = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            if (cross.sqrMagnitude <= 1e-12f)
                return;
            if (cross.y < 0f) { int swap = b; b = c; c = swap; }
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }

        private static void AddTriangleWithNormal(List<Vector3> vertices, List<Vector2> uv, List<Vector3> normals,
            List<int> triangles, Vector3 a, Vector3 b, Vector3 c, bool upward)
        {
            Vector3 cross = Vector3.Cross(b - a, c - a);
            if (cross.sqrMagnitude <= 1e-12f)
                return;
            if ((upward && cross.y < 0f) || (!upward && cross.y > 0f))
            {
                Vector3 swap = b;
                b = c;
                c = swap;
            }
            int start = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            AddUv(uv, a); AddUv(uv, b); AddUv(uv, c);
            Vector3 faceNormal = upward ? Vector3.up : Vector3.down;
            normals.Add(faceNormal); normals.Add(faceNormal); normals.Add(faceNormal);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
        }

        private static void AddWallIfBoundary(List<Vector3> vertices, List<Vector2> uv, List<Vector3> normals,
            List<int> triangles, Vector3 topA, Vector3 topB, Vector3 bottomA, Vector3 bottomB,
            Func<Point2D, bool> containsCurb, List<RoundedCorner> corners,
            IReadOnlyList<RoadJunctionAccessProfile> profiles)
        {
            double dx = topB.x - topA.x;
            double dz = topB.z - topA.z;
            double length = Math.Sqrt(dx * dx + dz * dz);
            if (length <= GeometryEpsilon)
                return;
            double probe = Math.Min(1e-5d, Math.Max(1e-7d, length * 1e-5d));
            var outside = new Point2D((topA.x + topB.x) * 0.5d + dz / length * probe,
                (topA.z + topB.z) * 0.5d - dx / length * probe);
            if (containsCurb(outside))
                return;

            Vector3 first = Vector3.Cross(topB - topA, bottomA - topA);
            if (first.sqrMagnitude <= 1e-12f)
                return;
            float normalLength = Mathf.Sqrt(first.sqrMagnitude);
            Vector3 actualFaceNormal = first / normalLength;
            Vector3 normalA = GetCurbWallNormalAtPoint(topA, actualFaceNormal, corners, profiles);
            Vector3 normalB = GetCurbWallNormalAtPoint(topB, actualFaceNormal, corners, profiles);
            int start = vertices.Count;
            vertices.Add(topA); vertices.Add(topB); vertices.Add(bottomA); vertices.Add(bottomB);
            AddUv(uv, topA); AddUv(uv, topB); AddUv(uv, bottomA); AddUv(uv, bottomB);
            normals.Add(normalA); normals.Add(normalB); normals.Add(normalA); normals.Add(normalB);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start + 1); triangles.Add(start + 3); triangles.Add(start + 2);
        }

        private static Vector3 GetCurbWallNormalAtPoint(Vector3 point, Vector3 straightNormal,
            List<RoundedCorner> corners, IReadOnlyList<RoadJunctionAccessProfile> profiles)
        {
            foreach (RoundedCorner corner in corners)
            {
                double centerX = corner.X + corner.SignX * corner.Radius;
                double centerZ = corner.Z + corner.SignZ * corner.Radius;
                double dx = point.x - centerX;
                double dz = point.z - centerZ;
                double distance = Math.Sqrt(dx * dx + dz * dz);
                if (distance > GeometryEpsilon &&
                    Math.Abs(distance - corner.Radius) <= MaximumArcChordError * 3d)
                {
                    Vector3 candidate = new Vector3((float)(dx / distance), 0f, (float)(dz / distance));
                    if (Vector3.Dot(candidate, straightNormal) > 0.99f)
                        return candidate;
                }

                if (!TryGetCornerProfiles(profiles, corner, out RoadJunctionAccessProfile horizontal,
                        out RoadJunctionAccessProfile vertical))
                    continue;
                double horizontalBand = Math.Min(CurbWidth, SidewalkWidthFacing(horizontal, 0, corner.SignZ));
                double verticalBand = Math.Min(CurbWidth, SidewalkWidthFacing(vertical, corner.SignX, 0));
                double innerU = Math.Max(0d, corner.Radius - verticalBand);
                double innerV = Math.Max(0d, corner.Radius - horizontalBand);
                if (innerU <= GeometryEpsilon || innerV <= GeometryEpsilon)
                    continue;
                double localU = corner.SignX * (point.x - centerX);
                double localV = corner.SignZ * (point.z - centerZ);
                double ellipseValue = localU * localU / (innerU * innerU) +
                                      localV * localV / (innerV * innerV);
                double tolerance = MaximumArcChordError * 4d / Math.Min(innerU, innerV);
                if (Math.Abs(ellipseValue - 1d) <= tolerance)
                {
                    double normalX = -corner.SignX * localU / (innerU * innerU);
                    double normalZ = -corner.SignZ * localV / (innerV * innerV);
                    double normalLength = Math.Sqrt(normalX * normalX + normalZ * normalZ);
                    if (normalLength > GeometryEpsilon)
                    {
                        Vector3 candidate = new Vector3((float)(normalX / normalLength), 0f,
                            (float)(normalZ / normalLength));
                        if (Vector3.Dot(candidate, straightNormal) > 0.99f)
                            return candidate;
                    }
                }
            }
            return straightNormal;
        }

        private static void AddUv(List<Vector2> uv, Vector3 point)
        {
            if (uv != null)
                uv.Add(new Vector2(point.x / 3f, point.z / 3f));
        }

        private static void BuildMarkings(IReadOnlyList<RoadJunctionAccessProfile> profiles,
            RoadJunctionAccessGeometry[] accesses, out RoadJunctionMeshData crosswalks, out RoadJunctionMeshData stopLines)
        {
            var crosswalkVertices = new List<Vector3>();
            var crosswalkUv = new List<Vector2>();
            var crosswalkTriangles = new List<int>();
            var stopVertices = new List<Vector3>();
            var stopUv = new List<Vector2>();
            var stopTriangles = new List<int>();

            for (int i = 0; i < profiles.Count; i++)
            {
                RoadJunctionAccessProfile profile = profiles[i];
                RoadJunctionAccessGeometry access = accesses[i];
                Vector2 direction = DirectionVector(profile.Direction);
                Vector2 right = new Vector2(direction.y, -direction.x);
                if (profile.CrosswalkEnabled)
                {
                    float start = access.MouthDistance - profile.CrosswalkOffsetFromMouth - profile.CrosswalkDepth;
                    float end = start + profile.CrosswalkDepth;
                    AddCrosswalkStripes(crosswalkVertices, crosswalkUv, crosswalkTriangles, direction, right,
                        profile.HalfRoadWidth, start, end, profile.CrosswalkStripeDepth,
                        profile.CrosswalkGap, MarkingHeight);
                }
                if (profile.StopLineEnabled)
                {
                    float center = access.MouthDistance - profile.StopLineDistanceFromMouth;
                    float halfDepth = profile.StopLineDepth * 0.5f;
                    AddAccessStripe(stopVertices, stopUv, stopTriangles, direction, right,
                        profile.HalfRoadWidth, center - halfDepth, center + halfDepth, MarkingHeight);
                }
            }

            crosswalks = new RoadJunctionMeshData(crosswalkVertices, crosswalkUv, crosswalkTriangles);
            stopLines = new RoadJunctionMeshData(stopVertices, stopUv, stopTriangles);
        }

        private static void AddAccessStripe(List<Vector3> vertices, List<Vector2> uv, List<int> triangles,
            Vector2 direction, Vector2 right, float halfWidth, float longitudinalStart, float longitudinalEnd, float y)
        {
            Vector2 a = direction * longitudinalStart - right * halfWidth;
            Vector2 b = direction * longitudinalStart + right * halfWidth;
            Vector2 c = direction * longitudinalEnd - right * halfWidth;
            Vector2 d = direction * longitudinalEnd + right * halfWidth;
            AddQuad(vertices, uv, triangles,
                new Vector3(a.x, y, a.y), new Vector3(b.x, y, b.y),
                new Vector3(c.x, y, c.y), new Vector3(d.x, y, d.y));
        }

        private static void AddCrosswalkStripes(List<Vector3> vertices, List<Vector2> uv, List<int> triangles,
            Vector2 direction, Vector2 right, float halfWidth, float longitudinalStart, float longitudinalEnd,
            float stripeWidth, float gap, float y)
        {
            float step = stripeWidth + gap;
            for (float lateral = -halfWidth; lateral + CoordinateEpsilon < halfWidth; lateral += step)
            {
                float lateralEnd = Mathf.Min(halfWidth, lateral + stripeWidth);
                Vector2 a = direction * longitudinalStart + right * lateral;
                Vector2 b = direction * longitudinalStart + right * lateralEnd;
                Vector2 c = direction * longitudinalEnd + right * lateral;
                Vector2 d = direction * longitudinalEnd + right * lateralEnd;
                AddQuad(vertices, uv, triangles,
                    new Vector3(a.x, y, a.y), new Vector3(b.x, y, b.y),
                    new Vector3(c.x, y, c.y), new Vector3(d.x, y, d.y));
            }
        }

        private static void AddQuad(List<Vector3> vertices, List<Vector2> uv, List<int> triangles,
            Vector3 bottomLeft, Vector3 bottomRight, Vector3 topLeft, Vector3 topRight)
        {
            int start = vertices.Count;
            vertices.Add(bottomLeft); vertices.Add(bottomRight); vertices.Add(topLeft); vertices.Add(topRight);
            uv.Add(new Vector2(bottomLeft.x / 3f, bottomLeft.z / 3f));
            uv.Add(new Vector2(bottomRight.x / 3f, bottomRight.z / 3f));
            uv.Add(new Vector2(topLeft.x / 3f, topLeft.z / 3f));
            uv.Add(new Vector2(topRight.x / 3f, topRight.z / 3f));
            Vector3 normal = Vector3.Cross(bottomRight - bottomLeft, topLeft - bottomLeft);
            if (normal.y <= 0f)
            {
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
                triangles.Add(start + 1); triangles.Add(start + 2); triangles.Add(start + 3);
            }
            else
            {
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                triangles.Add(start + 1); triangles.Add(start + 3); triangles.Add(start + 2);
            }
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
