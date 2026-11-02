using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads
{
    /// <summary>A point on a drivable surface with its frame. <see cref="SurfaceMeters"/> addresses the puddle mask.</summary>
    public struct RoadSurfaceSample
    {
        public Vector3 Position, Normal, Tangent, Lateral;
        public Vector2 SurfaceMeters;
    }

    /// <summary>
    /// Shared surface and weather state of every road piece (streets, junctions, ramps and
    /// roundabouts), so the same dirt, rain, puddles, surface profile and VFX apply to all of them.
    /// </summary>
    public interface IRoadSurfaceHost
    {
        float Wetness { get; set; }
        float DirtAmount { get; set; }
        float PuddleCoverage { get; set; }
        RoadSurfaceProfile SurfaceProfile { get; set; }

        /// <summary>Reapplies weather and profile to the generated asphalt without rebuilding meshes.</summary>
        void RefreshSurfacePreview();

        bool TryValidateSurface(out string error);

        /// <summary>Maps two uniform random numbers in [0, 1) to a point on the asphalt.</summary>
        bool TrySampleSurface(float u, float v, out RoadSurfaceSample sample);

        /// <summary>World points spread over the piece, used for cheap camera-distance tests.</summary>
        void GetSurfaceProbePoints(List<Vector3> points);
    }

    /// <summary>Network-wide surface and weather, applied to every piece so they all look the same.</summary>
    [Serializable]
    public sealed class RoadSurfaceSettings
    {
        [Range(0f, 1f)] public float wetness;
        [Tooltip("Dirt tint applied to the asphalt (0 = clean). Also scales vehicle dust.")]
        [Range(0f, 1f)] public float dirtAmount;
        [Range(0f, 1f)] public float puddleCoverage;
        [Tooltip("Optional PBR surface profile. Empty keeps each piece's current profile.")]
        public RoadSurfaceProfile surfaceProfile;
        [Tooltip("Rain intensity for road VFX controllers.")]
        [Range(0f, 1f)] public float rainfall;
        [Tooltip("Pieces created without a source road start with these values.")]
        public bool applyToNewPieces;

        public void ApplyTo(IRoadSurfaceHost host)
        {
            if (host == null) return;
            host.Wetness = Mathf.Clamp01(wetness);
            host.DirtAmount = Mathf.Clamp01(dirtAmount);
            host.PuddleCoverage = Mathf.Clamp01(puddleCoverage);
            if (surfaceProfile != null) host.SurfaceProfile = surfaceProfile;
        }

        public void CopyFrom(IRoadSurfaceHost host)
        {
            if (host == null) return;
            wetness = host.Wetness;
            dirtAmount = host.DirtAmount;
            puddleCoverage = host.PuddleCoverage;
            if (host.SurfaceProfile != null) surfaceProfile = host.SurfaceProfile;
        }
    }

    /// <summary>One implementation of the asphalt weather look for every piece type.</summary>
    public static class RoadSurfaceAppearance
    {
        private static readonly string[] SmoothnessRemap = { "_SmoothnessRemapMin", "_SmoothnessRemapMax" };

        /// <summary>
        /// Applies <paramref name="profile"/> when set (URP or HDRP adapter), otherwise the material
        /// based wet/dirt preview. <paramref name="profileApplied"/> tracks a profile block that must be
        /// cleared when the profile is removed. Shared materials are never modified.
        /// </summary>
        public static void Apply(Renderer renderer, RoadSurfaceProfile profile, RoadSurfaceState state,
            MaterialPropertyBlock properties, ref bool profileApplied, Object context, bool preserveExistingBlock = true)
        {
            if (renderer == null)
                return;
            Material material = renderer.sharedMaterial;
            if (properties == null)
                properties = new MaterialPropertyBlock();
            if (profile != null)
            {
                var tile = new Vector2(1f / 3f, 1f / 3f);
                string error;
                bool applied = RoadSurfaceHdrpAdapter.Supports(material)
                    ? RoadSurfaceHdrpAdapter.TryApply(profile, renderer, state, tile, properties,
                        RoadSurfacePropertyBlockMode.ReplaceExisting, out error)
                    : profile.TryApply(renderer, state, tile, properties,
                        RoadSurfacePropertyBlockMode.ReplaceExisting, out error);
                if (applied)
                {
                    profileApplied = true;
                    return;
                }
                Debug.LogWarning("Trama Roads surface profile could not be applied; using the material-based surface preview. " + error, context);
            }

            if (profileApplied)
            {
                renderer.SetPropertyBlock(null);
                profileApplied = false;
            }
            ApplyMaterialPreview(renderer, material, state, properties, preserveExistingBlock);
        }

        private static void ApplyMaterialPreview(Renderer renderer, Material material, RoadSurfaceState state,
            MaterialPropertyBlock properties, bool preserveExistingBlock)
        {
            float wet = state.Wetness, dirt = state.DirtAmount;
            if (preserveExistingBlock) renderer.GetPropertyBlock(properties);
            else properties.Clear();

            // Custom shaders with their own _Wetness response darken themselves; only feed them values.
            bool shaderHandlesWetness = material != null && material.HasProperty("_Wetness") &&
                                        !material.HasProperty("_TramaPuddleCoverage");
            if (material != null)
            {
                if (material.HasProperty("_Wetness")) properties.SetFloat("_Wetness", wet);
                if (material.HasProperty("_PuddleCoverage")) properties.SetFloat("_PuddleCoverage", state.PuddleCoverage);
                if (material.HasProperty("_TramaPuddleCoverage")) properties.SetFloat("_TramaPuddleCoverage", state.PuddleCoverage);
            }
            if (!shaderHandlesWetness)
            {
                Color dryColor = Color.white;
                float drySmoothness = 0.18f;
                if (material != null)
                {
                    if (material.HasProperty("_BaseColor")) dryColor = material.GetColor("_BaseColor");
                    else if (material.HasProperty("_Color")) dryColor = material.GetColor("_Color");
                    if (material.HasProperty("_Smoothness")) drySmoothness = material.GetFloat("_Smoothness");
                    else if (material.HasProperty("_Glossiness")) drySmoothness = material.GetFloat("_Glossiness");
                }
                var wetColor = new Color(dryColor.r * 0.42f, dryColor.g * 0.45f, dryColor.b * 0.50f, dryColor.a);
                var dirtColor = new Color(0.40f, 0.30f, 0.19f, dryColor.a);
                Color color = Color.Lerp(Color.Lerp(dryColor, wetColor, wet), dirtColor, dirt * 0.7f);
                float smoothness = Mathf.Lerp(Mathf.Lerp(drySmoothness, 0.82f, wet), 0.08f, dirt);
                if (material == null || material.HasProperty("_BaseColor")) properties.SetColor("_BaseColor", color);
                if (material == null || material.HasProperty("_Color")) properties.SetColor("_Color", color);
                if (material == null || material.HasProperty("_Smoothness")) properties.SetFloat("_Smoothness", smoothness);
                if (material == null || material.HasProperty("_Glossiness")) properties.SetFloat("_Glossiness", smoothness);
                if (material != null)
                    foreach (string property in SmoothnessRemap)
                        if (material.HasProperty(property))
                            properties.SetFloat(property, Mathf.Lerp(Mathf.Lerp(material.GetFloat(property), 0.82f, wet), 0.08f, dirt));
            }
            renderer.SetPropertyBlock(properties);
        }
    }

    /// <summary>Area-weighted random points on generated asphalt meshes, for pieces without a station frame.</summary>
    internal sealed class RoadSurfaceMeshSampler
    {
        private readonly List<MeshFilter> filters = new List<MeshFilter>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly List<float> cumulative = new List<float>();
        private readonly List<int> owner = new List<int>();
        private readonly List<int> firstIndex = new List<int>();
        private readonly List<Vector3[]> vertices = new List<Vector3[]>();
        private readonly List<int[]> triangles = new List<int[]>();
        private float total;

        /// <summary>Rebuilds the cached triangle table when the asphalt meshes changed.</summary>
        public void Bind(IList<MeshFilter> sources)
        {
            bool same = sources.Count == filters.Count;
            for (int i = 0; same && i < sources.Count; i++)
                same = sources[i] == filters[i] && sources[i] != null && sources[i].sharedMesh == meshes[i];
            if (same) return;
            filters.Clear(); meshes.Clear(); cumulative.Clear(); owner.Clear(); firstIndex.Clear();
            vertices.Clear(); triangles.Clear(); total = 0f;
            foreach (MeshFilter filter in sources)
            {
                if (filter == null || filter.sharedMesh == null) continue;
                Mesh mesh = filter.sharedMesh;
                int slot = filters.Count;
                filters.Add(filter); meshes.Add(mesh);
                Vector3[] points = mesh.vertices; int[] indices = mesh.triangles;
                vertices.Add(points); triangles.Add(indices);
                for (int t = 0; t + 2 < indices.Length; t += 3)
                {
                    float area = Vector3.Cross(points[indices[t + 1]] - points[indices[t]],
                        points[indices[t + 2]] - points[indices[t]]).magnitude * 0.5f;
                    if (area <= 0.000001f) continue;
                    total += area;
                    cumulative.Add(total); owner.Add(slot); firstIndex.Add(t);
                }
            }
        }

        public bool IsEmpty => cumulative.Count == 0;

        public bool TrySample(float u, float v, out RoadSurfaceSample sample)
        {
            sample = default;
            if (cumulative.Count == 0) return false;
            float target = Mathf.Clamp01(u) * total;
            int low = 0, high = cumulative.Count - 1;
            while (low < high) { int mid = (low + high) / 2; if (cumulative[mid] < target) low = mid + 1; else high = mid; }
            float start = low == 0 ? 0f : cumulative[low - 1];
            // Reuse the position inside the chosen triangle's bucket as a second uniform number.
            float w = Mathf.Clamp01((target - start) / Mathf.Max(0.000001f, cumulative[low] - start));
            float a = Mathf.Clamp01(v), b = w;
            if (a + b > 1f) { a = 1f - a; b = 1f - b; }
            Transform frame = filters[owner[low]].transform;
            Vector3[] points = vertices[owner[low]]; int[] indices = triangles[owner[low]]; int t = firstIndex[low];
            Vector3 p0 = frame.TransformPoint(points[indices[t]]);
            Vector3 p1 = frame.TransformPoint(points[indices[t + 1]]);
            Vector3 p2 = frame.TransformPoint(points[indices[t + 2]]);
            Vector3 position = p0 + (p1 - p0) * a + (p2 - p0) * b;
            Vector3 normal = Vector3.Cross(p1 - p0, p2 - p0).normalized;
            if (normal.y < 0f) normal = -normal;
            Vector3 tangent = Vector3.ProjectOnPlane(Vector3.forward, normal).normalized;
            if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.ProjectOnPlane(Vector3.right, normal).normalized;
            sample = new RoadSurfaceSample
            {
                Position = position, Normal = normal, Tangent = tangent,
                Lateral = Vector3.Cross(normal, tangent).normalized,
                SurfaceMeters = new Vector2(position.x, position.z)
            };
            return true;
        }

        public void GetProbePoints(List<Vector3> points)
        {
            foreach (MeshFilter filter in filters)
            {
                if (filter == null) continue;
                Renderer renderer = filter.GetComponent<Renderer>();
                if (renderer == null) continue;
                Bounds bounds = renderer.bounds;
                points.Add(bounds.center);
                points.Add(bounds.min); points.Add(bounds.max);
                points.Add(new Vector3(bounds.min.x, bounds.center.y, bounds.max.z));
                points.Add(new Vector3(bounds.max.x, bounds.center.y, bounds.min.z));
            }
        }
    }
}
