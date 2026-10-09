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
    /// <summary>
    /// A low, straight termination for one open road connector. It closes the carriageway with
    /// a curb-height bar and closes the sidewalk ends without adding a network connection.
    /// This is not a cul-de-sac or a turnaround.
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

        [SerializeField] private RoadSection section;
        [SerializeField] private RoadConnectorEnd end = RoadConnectorEnd.End;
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
            var vertices = new List<Vector3>(24);
            var uv = new List<Vector2>(24);
            var triangles = new List<int>(36);

            Vector3 Point(float x, float y, float stationOffset)
            {
                Vector3 world = sample.Position + sample.Lateral * x +
                    sample.Normal * y + sample.Tangent * stationOffset;
                return meshSpace.InverseTransformPoint(world);
            }

            Vector3 p000 = Point(minX, minY, minStation);
            Vector3 p100 = Point(maxX, minY, minStation);
            Vector3 p010 = Point(minX, maxY, minStation);
            Vector3 p110 = Point(maxX, maxY, minStation);
            Vector3 p001 = Point(minX, minY, maxStation);
            Vector3 p101 = Point(maxX, minY, maxStation);
            Vector3 p011 = Point(minX, maxY, maxStation);
            Vector3 p111 = Point(maxX, maxY, maxStation);

            AddFace(vertices, uv, triangles, p100, p110, p111, p101,
                new Vector2(minStation, minY), new Vector2(minStation, maxY),
                new Vector2(maxStation, maxY), new Vector2(maxStation, minY)); // +lateral
            AddFace(vertices, uv, triangles, p000, p001, p011, p010,
                new Vector2(minStation, minY), new Vector2(maxStation, minY),
                new Vector2(maxStation, maxY), new Vector2(minStation, maxY)); // -lateral
            AddFace(vertices, uv, triangles, p010, p011, p111, p110,
                new Vector2(minX, minStation), new Vector2(minX, maxStation),
                new Vector2(maxX, maxStation), new Vector2(maxX, minStation)); // +normal
            AddFace(vertices, uv, triangles, p000, p100, p101, p001,
                new Vector2(minX, minStation), new Vector2(maxX, minStation),
                new Vector2(maxX, maxStation), new Vector2(minX, maxStation)); // -normal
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
    }
}
