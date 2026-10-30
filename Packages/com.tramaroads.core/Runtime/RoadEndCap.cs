using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TramaRoads
{
    /// <summary>Selects which dead-end geometry a RoadEndCap builds.</summary>
    public enum RoadEndCapKind
    {
        /// <summary>The original low curb bar that only closes the carriageway at curb height.</summary>
        CurbBar,
        /// <summary>A deterministic earth mound with rubble blocks that physically blocks the carriageway.</summary>
        RubbleBerm,
        /// <summary>A circular turnaround with a central island.</summary>
        CulDeSac
    }

    /// <summary>
    /// A termination for one open road connector. It closes the carriageway and the sidewalk ends
    /// without adding a network connection. The <see cref="RoadEndCapKind"/> selects between the
    /// low curb bar, a rubble berm that blocks the carriageway, and a cul-de-sac.
    /// </summary>
    [AddComponentMenu("Trama Roads/Road End Cap")]
    public sealed class RoadEndCap : MonoBehaviour
    {
        private const string GeneratedRootName = "__TramaRoadEndCapGenerated";
        private const float SidewalkSurfaceOffset = 0.12f;
        private const float CurbBandWidth = 0.16f; // Keep aligned with RoadSection's curb band.
        private const float EndCapDepth = 0.08f;
        private const float TopSeamOffset = 0.001f;
        private const float ScaleTolerance = 0.0001f;
        private const float BermDepth = 1.4f;
        private const float BermHeight = 0.8f;
        private const float BermTopInset = 0.35f; // Horizontal inset of the plateau from each sloped end.
        private const float RubbleMinSize = 0.2f;
        private const float RubbleMaxSize = 0.8f;
        private const float RubbleMaxTiltDegrees = 24f;
        private const int MinRubbleBlocks = 3;
        private const int MaxRubbleBlocks = 15;

        [Tooltip("Road section whose free end this cap closes.")]
        [SerializeField] private RoadSection section;
        [Tooltip("Which end of the section is closed.")]
        [SerializeField] private RoadConnectorEnd end = RoadConnectorEnd.End;
        [Tooltip("Curb bar closure, rubble blockage or circular turnaround (cul-de-sac).")]
        [SerializeField] private RoadEndCapKind capKind = RoadEndCapKind.CurbBar;
        [Tooltip("Amount of rubble for the rubble blockage (0–1).")]
        [SerializeField, Range(0f, 1f)] private float rubbleAmount = 0.7f;
        [Tooltip("Optional rubble material; falls back to the road's curb material.")]
        [SerializeField] private Material rubbleMaterial;
        [Tooltip("Optional earth material under the rubble.")]
        [SerializeField] private Material earthMaterial;
        [Tooltip("Outer radius of the turnaround carriageway, in metres (minimum 5 m).")]
        [SerializeField, Min(5f)] private float culDeSacOuterRadius = 9f;
        [Tooltip("Radius of the central island, in metres. The ring must stay at least 2 m and 0.75 × road width wide.")]
        [SerializeField, Min(1f)] private float culDeSacIslandRadius = 3.5f;
        [SerializeField, HideInInspector] private GameObject generatedRoot;
        [SerializeField, HideInInspector] private List<Mesh> generatedMeshes = new List<Mesh>();

        public RoadSection Section
        {
            get => section;
            set => section = value;
        }

        public RoadConnectorEnd End
        {
            get => end;
            set => end = value;
        }

        /// <summary>Which dead-end geometry this cap builds. Defaults to the legacy curb bar.</summary>
        public RoadEndCapKind CapKind
        {
            get => capKind;
            set => capKind = value;
        }

        /// <summary>Density of the deterministic rubble blocks of the RubbleBerm variant (0..1).</summary>
        public float RubbleAmount
        {
            get => rubbleAmount;
            set => rubbleAmount = value;
        }

        /// <summary>Optional material for the rubble blocks; falls back to the section's curb material.</summary>
        public Material RubbleMaterial
        {
            get => rubbleMaterial;
            set => rubbleMaterial = value;
        }

        /// <summary>Optional material for the earth mound; falls back to the section's curb material.</summary>
        public Material EarthMaterial
        {
            get => earthMaterial;
            set => earthMaterial = value;
        }

        public float CulDeSacOuterRadius
        {
            get => culDeSacOuterRadius;
            set => culDeSacOuterRadius = value;
        }

        public float CulDeSacIslandRadius
        {
            get => culDeSacIslandRadius;
            set => culDeSacIslandRadius = value;
        }

        /// <summary>The generated hierarchy owned by this component.</summary>
        public GameObject GeneratedRoot => generatedRoot;

        public Mesh[] GetGeneratedMeshesSnapshot()
        {
            if (generatedMeshes == null)
                return Array.Empty<Mesh>();
            var meshes = new List<Mesh>(generatedMeshes.Count);
            foreach (Mesh mesh in generatedMeshes)
                if (mesh != null)
                    meshes.Add(mesh);
            return meshes.ToArray();
        }

        private void Reset()
        {
            section = GetComponent<RoadSection>();
        }

        private void OnValidate()
        {
            RoadEditorChangeNotifications.Notify(this);
        }

        /// <summary>Validates the target and confirms that the selected connector is open.</summary>
        public bool TryValidate(out string error)
        {
            error = null;
            if (section == null)
            {
                error = "Assign a RoadSection before building the end cap.";
                return false;
            }
            if (end != RoadConnectorEnd.Start && end != RoadConnectorEnd.End)
            {
                error = "Select a valid start or end connector.";
                return false;
            }
            if (!gameObject.scene.IsValid() || !gameObject.scene.isLoaded ||
                section.gameObject.scene != gameObject.scene)
            {
                error = "The end cap and its road section must belong to the same loaded scene.";
                return false;
            }
            if (!HasUnitWorldScale(transform))
            {
                error = "The end-cap transform must have unit world scale.";
                return false;
            }
            if (!IsFinite(rubbleAmount) || rubbleAmount < 0f || rubbleAmount > 1f)
            {
                error = "The rubble amount must be a finite number between 0 and 1.";
                return false;
            }
            if (!Enum.IsDefined(typeof(RoadEndCapKind), capKind))
            {
                error = "Select a valid end-cap kind.";
                return false;
            }
            if (capKind == RoadEndCapKind.CulDeSac &&
                (!IsFinite(culDeSacOuterRadius) || !IsFinite(culDeSacIslandRadius) ||
                 culDeSacOuterRadius < 5f || culDeSacIslandRadius < 1f ||
                 culDeSacOuterRadius - culDeSacIslandRadius < Mathf.Max(2f, 0.75f * section.RoadWidth)))
            {
                error = "Cul-de-sac radii must be finite (outer >= 5 m, island >= 1 m). " +
                    "The island must be smaller than the outer radius; the circulation ring must be " +
                    "at least 2 m wide and at least 0.75 times the road width.";
                return false;
            }
#if UNITY_EDITOR
            if (!Application.isPlaying &&
                (EditorUtility.IsPersistent(this) || PrefabUtility.IsPartOfPrefabAsset(gameObject) ||
                 EditorSceneManager.IsPreviewScene(gameObject.scene)))
            {
                error = "Build end caps in a loaded scene instance, not in a Prefab asset or preview scene.";
                return false;
            }
#endif
            if (!section.TryValidateForRebuild(out string sectionError, out _))
            {
                error = "The road section is not valid for a rebuild: " + sectionError;
                return false;
            }
            if (TryGetOccupiedConnectorReason(section, end, this, out error))
                return false;
            return true;
        }

        /// <summary>
        /// Builds a staged replacement and commits it only after all meshes and colliders exist.
        /// A failed validation or generation leaves the previous cap hierarchy intact.
        /// </summary>
        public bool TryRebuild(out string error)
        {
            return TryRebuildInternal(false, out error);
        }

#if UNITY_EDITOR
        /// <summary>Editor entry point that makes the whole replacement one Undo operation.</summary>
        public bool TryRebuildWithUndo(out string error)
        {
            error = null;
            if (!TryValidate(out error))
                return false;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Rebuild road end cap");
            try
            {
                if (!TryRebuildInternal(true, out error))
                {
                    Undo.RevertAllDownToGroup(undoGroup);
                    return false;
                }
                Undo.FlushUndoRecordObjects();
                Undo.CollapseUndoOperations(undoGroup);
                return true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(undoGroup);
                error = exception.Message;
                return false;
            }
        }

        /// <summary>Auto-refresh entry point: cleared caps stay inactive until an explicit build.</summary>
        public bool TryRefreshActiveWithUndo(out string error)
        {
            error = null;
            return generatedRoot == null || TryRebuildWithUndo(out error);
        }

        /// <summary>Removes only generated content owned by this component, with Undo support.</summary>
        public void ClearGeneratedWithUndo()
        {
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Clear road end cap");
            ClearGenerated(true);
            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(undoGroup);
        }
#endif

        /// <summary>Removes only generated content owned by this component.</summary>
        public void ClearGenerated()
        {
            ClearGenerated(false);
        }

        private bool TryRebuildInternal(bool recordUndo, out string error)
        {
            error = null;
            if (!TryValidate(out error))
                return false;

            GameObject stagedRoot = null;
            var stagedMeshes = new List<Mesh>();
            try
            {
                RoadPathSample sample = section.EvaluatePath(
                    end == RoadConnectorEnd.Start ? 0f : section.PathLength);
                if (!IsFinite(sample.Position) || !IsFinite(sample.Tangent) ||
                    !IsFinite(sample.Lateral) || !IsFinite(sample.Normal) ||
                    sample.Tangent.sqrMagnitude < 0.99f || sample.Lateral.sqrMagnitude < 0.99f ||
                    sample.Normal.sqrMagnitude < 0.99f)
                    throw new InvalidOperationException("The selected connector returned an invalid road frame.");

                stagedRoot = new GameObject(GeneratedRootName);
                stagedRoot.transform.SetParent(transform, false);
                stagedRoot.transform.localPosition = Vector3.zero;
                stagedRoot.transform.localRotation = Quaternion.identity;
                stagedRoot.transform.localScale = Vector3.one;
                BuildGeometry(stagedRoot.transform, sample, stagedMeshes);
                if (stagedMeshes.Count == 0)
                    throw new InvalidOperationException("No end-cap surfaces were generated for this road profile.");

                CommitStagedHierarchy(stagedRoot, stagedMeshes, recordUndo);
                return true;
            }
            catch (Exception exception)
            {
                DestroyStagedHierarchy(stagedRoot, stagedMeshes);
                error = exception.Message;
                return false;
            }
        }

        private void BuildGeometry(Transform root, RoadPathSample sample, List<Mesh> meshes)
        {
            switch (capKind)
            {
                case RoadEndCapKind.CurbBar:
                    BuildCurbClosure(root, sample, meshes);
                    break;
                case RoadEndCapKind.RubbleBerm:
                    BuildCurbClosure(root, sample, meshes);
                    BuildRubbleBerm(root, sample, meshes);
                    break;
                case RoadEndCapKind.CulDeSac:
                    BuildCulDeSac(root, sample, meshes);
                    break;
                default:
                    throw new InvalidOperationException("Select a valid end-cap kind.");
            }
        }

        private void BuildCulDeSac(Transform root, RoadPathSample sample, List<Mesh> meshes)
        {
            float halfRoad = section.RoadWidth * 0.5f;
            // Intersect the outer circle with the complete connector face. Clipping the rear
            // arc to this face fills the approach without overlapping coplanar surfaces.
            float center = Mathf.Sqrt(culDeSacOuterRadius * culDeSacOuterRadius - halfRoad * halfRoad);
            float mouthAngle = Mathf.Asin(halfRoad / culDeSacOuterRadius);
            float sidewalk = Mathf.Max(1f, Mathf.Max(section.EffectiveLeftSidewalkWidth,
                section.EffectiveRightSidewalkWidth) - CurbBandWidth);
            AddRadialPart("Cul-de-sac ring", culDeSacIslandRadius, culDeSacOuterRadius,
                0f, 0f, 0f, Mathf.PI * 2f, true, section.asphaltMaterial);
            AddRadialPart("Cul-de-sac island", 0f, culDeSacIslandRadius - CurbBandWidth,
                0f, SidewalkSurfaceOffset, 0f, Mathf.PI * 2f, false,
                earthMaterial != null ? earthMaterial : section.GetSidewalkMaterial(RoadSectionSide.Left));
            AddRadialPart("Cul-de-sac island curb", culDeSacIslandRadius - CurbBandWidth,
                culDeSacIslandRadius, 0f, SidewalkSurfaceOffset, 0f, Mathf.PI * 2f, false, section.curbMaterial);
            AddRadialPart("Cul-de-sac outer curb", culDeSacOuterRadius,
                culDeSacOuterRadius + CurbBandWidth, 0f, SidewalkSurfaceOffset,
                mouthAngle, Mathf.PI * 2f - mouthAngle, false, section.curbMaterial);
            AddRadialPart("Cul-de-sac outer sidewalk", culDeSacOuterRadius + CurbBandWidth,
                culDeSacOuterRadius + CurbBandWidth + sidewalk, 0f, SidewalkSurfaceOffset,
                mouthAngle, Mathf.PI * 2f - mouthAngle, false, section.GetSidewalkMaterial(RoadSectionSide.Left));

            void AddRadialPart(string name, float inner, float outer, float bottom, float top,
                float startAngle, float endAngle, bool clipApproach, Material material)
            {
                var vertices = new List<Vector3>();
                var uv = new List<Vector2>();
                var triangles = new List<int>();
                var angles = new List<float> { startAngle, endAngle };
                const int segments = 96;
                for (int i = 1; i < segments; i++)
                    angles.Add(Mathf.Lerp(startAngle, endAngle, i / (float)segments));
                if (clipApproach)
                {
                    angles.Add(mouthAngle);
                    angles.Add(Mathf.PI * 2f - mouthAngle);
                }
                angles.Sort();
                float sign = end == RoadConnectorEnd.End ? 1f : -1f;
                Vector3 Point(float radius, float angle, float height)
                {
                    bool outerBand = startAngle > 0f && inner >= culDeSacOuterRadius;
                    float fraction = (angle - startAngle) / (endAngle - startAngle);
                    if (outerBand)
                    {
                        float intersection = Mathf.Acos(center / radius);
                        angle = Mathf.Lerp(intersection, Mathf.PI * 2f - intersection, fraction);
                    }
                    float x = radius * Mathf.Sin(angle);
                    float z = center - radius * Mathf.Cos(angle);
                    if (clipApproach && radius == outer)
                        z = Mathf.Max(0f, z);
                    if (outerBand && (fraction < 0.000001f || fraction > 0.999999f))
                    {
                        bool positiveSide = fraction < 0.5f;
                        bool rightSide = positiveSide == (sign > 0f);
                        float width = rightSide ? section.EffectiveRightSidewalkWidth : section.EffectiveLeftSidewalkWidth;
                        x = (positiveSide ? 1f : -1f) *
                            (halfRoad + Mathf.Min(radius - culDeSacOuterRadius, width));
                        z = 0f;
                    }
                    // Start caps rotate both in-plane axes, preserving the normal and winding.
                    return transform.InverseTransformPoint(sample.Position + sample.Lateral * (sign * x) +
                        sample.Tangent * (sign * z) + sample.Normal * height);
                }
                Vector2 SurfaceUv(Vector3 point)
                {
                    Vector3 world = transform.TransformPoint(point) - sample.Position;
                    float connectorStation = end == RoadConnectorEnd.End ? section.PathLength : 0f;
                    // Match RoadSectionMeshBuilder's 3 m repeat and continue its grid at the mouth.
                    return new Vector2(Vector3.Dot(world, sample.Lateral),
                        connectorStation + Vector3.Dot(world, sample.Tangent)) / 3f;
                }
                void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
                {
                    AddFace(vertices, uv, triangles, a, b, c, d,
                        SurfaceUv(a), SurfaceUv(b), SurfaceUv(c), SurfaceUv(d));
                }
                for (int i = 0; i < angles.Count - 1; i++)
                {
                    float a = angles[i], b = angles[i + 1];
                    if (b - a < 0.000001f) continue;
                    if (inner > 0f)
                        Face(Point(outer, a, top), Point(inner, a, top),
                            Point(inner, b, top), Point(outer, b, top));
                    else
                    {
                        int first = vertices.Count;
                        Vector3[] points = { Point(0f, a, top), Point(outer, b, top), Point(outer, a, top) };
                        foreach (Vector3 point in points)
                        {
                            vertices.Add(point);
                            uv.Add(SurfaceUv(point));
                        }
                        triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
                    }
                    if (top > bottom)
                    {
                        Face(Point(outer, a, bottom), Point(outer, a, top),
                            Point(outer, b, top), Point(outer, b, bottom));
                        if (inner > 0f)
                            Face(Point(inner, b, bottom), Point(inner, b, top),
                                Point(inner, a, top), Point(inner, a, bottom));
                    }
                }
                if (endAngle - startAngle < Mathf.PI * 2f - 0.001f && top > bottom)
                {
                    Face(Point(inner, startAngle, bottom), Point(inner, startAngle, top),
                        Point(outer, startAngle, top), Point(outer, startAngle, bottom));
                    Face(Point(outer, endAngle, bottom), Point(outer, endAngle, top),
                        Point(inner, endAngle, top), Point(inner, endAngle, bottom));
                }
                var mesh = new Mesh { name = name + " mesh" };
                meshes.Add(mesh);
                mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                AddMeshPart(root, name, mesh, material);
            }
        }

        /// <summary>The legacy geometry: a curb-height bar plus the left and right sidewalk end caps.</summary>
        private void BuildCurbClosure(Transform root, RoadPathSample sample, List<Mesh> meshes)
        {
            float halfRoadWidth = section.RoadWidth * 0.5f;
            float leftSidewalk = section.EffectiveLeftSidewalkWidth;
            float rightSidewalk = section.EffectiveRightSidewalkWidth;
            float leftCurbWidth = leftSidewalk > 0.001f ? Mathf.Min(CurbBandWidth, leftSidewalk) : 0f;
            float rightCurbWidth = rightSidewalk > 0.001f ? Mathf.Min(CurbBandWidth, rightSidewalk) : 0f;
            float stationStart = end == RoadConnectorEnd.End ? 0f : -EndCapDepth;
            float stationEnd = end == RoadConnectorEnd.End ? EndCapDepth : 0f;
            float top = SidewalkSurfaceOffset + TopSeamOffset;

            float curbMinX = -halfRoadWidth - leftCurbWidth;
            float curbMaxX = halfRoadWidth + rightCurbWidth;
            AddBoxPart(root, "Road end curb", sample, curbMinX, curbMaxX,
                0f, top, stationStart, stationEnd, section.curbMaterial, meshes);

            if (leftSidewalk - leftCurbWidth > 0.001f)
            {
                AddBoxPart(root, "Left sidewalk end", sample,
                    -halfRoadWidth - leftSidewalk, -halfRoadWidth - leftCurbWidth,
                    0f, top, stationStart, stationEnd,
                    section.GetSidewalkMaterial(RoadSectionSide.Left), meshes);
            }
            if (rightSidewalk - rightCurbWidth > 0.001f)
            {
                AddBoxPart(root, "Right sidewalk end", sample,
                    halfRoadWidth + rightCurbWidth, halfRoadWidth + rightSidewalk,
                    0f, top, stationStart, stationEnd,
                    section.GetSidewalkMaterial(RoadSectionSide.Right), meshes);
            }
        }

        /// <summary>
        /// Closes the carriageway with an earth mound (width = road + curbs, ~1.4 m deep, ~0.8 m high)
        /// and deterministic rubble blocks on top. Purely additive to the curb closure; it never touches
        /// the road section or the Terrain.
        /// </summary>
        private void BuildRubbleBerm(Transform root, RoadPathSample sample, List<Mesh> meshes)
        {
            float halfRoadWidth = section.RoadWidth * 0.5f;
            float leftSidewalk = section.EffectiveLeftSidewalkWidth;
            float rightSidewalk = section.EffectiveRightSidewalkWidth;
            float leftCurbWidth = leftSidewalk > 0.001f ? Mathf.Min(CurbBandWidth, leftSidewalk) : 0f;
            float rightCurbWidth = rightSidewalk > 0.001f ? Mathf.Min(CurbBandWidth, rightSidewalk) : 0f;
            float minX = -halfRoadWidth - leftCurbWidth;
            float maxX = halfRoadWidth + rightCurbWidth;
            float stationStart = end == RoadConnectorEnd.End ? 0f : -BermDepth;
            float stationEnd = end == RoadConnectorEnd.End ? BermDepth : 0f;
            float minStation = Mathf.Min(stationStart, stationEnd);
            float maxStation = Mathf.Max(stationStart, stationEnd);

            Mesh baseMesh = CreateTaperedBoxMesh("Rubble berm base", sample, minX, maxX,
                0f, BermHeight, stationStart, stationEnd,
                stationStart + BermTopInset, stationEnd - BermTopInset, transform);
            meshes.Add(baseMesh);
            AddMeshPart(root, "Rubble berm base", baseMesh,
                earthMaterial != null ? earthMaterial : section.curbMaterial);

            float amount = Mathf.Clamp(rubbleAmount, 0f, 1f);
            int blockCount = Mathf.RoundToInt(Mathf.Lerp(MinRubbleBlocks, MaxRubbleBlocks, amount));
            if (blockCount <= 0)
                return;
            var random = new DeterministicRandom(HashString(section.StableId + "|" + end));
            Material rubble = rubbleMaterial != null ? rubbleMaterial : section.curbMaterial;
            for (int i = 0; i < blockCount; i++)
            {
                float sizeX = Mathf.Lerp(RubbleMinSize, RubbleMaxSize, random.NextFloat());
                float sizeY = Mathf.Lerp(RubbleMinSize, RubbleMaxSize, random.NextFloat());
                float sizeZ = Mathf.Lerp(RubbleMinSize, RubbleMaxSize, random.NextFloat());
                float x = Mathf.Lerp(minX + sizeX * 0.5f, maxX - sizeX * 0.5f, random.NextFloat());
                float station = Mathf.Lerp(minStation + BermTopInset, maxStation - BermTopInset,
                    random.NextFloat());
                float embed = sizeY * 0.25f * random.NextFloat();
                float y = BermHeight + sizeY * 0.5f - embed;
                float yaw = random.NextFloat() * 360f;
                float tiltX = (random.NextFloat() - 0.5f) * RubbleMaxTiltDegrees;
                float tiltZ = (random.NextFloat() - 0.5f) * RubbleMaxTiltDegrees;

                Mesh blockMesh = CreateBlockMesh("Rubble berm block " + (i + 1), sizeX, sizeY, sizeZ);
                meshes.Add(blockMesh);

                var block = new GameObject("Rubble berm block " + (i + 1));
                block.transform.SetParent(root, false);
                block.transform.position = sample.Position + sample.Lateral * x +
                    sample.Normal * y + sample.Tangent * station;
                block.transform.rotation = Quaternion.LookRotation(sample.Tangent, sample.Normal) *
                    Quaternion.Euler(tiltX, yaw, tiltZ);
                block.AddComponent<MeshFilter>().sharedMesh = blockMesh;
                block.AddComponent<MeshRenderer>().sharedMaterial = rubble;
                MeshCollider collider = block.AddComponent<MeshCollider>();
                collider.sharedMesh = blockMesh;
                collider.convex = false;
                collider.isTrigger = false;
            }
        }

        private void AddBoxPart(Transform root, string name, RoadPathSample sample,
            float minX, float maxX, float minY, float maxY, float minStation, float maxStation,
            Material material, List<Mesh> meshes)
        {
            if (maxX - minX <= 0.001f || maxY - minY <= 0.001f ||
                maxStation - minStation <= 0.001f)
                return;

            Mesh mesh = CreateBoxMesh(name, sample, minX, maxX, minY, maxY,
                minStation, maxStation, transform);
            meshes.Add(mesh);
            AddMeshPart(root, name, mesh, material);
        }

        private static void AddMeshPart(Transform root, string name, Mesh mesh, Material material)
        {
            var surface = new GameObject(name);
            surface.transform.SetParent(root, false);
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            surface.AddComponent<MeshRenderer>().sharedMaterial = material;
            MeshCollider collider = surface.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = false;
            collider.isTrigger = false;
        }

        private static Mesh CreateBoxMesh(string name, RoadPathSample sample,
            float minX, float maxX, float minY, float maxY,
            float minStation, float maxStation, Transform meshSpace)
        {
            return CreateTaperedBoxMesh(name, sample, minX, maxX, minY, maxY,
                minStation, maxStation, minStation, maxStation, meshSpace);
        }

        /// <summary>
        /// Builds a closed prism whose top-face stations may be inset relative to the bottom face,
        /// which shapes the rubble berm's sloped ends. Stations run along the road tangent and are
        /// expressed in the connector frame, so the result follows curves and slopes.
        /// </summary>
        private static Mesh CreateTaperedBoxMesh(string name, RoadPathSample sample,
            float minX, float maxX, float minY, float maxY,
            float bottomMinStation, float bottomMaxStation,
            float topMinStation, float topMaxStation, Transform meshSpace)
        {
            var vertices = new List<Vector3>(24);
            var uv = new List<Vector2>(24);
            var triangles = new List<int>(36);

            Vector3 Point(float x, float y, float stationOffset)
            {
                Vector3 world = sample.Position + sample.Lateral * x +
                    sample.Normal * y + sample.Tangent * stationOffset;
                return meshSpace.InverseTransformPoint(world);
            }

            Vector3 p000 = Point(minX, minY, bottomMinStation);
            Vector3 p100 = Point(maxX, minY, bottomMinStation);
            Vector3 p010 = Point(minX, maxY, topMinStation);
            Vector3 p110 = Point(maxX, maxY, topMinStation);
            Vector3 p001 = Point(minX, minY, bottomMaxStation);
            Vector3 p101 = Point(maxX, minY, bottomMaxStation);
            Vector3 p011 = Point(minX, maxY, topMaxStation);
            Vector3 p111 = Point(maxX, maxY, topMaxStation);

            AddFace(vertices, uv, triangles, p100, p110, p111, p101,
                new Vector2(bottomMinStation, minY), new Vector2(bottomMinStation, maxY),
                new Vector2(topMaxStation, maxY), new Vector2(topMaxStation, minY)); // +lateral
            AddFace(vertices, uv, triangles, p000, p001, p011, p010,
                new Vector2(bottomMinStation, minY), new Vector2(topMinStation, minY),
                new Vector2(topMaxStation, maxY), new Vector2(bottomMinStation, maxY)); // -lateral
            AddFace(vertices, uv, triangles, p010, p011, p111, p110,
                new Vector2(minX, bottomMinStation), new Vector2(minX, topMinStation),
                new Vector2(maxX, topMaxStation), new Vector2(maxX, bottomMaxStation)); // +normal
            AddFace(vertices, uv, triangles, p000, p100, p101, p001,
                new Vector2(minX, bottomMinStation), new Vector2(maxX, bottomMinStation),
                new Vector2(maxX, bottomMaxStation), new Vector2(minX, bottomMaxStation)); // -normal
            AddFace(vertices, uv, triangles, p001, p101, p111, p011,
                new Vector2(minX, minY), new Vector2(maxX, minY),
                new Vector2(maxX, maxY), new Vector2(minX, maxY)); // +station
            AddFace(vertices, uv, triangles, p000, p010, p110, p100,
                new Vector2(minX, minY), new Vector2(minX, maxY),
                new Vector2(maxX, maxY), new Vector2(maxX, minY)); // -station

            var mesh = new Mesh { name = name + " mesh" };
            try
            {
                mesh.vertices = vertices.ToArray();
                mesh.uv = uv.ToArray();
                mesh.triangles = triangles.ToArray();
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
            catch
            {
                DestroyMesh(mesh, false);
                throw;
            }
        }

        /// <summary>Builds a centered box mesh for one deterministic rubble block.</summary>
        private static Mesh CreateBlockMesh(string name, float sizeX, float sizeY, float sizeZ)
        {
            float hx = sizeX * 0.5f;
            float hy = sizeY * 0.5f;
            float hz = sizeZ * 0.5f;
            var vertices = new List<Vector3>(24);
            var uv = new List<Vector2>(24);
            var triangles = new List<int>(36);

            AddFace(vertices, uv, triangles,
                new Vector3(hx, -hy, hz), new Vector3(hx, hy, hz),
                new Vector3(hx, hy, -hz), new Vector3(hx, -hy, -hz),
                new Vector2(-hz, -hy), new Vector2(-hz, hy),
                new Vector2(hz, hy), new Vector2(hz, -hy)); // +x
            AddFace(vertices, uv, triangles,
                new Vector3(-hx, -hy, -hz), new Vector3(-hx, hy, -hz),
                new Vector3(-hx, hy, hz), new Vector3(-hx, -hy, hz),
                new Vector2(-hz, -hy), new Vector2(-hz, hy),
                new Vector2(hz, hy), new Vector2(hz, -hy)); // -x
            AddFace(vertices, uv, triangles,
                new Vector3(-hx, hy, hz), new Vector3(hx, hy, hz),
                new Vector3(hx, hy, -hz), new Vector3(-hx, hy, -hz),
                new Vector2(-hx, -hz), new Vector2(hx, -hz),
                new Vector2(hx, hz), new Vector2(-hx, hz)); // +y
            AddFace(vertices, uv, triangles,
                new Vector3(-hx, -hy, -hz), new Vector3(hx, -hy, -hz),
                new Vector3(hx, -hy, hz), new Vector3(-hx, -hy, hz),
                new Vector2(-hx, -hz), new Vector2(hx, -hz),
                new Vector2(hx, hz), new Vector2(-hx, hz)); // -y
            AddFace(vertices, uv, triangles,
                new Vector3(-hx, -hy, hz), new Vector3(hx, -hy, hz),
                new Vector3(hx, hy, hz), new Vector3(-hx, hy, hz),
                new Vector2(-hx, -hy), new Vector2(hx, -hy),
                new Vector2(hx, hy), new Vector2(-hx, hy)); // +z
            AddFace(vertices, uv, triangles,
                new Vector3(hx, -hy, -hz), new Vector3(-hx, -hy, -hz),
                new Vector3(-hx, hy, -hz), new Vector3(hx, hy, -hz),
                new Vector2(-hx, -hy), new Vector2(hx, -hy),
                new Vector2(hx, hy), new Vector2(-hx, hy)); // -z

            var mesh = new Mesh { name = name + " mesh" };
            try
            {
                mesh.vertices = vertices.ToArray();
                mesh.uv = uv.ToArray();
                mesh.triangles = triangles.ToArray();
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
            catch
            {
                DestroyMesh(mesh, false);
                throw;
            }
        }

        private static void AddFace(List<Vector3> vertices, List<Vector2> uv,
            List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            int first = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            uv.Add(uvA);
            uv.Add(uvB);
            uv.Add(uvC);
            uv.Add(uvD);
            triangles.Add(first);
            triangles.Add(first + 1);
            triangles.Add(first + 2);
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + 3);
        }

        private void CommitStagedHierarchy(GameObject stagedRoot, List<Mesh> stagedMeshes, bool recordUndo)
        {
            GameObject oldRoot = generatedRoot;
            Mesh[] oldMeshes = GetGeneratedMeshesSnapshot();
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
            {
                Undo.RegisterCompleteObjectUndo(this, "Rebuild road end cap");
                Undo.RegisterCreatedObjectUndo(stagedRoot, "Rebuild road end cap");
                foreach (Mesh mesh in stagedMeshes)
                    if (mesh != null)
                        Undo.RegisterCreatedObjectUndo(mesh, "Rebuild road end cap");
            }
#endif
            DestroyOwnedObject(oldRoot, recordUndo);
            foreach (Mesh mesh in oldMeshes)
                DestroyMesh(mesh, recordUndo);
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
                Undo.RecordObject(this, "Rebuild road end cap");
#endif
            generatedRoot = stagedRoot;
            generatedMeshes = new List<Mesh>(stagedMeshes);
            MarkDirty();
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
                Undo.FlushUndoRecordObjects();
#endif
        }

        private void ClearGenerated(bool recordUndo)
        {
            GameObject oldRoot = generatedRoot;
            Mesh[] oldMeshes = GetGeneratedMeshesSnapshot();
            if (oldRoot == null && oldMeshes.Length == 0)
                return;
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
                Undo.RegisterCompleteObjectUndo(this, "Clear road end cap");
#endif
            DestroyOwnedObject(oldRoot, recordUndo);
            foreach (Mesh mesh in oldMeshes)
                DestroyMesh(mesh, recordUndo);
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
                Undo.RecordObject(this, "Clear road end cap");
#endif
            generatedRoot = null;
            generatedMeshes = new List<Mesh>();
            MarkDirty();
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
                Undo.FlushUndoRecordObjects();
#endif
        }

        private void MarkDirty()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                EditorUtility.SetDirty(this);
                if (PrefabUtility.IsPartOfPrefabInstance(this))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(this);
                if (gameObject.scene.IsValid())
                    EditorSceneManager.MarkSceneDirty(gameObject.scene);
            }
#endif
        }

        private static bool TryGetOccupiedConnectorReason(RoadSection road, RoadConnectorEnd connectorEnd,
            RoadEndCap currentCap, out string reason)
        {
            reason = null;
            if (connectorEnd == RoadConnectorEnd.Start && road.ConnectedFrom != null)
            {
                reason = "The selected start connector is already connected to " + road.ConnectedFrom.name + ".";
                return true;
            }

            Scene scene = road.gameObject.scene;
            if (connectorEnd == RoadConnectorEnd.End)
            {
                RoadSection[] sections = FindObjectsByType<RoadSection>(FindObjectsInactive.Include);
                foreach (RoadSection candidate in sections)
                {
                    if (candidate != null && candidate.gameObject.scene == scene &&
                        candidate.ConnectedFrom == road)
                    {
                        reason = "The selected end connector is already connected to " + candidate.name + ".";
                        return true;
                    }
                }
            }

            RoadJunction[] junctions = FindObjectsByType<RoadJunction>(FindObjectsInactive.Include);
            foreach (RoadJunction junction in junctions)
            {
                if (junction == null || junction.gameObject.scene != scene || junction.accesses == null)
                    continue;
                foreach (RoadJunctionAccess access in junction.accesses)
                {
                    if (access != null && access.section == road && access.end == connectorEnd)
                    {
                        reason = "The selected connector is already used by junction " + junction.name + ".";
                        return true;
                    }
                }
            }

            string portId = road.GetConnector(connectorEnd).Id;
            RoadNetwork[] networks = FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include);
            foreach (RoadNetwork network in networks)
            {
                if (network == null || network.gameObject.scene != scene)
                    continue;
                RoadNodePort port = network.FindPort(portId);
                if (port != null && !string.IsNullOrEmpty(port.ConnectedPortId))
                {
                    reason = "The selected connector is already connected in network " + network.name + ".";
                    return true;
                }
                if (network.Connections == null)
                    continue;
                foreach (RoadNetwork.Connection connection in network.Connections)
                {
                    if (connection != null &&
                        (connection.FromPortId == portId || connection.ToPortId == portId))
                    {
                        reason = "The selected connector is already connected in network " + network.name + ".";
                        return true;
                    }
                }
            }

            RoadEndCap[] caps = FindObjectsByType<RoadEndCap>(FindObjectsInactive.Include);
            foreach (RoadEndCap other in caps)
            {
                if (other != null && other != currentCap && other.section == road &&
                    other.end == connectorEnd && other.gameObject.scene == scene)
                {
                    reason = "Another road end cap already targets this connector.";
                    return true;
                }
            }
            return false;
        }

        private static void DestroyStagedHierarchy(GameObject root, List<Mesh> meshes)
        {
            if (root != null)
            {
                if (Application.isPlaying)
                    Destroy(root);
                else
                    DestroyImmediate(root);
            }
            if (meshes == null)
                return;
            foreach (Mesh mesh in meshes)
                DestroyMesh(mesh, false);
        }

        private static void DestroyOwnedObject(UnityEngine.Object target, bool recordUndo)
        {
            if (target == null)
                return;
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
            {
                Undo.DestroyObjectImmediate(target);
                return;
            }
#endif
            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }

        private static void DestroyMesh(Mesh mesh, bool recordUndo)
        {
            if (mesh == null)
                return;
#if UNITY_EDITOR
            if (recordUndo && !Application.isPlaying)
            {
                Undo.DestroyObjectImmediate(mesh);
                return;
            }
#endif
            if (Application.isPlaying)
                Destroy(mesh);
            else
                DestroyImmediate(mesh);
        }

        private static bool HasUnitWorldScale(Transform target)
        {
            if (target == null)
                return false;
            Vector3 scale = target.lossyScale;
            return IsFinite(scale) && Mathf.Abs(scale.x - 1f) <= ScaleTolerance &&
                   Mathf.Abs(scale.y - 1f) <= ScaleTolerance &&
                   Mathf.Abs(scale.z - 1f) <= ScaleTolerance;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool IsFinite(Vector3 value) =>
            IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);

        /// <summary>FNV-1a 32-bit hash over the seed string, used to derive deterministic rubble layouts.</summary>
        private static uint HashString(string value)
        {
            unchecked
            {
                uint hash = 2166136261u;
                foreach (char character in value)
                {
                    hash ^= character;
                    hash *= 16777619u;
                }
                return hash;
            }
        }

        /// <summary>
        /// Minimal mulberry32 PRNG so the same seed always produces the same rubble layout,
        /// without touching UnityEngine.Random state.
        /// </summary>
        private struct DeterministicRandom
        {
            private uint state;

            public DeterministicRandom(uint seed)
            {
                state = seed == 0u ? 0x9E3779B9u : seed;
            }

            /// <summary>Returns the next uniform float in [0, 1).</summary>
            public float NextFloat()
            {
                unchecked
                {
                    state += 0x6D2B79F5u;
                    uint t = state;
                    t = (t ^ (t >> 15)) * (t | 1u);
                    t ^= t + ((t ^ (t >> 7)) * (t | 61u));
                    uint value = t ^ (t >> 14);
                    return (value & 0xFFFFFFu) / 16777216f;
                }
            }
        }
    }
}
