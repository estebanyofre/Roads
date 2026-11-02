using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;

namespace TramaRoads
{
    /// <summary>An explicitly configured directed connection between two access lanes.</summary>
    [Serializable]
    public sealed class RoadLaneMovement
    {
        public string fromAccessId;
        [Min(0)] public int fromLaneIndex;
        public string toAccessId;
        [Min(0)] public int toLaneIndex;

        /// <summary>Deterministic identity derived from both stable access IDs and lane indices.</summary>
        public string StableId
        {
            get
            {
                if (string.IsNullOrWhiteSpace(fromAccessId) || string.IsNullOrWhiteSpace(toAccessId) ||
                    fromLaneIndex < 0 || toLaneIndex < 0)
                    return string.Empty;
                return fromAccessId + ":lane:" + fromLaneIndex.ToString(CultureInfo.InvariantCulture) +
                       ">" + toAccessId + ":lane:" + toLaneIndex.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    /// <summary>
    /// Parametric, orthogonal T or four-way road junction. Access connector frames must already
    /// be aligned to this transform; failed validation leaves the previous generated hierarchy intact.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Trama Roads/Road Junction")]
    public sealed class RoadJunction : MonoBehaviour, IRoadSurfaceHost
    {
        private const string GeneratedName = "__TramaJunctionGenerated";
        private const string StagingName = "__TramaJunctionStaging";
        private const float AxisTolerance = RoadJunctionGeometry.ConnectorPositionTolerance;
        private const float FrameAngleTolerance = 0.5f;
        private const float ProfileMouthGradeTolerancePercent = 0.01f;

        [SerializeField, HideInInspector] private string stableId;
        [SerializeField, HideInInspector] private List<Mesh> generatedMeshes = new List<Mesh>();
        private MaterialPropertyBlock surfacePropertyBlock;
        private bool surfaceProfilePropertiesApplied, surfacePreviewApplied;
        private readonly RoadSurfaceMeshSampler surfaceSampler = new RoadSurfaceMeshSampler();

        [Header("Junction")]
        public RoadJunctionShape shape = RoadJunctionShape.Tee;
        [Tooltip("The curb-return radius. Per-access overrides can reduce this radius.")]
        [Min(0f)] public float cornerRadius = 3f;
        [Tooltip("Inner cutout radius of the sidewalk corner return. It must be smaller than the road curb return radius. Negative derives it from the adjacent sidewalk widths.")]
        [Min(-1f)] public float sidewalkCornerRadius = -1f;
        [Tooltip("Each direction is measured from this junction centre toward the connected road section.")]
        public List<RoadJunctionAccess> accesses = new List<RoadJunctionAccess>();
        [Tooltip("Explicit directed lane connections. The junction does not infer lane direction or traffic rules.")]
        public List<RoadLaneMovement> laneMovements = new List<RoadLaneMovement>();

        [Header("Surface preview")]
        [Range(0f, 1f)] public float wetness;
        [Range(0f, 1f)] public float dirtAmount;
        [Range(0f, 1f)] public float puddleCoverage;
        public RoadSurfaceProfile surfaceProfile;

        [Header("Shared preview materials")]
        public Material asphaltMaterial;
        public Material sidewalkMaterial;
        public Material curbMaterial;
        public Material whiteMarkingMaterial;
        public Material yellowMarkingMaterial;

        [Header("Collision")]
        public bool generateColliders = true;
        public PhysicsMaterial physicsMaterial;
        public MeshColliderCookingOptions cookingOptions =
            MeshColliderCookingOptions.EnableMeshCleaning |
            MeshColliderCookingOptions.WeldColocatedVertices |
            MeshColliderCookingOptions.CookForFasterSimulation;

        /// <summary>Stable serialized identity for graph and port references.</summary>
        public string StableId
        {
            get
            {
                EnsureStableIds();
                return stableId;
            }
            set => stableId = value;
        }

        public Mesh[] GetGeneratedMeshesSnapshot()
        {
            return generatedMeshes.FindAll(mesh => mesh != null).ToArray();
        }

        public IReadOnlyList<RoadLaneMovement> GetLaneMovements()
        {
            return laneMovements != null ? laneMovements.AsReadOnly() : Array.Empty<RoadLaneMovement>();
        }

        /// <summary>Checks that movement access IDs resolve and lane indices fit their connector lane counts.</summary>
        public bool TryValidateLaneMovements(out string reason)
        {
            reason = null;
            if (laneMovements == null || laneMovements.Count == 0)
                return true;
            if (accesses == null)
            {
                reason = "Lane movements require configured junction accesses.";
                return false;
            }

            EnsureStableIds();
            var accessesById = new Dictionary<string, RoadJunctionAccess>(StringComparer.Ordinal);
            foreach (RoadJunctionAccess access in accesses)
            {
                if (access == null)
                    continue;
                if (accessesById.ContainsKey(access.StableId))
                {
                    reason = "Junction access stable IDs must be unique before lane movements can be resolved.";
                    return false;
                }
                accessesById.Add(access.StableId, access);
            }

            var movementIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < laneMovements.Count; i++)
            {
                RoadLaneMovement movement = laneMovements[i];
                if (movement == null)
                {
                    reason = "Lane movement " + i + " is empty.";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(movement.fromAccessId) ||
                    !accessesById.TryGetValue(movement.fromAccessId, out RoadJunctionAccess fromAccess))
                {
                    reason = "Lane movement " + i + " references an unknown from-access ID.";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(movement.toAccessId) ||
                    !accessesById.TryGetValue(movement.toAccessId, out RoadJunctionAccess toAccess))
                {
                    reason = "Lane movement " + i + " references an unknown to-access ID.";
                    return false;
                }
                if (fromAccess.section == null || toAccess.section == null)
                {
                    reason = "Lane movement " + i + " access must reference a RoadSection.";
                    return false;
                }
                if ((fromAccess.end != RoadConnectorEnd.Start && fromAccess.end != RoadConnectorEnd.End) ||
                    (toAccess.end != RoadConnectorEnd.Start && toAccess.end != RoadConnectorEnd.End))
                {
                    reason = "Lane movement " + i + " access has an invalid connector end.";
                    return false;
                }

                int fromLaneCount = fromAccess.section.GetConnector(fromAccess.end).LaneCount;
                int toLaneCount = toAccess.section.GetConnector(toAccess.end).LaneCount;
                if (movement.fromLaneIndex < 0 || movement.fromLaneIndex >= fromLaneCount)
                {
                    reason = "Lane movement " + i + " from-lane index must be between 0 and " + (fromLaneCount - 1) + ".";
                    return false;
                }
                if (movement.toLaneIndex < 0 || movement.toLaneIndex >= toLaneCount)
                {
                    reason = "Lane movement " + i + " to-lane index must be between 0 and " + (toLaneCount - 1) + ".";
                    return false;
                }
                if (!movementIds.Add(movement.StableId))
                {
                    reason = "Lane movements must have unique from/to access and lane combinations.";
                    return false;
                }
            }
            return true;
        }

        /// <summary>Editor rebuild transactions take ownership of the old meshes before deleting them with Undo.</summary>
        public void ClearGeneratedMeshOwnershipForEditorTransaction()
        {
            generatedMeshes.Clear();
        }

        public bool TryBuildGeometry(out RoadJunctionGeometryData data, out string reason)
        {
            data = null;
            reason = null;
            if (!HasUnitWorldScale(transform))
            {
                reason = "Junction transforms must have unit world scale so dimensions remain in metres.";
                return false;
            }
            if (accesses == null)
            {
                reason = "The junction needs three or four configured accesses.";
                return false;
            }
            if (!TryValidateLaneMovements(out reason))
                return false;

            var profiles = new List<RoadJunctionAccessProfile>(accesses.Count);
            var uniqueSections = new HashSet<RoadSection>();
            for (int i = 0; i < accesses.Count; i++)
            {
                RoadJunctionAccess access = accesses[i];
                if (access == null || access.section == null)
                {
                    reason = "Access " + i + " must reference a RoadSection and connector end.";
                    return false;
                }
                if (!uniqueSections.Add(access.section))
                {
                    reason = "A RoadSection can be used by only one access in a junction.";
                    return false;
                }
                if (!HasUnitWorldScale(access.section.transform))
                {
                    reason = "Connected RoadSection transforms must have unit world scale.";
                    return false;
                }

                Vector3 sectionPlaneNormal = access.section.referencePlaneNormal;
                if (!IsFinite(sectionPlaneNormal) || sectionPlaneNormal.sqrMagnitude < 0.000001f)
                {
                    reason = "Access " + i + " must use a finite, non-zero RoadSection referencePlaneNormal.";
                    return false;
                }
                Vector3 localReferenceNormal = transform.InverseTransformDirection(sectionPlaneNormal.normalized).normalized;
                if (Vector3.Angle(localReferenceNormal, Vector3.up) > FrameAngleTolerance)
                {
                    reason = "Access " + i + " RoadSection referencePlaneNormal must match the junction plane. " +
                             "All accesses share this plane; no per-access crossfall is synthesized.";
                    return false;
                }

                if (access.section.verticalProfile != null)
                {
                    if (!access.section.verticalProfile.TryValidate(access.section.PathLength,
                            out string profileReason, out _))
                    {
                        reason = "Access " + i + " has an invalid vertical profile: " + profileReason;
                        return false;
                    }

                    float profileStation = access.end == RoadConnectorEnd.Start ? 0f : access.section.PathLength;
                    access.section.verticalProfile.Evaluate(profileStation, access.section.PathLength,
                        out _, out float residualGradePercent);
                    if (Mathf.Abs(residualGradePercent) > ProfileMouthGradeTolerancePercent)
                    {
                        reason = "Access " + i + " needs zero residual vertical-profile grade at its mouth to meet the shared " +
                                 "tilted plane (grade tolerance 0.01%). Profile elevation is accepted when its transform " +
                                 "places the connector and both edges on the shared plane.";
                        return false;
                    }
                }

                RoadConnector connector = access.section.GetConnector(access.end);
                Vector2 axis = RoadJunctionGeometry.DirectionVector(access.direction);
                Vector3 expectedOutward = new Vector3(-axis.x, 0f, -axis.y);
                Vector3 localPosition = transform.InverseTransformPoint(connector.Position);
                Vector3 localOutward = transform.InverseTransformDirection(connector.OutwardDirection).normalized;
                Vector3 localUp = transform.InverseTransformDirection(connector.Rotation * Vector3.up).normalized;
                Vector3 right = new Vector3(axis.y, 0f, -axis.x);

                if (Mathf.Abs(localPosition.y) > AxisTolerance || Mathf.Abs(Vector3.Dot(localPosition, right)) > AxisTolerance)
                {
                    reason = "Access " + i + " connector is outside the junction plane or off its cardinal centreline.";
                    return false;
                }
                if (Vector3.Angle(localOutward, expectedOutward) > FrameAngleTolerance)
                {
                    reason = "Access " + i + " connector faces away from the junction. Check its RoadSection end and direction.";
                    return false;
                }
                if (Vector3.Angle(localUp, Vector3.up) > FrameAngleTolerance)
                {
                    reason = "Access " + i + " road surface frame is not coplanar with the junction. " +
                             "Match its referencePlaneNormal and endpoint grade to the shared plane.";
                    return false;
                }

                float mouthDistance = Vector3.Dot(localPosition, new Vector3(axis.x, 0f, axis.y));
                float leftSidewalkWidth = connector.LeftSidewalkWidth;
                float rightSidewalkWidth = connector.RightSidewalkWidth;
                if (access.end == RoadConnectorEnd.End)
                {
                    float swap = leftSidewalkWidth;
                    leftSidewalkWidth = rightSidewalkWidth;
                    rightSidewalkWidth = swap;
                }
                profiles.Add(new RoadJunctionAccessProfile(
                    access.direction,
                    connector.LaneCount,
                    connector.LaneWidth,
                    leftSidewalkWidth,
                    rightSidewalkWidth,
                    access.cornerRadiusOverride,
                    mouthDistance,
                    access.crosswalkEnabled,
                    access.crosswalkOffsetFromMouth,
                    access.crosswalkDepth,
                    access.crosswalkStripeDepth,
                    access.crosswalkGap,
                    access.stopLineEnabled,
                    access.stopLineDistanceFromMouth,
                    access.stopLineDepth,
                    access.sidewalkCornerRadiusOverride));
            }

            if (!RoadJunctionGeometry.TryBuild(shape, profiles, cornerRadius, sidewalkCornerRadius,
                    out data, out reason))
                return false;

            for (int i = 0; i < data.Accesses.Length; i++)
            {
                RoadJunctionAccess access = accesses[i];
                RoadConnector connector = access.section.GetConnector(access.end);
                Vector3 localPosition = transform.InverseTransformPoint(connector.Position);
                if (Vector3.Distance(localPosition, data.Accesses[i].MouthLocalPosition) > AxisTolerance)
                {
                    reason = "Access " + i + " does not meet its generated junction mouth.";
                    data = null;
                    return false;
                }

                Vector2 axis = RoadJunctionGeometry.DirectionVector(access.direction);
                Vector3 canonicalLateral = new Vector3(axis.y, 0f, -axis.x);
                Vector3 sectionLateralWorld = connector.Rotation * Vector3.right;
                if (access.end == RoadConnectorEnd.Start)
                    sectionLateralWorld = -sectionLateralWorld;
                Vector3 localSectionLateral = transform.InverseTransformDirection(sectionLateralWorld).normalized;
                float sideAlignment = Vector3.Dot(localSectionLateral, canonicalLateral);
                if (Mathf.Abs(Mathf.Abs(sideAlignment) - 1f) > 0.0002f)
                {
                    reason = "Access " + i + " cross-section is not aligned with its generated junction mouth.";
                    data = null;
                    return false;
                }

                float roadHalfWidth = connector.LaneCount * connector.LaneWidth * 0.5f;
                for (int sectionSide = -1; sectionSide <= 1; sectionSide += 2)
                {
                    float sidewalkWidth = sectionSide > 0
                        ? connector.RightSidewalkWidth
                        : connector.LeftSidewalkWidth;
                    float[] edgeExtents = { roadHalfWidth, roadHalfWidth + sidewalkWidth };
                    foreach (float extent in edgeExtents)
                    {
                        float canonicalSide = sideAlignment * sectionSide;
                        Vector3 actualEdge = transform.InverseTransformPoint(
                            connector.Position + sectionLateralWorld * (sectionSide * extent));
                        Vector3 expectedEdge = data.Accesses[i].MouthLocalPosition +
                                               canonicalLateral * (canonicalSide * extent);
                        if (Vector3.Distance(actualEdge, expectedEdge) > AxisTolerance)
                        {
                            reason = "Access " + i + " road or sidewalk edge does not meet its generated junction mouth " +
                                     "within 1 mm.";
                            data = null;
                            return false;
                        }
                    }
                }
            }
            return true;
        }

        /// <summary>Validates, stages every mesh and collider, then replaces the old hierarchy atomically.</summary>
        public bool TryRebuild(out string reason)
        {
            if (!TryBuildGeometry(out RoadJunctionGeometryData data, out reason))
                return false;
            if (!TryCreateStagedHierarchy(data, out GameObject stagedRoot, out Mesh[] newMeshes, out reason))
                return false;

            Transform oldRoot = transform.Find(GeneratedName);
            Mesh[] oldMeshes = GetGeneratedMeshesSnapshot();
            if (oldRoot != null)
                ReleaseGeneratedObject(oldRoot.gameObject);
            foreach (Mesh mesh in oldMeshes)
                ReleaseGeneratedObject(mesh);
            CommitStagedHierarchy(stagedRoot, newMeshes);
            reason = null;
            return true;
        }

        [ContextMenu("Rebuild junction")]
        public void Rebuild()
        {
            if (!TryRebuild(out string reason))
                Debug.LogWarning("Trama Roads could not rebuild this junction: " + reason, this);
        }

        /// <summary>
        /// Creates a staging hierarchy without changing the currently generated surfaces. Editor
        /// tooling uses this to register the full replacement with Unity Undo before committing it.
        /// </summary>
        public bool TryCreateStagedHierarchy(RoadJunctionGeometryData data, out GameObject stagedRoot,
            out Mesh[] meshes, out string reason)
        {
            stagedRoot = null;
            meshes = Array.Empty<Mesh>();
            reason = null;
            if (data == null || data.Asphalt == null || data.Asphalt.IsEmpty)
            {
                reason = "No valid asphalt surface is available to stage.";
                return false;
            }

            var createdMeshes = new List<Mesh>();
            GameObject root = null;
            try
            {
                root = new GameObject(StagingName);
                root.transform.SetParent(transform, false);
                AddSurface(root.transform, "Asphalt", data.Asphalt, asphaltMaterial, createdMeshes, true);
                AddSurface(root.transform, "Sidewalks", data.Sidewalks, sidewalkMaterial, createdMeshes, true);
                AddSurface(root.transform, "Curbs", data.Curbs, curbMaterial, createdMeshes, true);
                AddSurface(root.transform, "Crosswalks", data.Crosswalks, whiteMarkingMaterial, createdMeshes, false);
                AddSurface(root.transform, "Stop lines", data.StopLines, whiteMarkingMaterial, createdMeshes, false);
                stagedRoot = root;
                meshes = createdMeshes.ToArray();
                return true;
            }
            catch (Exception exception)
            {
                if (root != null)
                    ReleaseGeneratedObject(root);
                foreach (Mesh mesh in createdMeshes)
                    ReleaseGeneratedObject(mesh);
                reason = "Junction mesh staging failed: " + exception.Message;
                return false;
            }
        }

        /// <summary>Commits a previously staged hierarchy after the old root has been removed.</summary>
        public void CommitStagedHierarchy(GameObject stagedRoot, Mesh[] meshes)
        {
            if (stagedRoot == null)
                throw new ArgumentNullException(nameof(stagedRoot));
            if (stagedRoot.transform.parent != transform)
                stagedRoot.transform.SetParent(transform, false);
            stagedRoot.name = GeneratedName;
            generatedMeshes.Clear();
            if (meshes != null)
                generatedMeshes.AddRange(meshes);
            EnsureStableIds();
        }

        /// <summary>Destroys an uncommitted staging hierarchy and its owned meshes.</summary>
        public void DestroyStagedHierarchy(GameObject stagedRoot, Mesh[] meshes)
        {
            if (stagedRoot != null)
                ReleaseGeneratedObject(stagedRoot);
            if (meshes != null)
            {
                foreach (Mesh mesh in meshes)
                {
                    if (mesh != null)
                        ReleaseGeneratedObject(mesh);
                }
            }
        }

        float IRoadSurfaceHost.Wetness { get => wetness; set => wetness = value; }
        float IRoadSurfaceHost.DirtAmount { get => dirtAmount; set => dirtAmount = value; }
        float IRoadSurfaceHost.PuddleCoverage { get => puddleCoverage; set => puddleCoverage = value; }
        RoadSurfaceProfile IRoadSurfaceHost.SurfaceProfile { get => surfaceProfile; set => surfaceProfile = value; }

        bool IRoadSurfaceHost.TryValidateSurface(out string error)
        {
            if (!TryBuildGeometry(out _, out error)) return false;
            if (BindSurfaceSampler()) return true;
            error = "Rebuild the junction to generate its asphalt.";
            return false;
        }

        public bool TrySampleSurface(float u, float v, out RoadSurfaceSample sample)
        {
            sample = default;
            return BindSurfaceSampler() && surfaceSampler.TrySample(u, v, out sample);
        }

        public void GetSurfaceProbePoints(List<Vector3> points)
        {
            if (BindSurfaceSampler()) surfaceSampler.GetProbePoints(points);
            else points.Add(transform.position);
        }

        private bool BindSurfaceSampler()
        {
            MeshFilter asphalt = transform.Find(GeneratedName)?.Find("Asphalt")?.GetComponent<MeshFilter>();
            surfaceSampler.Bind(asphalt != null ? new[] { asphalt } : System.Array.Empty<MeshFilter>());
            return !surfaceSampler.IsEmpty;
        }

        public void RefreshSurfacePreview()
        {
            Transform root = transform.Find(GeneratedName);
            if (root == null)
                return;
            MeshRenderer asphalt = root.Find("Asphalt")?.GetComponent<MeshRenderer>();
            if (asphalt != null)
                ApplySurfaceProfile(asphalt);
        }

        private void AddSurface(Transform parent, string name, RoadJunctionMeshData data, Material material,
            List<Mesh> ownedMeshes, bool addCollider)
        {
            if (data == null || data.IsEmpty)
                return;

            var mesh = new Mesh { name = name };
            if (data.Vertices.Length > 65535)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = data.Vertices;
            mesh.uv = data.Uv;
            mesh.triangles = data.Triangles;
            mesh.RecalculateNormals();
            if (data.Normals != null && data.Normals.Length == data.Vertices.Length)
                mesh.normals = data.Normals;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            ownedMeshes.Add(mesh);

            var surface = new GameObject(name);
            surface.transform.SetParent(parent, false);
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = surface.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (name == "Asphalt")
                ApplySurfaceProfile(renderer);

            if (addCollider && generateColliders)
            {
                MeshCollider collider = surface.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = false;
                collider.isTrigger = false;
                collider.sharedMaterial = physicsMaterial;
                collider.cookingOptions = cookingOptions;
            }
        }

        private void ApplySurfaceProfile(MeshRenderer renderer)
        {
            if (renderer == null)
                return;
            // A dry, clean junction without a profile keeps the shared material untouched (SRP Batcher).
            if (surfaceProfile == null && !surfaceProfilePropertiesApplied && !surfacePreviewApplied &&
                wetness <= 0f && dirtAmount <= 0f && puddleCoverage <= 0f)
                return;
            if (surfacePropertyBlock == null)
                surfacePropertyBlock = new MaterialPropertyBlock();
            RoadSurfaceAppearance.Apply(renderer, surfaceProfile, new RoadSurfaceState(wetness, dirtAmount, puddleCoverage),
                surfacePropertyBlock, ref surfaceProfilePropertiesApplied, this);
            surfacePreviewApplied = true;
        }

        private void EnsureStableIds()
        {
            if (string.IsNullOrWhiteSpace(stableId))
                stableId = Guid.NewGuid().ToString("N");
            if (accesses == null)
                return;
            foreach (RoadJunctionAccess access in accesses)
                access?.EnsureStableId();
        }

        private void OnValidate()
        {
            EnsureStableIds();
            RoadEditorChangeNotifications.Notify(this);
        }

        private void OnDestroy()
        {
            foreach (Mesh mesh in generatedMeshes)
            {
                if (mesh != null)
                    ReleaseGeneratedObject(mesh);
            }
            generatedMeshes.Clear();
        }

        private static bool HasUnitWorldScale(Transform target)
        {
            Vector3 scale = target.lossyScale;
            return Mathf.Abs(scale.x - 1f) <= 0.001f &&
                   Mathf.Abs(scale.y - 1f) <= 0.001f &&
                   Mathf.Abs(scale.z - 1f) <= 0.001f;
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static void ReleaseGeneratedObject(UnityEngine.Object target)
        {
            if (target == null)
                return;
            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }
    }
}
