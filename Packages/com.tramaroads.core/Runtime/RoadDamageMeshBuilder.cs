using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;

namespace TramaRoads
{
    /// <summary>
    /// Pure deterministic mesh generation in a road sampler's local frame. The caller owns
    /// returned meshes. No scene objects, materials, terrain or global random state are touched.
    /// </summary>
    public static class RoadDamageMeshBuilder
    {
        private const int AlongSegments = 12;
        private const int AcrossSegments = 8;

        public static uint GetSeed(string stableId, int index)
        {
            uint hash = 2166136261u;
            string text = (stableId ?? string.Empty) + "|damage|" + index.ToString(CultureInfo.InvariantCulture);
            foreach (char value in text) hash = unchecked((hash ^ value) * 16777619u);
            return hash;
        }

        public static int GetCrackCount(uint seed) => 2 + (int)(seed % 3u);
        public static int GetRubbleCount(RoadDamagePatchFeature patch)
            => Mathf.RoundToInt(patch.rubbleAmount * 12f);

        public static bool TryValidate(RoadDamagePatchFeature patch, float pathLength,
            float roadWidth, out string error)
        {
            error = null;
            if (patch == null || !Finite(pathLength) || !Finite(roadWidth) ||
                !Finite(patch.station) || !Finite(patch.length) || !Finite(patch.lateralOffset) ||
                !Finite(patch.width) || !Finite(patch.depth) || !Finite(patch.rubbleAmount))
                error = "Damage dimensions and stations must be finite.";
            else if (patch.length < 0.3f || patch.width < 0.3f ||
                     patch.depth < 0.02f || patch.depth > 0.35f ||
                     patch.rubbleAmount < 0f || patch.rubbleAmount > 1f)
                error = "Damage needs length/width >= 0.3 m, depth 0.02..0.35 m and rubble amount 0..1.";
            else if (patch.station - patch.length * 0.5f < 0f ||
                     patch.station + patch.length * 0.5f > pathLength)
                error = "Damage must fit inside the section station range.";
            else if (Mathf.Abs(patch.lateralOffset) + patch.width * 0.5f > roadWidth * 0.5f)
                error = "Damage width and lateral offset must fit inside the carriageway.";
            return error == null;
        }

        public static Mesh BuildPatch(string name, RoadDamagePatchFeature patch, uint seed,
            Func<float, RoadPathSample> evaluateLocal)
        {
            Validate(patch, evaluateLocal);
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int row = 0; row <= AlongSegments; row++)
            {
                float v = row / (float)AlongSegments;
                for (int col = 0; col <= AcrossSegments; col++)
                {
                    float u = col / (float)AcrossSegments;
                    vertices.Add(Point(patch, u, v, Height(patch, seed, u, v), evaluateLocal));
                    uv.Add(new Vector2(u * patch.width, v * patch.length));
                    if (row == AlongSegments || col == AcrossSegments) continue;
                    int a = row * (AcrossSegments + 1) + col;
                    Quad(triangles, a, a + 1, a + AcrossSegments + 1, a + AcrossSegments + 2);
                }
            }
            return CreateMesh(name, vertices, uv, triangles);
        }

        public static Mesh BuildCrack(string name, RoadDamagePatchFeature patch, uint seed,
            int index, Func<float, RoadPathSample> evaluateLocal)
        {
            Validate(patch, evaluateLocal);
            if (index < 0 || index >= GetCrackCount(seed))
                throw new ArgumentException("Damage crack index is out of range.");
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            float angle = CrackAngle(seed, index);
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 across = new Vector2(direction.y, -direction.x) * 0.007f;
            for (int row = 0; row <= 8; row++)
            {
                Vector2 centre = Vector2.one * 0.5f + direction * (0.03f + row / 8f * 0.34f);
                for (int col = 0; col < 2; col++)
                {
                    Vector2 p = centre + across * (col == 0 ? -1f : 1f);
                    // Follow the actual triangulated depression, rather than disappearing below it.
                    float height = MeshHeight(patch, seed, p.x, p.y) + 0.001f;
                    vertices.Add(Point(patch, p.x, p.y, height, evaluateLocal));
                    uv.Add(new Vector2(col * patch.width * 0.014f, row / 8f * patch.length * 0.34f));
                }
                if (row < 8) Quad(triangles, row * 2, row * 2 + 1, row * 2 + 2, row * 2 + 3);
            }
            return CreateMesh(name, vertices, uv, triangles);
        }

        public static Mesh BuildRubble(string name, RoadDamagePatchFeature patch, uint seed,
            int index, Func<float, RoadPathSample> evaluateLocal)
        {
            Validate(patch, evaluateLocal);
            if (index < 0 || index >= GetRubbleCount(patch))
                throw new ArgumentException("Damage rubble index is out of range.");
            uint blockSeed = unchecked(seed + (uint)index * 37397u);
            float sizeX = Mathf.Min(patch.width * 0.3f, Mathf.Lerp(0.18f, 0.48f, Unit(blockSeed, 1)));
            float sizeZ = Mathf.Min(patch.length * 0.3f, Mathf.Lerp(0.18f, 0.48f, Unit(blockSeed, 2)));
            float height = Mathf.Lerp(0.08f, patch.severe ? 0.55f : 0.22f, Unit(blockSeed, 3));
            float u = Mathf.Lerp(sizeX / patch.width, 1f - sizeX / patch.width, Unit(blockSeed, 4));
            float v = Mathf.Lerp(sizeZ / patch.length, 1f - sizeZ / patch.length, Unit(blockSeed, 5));
            float station = patch.station + (v - 0.5f) * patch.length;
            RoadPathSample sample = Sample(evaluateLocal, station);
            Vector3 centre = Point(patch, u, v, 0.02f + height * 0.5f, evaluateLocal);
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            var corners = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                bool top = (i & 4) != 0;
                float inset = top ? Mathf.Lerp(0.55f, 0.85f, Unit(blockSeed, 6)) : 1f;
                corners[i] = centre + sample.Lateral * (((i & 1) == 0 ? -1f : 1f) * sizeX * 0.5f * inset) +
                             sample.Tangent * (((i & 2) == 0 ? -1f : 1f) * sizeZ * 0.5f * inset) +
                             sample.Normal * ((top ? 1f : -1f) * height * 0.5f);
            }
            int[] faces = { 0, 2, 1, 3, 4, 5, 6, 7, 0, 1, 4, 5,
                2, 6, 3, 7, 0, 4, 2, 6, 1, 3, 5, 7 };
            for (int face = 0; face < 6; face++)
            {
                int start = vertices.Count;
                for (int corner = 0; corner < 4; corner++)
                {
                    vertices.Add(corners[faces[face * 4 + corner]]);
                    uv.Add(new Vector2((corner & 1) * sizeX, (corner / 2) * sizeZ));
                }
                Quad(triangles, start, start + 1, start + 2, start + 3);
            }
            return CreateMesh(name, vertices, uv, triangles);
        }

        /// <summary>Visible asphalt excluding active damage rectangles. Collision can retain the original surface.</summary>
        public static Mesh BuildSurfaceWithCutouts(string name, float[] stations,
            Func<float, RoadPathSample> evaluateLocal, float halfRoad,
            IList<RoadDamagePatchFeature> patches, Func<float,Vector2> surfaceBounds = null)
        {
            if (stations == null || stations.Length < 2 || evaluateLocal == null ||
                !Finite(halfRoad) || halfRoad <= 0f || patches == null)
                throw new ArgumentException("Damage asphalt needs finite stations, a sampler and a positive road width.");
            var rows = new List<float>(stations);
            for (int i = 0; i < stations.Length; i++)
                if (!Finite(stations[i]) || (i > 0 && stations[i] <= stations[i - 1]))
                    throw new ArgumentException("Damage asphalt stations must be finite and increasing.");
            foreach (RoadDamagePatchFeature patch in patches)
            {
                if (patch == null || !patch.enabled) continue;
                if (!TryValidate(patch, stations[stations.Length - 1], halfRoad * 2f, out string error))
                    throw new ArgumentException(error);
                rows.Add(patch.station - patch.length * 0.5f);
                rows.Add(patch.station + patch.length * 0.5f);
            }
            rows.Sort();
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int row = 0; row + 1 < rows.Count; row++)
            {
                float start = rows[row];
                float end = rows[row + 1];
                if (end - start < 0.00001f) continue;
                float midpoint = (start + end) * 0.5f;
                var excluded = new List<Vector2>();
                foreach (RoadDamagePatchFeature patch in patches)
                    if (patch != null && patch.enabled && Mathf.Abs(midpoint - patch.station) < patch.length * 0.5f)
                        excluded.Add(new Vector2(patch.lateralOffset - patch.width * 0.5f,
                            patch.lateralOffset + patch.width * 0.5f));
                excluded.Sort((a, b) => a.x.CompareTo(b.x));
                Vector2 startBounds=surfaceBounds!=null?surfaceBounds(start):new Vector2(-halfRoad,halfRoad);
                Vector2 endBounds=surfaceBounds!=null?surfaceBounds(end):new Vector2(-halfRoad,halfRoad);
                float cursor = startBounds.x, endCursor=endBounds.x;
                foreach (Vector2 gap in excluded)
                {
                    if (gap.x > cursor && gap.x>endCursor) AddVariableSurfaceQuad(vertices, uv, triangles, cursor, gap.x, endCursor,gap.x,start, end, evaluateLocal);
                    cursor = Mathf.Max(cursor, gap.y);
                    endCursor=Mathf.Max(endCursor,gap.y);
                }
                if (cursor < startBounds.y && endCursor<endBounds.y) AddVariableSurfaceQuad(vertices, uv, triangles, cursor,startBounds.y,endCursor,endBounds.y,start, end,evaluateLocal);
            }
            return CreateMesh(name, vertices, uv, triangles);
        }

        private static void AddSurfaceQuad(List<Vector3> vertices, List<Vector2> uv, List<int> triangles,
            float x0, float x1, float start, float end, Func<float, RoadPathSample> evaluate)
        { AddVariableSurfaceQuad(vertices,uv,triangles,x0,x1,x0,x1,start,end,evaluate); }

        private static void AddVariableSurfaceQuad(List<Vector3> vertices,List<Vector2> uv,List<int> triangles,
            float x0,float x1,float endX0,float endX1,float start,float end,Func<float,RoadPathSample> evaluate)
        {
            int first = vertices.Count;
            RoadPathSample a = Sample(evaluate, start);
            RoadPathSample b = Sample(evaluate, end);
            vertices.Add(a.Position + a.Lateral * x0);
            vertices.Add(a.Position + a.Lateral * x1);
            vertices.Add(b.Position + b.Lateral * endX0);
            vertices.Add(b.Position + b.Lateral * endX1);
            uv.Add(new Vector2(x0 / 3f, start / 3f));
            uv.Add(new Vector2(x1 / 3f, start / 3f));
            uv.Add(new Vector2(endX0 / 3f, end / 3f));
            uv.Add(new Vector2(endX1 / 3f, end / 3f));
            Quad(triangles, first, first + 1, first + 2, first + 3);
        }

        private static Vector3 Point(RoadDamagePatchFeature patch, float u, float v, float height,
            Func<float, RoadPathSample> evaluate)
        {
            RoadPathSample sample = Sample(evaluate, patch.station + (v - 0.5f) * patch.length);
            return sample.Position + sample.Lateral * (patch.lateralOffset + (u - 0.5f) * patch.width) +
                   sample.Normal * height;
        }

        private static float Height(RoadDamagePatchFeature patch, uint seed, float u, float v)
        {
            float radius = Mathf.Max(Mathf.Abs(u * 2f - 1f), Mathf.Abs(v * 2f - 1f));
            // End the depression before the outer lip, so severe depth does not swallow its raised rim.
            float basin = Mathf.Pow(Mathf.Clamp01(1f - radius / 0.8f), patch.severe ? 0.55f : 1.25f);
            float irregularity = Mathf.Lerp(0.78f, 1f, Unit(seed, (int)(u * AcrossSegments) + (int)(v * AlongSegments) * 31));
            float depth = patch.severe ? Mathf.Min(0.35f, Mathf.Max(0.18f, patch.depth * 2.5f)) : patch.depth;
            float rim = Mathf.Sin(Mathf.Clamp01((radius - 0.65f) / 0.35f) * Mathf.PI) *
                        (patch.severe ? 0.09f : 0.03f) * irregularity;
            float crease = 0f;
            Vector2 delta = new Vector2(u - 0.5f, v - 0.5f);
            for (int crack = 0; crack < GetCrackCount(seed); crack++)
            {
                float angle = CrackAngle(seed, crack);
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                if (Vector2.Dot(delta, direction) <= 0f) continue;
                float distance = Mathf.Abs(delta.x * direction.y - delta.y * direction.x);
                crease = Mathf.Max(crease, Mathf.Clamp01(1f - distance / 0.075f) * basin * depth * 0.12f);
            }
            return 0.02f + rim - Mathf.Min(depth, depth * basin * irregularity + crease);
        }

        // Height on the same two triangles used by BuildPatch, for an overlay inside the grooves.
        private static float MeshHeight(RoadDamagePatchFeature patch, uint seed, float u, float v)
        {
            float x = u * AcrossSegments;
            float y = v * AlongSegments;
            int col = Mathf.Min(AcrossSegments - 1, Mathf.FloorToInt(x));
            int row = Mathf.Min(AlongSegments - 1, Mathf.FloorToInt(y));
            float fx = x - col;
            float fy = y - row;
            float a = Height(patch, seed, col / (float)AcrossSegments, row / (float)AlongSegments);
            float b = Height(patch, seed, (col + 1f) / AcrossSegments, row / (float)AlongSegments);
            float c = Height(patch, seed, col / (float)AcrossSegments, (row + 1f) / AlongSegments);
            float d = Height(patch, seed, (col + 1f) / AcrossSegments, (row + 1f) / AlongSegments);
            return fx + fy <= 1f ? a + fx * (b - a) + fy * (c - a)
                : d + (1f - fy) * (b - d) + (1f - fx) * (c - d);
        }

        private static float CrackAngle(uint seed, int index)
            => Unit(seed, 900) * Mathf.PI * 2f + index * Mathf.PI * 2f / GetCrackCount(seed);

        private static float Unit(uint seed, int index)
        {
            uint hash = unchecked(seed ^ ((uint)index + 1u) * 2246822519u);
            hash ^= hash >> 16;
            hash = unchecked(hash * 3266489917u);
            hash ^= hash >> 15;
            return (hash & 0x00ffffffu) / 16777215f;
        }

        private static void Quad(List<int> triangles, int a, int b, int c, int d)
        {
            triangles.Add(a); triangles.Add(c); triangles.Add(b);
            triangles.Add(b); triangles.Add(c); triangles.Add(d);
        }

        private static Mesh CreateMesh(string name, List<Vector3> vertices, List<Vector2> uv, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            try
            {
                if (vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
            catch
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
                else UnityEngine.Object.DestroyImmediate(mesh);
                throw;
            }
        }

        private static void Validate(RoadDamagePatchFeature patch, Func<float, RoadPathSample> evaluate)
        {
            if (evaluate == null) throw new ArgumentException("Damage needs a local road sampler.");
            if (!TryValidate(patch, float.MaxValue, float.MaxValue, out string error))
                throw new ArgumentException(error);
        }

        private static RoadPathSample Sample(Func<float, RoadPathSample> evaluate, float station)
        {
            RoadPathSample sample = evaluate(station);
            if (!Finite(sample.Position.x) || !Finite(sample.Position.y) || !Finite(sample.Position.z) ||
                !Finite(sample.Normal.x) || !Finite(sample.Normal.y) || !Finite(sample.Normal.z) ||
                !Finite(sample.Lateral.x) || !Finite(sample.Lateral.y) || !Finite(sample.Lateral.z) ||
                !Finite(sample.Tangent.x) || !Finite(sample.Tangent.y) || !Finite(sample.Tangent.z) ||
                sample.Normal.sqrMagnitude < 0.9f || sample.Lateral.sqrMagnitude < 0.9f ||
                sample.Tangent.sqrMagnitude < 0.9f)
                throw new ArgumentException("Damage sampler returned an invalid road frame.");
            return sample;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
