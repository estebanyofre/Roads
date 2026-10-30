using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TramaRoads
{
    public enum RoadSectionShape
    {
        Straight,
        CircularCurve,
        Composite
    }

    public enum RoadConnectorEnd
    {
        Start,
        End
    }

    /// <summary>Side of the road, viewed in the direction of increasing section station.</summary>
    public enum RoadSectionSide
    {
        Left,
        Right
    }

    /// <summary>Travel direction along a section's station axis.</summary>
    public enum RoadTravelDirection
    {
        IncreasingStation,
        DecreasingStation
    }

    /// <summary>
    /// World-space connector snapshot. Rotation.forward points away from the section.
    /// Width and sidewalk values remain in section-local metres.
    /// </summary>
    public readonly struct RoadConnector
    {
        public RoadConnectorEnd End { get; }
        /// <summary>Stable identifier unique to this section end.</summary>
        public string Id { get; }
        /// <summary>Stable identifier of the graph port at the other end, when synchronized into a network.</summary>
        public string ConnectedPortId { get; }
        public Vector3 Position { get; }
        public Quaternion Rotation { get; }
        /// <summary>Centreline tangent in the direction of increasing station.</summary>
        public Vector3 Tangent { get; }
        public Vector3 Normal { get; }
        /// <summary>Signed rise over run in the direction of increasing station.</summary>
        public float GradePercent { get; }
        public Vector3 OutwardDirection => Rotation * Vector3.forward;
        public int LaneCount { get; }
        public float LaneWidth { get; }
        public float LeftSidewalkWidth { get; }
        public float RightSidewalkWidth { get; }
        public float LeftShoulder { get; }
        public float RightShoulder { get; }
        public float RoadWidth => LaneCount * LaneWidth;
        public float SurfaceWidth => RoadWidth + LeftShoulder + RightShoulder;

        internal RoadConnector(RoadConnectorEnd end, string id, Vector3 position, Vector3 tangent,
            Vector3 normal, float gradePercent,
            int laneCount, float laneWidth, float leftSidewalkWidth, float rightSidewalkWidth,
            string connectedPortId = null, float leftShoulder = 0f, float rightShoulder = 0f)
        {
            End = end;
            Id = id;
            ConnectedPortId = connectedPortId;
            Position = position;
            Tangent = tangent.normalized;
            Normal = normal.normalized;
            GradePercent = gradePercent;
            Vector3 outwardTangent = end == RoadConnectorEnd.Start ? -Tangent : Tangent;
            Rotation = Quaternion.LookRotation(outwardTangent, Normal);
            LaneCount = laneCount;
            LaneWidth = laneWidth;
            LeftSidewalkWidth = leftSidewalkWidth;
            RightSidewalkWidth = rightSidewalkWidth;
            LeftShoulder = leftShoulder;
            RightShoulder = rightShoulder;
        }

        internal RoadConnector WithConnectedPortId(string connectedPortId)
        {
            return new RoadConnector(End, Id, Position, Tangent, Normal, GradePercent,
                LaneCount, LaneWidth, LeftSidewalkWidth, RightSidewalkWidth, connectedPortId, LeftShoulder, RightShoulder);
        }
    }

    public enum CenterLineStyle
    {
        None,
        Solid,
        Dashed,
        DoubleSolid
    }

    public enum RoadLineColor
    {
        White,
        Yellow
    }

    [Serializable]
    public sealed class CrosswalkFeature
    {
        public bool enabled = true;
        [Min(0f)] public float distance = 8f;
        [Min(0.5f)] public float depth = 2.5f;
        [Min(0.2f)] public float stripeWidth = 0.5f;
        [Min(0.1f)] public float stripeGap = 0.5f;
    }

    [Serializable]
    public sealed class SpeedLimitFeature : ISerializationCallbackReceiver
    {
        private const int CurrentSerializationVersion = 1;
        [SerializeField, HideInInspector] private int serializationVersion = CurrentSerializationVersion;

        public bool enabled = true;
        [Min(1)] public int kilometersPerHour = 40;
        [Min(0f)] public float distance = 18f;
        [Tooltip("Generate the upright roadside speed-limit sign. Existing speed-limit features keep this enabled by default.")]
        public bool signEnabled = true;
        [Tooltip("Generate a white circled speed marking on the selected lane.")]
        public bool roadMarkingEnabled;
        [Tooltip("Roadside sign location relative to increasing station. A left-side sign faces traffic moving toward decreasing station.")]
        public RoadSectionSide signSide = RoadSectionSide.Right;
        [Tooltip("Outside diameter of the round sign face, in metres.")]
        [Min(0.2f)] public float signDiameter = 1.05f;
        [Tooltip("Height of the sign face centre above the road surface, in metres.")]
        [Min(0.5f)] public float signCenterHeight = 2.2f;
        [Tooltip("Zero-based lane index from the left edge when viewed toward increasing station.")]
        [Min(0)] public int laneIndex;
        [Tooltip("Direction the painted number faces along the section.")]
        public RoadTravelDirection markingDirection = RoadTravelDirection.IncreasingStation;
        [Tooltip("Outside diameter of the painted circle. It must fit inside the selected lane.")]
        [Min(0.3f)] public float markingDiameter = 1.6f;

        public void OnBeforeSerialize() { }

        public void OnAfterDeserialize()
        {
            if (serializationVersion >= CurrentSerializationVersion)
                return;

            // Before per-feature display controls existed, every enabled speed-limit entry
            // generated a roadside sign. Preserve that appearance when old scenes are loaded.
            signEnabled = true;
            roadMarkingEnabled = false;
            signSide = RoadSectionSide.Right;
            signDiameter = 1.05f;
            signCenterHeight = 2.2f;
            laneIndex = 0;
            markingDirection = RoadTravelDirection.IncreasingStation;
            markingDiameter = 1.6f;
            serializationVersion = CurrentSerializationVersion;
        }
    }

    /// <summary>
    /// A driveway apron and lowered curb on one side of a road section. Station is the centre
    /// of the clear opening along the road; transitionLength extends the ramp past each edge.
    /// Height is the apron elevation at the outer sidewalk edge, measured from the road surface.
    /// </summary>
    [Serializable]
    public sealed class RoadDrivewayFeature
    {
        public bool enabled = true;
        public RoadSectionSide side = RoadSectionSide.Right;
        [Tooltip("Centre station of the clear curb opening, in metres along the section.")]
        [Min(0f)] public float station = 15f;
        [Tooltip("Clear opening width along the road, in metres.")]
        [Min(0.5f)] public float width = 3f;
        [Tooltip("Ramp transition length on each side of the opening, in metres. Minimum 0.1 m avoids an abrupt step.")]
        [Min(0.1f)] public float transitionLength = 1f;
        [Tooltip("Ramp height at the outer sidewalk edge. Valid range: 0 to 0.12 m; 0.12 m matches the existing sidewalk height.")]
        [Range(0f, 0.12f)] public float height = 0.12f;
    }

    /// <summary>A deterministic pavement depression. Station is its centre on the section.</summary>
    [Serializable]
    public sealed class RoadDamagePatchFeature
    {
        public bool enabled = true;
        [Min(0f)] public float station = 10f;
        [Min(0.3f)] public float length = 3f;
        public float lateralOffset;
        [Min(0.3f)] public float width = 2.5f;
        [Range(0.02f, 0.35f)] public float depth = 0.08f;
        [Range(0f, 1f)] public float rubbleAmount = 0.5f;
        public bool severe;
        [Tooltip("Adds static, non-convex colliders to the damaged patch and rubble. Visual damage otherwise preserves the ordinary road collision surface.")]
        public bool blockTraffic;
    }

    /// <summary>
    /// Parametric road section with straight and fixed-radius circular layouts.
    /// Dimensions are metres. Generated children can be rebuilt in the editor.
    /// </summary>
    [AddComponentMenu("Trama Roads/Road Section")]
    public sealed class RoadSection : MonoBehaviour
    {
        private const string GeneratedName = "__TramaGenerated";
        private const float SidewalkSurfaceOffset = 0.12f;
        private const float CurbBandWidth = 0.16f;
        private const float CurbHeight = 0.12f;
        private const float MinimumDrivewayWidth = 0.5f;
        private const float MinimumDrivewayTransitionLength = 0.1f;
        private const float SpeedMarkingLaneClearance = 0.08f;
        private const float SpeedMarkingEndClearance = 0.05f;
        private const float SpeedMarkingOverlapClearance = 0.05f;
        private const float SpeedMarkingSurfaceOffset = 0.025f;
        [SerializeField, HideInInspector] private List<Mesh> generatedMeshes = new List<Mesh>();
        [NonSerialized] private List<Mesh> stagingMeshSink;
        [SerializeField, HideInInspector] private RoadSection connectedFrom;
        [SerializeField, HideInInspector] private string stableId;
        private MaterialPropertyBlock surfacePropertyBlock;
        private bool surfaceProfilePropertiesApplied;

        private enum RenderBatchCategory
        {
            Sidewalk,
            Curb,
            Marking,
            Signage
        }

        private sealed class RenderBatch
        {
            public RenderBatchCategory Category;
            public Material Material;
            public int Layer;
            public MeshRenderer ReferenceRenderer;
            public readonly List<MeshRenderer> Sources = new List<MeshRenderer>();
        }

        [Header("Alignment")]
        [Tooltip("Straight keeps the original longitudinal layout. Circular Curve uses the signed angle and radius below.")]
        public RoadSectionShape shape = RoadSectionShape.Straight;
        public RoadAlignment alignment = new RoadAlignment();
        public RoadCrossSectionProfile crossSection = new RoadCrossSectionProfile();
        [Header("Road (meters)")]
        [Tooltip("Used by straight sections. One Unity unit represents one metre.")]
        [Min(1f)] public float length = 30f;
        [Tooltip("Requested curve radius at the road centreline. Small values are raised when needed to prevent the road or sidewalks folding.")]
        [Min(0.5f)] public float curveRadius = 20f;
        [Tooltip("Signed horizontal turn angle. Positive bends right, negative bends left. Supported range: -170 to 170 degrees.")]
        [Range(-170f, 170f)] public float curveAngleDegrees = 45f;
        [Range(1, 12)] public int laneCount = 2;
        [Min(2f)] public float laneWidth = 3f;
        [Min(0f)] public float leftSidewalkWidth = 2f;
        [Min(0f)] public float rightSidewalkWidth = 2f;

        [Header("Driveways")]
        [Tooltip("Optional driveway curb cuts and sidewalk aprons. Station is the opening centre; the transition extends on both ends. Left and right are relative to increasing station.")]
        public List<RoadDrivewayFeature> driveways = new List<RoadDrivewayFeature>();

        [Header("Damage")]
        [Tooltip("Optional pavement damage. Active rectangles must fit inside the road and cannot overlap. Intersections with markings or driveways are not checked.")]
        public List<RoadDamagePatchFeature> damagePatches = new List<RoadDamagePatchFeature>();
        [Tooltip("Optional material for pavement damage and rubble; falls back to Asphalt Material.")]
        public Material roadDamageMaterial;

        [Header("Markings")]
        public CenterLineStyle centerLine = CenterLineStyle.Dashed;
        public RoadLineColor centerLineColor = RoadLineColor.Yellow;
        public bool laneDividerLines = true;
        [Tooltip("Continuous white carriageway edges. Ramp mouths interrupt their corresponding side.")]
        public bool edgeLines;
        public List<CrosswalkFeature> crosswalks = new List<CrosswalkFeature>();
        public List<SpeedLimitFeature> speedLimits = new List<SpeedLimitFeature>();

        [Header("Surface preview")]
        [Tooltip("Darkens the asphalt and raises smoothness. Zero represents the dry material baseline.")]
        [Range(0f, 1f)] public float wetness;
        [Tooltip("Adds a warm earth tint and lowers smoothness. It can be combined with wetness.")]
        [Range(0f, 1f)] public float dirtAmount;
        [Tooltip("Controls puddle coverage for shaders with Trama puddle support. Effective coverage is also scaled by wetness.")]
        [Range(0f, 1f)] public float puddleCoverage;
        [Tooltip("Optional shared surface definition for asphalt. When empty, the material's current dry values are used.")]
        public RoadSurfaceProfile surfaceProfile;

        [Header("Preview materials")]
        public Material asphaltMaterial;
        public Material sidewalkMaterial;
        [Tooltip("Optional left-side sidewalk material. When empty, Sidewalk Material is used.")]
        public Material leftSidewalkMaterial;
        [Tooltip("Optional right-side sidewalk material. When empty, Sidewalk Material is used.")]
        public Material rightSidewalkMaterial;
        public Material curbMaterial;
        public Material whiteMarkingMaterial;
        public Material yellowMarkingMaterial;
        public Material signBorderMaterial;
        public Material signTextMaterial;

        public int EffectiveLaneCount => Mathf.Clamp(laneCount, 1, 12);
        public float EffectiveLaneWidth => Mathf.Max(2f, laneWidth);
        public float EffectiveLeftSidewalkWidth => Mathf.Max(0f, leftSidewalkWidth);
        public float EffectiveRightSidewalkWidth => Mathf.Max(0f, rightSidewalkWidth);
        public float RoadWidth => EffectiveLaneCount * EffectiveLaneWidth;
        public float PathLength => shape == RoadSectionShape.Composite ? alignment.Length : UsesCircularCurve
            ? EffectiveCurveRadius * Mathf.Abs(EffectiveCurveAngleRadians)
            : Mathf.Max(1f, length);
        /// <summary>Three-dimensional centreline length. PathLength remains horizontal station.</summary>
        public float SpatialLength => CreatePathSampler().CalculateSpatialLength();
        public RoadConnector StartConnector => GetConnector(RoadConnectorEnd.Start);
        public RoadConnector EndConnector => GetConnector(RoadConnectorEnd.End);
        public RoadSection ConnectedFrom => connectedFrom;
        public string StableId => EnsureStableId();
        public float EffectiveCurveRadius => Mathf.Max(MinimumSafeCurveRadius, Mathf.Max(0.5f, curveRadius));
        public RoadCrossSectionSample EvaluateCrossSection(float station) => crossSection != null
            ? crossSection.Evaluate(Mathf.Clamp(station, 0f, PathLength), EffectiveLaneCount, EffectiveLaneWidth)
            : new RoadCrossSectionSample(EffectiveLaneCount, EffectiveLaneWidth, 0f, 0f, 0f);

        /// <summary>Returns the side override when assigned, otherwise the legacy shared sidewalk material.</summary>
        public Material GetSidewalkMaterial(RoadSectionSide side)
        {
            if (side == RoadSectionSide.Left && leftSidewalkMaterial != null)
                return leftSidewalkMaterial;
            if (side == RoadSectionSide.Right && rightSidewalkMaterial != null)
                return rightSidewalkMaterial;
            return sidewalkMaterial;
        }

        [Header("Vertical profile")]
        [Tooltip("Optional centreline elevation in metres above this section origin. Stations use horizontal path distance.")]
        public RoadVerticalProfile verticalProfile = new RoadVerticalProfile();

        [Header("Reference plane")]
        [Tooltip("World-space normal of the fixed road reference plane. It permits a shared inclined plane without adding variable crossfall.")]
        public Vector3 referencePlaneNormal = Vector3.up;

        /// <summary>Snapshot used by editor transactions that must register generated meshes with Undo.</summary>
        public Mesh[] GetGeneratedMeshesSnapshot()
        {
            return generatedMeshes.FindAll(mesh => mesh != null).ToArray();
        }

        /// <summary>
        /// Releases ownership without destroying meshes. Editor tooling must immediately hand the
        /// returned snapshot and generated hierarchy to its own lifetime/Undo mechanism.
        /// </summary>
        public void ClearGeneratedMeshOwnershipForEditorTransaction()
        {
            generatedMeshes.Clear();
        }

        private bool UsesCircularCurve => shape == RoadSectionShape.CircularCurve && Mathf.Abs(curveAngleDegrees) >= 0.1f;
        private float EffectiveCurveAngleRadians => Mathf.Clamp(curveAngleDegrees, -170f, 170f) * Mathf.Deg2Rad;

        private float MinimumSafeCurveRadius
        {
            get
            {
                float halfRoad = RoadWidth * 0.5f;
                float outerSidewalk = halfRoad + Mathf.Max(EffectiveLeftSidewalkWidth, EffectiveRightSidewalkWidth);
                if(crossSection!=null&&crossSection.keys!=null)foreach(var key in crossSection.keys)if(key!=null)
                    outerSidewalk=Mathf.Max(outerSidewalk,key.laneWidth*EffectiveLaneCount*0.5f+
                        Mathf.Max(key.leftShoulder+EffectiveLeftSidewalkWidth,key.rightShoulder+EffectiveRightSidewalkWidth));
                return Mathf.Max(0.5f, outerSidewalk + 0.5f);
            }
        }

        /// <summary>Returns an explanation when the requested radius is raised to avoid folded offsets.</summary>
        public string GetCurveRadiusWarning()
        {
            if (!UsesCircularCurve || curveRadius >= MinimumSafeCurveRadius)
                return null;
            return "Requested radius " + curveRadius.ToString("0.##") + " m is too tight for this road profile. " +
                   "Geometry uses " + EffectiveCurveRadius.ToString("0.##") + " m to keep the road and sidewalks from folding.";
        }

        public string GetCurveParameterWarning()
        {
            if (shape != RoadSectionShape.CircularCurve)
                return null;
            if (curveAngleDegrees < -170f || curveAngleDegrees > 170f)
                return "Requested turn angle is outside the supported range; geometry is limited to -170 through 170 degrees.";
            return GetCurveRadiusWarning();
        }

        public RoadConnector GetConnector(RoadConnectorEnd end)
        {
            float distance = end == RoadConnectorEnd.Start ? 0f : PathLength;
            RoadPathSample sample = EvaluatePath(distance);
            string portName = end == RoadConnectorEnd.Start ? "start" : "end";
            RoadCrossSectionSample profile = EvaluateCrossSection(distance);
            return new RoadConnector(end, EnsureStableId() + ":" + portName, sample.Position,
                sample.Tangent, sample.Normal, sample.GradePercent,
                profile.LaneCount, profile.LaneWidth,
                EffectiveLeftSidewalkWidth, EffectiveRightSidewalkWidth, leftShoulder:profile.LeftShoulder,rightShoulder:profile.RightShoulder);
        }

        /// <summary>
        /// Evaluates the centreline at horizontal station and returns its world position and
        /// orthonormal three-dimensional road frame. Stations are clamped to PathLength.
        /// </summary>
        public RoadPathSample EvaluatePath(float station)
        {
            return CreatePathSampler().Evaluate(transform, station);
        }

        /// <summary>Creates a reusable sampler snapshot in the section's local frame.</summary>
        public RoadPathSampler CreatePathSampler()
        {
            Vector3 localNormal = Quaternion.Inverse(transform.rotation) * referencePlaneNormal;
            return new RoadPathSampler(PathLength, shape, EffectiveCurveRadius, curveAngleDegrees,
                verticalProfile, localNormal, shape == RoadSectionShape.Composite ? alignment : null, crossSection);
        }

        /// <summary>Validates data used by Rebuild without changing the transform or generated meshes.</summary>
        public bool TryValidateForRebuild(out string error, out string warning)
        {
            error = null;
            warning = null;
            if (!HasUnitWorldScale(transform))
            {
                error = "Road sections require unscaled transforms so dimensions stay in metres.";
                return false;
            }
            if (!HasYawOnlyRotation(transform.rotation))
            {
                error = "Road sections must use yaw-only rotation; vertical grade belongs in the profile.";
                return false;
            }
            if (!IsValidReferencePlane(referencePlaneNormal, out error))
                return false;
            if (!IsFinite(length) || !IsFinite(curveRadius) || !IsFinite(curveAngleDegrees) ||
                !IsFinite(laneWidth) || !IsFinite(leftSidewalkWidth) || !IsFinite(rightSidewalkWidth) ||
                !IsFinite(wetness) || !IsFinite(dirtAmount) || !IsFinite(puddleCoverage))
            {
                error = "Road dimensions and alignment values must be finite.";
                return false;
            }
            if (shape != RoadSectionShape.Straight && shape != RoadSectionShape.CircularCurve && shape != RoadSectionShape.Composite)
            {
                error = "Road section shape is invalid.";
                return false;
            }
            if (shape == RoadSectionShape.Composite && (alignment == null || !alignment.TryValidate(out error)))
            { if (error == null) error = "Composite alignment is missing."; return false; }
            if (crossSection != null && !crossSection.TryValidate(PathLength, EffectiveLaneCount, out error)) return false;
            if (shape == RoadSectionShape.Composite)
            {
                float widest = RoadWidth * 0.5f + Mathf.Max(EffectiveLeftSidewalkWidth, EffectiveRightSidewalkWidth);
                if (crossSection != null && crossSection.keys != null) foreach (var key in crossSection.keys)
                    widest = Mathf.Max(widest, key.laneWidth * EffectiveLaneCount * 0.5f +
                        Mathf.Max(key.leftShoulder + EffectiveLeftSidewalkWidth, key.rightShoulder + EffectiveRightSidewalkWidth));
                if (alignment.MaximumCurvature * (widest + 0.1f) >= 1f)
                { error = "Alignment radius is too small for the cross-section; road edges would fold."; return false; }
            }
            if (crosswalks != null)
            {
                foreach (CrosswalkFeature crossing in crosswalks)
                {
                    if (crossing != null && (!IsFinite(crossing.distance) || !IsFinite(crossing.depth) ||
                                             !IsFinite(crossing.stripeWidth) || !IsFinite(crossing.stripeGap)))
                    {
                        error = "Crosswalk dimensions and stations must be finite.";
                        return false;
                    }
                }
            }
            if (!TryValidateSpeedLimits(out error))
                return false;
            if (!TryValidateDriveways(out error))
                return false;
            if (!TryValidateDamagePatches(out error))
                return false;
            if (verticalProfile != null && !verticalProfile.TryValidate(PathLength, out error, out warning))
                return false;

            RoadPathSampler pathSampler = CreatePathSampler();
            if (!pathSampler.TryValidateTotalGrade(
                    RoadVerticalProfile.TechnicalMaximumGradePercent, out error))
                return false;
            if (!pathSampler.TryValidateTotalGrade(RoadVerticalProfile.DesignWarningGradePercent, out _))
            {
                const string combinedGradeWarning =
                    "Combined reference-plane and vertical-profile grade may exceed the provisional 8% design warning threshold.";
                warning = string.IsNullOrEmpty(warning)
                    ? combinedGradeWarning
                    : warning + " " + combinedGradeWarning;
            }

            if (connectedFrom != null)
            {
                if (!HasUnitWorldScale(transform) || !HasUnitWorldScale(connectedFrom.transform))
                {
                    error = "Connector snapping requires unscaled section transforms so dimensions stay in metres.";
                    return false;
                }
                if (!HasYawOnlyRotation(connectedFrom.transform.rotation))
                {
                    error = "The previous section must use yaw-only rotation; vertical grade belongs in its profile.";
                    return false;
                }
                if (connectedFrom.verticalProfile != null &&
                    !connectedFrom.verticalProfile.TryValidate(connectedFrom.PathLength, out error, out _))
                    return false;
                if (!connectedFrom.CreatePathSampler().TryValidateTotalGrade(
                        RoadVerticalProfile.TechnicalMaximumGradePercent, out error))
                    return false;
                if (!ProfilesMatchForContinuation(this, connectedFrom, out error))
                    return false;
            }
            return true;
        }

        private bool TryValidateSpeedLimits(out string error)
        {
            error = null;
            if (speedLimits == null)
                return true;

            var markingIntervalsByLane = new List<Vector2>[EffectiveLaneCount];
            float halfRoad = RoadWidth * 0.5f;
            for (int i = 0; i < speedLimits.Count; i++)
            {
                SpeedLimitFeature speed = speedLimits[i];
                if (speed == null)
                    continue;
                if (!IsFinite(speed.distance) || !IsFinite(speed.signDiameter) ||
                    !IsFinite(speed.signCenterHeight) || !IsFinite(speed.markingDiameter))
                {
                    error = "Speed-limit stations and dimensions must be finite.";
                    return false;
                }
                if (!speed.enabled)
                    continue;

                if (speed.signEnabled)
                {
                    if (speed.signSide != RoadSectionSide.Left && speed.signSide != RoadSectionSide.Right)
                    {
                        error = "Speed sign " + i + " has an invalid roadside placement.";
                        return false;
                    }
                    if (speed.signDiameter < 0.2f || speed.signCenterHeight < 0.5f ||
                        speed.signCenterHeight <= speed.signDiameter * 0.5f + 0.1f)
                    {
                        error = "Speed sign " + i + " needs a diameter of at least 0.2 m and its centre must sit at least 0.1 m above the sign radius.";
                        return false;
                    }
                }

                if (!speed.roadMarkingEnabled)
                    continue;
                if (speed.laneIndex < 0 || speed.laneIndex >= EffectiveLaneCount)
                {
                    error = "Speed marking " + i + " lane index must select one of the road's lanes.";
                    return false;
                }
                if (speed.markingDirection != RoadTravelDirection.IncreasingStation &&
                    speed.markingDirection != RoadTravelDirection.DecreasingStation)
                {
                    error = "Speed marking " + i + " has an invalid travel direction.";
                    return false;
                }
                float radius = speed.markingDiameter * 0.5f;
                float minimumLaneWidth = Mathf.Min(EvaluateCrossSection(speed.distance - radius).LaneWidth,
                    EvaluateCrossSection(speed.distance + radius).LaneWidth);
                if (crossSection != null && crossSection.HasKeys)
                    foreach (var key in crossSection.keys)
                        if (key.station >= speed.distance - radius && key.station <= speed.distance + radius)
                            minimumLaneWidth = Mathf.Min(minimumLaneWidth, key.laneWidth);
                if (speed.markingDiameter < 0.3f ||
                    speed.markingDiameter > minimumLaneWidth - SpeedMarkingLaneClearance * 2f)
                {
                    error = "Speed marking " + i + " must fit inside its lane with at least 0.08 m of clearance on each side.";
                    return false;
                }

                if (speed.distance - radius < SpeedMarkingEndClearance ||
                    speed.distance + radius > PathLength - SpeedMarkingEndClearance)
                {
                    error = "Speed marking " + i + " circle must fit inside the section's station range.";
                    return false;
                }

                float laneCenter = -halfRoad + (speed.laneIndex + 0.5f) * EffectiveLaneWidth;
                float nearestProfileLaneCenter = laneCenter * minimumLaneWidth / EffectiveLaneWidth;
                if (centerLine != CenterLineStyle.None)
                {
                    float[] lineCenters = centerLine == CenterLineStyle.DoubleSolid
                        ? new[] { -0.12f, 0.12f }
                        : new[] { 0f };
                    float lineHalfWidth = centerLine == CenterLineStyle.DoubleSolid ? 0.05f : 0.06f;
                    foreach (float lineCenter in lineCenters)
                    {
                        if (Mathf.Abs(nearestProfileLaneCenter - lineCenter) < radius + lineHalfWidth + SpeedMarkingLaneClearance)
                        {
                            error = "Speed marking " + i + " overlaps the road's central line; select a different lane or remove the central line.";
                            return false;
                        }
                    }
                }

                if (crosswalks != null)
                {
                    foreach (CrosswalkFeature crossing in crosswalks)
                    {
                        if (crossing == null || !crossing.enabled)
                            continue;
                        float crossingStart = Mathf.Clamp(crossing.distance, 0f, PathLength);
                        float crossingEnd = Mathf.Min(crossingStart + Mathf.Max(0.5f, crossing.depth), PathLength);
                        if (speed.distance + radius + SpeedMarkingOverlapClearance > crossingStart &&
                            speed.distance - radius - SpeedMarkingOverlapClearance < crossingEnd)
                        {
                            error = "Speed marking " + i + " overlaps a crosswalk.";
                            return false;
                        }
                    }
                }

                List<Vector2> laneIntervals = markingIntervalsByLane[speed.laneIndex] ??
                    (markingIntervalsByLane[speed.laneIndex] = new List<Vector2>());
                var interval = new Vector2(speed.distance - radius, speed.distance + radius);
                foreach (Vector2 existing in laneIntervals)
                {
                    if (interval.x - SpeedMarkingOverlapClearance < existing.y &&
                        interval.y + SpeedMarkingOverlapClearance > existing.x)
                    {
                        error = "Speed markings cannot overlap in the same lane.";
                        return false;
                    }
                }
                laneIntervals.Add(interval);
            }
            return true;
        }

        private bool TryValidateDriveways(out string error)
        {
            error = null;
            if (driveways == null)
                return true;

            var leftIntervals = new List<Vector2>();
            var rightIntervals = new List<Vector2>();
            for (int i = 0; i < driveways.Count; i++)
            {
                RoadDrivewayFeature driveway = driveways[i];
                if (driveway == null)
                    continue;
                if (!IsFinite(driveway.station) || !IsFinite(driveway.width) ||
                    !IsFinite(driveway.transitionLength) || !IsFinite(driveway.height))
                {
                    error = "Driveway " + i + " station, width, transition and height must be finite.";
                    return false;
                }
                if (driveway.side != RoadSectionSide.Left && driveway.side != RoadSectionSide.Right)
                {
                    error = "Driveway " + i + " has an invalid road side.";
                    return false;
                }
                if (!driveway.enabled)
                    continue;
                if (driveway.width < MinimumDrivewayWidth || driveway.transitionLength < MinimumDrivewayTransitionLength ||
                    driveway.height < 0f || driveway.height > SidewalkSurfaceOffset)
                {
                    error = "Driveway " + i + " needs a width of at least 0.5 m, a transition of at least 0.1 m, and a height from 0 to 0.12 m.";
                    return false;
                }

                float sidewalkWidth = driveway.side == RoadSectionSide.Left
                    ? EffectiveLeftSidewalkWidth
                    : EffectiveRightSidewalkWidth;
                if (sidewalkWidth <= 0.001f)
                {
                    error = "Driveway " + i + " requires a sidewalk on its selected side.";
                    return false;
                }

                float openStart = driveway.station - driveway.width * 0.5f;
                float openEnd = driveway.station + driveway.width * 0.5f;
                float rampStart = openStart - driveway.transitionLength;
                float rampEnd = openEnd + driveway.transitionLength;
                if (!IsFinite(rampStart) || !IsFinite(rampEnd) ||
                    rampStart < 0f || rampEnd > PathLength)
                {
                    error = "Driveway " + i + " opening and transitions must fit inside the road section.";
                    return false;
                }

                (driveway.side == RoadSectionSide.Left ? leftIntervals : rightIntervals)
                    .Add(new Vector2(rampStart, rampEnd));
            }

            if (HasOverlappingDrivewayIntervals(leftIntervals) || HasOverlappingDrivewayIntervals(rightIntervals))
            {
                error = "Driveway openings and transitions cannot overlap on the same side of a section.";
                return false;
            }
            return true;
        }

        private bool TryValidateDamagePatches(out string error)
        {
            error = null;
            if (damagePatches == null) return true;
            for (int i = 0; i < damagePatches.Count; i++)
            {
                RoadDamagePatchFeature patch = damagePatches[i];
                if (patch == null || !patch.enabled) continue;
                float availableWidth=RoadWidth;
                if(crossSection!=null&&crossSection.HasKeys)
                {
                    float start=patch.station-patch.length*0.5f,end=patch.station+patch.length*0.5f;
                    availableWidth=Mathf.Min(EvaluateCrossSection(start).CarriagewayWidth,EvaluateCrossSection(end).CarriagewayWidth);
                    foreach(var key in crossSection.keys)if(key.station>start&&key.station<end)
                        availableWidth=Mathf.Min(availableWidth,key.laneWidth*EffectiveLaneCount);
                }
                if (!RoadDamageMeshBuilder.TryValidate(patch, PathLength, availableWidth, out string reason))
                {
                    error = "Damage patch " + i + ": " + reason;
                    return false;
                }
                for (int j = 0; j < i; j++)
                {
                    RoadDamagePatchFeature previous = damagePatches[j];
                    if (previous == null || !previous.enabled) continue;
                    float stationOverlap = (patch.length + previous.length) * 0.5f -
                                           Mathf.Abs(patch.station - previous.station);
                    float lateralOverlap = (patch.width + previous.width) * 0.5f -
                                           Mathf.Abs(patch.lateralOffset - previous.lateralOffset);
                    if (stationOverlap > 0.01f && lateralOverlap > 0.01f)
                    {
                        error = "Damage patches " + j + " and " + i + " overlap (tolerance 0.01 m).";
                        return false;
                    }
                }
            }
            return true;
        }

        private static bool HasOverlappingDrivewayIntervals(List<Vector2> intervals)
        {
            intervals.Sort((left, right) => left.x.CompareTo(right.x));
            for (int i = 1; i < intervals.Count; i++)
            {
                if (intervals[i].x < intervals[i - 1].y)
                    return true;
            }
            return false;
        }

        /// <summary>Checks whether this section can connect to the previous section without moving either.</summary>
        public bool CanConnectStartTo(RoadSection previousSection, out string reason)
        {
            if (previousSection == null)
            {
                reason = "A previous road section is required.";
                return false;
            }
            if (previousSection == this)
            {
                reason = "A section cannot connect to itself.";
                return false;
            }
            if (WouldCreateConnectionCycle(previousSection))
            {
                reason = "The connection would create a cycle in the section chain.";
                return false;
            }
            if (!HasUnitWorldScale(transform) || !HasUnitWorldScale(previousSection.transform))
            {
                reason = "Connector snapping requires unscaled section transforms so dimensions stay in metres.";
                return false;
            }
            if (verticalProfile != null && !verticalProfile.TryValidate(PathLength, out reason, out _))
                return false;
            if (previousSection.verticalProfile != null &&
                !previousSection.verticalProfile.TryValidate(previousSection.PathLength, out reason, out _))
                return false;
            if (!CreatePathSampler().TryValidateTotalGrade(
                    RoadVerticalProfile.TechnicalMaximumGradePercent, out reason) ||
                !previousSection.CreatePathSampler().TryValidateTotalGrade(
                    RoadVerticalProfile.TechnicalMaximumGradePercent, out reason))
                return false;
            if (!HasYawOnlyRotation(previousSection.transform.rotation))
            {
                reason = "The previous section must use yaw-only rotation; vertical grade belongs in its profile.";
                return false;
            }
            return ProfilesMatchForContinuation(this, previousSection, out reason);
        }

        /// <summary>
        /// Places this section's start connector against a previous section's end connector.
        /// The operation snaps transforms only; it does not create a persistent road-graph link.
        /// </summary>
        public bool TrySnapStartTo(RoadSection previousSection, out string reason)
        {
            if (!CanConnectStartTo(previousSection, out reason))
                return false;
            RoadConnector target = previousSection.EndConnector;
            GetLocalPathFrame(0f, out Vector3 sourceLocalPosition, out Quaternion sourceLocalRotation);
            EvaluateVertical(0f, out float startElevation, out _);
            sourceLocalPosition += Vector3.up * startElevation;

            Vector3 horizontalTangent = target.Tangent;
            horizontalTangent.y = 0f;
            if (horizontalTangent.sqrMagnitude <= 0.000001f)
            {
                reason = "The previous section has no usable horizontal connector direction.";
                return false;
            }
            Quaternion desiredWorldHeading = Quaternion.LookRotation(horizontalTangent.normalized, Vector3.up);
            Quaternion worldRotation = desiredWorldHeading * Quaternion.Inverse(sourceLocalRotation);
            worldRotation = Quaternion.Euler(0f, worldRotation.eulerAngles.y, 0f);
            Vector3 worldPosition = target.Position - worldRotation * sourceLocalPosition;
            transform.SetPositionAndRotation(worldPosition, worldRotation);
            reason = null;
            return true;
        }

        /// <summary>
        /// Snaps this section and records a persistent upstream link. Rebuilding the upstream
        /// section then rebuilds and repositions this section and every downstream section.
        /// </summary>
        public bool TryConnectStartTo(RoadSection previousSection, out string reason)
        {
            if (!CanConnectStartTo(previousSection, out reason))
                return false;
            if (!TrySnapStartTo(previousSection, out reason))
                return false;

            connectedFrom = previousSection;
            return true;
        }

        public void DisconnectStart()
        {
            connectedFrom = null;
        }

        public void RefreshSurfacePreview()
        {
            Transform generated = transform.Find(GeneratedName);
            if (generated == null)
                return;
            foreach (MeshRenderer renderer in generated.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.name == "Asphalt" || renderer.name == "Asphalt with damage")
                    ApplyAsphaltSurfaceProperties(renderer);
            }
        }

        private bool WouldCreateConnectionCycle(RoadSection candidate)
        {
            var visited = new HashSet<RoadSection>();
            RoadSection current = candidate;
            while (current != null && visited.Add(current))
            {
                if (current == this)
                    return true;
                current = current.connectedFrom;
            }
            return current != null;
        }

        private static bool ProfilesMatchForContinuation(RoadSection next, RoadSection previous, out string reason)
        {
            if (!IsValidReferencePlane(next.referencePlaneNormal, out reason) ||
                !IsValidReferencePlane(previous.referencePlaneNormal, out reason) ||
                !TryGetValidReferencePlane(next.referencePlaneNormal, out Vector3 nextPlaneNormal) ||
                !TryGetValidReferencePlane(previous.referencePlaneNormal, out Vector3 previousPlaneNormal))
            {
                if (string.IsNullOrEmpty(reason))
                    reason = "Both sections need a finite, upward reference-plane normal.";
                return false;
            }
            if (Vector3.Dot(nextPlaneNormal, previousPlaneNormal) < 0.9999985f)
            {
                reason = "Reference-plane normals differ; connected sections must share one fixed plane.";
                return false;
            }
            if (next.EffectiveLaneCount != previous.EffectiveLaneCount)
            {
                reason = "Lane counts differ; use an explicit transition section.";
                return false;
            }
            var nextProfile=next.EvaluateCrossSection(0f);var previousProfile=previous.EvaluateCrossSection(previous.PathLength);
            if (!Approximately(nextProfile.LaneWidth, previousProfile.LaneWidth) ||
                !Approximately(nextProfile.LeftShoulder,previousProfile.LeftShoulder)||!Approximately(nextProfile.RightShoulder,previousProfile.RightShoulder)||
                !Approximately(nextProfile.BankDegrees,previousProfile.BankDegrees))
            {
                reason = "Lane widths differ; a direct connection would change the road profile abruptly.";
                return false;
            }
            if (!Approximately(next.EffectiveLeftSidewalkWidth, previous.EffectiveLeftSidewalkWidth) ||
                !Approximately(next.EffectiveRightSidewalkWidth, previous.EffectiveRightSidewalkWidth))
            {
                reason = "Sidewalk widths differ; use a profile transition before connecting these sections.";
                return false;
            }

            next.EvaluateVertical(0f, out _, out float nextStartGrade);
            previous.EvaluateVertical(previous.PathLength, out _, out float previousEndGrade);
            if (!Approximately(nextStartGrade * 100f, previousEndGrade * 100f))
            {
                reason = "Endpoint grades differ; add a vertical transition before connecting these sections.";
                return false;
            }

            reason = null;
            return true;
        }

        private void EvaluateVertical(float station, out float elevation, out float grade)
        {
            if (verticalProfile == null)
            {
                elevation = 0f;
                grade = 0f;
                return;
            }
            verticalProfile.Evaluate(station, PathLength, out elevation, out float gradePercent);
            grade = gradePercent * 0.01f;
        }

        private string EnsureStableId()
        {
            if (string.IsNullOrEmpty(stableId))
                stableId = Guid.NewGuid().ToString("N");
            return stableId;
        }

        internal string EnsureUniqueStableId(HashSet<string> usedIds)
        {
            string id = EnsureStableId();
            if (usedIds.Add(id))
                return id;

            do
            {
                stableId = Guid.NewGuid().ToString("N");
            }
            while (!usedIds.Add(stableId));
            return stableId;
        }

        private static bool HasYawOnlyRotation(Quaternion rotation)
        {
            Vector3 up = rotation * Vector3.up;
            return Vector3.Dot(up.normalized, Vector3.up) > 0.9999f;
        }

        private static bool Approximately(float a, float b) => Mathf.Abs(a - b) <= 0.01f;

        private static bool IsValidReferencePlane(Vector3 normal, out string error)
        {
            if (!TryGetValidReferencePlane(normal, out Vector3 normalized))
            {
                error = "Reference-plane normal must be finite, nonzero and point upward.";
                return false;
            }

            float maximumGradePercent = Mathf.Sqrt(normalized.x * normalized.x + normalized.z * normalized.z) /
                                        normalized.y * 100f;
            if (maximumGradePercent > RoadVerticalProfile.TechnicalMaximumGradePercent + 0.001f)
            {
                error = "Reference-plane slope exceeds the technical maximum grade of " +
                        RoadVerticalProfile.TechnicalMaximumGradePercent.ToString("0.#") + "%.";
                return false;
            }

            error = null;
            return true;
        }

        private static bool TryGetValidReferencePlane(Vector3 normal, out Vector3 normalized)
        {
            normalized = Vector3.zero;
            if (!IsFinite(normal.x) || !IsFinite(normal.y) || !IsFinite(normal.z) ||
                normal.sqrMagnitude <= 0.000001f)
                return false;
            normalized = normal.normalized;
            return normalized.y > 0.0001f;
        }

        private static bool HasUnitWorldScale(Transform target)
        {
            Vector3 scale = target.lossyScale;
            return Mathf.Abs(scale.x - 1f) <= 0.001f &&
                   Mathf.Abs(scale.y - 1f) <= 0.001f &&
                   Mathf.Abs(scale.z - 1f) <= 0.001f;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public void Rebuild()
        {
            if (!TryRebuild(out string error))
                Debug.LogWarning("Trama Roads kept the previous road geometry because " + error, this);
        }

        /// <summary>Editor entry point that records the staged replacement as one undoable rebuild.</summary>
        public void RebuildWithUndo()
        {
            if (!TryRebuildWithUndo(out string error))
                Debug.LogWarning("Trama Roads kept the previous road geometry because " + error, this);
        }

        public bool TryRebuild(out string error)
        {
            return TryRebuild(new HashSet<RoadSection>(), false, out error);
        }

        public bool TryRebuildWithUndo(out string error)
        {
            return TryRebuild(new HashSet<RoadSection>(), true, out error);
        }

        private bool TryRebuild(HashSet<RoadSection> rebuiltSections, bool recordUndo, out string error)
        {
            error = null;
            if (rebuiltSections.Contains(this))
                return true;

            if (!TryValidateForRebuild(out string validationError, out string validationWarning))
            {
                error = "rebuild validation failed: " + validationError;
                return false;
            }

#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
                UnityEditor.Undo.RegisterCompleteObjectUndo(
                    new UnityEngine.Object[] { this, transform }, "Rebuild road section");
#endif
            Vector3 originalPosition = transform.position;
            Quaternion originalRotation = transform.rotation;
            if (connectedFrom != null && !TrySnapStartTo(connectedFrom, out string connectionReason))
            {
                error = "the connection could not be preserved: " + connectionReason;
                return false;
            }
            if (!rebuiltSections.Add(this))
                return true;

            if (!string.IsNullOrEmpty(validationWarning))
                Debug.LogWarning(validationWarning, this);

            Transform old = transform.Find(GeneratedName);
            Mesh[] oldMeshes = GetGeneratedMeshesSnapshot();
            if (!TryCreateStagedHierarchy(out GameObject stagedRoot, out List<Mesh> stagedMeshes,
                    out string stagingError))
            {
                if (connectedFrom != null)
                    transform.SetPositionAndRotation(originalPosition, originalRotation);
                error = "generation staging failed: " + stagingError;
                return false;
            }

            CommitStagedHierarchy(old, oldMeshes, stagedRoot, stagedMeshes, recordUndo);

            RoadSection[] sceneSections = FindObjectsByType<RoadSection>(FindObjectsInactive.Include);
            foreach (RoadSection section in sceneSections)
            {
                if (section != null && section.connectedFrom == this)
                {
                    if (!section.TryRebuild(rebuiltSections, recordUndo, out error))
                        return false;
                }
            }
            return true;
        }

        private bool TryCreateStagedHierarchy(out GameObject root, out List<Mesh> meshes, out string error)
        {
            root = null;
            meshes = new List<Mesh>();
            error = null;
            List<Mesh> previousSink = stagingMeshSink;
            stagingMeshSink = meshes;
            try
            {
                root = new GameObject(GeneratedName);
                root.transform.SetParent(transform, false);

                float safeLength = PathLength;
                int safeLaneCount = EffectiveLaneCount;
                float safeLaneWidth = EffectiveLaneWidth;
                float width = RoadWidth;
                float half = width * 0.5f;

                string curveWarning = GetCurveParameterWarning();
                if (!string.IsNullOrEmpty(curveWarning))
                    Debug.LogWarning(curveWarning, this);

                AddSurface(root.transform, "Asphalt", -half, half, 0f, safeLength, 0f, asphaltMaterial);
                AddDamagePatches(root.transform, half, safeLength);

                float leftWidth = EffectiveLeftSidewalkWidth;
                float rightWidth = EffectiveRightSidewalkWidth;
                if (leftWidth > 0f)
                    AddSidewalkWithDriveways(root.transform, "Left", RoadSectionSide.Left,
                        -1f, -half, leftWidth, safeLength);
                if (rightWidth > 0f)
                    AddSidewalkWithDriveways(root.transform, "Right", RoadSectionSide.Right,
                        1f, half, rightWidth, safeLength);

                Material centerMaterial = centerLineColor == RoadLineColor.Yellow ? yellowMarkingMaterial : whiteMarkingMaterial;
                if (centerLine == CenterLineStyle.Solid)
                    AddRoadStripe(root.transform, "Center line", 0f, 0f, safeLength, 0.12f, centerMaterial);
                else if (centerLine == CenterLineStyle.DoubleSolid)
                {
                    AddRoadStripe(root.transform, "Center line left", -0.12f, 0f, safeLength, 0.1f, centerMaterial);
                    AddRoadStripe(root.transform, "Center line right", 0.12f, 0f, safeLength, 0.1f, centerMaterial);
                }
                else if (centerLine == CenterLineStyle.Dashed)
                    AddDashedLine(root.transform, "Center dash", 0f, safeLength, centerMaterial);

                if (laneDividerLines)
                {
                    for (int lane = 1; lane < safeLaneCount; lane++)
                    {
                        float x = -half + lane * safeLaneWidth;
                        if (Mathf.Abs(x) < 0.01f && centerLine != CenterLineStyle.None)
                            continue;
                        AddDashedLine(root.transform, "Lane divider " + lane, x, safeLength, whiteMarkingMaterial);
                    }
                }

                if(edgeLines)
                {
                    foreach(var span in GetRampFreeIntervals(RoadSectionSide.Left,0f,safeLength))
                        AddRoadStripe(root.transform,"Left road edge line",-half+0.08f,span.x,span.y,0.12f,whiteMarkingMaterial);
                    foreach(var span in GetRampFreeIntervals(RoadSectionSide.Right,0f,safeLength))
                        AddRoadStripe(root.transform,"Right road edge line",half-0.08f,span.x,span.y,0.12f,whiteMarkingMaterial);
                }

                if (crosswalks != null)
                {
                    for (int i = 0; i < crosswalks.Count; i++)
                    {
                        CrosswalkFeature crossing = crosswalks[i];
                        if (crossing == null || !crossing.enabled)
                            continue;
                        float stripe = Mathf.Max(0.2f, crossing.stripeWidth);
                        float step = stripe + Mathf.Max(0.1f, crossing.stripeGap);
                        float start = Mathf.Clamp(crossing.distance, 0f, safeLength);
                        float end = Mathf.Min(start + Mathf.Max(0.5f, crossing.depth), safeLength);
                        for (float x = -half + step * 0.5f; x + stripe * 0.5f < half; x += step)
                            AddStripe(root.transform, "Crosswalk " + i, x, start, end, stripe, whiteMarkingMaterial);
                    }
                }

                if (speedLimits != null)
                {
                    for (int i = 0; i < speedLimits.Count; i++)
                    {
                        SpeedLimitFeature speed = speedLimits[i];
                        if (speed == null || !speed.enabled)
                            continue;
                        if (speed.signEnabled)
                        {
                            float sideWidth = speed.signSide == RoadSectionSide.Left ? leftWidth : rightWidth;
                            float outwardSign = speed.signSide == RoadSectionSide.Left ? -1f : 1f;
                            float signX = outwardSign * (half + Mathf.Max(0.6f, sideWidth * 0.5f));
                            AddSpeedSign(root.transform, i, speed, signX, safeLength);
                        }
                        if (speed.roadMarkingEnabled)
                            AddSpeedRoadMarking(root.transform, i, speed, safeLength);
                    }
                }

                CombineGeneratedRenderers(root.transform);

                RoadColliderSettings colliderSettings = GetComponent<RoadColliderSettings>();
                if (colliderSettings != null &&
                    !RoadColliderUtility.TryRebuild(colliderSettings, out _, out string colliderReason))
                    throw new InvalidOperationException("Road collider staging failed: " + colliderReason);

                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                DestroyStagedHierarchy(root, meshes);
                root = null;
                meshes.Clear();
                return false;
            }
            finally
            {
                stagingMeshSink = previousSink;
            }
        }

        private void CommitStagedHierarchy(Transform oldRoot, Mesh[] oldMeshes, GameObject stagedRoot,
            List<Mesh> stagedMeshes, bool recordUndo)
        {
            stagedRoot.name = GeneratedName;
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
            {
                // Register the new child before deleting the old one. Deletion records
                // the parent's hierarchy and must not see an unregistered staged child.
                UnityEditor.Undo.RegisterCreatedObjectUndo(stagedRoot, "Rebuild road section");
                foreach (Mesh mesh in stagedMeshes)
                {
                    if (mesh != null)
                        UnityEditor.Undo.RegisterCreatedObjectUndo(mesh, "Rebuild road section");
                }
            }
#endif
            if (oldRoot != null)
                DestroyGeneratedObject(oldRoot.gameObject, recordUndo);
            foreach (Mesh mesh in oldMeshes)
            {
                if (mesh != null)
                    DestroyGeneratedMeshIfUnshared(mesh, recordUndo);
            }
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
                UnityEditor.Undo.RecordObject(this, "Rebuild road section");
#endif
            generatedMeshes = new List<Mesh>(stagedMeshes);
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
                UnityEditor.Undo.FlushUndoRecordObjects();
#endif
        }

        private void DestroyStagedHierarchy(GameObject root, List<Mesh> meshes)
        {
            if (root != null)
            {
                if (Application.isPlaying)
                    Destroy(root);
                else
                    DestroyImmediate(root);
            }
            foreach (Mesh mesh in meshes)
            {
                if (mesh == null)
                    continue;
                if (Application.isPlaying)
                    Destroy(mesh);
                else
                    DestroyImmediate(mesh);
            }
        }

        private static void DestroyGeneratedObject(UnityEngine.Object target, bool recordUndo)
        {
            if (target == null)
                return;
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
            {
                UnityEditor.Undo.DestroyObjectImmediate(target);
                return;
            }
#endif
            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }

        private void DestroyGeneratedMeshIfUnshared(Mesh mesh, bool recordUndo)
        {
            RoadSection[] sections = FindObjectsByType<RoadSection>(FindObjectsInactive.Include);
            foreach (RoadSection section in sections)
            {
                if (section == null || section == this)
                    continue;
                if (section.generatedMeshes != null && section.generatedMeshes.Contains(mesh))
                    return;

                Transform otherRoot = section.transform.Find(GeneratedName);
                if (otherRoot == null)
                    continue;
                foreach (MeshFilter filter in otherRoot.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter != null && filter.sharedMesh == mesh)
                        return;
                }
            }

            DestroyGeneratedObject(mesh, recordUndo);
        }

        private void RegisterGeneratedMesh(Mesh mesh)
        {
            List<Mesh> target = stagingMeshSink ?? generatedMeshes;
            target.Add(mesh);
        }

        private void ReleaseGeneratedMeshes()
        {
            foreach (Mesh mesh in generatedMeshes)
            {
                if (mesh == null) continue;
                DestroyGeneratedMeshIfUnshared(mesh, false);
            }
            generatedMeshes.Clear();
        }

        /// <summary>
        /// Merges generated details that share a material and render state. Source MeshFilters
        /// and their meshes stay in place for semantic validation and surface colliders; only
        /// their renderers are replaced by the combined visual mesh.
        /// </summary>
        private void CombineGeneratedRenderers(Transform generatedRoot)
        {
            var batches = new List<RenderBatch>();
            MeshRenderer[] renderers = generatedRoot.GetComponentsInChildren<MeshRenderer>(true);
            foreach (MeshRenderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                    renderer.forceRenderingOff || renderer.HasPropertyBlock())
                    continue;

                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                Mesh sourceMesh = filter != null ? filter.sharedMesh : null;
                if (sourceMesh == null || !sourceMesh.isReadable || sourceMesh.subMeshCount != 1 ||
                    renderer.sharedMaterial == null || renderer.sharedMaterials.Length != 1 ||
                    renderer.lightmapIndex >= 0 || renderer.realtimeLightmapIndex >= 0)
                    continue;

                if (!TryGetRenderBatchCategory(renderer.transform, generatedRoot, out RenderBatchCategory category))
                    continue;

                RenderBatch batch = FindCompatibleBatch(batches, category, renderer);
                if (batch == null)
                {
                    batch = new RenderBatch
                    {
                        Category = category,
                        Material = renderer.sharedMaterial,
                        Layer = renderer.gameObject.layer,
                        ReferenceRenderer = renderer
                    };
                    batches.Add(batch);
                }
                batch.Sources.Add(renderer);
            }

            int batchIndex = 0;
            foreach (RenderBatch batch in batches)
            {
                // A single source has no renderer-count benefit, so leave it untouched.
                if (batch.Sources.Count < 2 || !TryCreateCombinedRenderer(generatedRoot, batch, batchIndex++))
                    continue;

                foreach (MeshRenderer source in batch.Sources)
                {
                    if (source == null)
                        continue;
                    source.enabled = false;
                    if (Application.isPlaying)
                        Destroy(source);
                    else
                        DestroyImmediate(source);
                }
            }
        }

        private bool TryCreateCombinedRenderer(Transform generatedRoot, RenderBatch batch, int batchIndex)
        {
            long vertexCount = 0;
            foreach (MeshRenderer source in batch.Sources)
            {
                MeshFilter filter = source != null ? source.GetComponent<MeshFilter>() : null;
                if (filter == null || filter.sharedMesh == null)
                    return false;
                vertexCount += filter.sharedMesh.vertexCount;
            }

            var combineInstances = new CombineInstance[batch.Sources.Count];
            Matrix4x4 worldToRoot = generatedRoot.worldToLocalMatrix;
            for (int i = 0; i < batch.Sources.Count; i++)
            {
                MeshRenderer source = batch.Sources[i];
                MeshFilter filter = source.GetComponent<MeshFilter>();
                combineInstances[i] = new CombineInstance
                {
                    mesh = filter.sharedMesh,
                    subMeshIndex = 0,
                    transform = worldToRoot * filter.transform.localToWorldMatrix
                };
            }

            Mesh combinedMesh = new Mesh
            {
                name = "Trama Roads " + batch.Category + " Batch " + batchIndex
            };
            try
            {
                if (vertexCount > 65535)
                    combinedMesh.indexFormat = IndexFormat.UInt32;
                combinedMesh.CombineMeshes(combineInstances, true, true, false);
                if (combinedMesh.vertexCount == 0)
                    throw new InvalidOperationException("The combined mesh has no vertices.");
            }
            catch (Exception exception)
            {
                if (Application.isPlaying)
                    Destroy(combinedMesh);
                else
                    DestroyImmediate(combinedMesh);
                Debug.LogWarning("Trama Roads kept the source renderers because a " + batch.Category +
                                 " batch could not be built: " + exception.Message, this);
                return false;
            }

            RegisterGeneratedMesh(combinedMesh);
            GameObject batchObject = new GameObject("__TramaBatch " + batch.Category + " " + batchIndex);
            batchObject.layer = batch.Layer;
            batchObject.transform.SetParent(generatedRoot, false);
            batchObject.AddComponent<MeshFilter>().sharedMesh = combinedMesh;
            MeshRenderer combinedRenderer = batchObject.AddComponent<MeshRenderer>();
            CopyBatchRenderState(batch.ReferenceRenderer, combinedRenderer);
            combinedRenderer.sharedMaterial = batch.Material;
            return true;
        }

        private static RenderBatch FindCompatibleBatch(List<RenderBatch> batches,
            RenderBatchCategory category, MeshRenderer candidate)
        {
            foreach (RenderBatch batch in batches)
            {
                if (batch.Category == category && batch.Material == candidate.sharedMaterial &&
                    batch.Layer == candidate.gameObject.layer && HasSameRenderState(batch.ReferenceRenderer, candidate))
                    return batch;
            }
            return null;
        }

        private static bool HasSameRenderState(MeshRenderer a, MeshRenderer b)
        {
            return a.shadowCastingMode == b.shadowCastingMode &&
                   a.receiveShadows == b.receiveShadows &&
                   a.lightProbeUsage == b.lightProbeUsage &&
                   a.reflectionProbeUsage == b.reflectionProbeUsage &&
                   a.motionVectorGenerationMode == b.motionVectorGenerationMode &&
                   a.sortingLayerID == b.sortingLayerID &&
                   a.sortingOrder == b.sortingOrder &&
                   a.allowOcclusionWhenDynamic == b.allowOcclusionWhenDynamic &&
                   a.renderingLayerMask == b.renderingLayerMask &&
                   a.probeAnchor == b.probeAnchor &&
                   a.lightProbeProxyVolumeOverride == b.lightProbeProxyVolumeOverride;
        }

        private static void CopyBatchRenderState(MeshRenderer source, MeshRenderer destination)
        {
            destination.shadowCastingMode = source.shadowCastingMode;
            destination.receiveShadows = source.receiveShadows;
            destination.lightProbeUsage = source.lightProbeUsage;
            destination.reflectionProbeUsage = source.reflectionProbeUsage;
            destination.motionVectorGenerationMode = source.motionVectorGenerationMode;
            destination.sortingLayerID = source.sortingLayerID;
            destination.sortingOrder = source.sortingOrder;
            destination.allowOcclusionWhenDynamic = source.allowOcclusionWhenDynamic;
            destination.renderingLayerMask = source.renderingLayerMask;
            destination.probeAnchor = source.probeAnchor;
            destination.lightProbeProxyVolumeOverride = source.lightProbeProxyVolumeOverride;
        }

        private static bool TryGetRenderBatchCategory(Transform candidate, Transform generatedRoot,
            out RenderBatchCategory category)
        {
            for (Transform current = candidate; current != null && current != generatedRoot; current = current.parent)
            {
                if (current.name.StartsWith("Speed limit ", StringComparison.Ordinal))
                {
                    category = RenderBatchCategory.Signage;
                    return true;
                }
                if (current.name.StartsWith("Speed marking ", StringComparison.Ordinal))
                {
                    category = RenderBatchCategory.Marking;
                    return true;
                }
            }

            string name = candidate.name;
            if (name.EndsWith(" sidewalk", StringComparison.Ordinal))
            {
                category = RenderBatchCategory.Sidewalk;
                return true;
            }
            if (name.EndsWith(" curb", StringComparison.Ordinal))
            {
                category = RenderBatchCategory.Curb;
                return true;
            }
            if (name.StartsWith("Center ", StringComparison.Ordinal) ||
                name.StartsWith("Lane divider ", StringComparison.Ordinal) ||
                name.StartsWith("Crosswalk ", StringComparison.Ordinal))
            {
                category = RenderBatchCategory.Marking;
                return true;
            }

            category = default;
            return false;
        }

        private void OnDestroy() => ReleaseGeneratedMeshes();

        private void AddDashedLine(Transform parent, string name, float x, float length, Material material)
        {
            const float dash = 2f;
            const float gap = 2f;
            for (float z = 0f; z < length; z += dash + gap)
                AddRoadStripe(parent, name, x, z, Mathf.Min(z + dash, length), 0.12f, material);
        }

        private void AddRoadStripe(Transform parent, string name, float x, float start, float end, float width, Material material)
        {
            var spans = new List<Vector2> { new Vector2(start, end) };
            float sectionLength = PathLength;
            if (crosswalks != null)
            {
                foreach (CrosswalkFeature crossing in crosswalks)
                {
                    if (crossing == null || !crossing.enabled) continue;
                    float a = Mathf.Clamp(crossing.distance, 0f, sectionLength);
                    float b = Mathf.Min(a + Mathf.Max(0.5f, crossing.depth), sectionLength);
                    for (int i = spans.Count - 1; i >= 0; i--)
                    {
                        Vector2 span = spans[i];
                        if (b <= span.x || a >= span.y) continue;
                        spans.RemoveAt(i);
                        if (a > span.x) spans.Add(new Vector2(span.x, a));
                        if (b < span.y) spans.Add(new Vector2(b, span.y));
                    }
                }
            }
            foreach (Vector2 span in spans)
                AddStripe(parent, name, x, span.x, span.y, width, material);
        }

        private void AddStripe(Transform parent, string name, float x, float start, float end, float width, Material material)
        {
            if (end - start <= 0.001f)
                return;
            AddSurface(parent, name, x - width * 0.5f, x + width * 0.5f, start, end, 0.015f, material);
        }

        private void AddSurface(Transform parent, string name, float x0, float x1, float z0, float z1, float y, Material material, bool trimRampMouths = true)
        {
            if (z1 - z0 <= 0.001f || x1 - x0 <= 0.001f)
                return;
            if(trimRampMouths && (name=="Left sidewalk"||name=="Right sidewalk"))
            {
                foreach(var span in GetRampFreeIntervals(name.StartsWith("Left")?RoadSectionSide.Left:RoadSectionSide.Right,z0,z1))
                    AddSurface(parent,name,x0,x1,span.x,span.y,y,material,false);
                return;
            }

            bool flatStraight = shape == RoadSectionShape.Straight && (crossSection == null || !crossSection.HasKeys) && (verticalProfile == null || verticalProfile.IsFlat) &&
                                HasHorizontalReferencePlane();
            float[] stations = flatStraight ? new[] { z0, z1 } : GetSampleStations(z0, z1);
            RoadPathSampler sampler = CreatePathSampler();
            Mesh mesh = crossSection != null && crossSection.HasKeys
                ? RoadSectionMeshBuilder.BuildVariableSurface(name, stations, sampler.EvaluateLocal,
                    s => MapProfileOffset(s, x0), s => MapProfileOffset(s, x1), y)
                : RoadSectionMeshBuilder.BuildSurface(name, stations, sampler.EvaluateLocal, x0, x1, y);
            RegisterGeneratedMesh(mesh);

            GameObject part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (name == "Asphalt")
                ApplyAsphaltSurfaceProperties(renderer);
        }

        private float MapProfileOffset(float station, float offset)
        {
            RoadCrossSectionSample profile = EvaluateCrossSection(station);
            float half = RoadWidth * 0.5f;
            if (offset <= -half) return profile.LeftEdge + offset + half;
            if (offset >= half) return profile.RightEdge + offset - half;
            return offset * profile.CarriagewayWidth / RoadWidth;
        }

        private void AddDamagePatches(Transform parent, float halfRoad, float sectionLength)
        {
            if (damagePatches == null || !damagePatches.Exists(patch => patch != null && patch.enabled))
                return;

            RoadPathSampler sampler = CreatePathSampler();
            // Keep the original semantic source for RoadColliderUtility. Visual damage must not
            // silently punch holes in ordinary road collision when blockTraffic is disabled.
            parent.Find("Asphalt").GetComponent<MeshRenderer>().enabled = false;
            Mesh asphalt = RoadDamageMeshBuilder.BuildSurfaceWithCutouts("Asphalt with damage",
                GetSampleStations(0f, sectionLength), sampler.EvaluateLocal, halfRoad, damagePatches,
                crossSection!=null&&crossSection.HasKeys ? s=>new Vector2(EvaluateCrossSection(s).LeftEdge,EvaluateCrossSection(s).RightEdge) : (Func<float,Vector2>)null);
            MeshRenderer asphaltRenderer = AddGeneratedMesh(parent, "Asphalt with damage", asphalt, asphaltMaterial);
            ApplyAsphaltSurfaceProperties(asphaltRenderer);
            Material material = roadDamageMaterial != null ? roadDamageMaterial : asphaltMaterial;
            for (int i = 0; i < damagePatches.Count; i++)
            {
                RoadDamagePatchFeature patch = damagePatches[i];
                if (patch == null || !patch.enabled) continue;
                uint seed = RoadDamageMeshBuilder.GetSeed(StableId, i);
                MeshRenderer renderer = AddGeneratedMesh(parent, "Damage patch " + i,
                    RoadDamageMeshBuilder.BuildPatch("Damage patch " + i, patch, seed, sampler.EvaluateLocal), material);
                if (patch.blockTraffic) AddDamageCollider(renderer);
                int crackCount = RoadDamageMeshBuilder.GetCrackCount(seed);
                for (int crack = 0; crack < crackCount; crack++)
                    AddGeneratedMesh(parent, "Damage crack " + i + "." + crack,
                        RoadDamageMeshBuilder.BuildCrack("Damage crack " + i + "." + crack,
                            patch, seed, crack, sampler.EvaluateLocal), material);
                int rubbleCount = RoadDamageMeshBuilder.GetRubbleCount(patch);
                for (int rubble = 0; rubble < rubbleCount; rubble++)
                {
                    MeshRenderer block = AddGeneratedMesh(parent, "Damage rubble " + i + "." + rubble,
                        RoadDamageMeshBuilder.BuildRubble("Damage rubble " + i + "." + rubble,
                            patch, seed, rubble, sampler.EvaluateLocal), material);
                    if (patch.blockTraffic) AddDamageCollider(block);
                }
            }
        }

        private static void AddDamageCollider(MeshRenderer renderer)
        {
            MeshCollider collider = renderer.gameObject.AddComponent<MeshCollider>();
            collider.convex = false;
            collider.sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        }

        private void ApplyAsphaltSurfaceProperties(MeshRenderer renderer)
        {
            Material material = renderer.sharedMaterial;
            MaterialPropertyBlock properties = GetSurfacePropertyBlock();
            if (surfaceProfile != null)
            {
                var state = new RoadSurfaceState(wetness, dirtAmount, puddleCoverage);
                bool hdrpMaterial = RoadSurfaceHdrpAdapter.Supports(material);
                string error;
                bool applied = hdrpMaterial
                    ? RoadSurfaceHdrpAdapter.TryApply(surfaceProfile, renderer, state,
                        new Vector2(1f / 3f, 1f / 3f), properties,
                        RoadSurfacePropertyBlockMode.ReplaceExisting, out error)
                    : surfaceProfile.TryApply(renderer, state, new Vector2(1f / 3f, 1f / 3f),
                        properties, RoadSurfacePropertyBlockMode.ReplaceExisting, out error);
                if (applied)
                {
                    surfaceProfilePropertiesApplied = true;
                    return;
                }

                Debug.LogWarning("Trama Roads surface profile could not be applied; using the material-based surface preview. " + error, this);
            }

            if (surfaceProfilePropertiesApplied)
            {
                renderer.SetPropertyBlock(null);
                surfaceProfilePropertiesApplied = false;
            }
            ApplyLegacyAsphaltSurfaceProperties(renderer, material, properties);
        }

        private void ApplyLegacyAsphaltSurfaceProperties(MeshRenderer renderer, Material material,
            MaterialPropertyBlock properties)
        {
            Color dryColor = Color.white;
            float drySmoothness = 0.18f;
            if (material != null)
            {
                if (material.HasProperty("_BaseColor"))
                    dryColor = material.GetColor("_BaseColor");
                else if (material.HasProperty("_Color"))
                    dryColor = material.GetColor("_Color");
                if (material.HasProperty("_Smoothness"))
                    drySmoothness = material.GetFloat("_Smoothness");
                else if (material.HasProperty("_Glossiness"))
                    drySmoothness = material.GetFloat("_Glossiness");
            }

            float safeWetness = Mathf.Clamp01(wetness);
            float safeDirt = Mathf.Clamp01(dirtAmount);
            Color wetColor = new Color(dryColor.r * 0.42f, dryColor.g * 0.45f, dryColor.b * 0.50f, dryColor.a);
            Color dirtColor = new Color(0.40f, 0.30f, 0.19f, dryColor.a);
            Color surfaceColor = Color.Lerp(dryColor, wetColor, safeWetness);
            surfaceColor = Color.Lerp(surfaceColor, dirtColor, safeDirt * 0.7f);
            float smoothness = Mathf.Lerp(drySmoothness, 0.82f, safeWetness);
            smoothness = Mathf.Lerp(smoothness, 0.08f, safeDirt);

            renderer.GetPropertyBlock(properties);
            if (material == null || material.HasProperty("_BaseColor"))
                properties.SetColor("_BaseColor", surfaceColor);
            if (material == null || material.HasProperty("_Color"))
                properties.SetColor("_Color", surfaceColor);
            if (material == null || material.HasProperty("_Smoothness"))
                properties.SetFloat("_Smoothness", smoothness);
            if (material == null || material.HasProperty("_Glossiness"))
                properties.SetFloat("_Glossiness", smoothness);
            renderer.SetPropertyBlock(properties);
        }

        private MaterialPropertyBlock GetSurfacePropertyBlock()
        {
            if (surfacePropertyBlock == null)
                surfacePropertyBlock = new MaterialPropertyBlock();
            return surfacePropertyBlock;
        }

        private void OnEnable()
        {
            RefreshSurfacePreview();
        }

        private void OnValidate()
        {
            EnsureStableId();
            RoadEditorChangeNotifications.Notify(this);
        }

        private void AddSidewalkWithDriveways(Transform parent, string sideName, RoadSectionSide side,
            float outwardSign, float roadEdgeX, float sidewalkWidth, float sectionLength)
        {
            Material material = GetSidewalkMaterial(side);
            string sidewalkName = sideName + " sidewalk";
            string curbName = sideName + " curb";
            float curbWidth = Mathf.Min(CurbBandWidth, sidewalkWidth);
            float curbCenterX = roadEdgeX + outwardSign * curbWidth * 0.5f;
            float sidewalkInnerX = roadEdgeX + outwardSign * curbWidth;
            float sidewalkOuterX = roadEdgeX + outwardSign * sidewalkWidth;
            float sidewalkX0 = Mathf.Min(sidewalkInnerX, sidewalkOuterX);
            float sidewalkX1 = Mathf.Max(sidewalkInnerX, sidewalkOuterX);
            var activeDriveways = new List<RoadDrivewayFeature>();
            if (driveways != null)
            {
                foreach (RoadDrivewayFeature driveway in driveways)
                {
                    if (driveway != null && driveway.enabled && driveway.side == side)
                        activeDriveways.Add(driveway);
                }
            }

            activeDriveways.Sort((left, right) =>
                (left.station - left.width * 0.5f - left.transitionLength).CompareTo(
                    right.station - right.width * 0.5f - right.transitionLength));
            if (activeDriveways.Count == 0)
            {
                AddSurface(parent, sidewalkName, sidewalkX0, sidewalkX1, 0f, sectionLength,
                    SidewalkSurfaceOffset, material);
                AddCurb(parent, curbName, curbCenterX, curbWidth, 0f, sectionLength, curbMaterial);
                return;
            }

            float cursor = 0f;
            for (int i = 0; i < activeDriveways.Count; i++)
            {
                RoadDrivewayFeature driveway = activeDriveways[i];
                float openingStart = driveway.station - driveway.width * 0.5f;
                float openingEnd = driveway.station + driveway.width * 0.5f;
                float rampStart = openingStart - driveway.transitionLength;
                float rampEnd = openingEnd + driveway.transitionLength;

                AddSurface(parent, sidewalkName, sidewalkX0, sidewalkX1, cursor, rampStart,
                    SidewalkSurfaceOffset, material);
                AddDrivewayRamp(parent, sidewalkName, sideName + " driveway ramp " + i,
                    driveway, outwardSign, roadEdgeX, sidewalkWidth,
                    rampStart, openingStart, openingEnd, rampEnd);
                AddCurb(parent, curbName, curbCenterX, curbWidth, cursor, rampStart, curbMaterial);
                cursor = rampEnd;
            }

            AddSurface(parent, sidewalkName, sidewalkX0, sidewalkX1, cursor, sectionLength,
                SidewalkSurfaceOffset, material);
            AddCurb(parent, curbName, curbCenterX, curbWidth, cursor, sectionLength, curbMaterial);
        }

        private void AddDrivewayRamp(Transform parent, string sidewalkObjectName, string meshName,
            RoadDrivewayFeature driveway, float outwardSign, float roadEdgeX, float sidewalkWidth,
            float rampStart, float openingStart, float openingEnd, float rampEnd)
        {
            float[] stations = GetDrivewaySampleStations(rampStart, rampEnd,
                driveway.station, openingStart, openingEnd);
            RoadPathSampler sampler = CreatePathSampler();
            Mesh mesh = RoadSectionMeshBuilder.BuildDrivewayRamp(meshName, stations,
                s => ShiftProfileSample(sampler.EvaluateLocal(s),s,roadEdgeX), roadEdgeX, sidewalkWidth, outwardSign,
                rampStart, openingStart, openingEnd, rampEnd,
                SidewalkSurfaceOffset, driveway.height);
            RegisterGeneratedMesh(mesh);
            GameObject part = new GameObject(sidewalkObjectName);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = GetSidewalkMaterial(driveway.side);
        }

        private float[] GetDrivewaySampleStations(float start, float end,
            float openingCenter, float openingStart, float openingEnd)
        {
            RoadPathSampler sampler = CreatePathSampler();
            var stations = new List<float>(sampler.GetSampleStations(start, end));
            float span = end - start;
            int intervals = Mathf.Clamp(Mathf.CeilToInt(span / 0.5f), 1, 8192);
            for (int i = 0; i <= intervals; i++)
                stations.Add(Mathf.Lerp(start, end, i / (float)intervals));
            stations.Add(openingCenter);
            stations.Add(openingStart);
            stations.Add(openingEnd);
            stations.Sort();

            var unique = new List<float>(stations.Count);
            float[] exactBoundaryStations = { start, openingCenter, openingStart, openingEnd, end };
            foreach (float station in stations)
            {
                bool isExactBoundary = false;
                bool previousIsExactBoundary = false;
                foreach (float boundary in exactBoundaryStations)
                {
                    isExactBoundary |= station == boundary;
                    if (unique.Count > 0)
                        previousIsExactBoundary |= unique[unique.Count - 1] == boundary;
                }
                if (unique.Count == 0 || station - unique[unique.Count - 1] > 0.0001f)
                    unique.Add(station);
                else if (isExactBoundary && !previousIsExactBoundary)
                    unique[unique.Count - 1] = station;
            }
            return unique.ToArray();
        }

        private void AddCurb(Transform parent, string name, float centerX, float width,
            float start, float end, Material material, bool trimRampMouths = true)
        {
            if (end - start <= 0.001f)
                return;
            if(trimRampMouths)
            {
                foreach(var span in GetRampFreeIntervals(name.StartsWith("Left")?RoadSectionSide.Left:RoadSectionSide.Right,start,end))
                    AddCurb(parent,name,centerX,width,span.x,span.y,material,false);
                return;
            }
            if (shape==RoadSectionShape.Straight && (crossSection==null||!crossSection.HasKeys) && (verticalProfile == null || verticalProfile.IsFlat) &&
                HasHorizontalReferencePlane())
            {
                AddBox(parent, name, new Vector3(centerX, CurbHeight * 0.5f, (start + end) * 0.5f),
                    new Vector3(width, CurbHeight, end - start), material);
                return;
            }

            AddPathBox(parent, name, centerX, start, end, width, CurbHeight, material);
        }

        private void AddPathBox(Transform parent, string name, float centerX, float start, float end,
            float width, float height, Material material)
        {
            float[] stations = GetSampleStations(start, end);
            RoadPathSampler sampler = CreatePathSampler();
            Mesh mesh = RoadSectionMeshBuilder.BuildBox(name, stations,
                crossSection!=null&&crossSection.HasKeys ? s=>ShiftProfileSample(sampler.EvaluateLocal(s),s,centerX) : sampler.EvaluateLocal,
                centerX, width, height);
            RegisterGeneratedMesh(mesh);
            GameObject part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        private float[] GetSampleStations(float start, float end)
        {
            return CreatePathSampler().GetSampleStations(start, end);
        }
        private RoadPathSample ShiftProfileSample(RoadPathSample p,float station,float offset)
        { return new RoadPathSample(p.Station,p.Position+p.Lateral*(MapProfileOffset(station,offset)-offset),p.Tangent,p.Lateral,p.Normal,p.GradePercent); }
        private List<Vector2> GetRampFreeIntervals(RoadSectionSide side,float start,float end)
        {
            var spans=new List<Vector2>{new Vector2(start,end)};
            foreach(var ramp in FindObjectsByType<RoadRamp>(FindObjectsInactive.Include))
            {
                if(ramp.source!=this||ramp.side!=side)continue;
                for(int i=spans.Count-1;i>=0;i--)
                { var span=spans[i];if(ramp.EndStation<=span.x||ramp.station>=span.y)continue;spans.RemoveAt(i);
                    if(ramp.station>span.x)spans.Add(new Vector2(span.x,ramp.station));if(ramp.EndStation<span.y)spans.Add(new Vector2(ramp.EndStation,span.y)); }
            }
            return spans;
        }

        private void GetLocalRoadFrame(float station, out Vector3 position, out Vector3 tangent,
            out Vector3 lateral, out Vector3 normal, out float grade)
        {
            CreatePathSampler().EvaluateLocalFrame(station, out position, out tangent,
                out lateral, out normal, out grade);
        }

        private void GetLocalPathFrame(float distance, out Vector3 position, out Quaternion rotation)
        {
            CreatePathSampler().GetHorizontalPathFrame(distance, out position, out rotation);
        }

        private bool HasHorizontalReferencePlane()
        {
            if (!TryGetValidReferencePlane(referencePlaneNormal, out Vector3 normal))
                return false;
            return Vector3.Dot(normal, Vector3.up) >= 0.999999f;
        }

        private void OnDrawGizmosSelected()
        {
            RoadConnector start = StartConnector;
            RoadConnector end = EndConnector;
            DrawConnectorGizmo(start, new Color(0.2f, 0.75f, 1f, 1f));
            DrawConnectorGizmo(end, new Color(0.3f, 1f, 0.45f, 1f));
        }

        private static void DrawConnectorGizmo(RoadConnector connector, Color color)
        {
            Gizmos.color = color;
            Gizmos.DrawSphere(connector.Position, 0.14f);
            Gizmos.DrawLine(connector.Position, connector.Position + connector.OutwardDirection * 1.2f);
        }

        private static void AddBox(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            Collider collider = part.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying) Destroy(collider);
                else DestroyImmediate(collider);
            }
        }

        private void AddSpeedSign(Transform parent, int index, SpeedLimitFeature speed, float x, float length)
        {
            float z = Mathf.Clamp(speed.distance, 0f, length);
            RoadPathSampler sampler = CreatePathSampler();
            sampler.GetHorizontalPathFrame(z, out _, out Quaternion rotation);
            RoadPathSample sample = sampler.EvaluateLocal(z);
            Vector3 center = sample.Position + sample.Lateral * MapProfileOffset(z, x);
            GameObject sign = new GameObject("Speed limit " + index + " (km/h)");
            sign.transform.SetParent(parent, false);
            sign.transform.localPosition = center;
            sign.transform.localRotation = rotation *
                (speed.signSide == RoadSectionSide.Left ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity);
            float postHeight = Mathf.Max(0.4f, speed.signCenterHeight - speed.signDiameter * 0.5f + 0.08f);
            AddBox(sign.transform, "Post", new Vector3(0f, postHeight * 0.5f, 0.035f),
                new Vector3(0.08f, postHeight, 0.08f), curbMaterial);
            AddGeneratedMesh(sign.transform, "Red border",
                RoadSpeedLimitMeshBuilder.BuildSignPlate("Red border", speed.signDiameter,
                    speed.signCenterHeight), signBorderMaterial);
            float faceDiameter = speed.signDiameter * 0.82f;
            AddGeneratedMesh(sign.transform, "White face",
                RoadSpeedLimitMeshBuilder.BuildSignFace("White face", faceDiameter,
                    speed.signCenterHeight, -speed.signDiameter * 0.055f), whiteMarkingMaterial);

            string value = Mathf.Max(1, speed.kilometersPerHour).ToString();
            float textWidth = faceDiameter * 0.78f;
            float advance = textWidth / value.Length;
            float digitHeight = Mathf.Min(faceDiameter * 0.68f, advance / 0.7f);
            float digitWidth = digitHeight * 0.58f;
            for (int digit = 0; digit < value.Length; digit++)
            {
                float xCenter = (digit - (value.Length - 1) * 0.5f) * advance;
                Mesh digitMesh = RoadSpeedLimitMeshBuilder.BuildSignDigit(
                    "Digit " + value[digit], value[digit] - '0', xCenter,
                    speed.signCenterHeight, -speed.signDiameter * 0.074f, digitWidth, digitHeight);
                Material digitMaterial = signTextMaterial != null ? signTextMaterial :
                    (signBorderMaterial != null ? signBorderMaterial : whiteMarkingMaterial);
                MeshRenderer digitRenderer = AddGeneratedMesh(sign.transform,
                    "Digit " + value[digit], digitMesh, digitMaterial);
                if (signTextMaterial == null)
                {
                    var textProperties = new MaterialPropertyBlock();
                    digitRenderer.GetPropertyBlock(textProperties);
                    textProperties.SetColor("_BaseColor", Color.black);
                    textProperties.SetColor("_Color", Color.black);
                    digitRenderer.SetPropertyBlock(textProperties);
                }
            }
        }

        private void AddSpeedRoadMarking(Transform parent, int index, SpeedLimitFeature speed, float length)
        {
            float station = Mathf.Clamp(speed.distance, 0f, length);
            float half = RoadWidth * 0.5f;
            float laneCenter = -half + (speed.laneIndex + 0.5f) * EffectiveLaneWidth;
            float radius = speed.markingDiameter * 0.5f;
            string markingName = "Speed marking " + index + " (km/h)";
            var marking = new GameObject(markingName);
            marking.transform.SetParent(parent, false);
            marking.transform.localPosition = Vector3.zero;
            marking.transform.localRotation = Quaternion.identity;

            RoadPathSampler sampler = CreatePathSampler();
            Func<float, RoadPathSample> markingSampler = crossSection != null && crossSection.HasKeys
                ? s => ShiftProfileSample(sampler.EvaluateLocal(s), s, laneCenter)
                : sampler.EvaluateLocal;
            AddGeneratedMesh(marking.transform, "Circle",
                RoadSpeedLimitMeshBuilder.BuildRoadMarkingOutline(
                    markingName + " circle", station, laneCenter, radius,
                    Mathf.Min(0.09f, radius * 0.16f), SpeedMarkingSurfaceOffset,
                    markingSampler), whiteMarkingMaterial);

            string value = Mathf.Max(1, speed.kilometersPerHour).ToString();
            float textArea = speed.markingDiameter * 0.72f;
            float advance = textArea / value.Length;
            float digitHeight = Mathf.Min(speed.markingDiameter * 0.44f, advance / 0.68f);
            float digitWidth = digitHeight * 0.55f;
            int direction = speed.markingDirection == RoadTravelDirection.DecreasingStation ? -1 : 1;
            for (int digit = 0; digit < value.Length; digit++)
            {
                float lateralOffset = (digit - (value.Length - 1) * 0.5f) * advance;
                Mesh digitMesh = RoadSpeedLimitMeshBuilder.BuildRoadMarkingDigit(
                    "Digit " + value[digit], value[digit] - '0', station, laneCenter,
                    direction, lateralOffset, digitWidth, digitHeight,
                    SpeedMarkingSurfaceOffset + 0.002f, markingSampler);
                AddGeneratedMesh(marking.transform, "Digit " + value[digit], digitMesh,
                    whiteMarkingMaterial);
            }
        }

        private MeshRenderer AddGeneratedMesh(Transform parent, string name, Mesh mesh, Material material)
        {
            RegisterGeneratedMesh(mesh);
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }
    }
}
