using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TramaRoads
{
    public sealed class RoadPieceBuildData
    {
        public readonly List<RoadPieceMesh> Meshes = new List<RoadPieceMesh>();
    }
    public sealed class RoadPieceMesh
    {
        public string Name;
        public Mesh Mesh;
        public Material Material;
        public bool Collision;
    }

    /// <summary>Common staged lifetime for independently editable network pieces. Building never edits Terrain.</summary>
    [ExecuteAlways]
    public abstract class RoadNetworkPiece : MonoBehaviour, IRoadSurfaceHost
    {
        public const string GeneratedName = "__TramaPieceGenerated";
        [SerializeField, HideInInspector] private string stableId;
        [SerializeField, HideInInspector] private List<Mesh> generatedMeshes = new List<Mesh>();
        public Material asphaltMaterial, markingMaterial, curbMaterial, islandMaterial;
        public bool generateColliders = true;
        public PhysicsMaterial physicsMaterial;
        [Header("Surface and weather")]
        [Range(0f, 1f)] public float wetness;
        [Tooltip("Dirt tint applied to the asphalt preview (0 = clean).")]
        [Range(0f, 1f)] public float dirtAmount;
        [Range(0f, 1f)] public float puddleCoverage;
        [Tooltip("Optional PBR surface profile shared with streets and junctions.")]
        public RoadSurfaceProfile surfaceProfile;
        private readonly RoadSurfaceMeshSampler surfaceSampler = new RoadSurfaceMeshSampler();
        private readonly List<MeshFilter> surfaceFilters = new List<MeshFilter>();
        public string StableId { get { if (string.IsNullOrEmpty(stableId)) stableId = Guid.NewGuid().ToString("N"); return stableId; } }
        public void EnsureUniqueStableId(HashSet<string> used)
        { if (!used.Add(StableId)) { do { stableId = Guid.NewGuid().ToString("N"); } while (!used.Add(stableId)); } }
        public Mesh[] GetGeneratedMeshesSnapshot() => generatedMeshes.ToArray();
        public abstract bool TryValidate(out string error);
        public abstract bool TryBuildGeometry(out RoadPieceBuildData data, out string error);
        public abstract void AppendLanes(RoadLaneGraph.Builder builder);
        public abstract IEnumerable<string> PortIds { get; }
        public abstract RoadConnector GetPortConnector(string portId);
        public virtual RoadSection GetAttachedSection(string portId, out RoadConnectorEnd end) { end = RoadConnectorEnd.Start; return null; }

        public bool TryRebuild(out string error)
        {
            if (!TryCreateStagedHierarchy(out GameObject staged, out Mesh[] meshes, out error)) return false;
            Transform old = transform.Find(GeneratedName);
            if (old != null) DestroyOwned(old.gameObject);
            foreach (Mesh mesh in generatedMeshes) if (mesh != null) DestroyOwned(mesh);
            CommitStaged(staged, meshes);
            return true;
        }
        public bool TryCreateStagedHierarchy(out GameObject root, out Mesh[] meshes, out string error)
        {
            root = null; meshes = Array.Empty<Mesh>();
            if (!TryValidate(out error)) return false;
            RoadPieceBuildData data = null;
            try
            {
                if (!TryBuildGeometry(out data, out error)) { DisposeData(data); return false; }
                root = new GameObject("__TramaPieceStaging"); root.transform.SetParent(transform, false);
                var owned = new List<Mesh>();
                foreach (var part in data.Meshes)
                {
                    owned.Add(part.Mesh);
                    var child = new GameObject(part.Name); child.transform.SetParent(root.transform, false);
                    child.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                    var renderer = child.AddComponent<MeshRenderer>(); renderer.sharedMaterial = part.Material;
                    ApplySurfaceWeather(renderer);
                    if (part.Collision && generateColliders)
                    { var collider = child.AddComponent<MeshCollider>(); collider.sharedMesh = part.Mesh; collider.sharedMaterial = physicsMaterial; }
                }
                meshes = owned.ToArray(); return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                if (root != null) DestroyOwned(root); root = null;
                DisposeData(data); return false;
            }
        }
        internal static bool IsWeatherMaterial(Material material)
        {
            if (material == null || material.shader == null) return false;
            string shader = material.shader.name;
            return ((shader == "Trama Roads/URP/Road Surface" || shader == "Trama Roads/HDRP/Road Surface") && material.HasProperty("_TramaPuddleCoverage")) ||
                (material.HasProperty("_Wetness") && material.HasProperty("_BaseColor"));
        }
        internal static void ApplyWeather(Material material, MaterialPropertyBlock block, float wetness, float puddles)
        {
            float wet = Mathf.Clamp01(wetness);
            if (material.HasProperty("_Wetness")) block.SetFloat("_Wetness", wet);
            if (material.HasProperty("_PuddleCoverage")) block.SetFloat("_PuddleCoverage", Mathf.Clamp01(puddles));
            if (!material.HasProperty("_TramaPuddleCoverage")) return;
            block.SetFloat("_TramaPuddleCoverage", Mathf.Clamp01(puddles));
            if (material.HasProperty("_BaseColor"))
            {
                Color dry = material.GetColor("_BaseColor");
                block.SetColor("_BaseColor", Color.Lerp(dry, new Color(dry.r * .42f, dry.g * .45f, dry.b * .50f, dry.a), wet));
            }
            foreach (string property in new[] { "_Smoothness", "_SmoothnessRemapMin", "_SmoothnessRemapMax" })
                if (material.HasProperty(property)) block.SetFloat(property, Mathf.Lerp(material.GetFloat(property), .82f, wet));
        }
        private static bool IsAsphalt(Renderer renderer) =>
            renderer.name.IndexOf("asphalt", StringComparison.OrdinalIgnoreCase) >= 0 || renderer.name == "Paved gore";
        private void ApplySurfaceWeather(Renderer renderer)
        {
            if (!IsAsphalt(renderer)) return;
            // Same look as streets and junctions: profile when assigned, otherwise the wet/dirt preview.
            bool profileApplied = surfaceProfile != null;
            RoadSurfaceAppearance.Apply(renderer, surfaceProfile, new RoadSurfaceState(wetness, dirtAmount, puddleCoverage),
                new MaterialPropertyBlock(), ref profileApplied, this, false);
        }
        public void RefreshSurfacePreview()
        {
            var root = transform.Find(GeneratedName);
            if (root != null)
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true)) ApplySurfaceWeather(renderer);
        }
        protected virtual void OnEnable() => RefreshSurfacePreview();

        float IRoadSurfaceHost.Wetness { get => wetness; set => wetness = value; }
        float IRoadSurfaceHost.DirtAmount { get => dirtAmount; set => dirtAmount = value; }
        float IRoadSurfaceHost.PuddleCoverage { get => puddleCoverage; set => puddleCoverage = value; }
        RoadSurfaceProfile IRoadSurfaceHost.SurfaceProfile { get => surfaceProfile; set => surfaceProfile = value; }
        bool IRoadSurfaceHost.TryValidateSurface(out string error)
        {
            if (!TryValidate(out error)) return false;
            if (BindSurfaceSampler()) return true;
            error = "Rebuild the piece to generate its asphalt.";
            return false;
        }
        public virtual bool TrySampleSurface(float u, float v, out RoadSurfaceSample sample)
        { sample = default; return BindSurfaceSampler() && surfaceSampler.TrySample(u, v, out sample); }
        public void GetSurfaceProbePoints(List<Vector3> points)
        { if (BindSurfaceSampler()) surfaceSampler.GetProbePoints(points); else points.Add(transform.position); }
        private bool BindSurfaceSampler()
        {
            surfaceFilters.Clear();
            var root = transform.Find(GeneratedName);
            if (root != null)
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    if (IsAsphalt(renderer) && renderer.TryGetComponent(out MeshFilter filter)) surfaceFilters.Add(filter);
            surfaceSampler.Bind(surfaceFilters);
            return !surfaceSampler.IsEmpty;
        }
        public void CommitStaged(GameObject root, Mesh[] meshes)
        { root.name = GeneratedName; generatedMeshes = new List<Mesh>(meshes); }
        public void ClearGeneratedMeshOwnershipForEditorTransaction() => generatedMeshes.Clear();
        protected static void Add(RoadPieceBuildData data, string name, Mesh mesh, Material material, bool collision = false)
        { data.Meshes.Add(new RoadPieceMesh { Name = name, Mesh = mesh, Material = material, Collision = collision }); }
        protected static void DisposeData(RoadPieceBuildData data)
        { if (data != null) foreach (var m in data.Meshes) if (m.Mesh != null) DestroyOwned(m.Mesh); }
        internal static void DestroyOwned(UnityEngine.Object item)
        { if (Application.isPlaying) Destroy(item); else DestroyImmediate(item); }
        protected virtual void OnDestroy()
        { foreach (Mesh m in generatedMeshes) if (m != null) DestroyOwned(m); }
        protected virtual void OnValidate() => RoadEditorChangeNotifications.Notify(this);
        protected bool ValidateTransform(out string error)
        {
            error = null;
            Vector3 scale = transform.lossyScale;
            if ((scale - Vector3.one).sqrMagnitude > 0.000001f)
            { error = "Road pieces require unit world scale."; return false; }
            return true;
        }
    }

    internal static class RoadPieceMeshBuilder
    {
        public static Mesh Grid(string name, int along, int across, Func<int, int, Vector3> position,
            Func<int, int, Vector2> textureCoordinates = null)
        {
            var vertices = new Vector3[(along + 1) * (across + 1)]; var uv = new Vector2[vertices.Length];
            var triangles = new List<int>(along * across * 6);
            for (int a = 0; a <= along; a++) for (int b = 0; b <= across; b++)
            {
                int i = a * (across + 1) + b; Vector3 point = position(a, b); vertices[i] = point;
                uv[i] = textureCoordinates != null ? textureCoordinates(a, b) : new Vector2(point.x / 3f, point.z / 3f);
            }
            for (int a = 0; a < along; a++) for (int b = 0; b < across; b++)
            {
                int i = a * (across + 1) + b, j = i + across + 1;
                Triangle(vertices, triangles, i, j, i + 1); Triangle(vertices, triangles, i + 1, j, j + 1);
            }
            return Create(name, vertices, uv, triangles.ToArray());
        }
        private static void Triangle(Vector3[] vertices, List<int> triangles, int a, int b, int c)
        {
            Vector3 normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            if (normal.sqrMagnitude < 0.0000000001f) return;
            triangles.Add(a); triangles.Add(normal.y >= 0 ? b : c); triangles.Add(normal.y >= 0 ? c : b);
        }
        public static Mesh Create(string name, Vector3[] vertices, Vector2[] uv, int[] triangles)
        {
            foreach (Vector3 v in vertices) if (!RoadAlignment.Finite(v.x) || !RoadAlignment.Finite(v.y) || !RoadAlignment.Finite(v.z))
                throw new ArgumentException("Mesh has non-finite coordinates: " + name);
            var mesh = new Mesh { name = name, indexFormat = vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = vertices; mesh.uv = uv; mesh.triangles = triangles; mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
        }
        public static Mesh Ribbon(string name, Vector3[] centers, Vector3[] normals, float width)
        {
            return Grid(name, centers.Length - 1, 1, (a, b) =>
            {
                Vector3 tangent = a + 1 < centers.Length ? centers[a + 1] - centers[a] : centers[a] - centers[a - 1];
                Vector3 lateral = Vector3.Cross(normals[a], tangent.normalized).normalized;
                return centers[a] + lateral * ((b - 0.5f) * width) + normals[a] * 0.015f;
            });
        }
        public static Vector3 Hermite(Vector3 a, Vector3 b, Vector3 ta, Vector3 tb, float t)
        { float t2 = t*t, t3 = t2*t; return (2*t3-3*t2+1)*a + (t3-2*t2+t)*ta + (-2*t3+3*t2)*b + (t3-t2)*tb; }
    }
}
