using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TramaRoads
{
    /// <summary>
    /// Creates path-based meshes without touching a scene hierarchy, materials or terrain.
    /// The caller owns the returned mesh and commits it only after all generation succeeds.
    /// Samples and offsets must use the same coordinate space; stations and UVs are in metres.
    /// </summary>
    public static class RoadSectionMeshBuilder
    {
        private const int DrivewayAcrossSegments = 8;
        private const float MinimumDrivewayTransitionLength = 0.1f;

        public static Mesh BuildVariableSurface(string name, float[] stations,
            Func<float, RoadPathSample> evaluateLocal, Func<float, float> left, Func<float, float> right, float offsetY)
        {
            ValidateStations(stations, evaluateLocal);
            var vertices = new Vector3[stations.Length * 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(stations.Length - 1) * 6];
            for (int i = 0; i < stations.Length; i++)
            {
                float a = left(stations[i]), b = right(stations[i]);
                if (!Finite(a) || !Finite(b) || b - a <= 0.0001f) throw new ArgumentException("Variable surface has invalid width.");
                var p = evaluateLocal(stations[i]); ValidateSample(p);
                vertices[i * 2] = p.Position + p.Lateral * a + p.Normal * offsetY;
                vertices[i * 2 + 1] = p.Position + p.Lateral * b + p.Normal * offsetY;
                uv[i * 2] = new Vector2(a / 3f, stations[i] / 3f);
                uv[i * 2 + 1] = new Vector2(b / 3f, stations[i] / 3f);
                if (i + 1 < stations.Length)
                { int t = i * 6, v = i * 2; triangles[t] = v; triangles[t+1] = v+2; triangles[t+2] = v+1;
                  triangles[t+3] = v+1; triangles[t+4] = v+2; triangles[t+5] = v+3; }
            }
            return CreateMesh(name, vertices, uv, triangles);
        }

        public static Mesh BuildSurface(string name, float[] stations,
            Func<float, RoadPathSample> evaluateLocal, float x0, float x1, float offsetY)
        {
            ValidateStations(stations, evaluateLocal);
            if (!Finite(x0) || !Finite(x1) || !Finite(offsetY) || x1 - x0 <= 0.001f)
                throw new ArgumentException("Surface offsets must be finite with positive width.");
            var vertices = new Vector3[stations.Length * 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(stations.Length - 1) * 6];
            for (int i = 0; i < stations.Length; i++)
            {
                RoadPathSample sample = evaluateLocal(stations[i]);
                ValidateSample(sample);
                int vertex = i * 2;
                vertices[vertex] = sample.Position + sample.Lateral * x0 + sample.Normal * offsetY;
                vertices[vertex + 1] = sample.Position + sample.Lateral * x1 + sample.Normal * offsetY;
                uv[vertex] = new Vector2(x0 / 3f, stations[i] / 3f);
                uv[vertex + 1] = new Vector2(x1 / 3f, stations[i] / 3f);
                if (i + 1 == stations.Length) continue;
                int triangle = i * 6;
                triangles[triangle] = vertex;
                triangles[triangle + 1] = vertex + 2;
                triangles[triangle + 2] = vertex + 1;
                triangles[triangle + 3] = vertex + 1;
                triangles[triangle + 4] = vertex + 2;
                triangles[triangle + 5] = vertex + 3;
            }
            return CreateMesh(name, vertices, uv, triangles);
        }

        /// <summary>
        /// Builds a sidewalk apron that descends from the ordinary sidewalk height to the road
        /// at the inner edge, then rises to drivewayHeight at the outer edge. Transition rows
        /// return continuously to sidewalkHeight at rampStart and rampEnd.
        /// </summary>
        public static Mesh BuildDrivewayRamp(string name, float[] stations,
            Func<float, RoadPathSample> evaluateLocal, float roadEdgeX, float sidewalkWidth,
            float outwardSign, float rampStart, float openingStart, float openingEnd, float rampEnd,
            float sidewalkHeight, float drivewayHeight)
        {
            ValidateStations(stations, evaluateLocal);
            if (!Finite(roadEdgeX) || !Finite(sidewalkWidth) || sidewalkWidth <= 0f ||
                !Finite(outwardSign) || Mathf.Abs(Mathf.Abs(outwardSign) - 1f) > 0.0001f ||
                !Finite(rampStart) || !Finite(openingStart) || !Finite(openingEnd) || !Finite(rampEnd) ||
                !Finite(sidewalkHeight) || !Finite(drivewayHeight) ||
                sidewalkHeight < 0f || drivewayHeight < 0f || drivewayHeight > sidewalkHeight ||
                rampStart > openingStart || openingStart > openingEnd || openingEnd > rampEnd ||
                openingStart - rampStart < MinimumDrivewayTransitionLength ||
                rampEnd - openingEnd < MinimumDrivewayTransitionLength || rampStart >= rampEnd ||
                Mathf.Abs(stations[0] - rampStart) > 0.0001f ||
                Mathf.Abs(stations[stations.Length - 1] - rampEnd) > 0.0001f)
            {
                throw new ArgumentException("Driveway ramp dimensions and stations must be finite and compatible.");
            }

            int rowWidth = DrivewayAcrossSegments + 1;
            var vertices = new Vector3[stations.Length * rowWidth];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(stations.Length - 1) * DrivewayAcrossSegments * 6];
            for (int row = 0; row < stations.Length; row++)
            {
                float station = stations[row];
                RoadPathSample sample = evaluateLocal(station);
                ValidateSample(sample);
                float transitionWeight = GetDrivewayTransitionWeight(station,
                    rampStart, openingStart, openingEnd, rampEnd);
                for (int column = 0; column < rowWidth; column++)
                {
                    float across = column / (float)DrivewayAcrossSegments;
                    float x = outwardSign < 0f
                        ? roadEdgeX - sidewalkWidth + sidewalkWidth * across
                        : roadEdgeX + sidewalkWidth * across;
                    float fromRoadEdge = Mathf.Clamp01((x - roadEdgeX) * outwardSign / sidewalkWidth);
                    float apronHeight = drivewayHeight * fromRoadEdge;
                    float height = Mathf.Lerp(sidewalkHeight, apronHeight, transitionWeight);
                    int vertex = row * rowWidth + column;
                    vertices[vertex] = sample.Position + sample.Lateral * x + sample.Normal * height;
                    uv[vertex] = new Vector2(x / 3f, station / 3f);
                }
            }

            int triangleIndex = 0;
            for (int row = 0; row + 1 < stations.Length; row++)
            {
                for (int column = 0; column < DrivewayAcrossSegments; column++)
                {
                    int a = row * rowWidth + column;
                    int b = a + 1;
                    int c = (row + 1) * rowWidth + column;
                    int d = c + 1;
                    triangles[triangleIndex++] = a;
                    triangles[triangleIndex++] = c;
                    triangles[triangleIndex++] = b;
                    triangles[triangleIndex++] = b;
                    triangles[triangleIndex++] = c;
                    triangles[triangleIndex++] = d;
                }
            }
            return CreateMesh(name, vertices, uv, triangles);
        }

        public static Mesh BuildBox(string name, float[] stations,
            Func<float, RoadPathSample> evaluateLocal, float centerX, float width, float height)
        {
            ValidateStations(stations, evaluateLocal);
            if (!Finite(centerX) || !Finite(width) || !Finite(height) || width <= 0 || height <= 0)
                throw new ArgumentException("Box offsets must be finite with positive width and height.");
            // Keep the four longitudinal faces separate so RecalculateNormals can smooth
            // along the path while retaining hard edges between the top and side faces.
            int faceVertexCount = stations.Length * 2;
            int capVertexStart = faceVertexCount * 4;
            var vertices = new Vector3[capVertexStart + 8];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(stations.Length - 1) * 24 + 12];
            float[] cornerX = { centerX - width * 0.5f, centerX + width * 0.5f,
                centerX + width * 0.5f, centerX - width * 0.5f };
            float[] cornerY = { 0, 0, height, height };
            for (int face = 0; face < 4; face++)
            {
                int nextCorner = (face + 1) % 4;
                int faceStart = face * faceVertexCount;
                for (int stationIndex = 0; stationIndex < stations.Length; stationIndex++)
                {
                    RoadPathSample sample = evaluateLocal(stations[stationIndex]);
                    ValidateSample(sample);
                    int vertex = faceStart + stationIndex * 2;
                    vertices[vertex] = sample.Position + sample.Lateral * cornerX[face] +
                        sample.Normal * cornerY[face];
                    vertices[vertex + 1] = sample.Position + sample.Lateral * cornerX[nextCorner] +
                        sample.Normal * cornerY[nextCorner];
                    uv[vertex] = new Vector2(cornerX[face] / 3f, stations[stationIndex] / 3f);
                    uv[vertex + 1] = new Vector2(cornerX[nextCorner] / 3f, stations[stationIndex] / 3f);
                }
            }

            int triangleIndex = 0;
            for (int face = 0; face < 4; face++)
            {
                int faceStart = face * faceVertexCount;
                for (int stationIndex = 0; stationIndex + 1 < stations.Length; stationIndex++)
                {
                    int a = faceStart + stationIndex * 2;
                    int b = a + 1;
                    int c = faceStart + (stationIndex + 1) * 2;
                    int d = c + 1;
                    triangles[triangleIndex++] = a;
                    triangles[triangleIndex++] = b;
                    triangles[triangleIndex++] = c;
                    triangles[triangleIndex++] = b;
                    triangles[triangleIndex++] = d;
                    triangles[triangleIndex++] = c;
                }
            }

            RoadPathSample firstSample = evaluateLocal(stations[0]);
            RoadPathSample lastSample = evaluateLocal(stations[stations.Length - 1]);
            ValidateSample(firstSample);
            ValidateSample(lastSample);
            int lastCapStart = capVertexStart + 4;
            for (int corner = 0; corner < 4; corner++)
            {
                vertices[capVertexStart + corner] = firstSample.Position +
                    firstSample.Lateral * cornerX[corner] + firstSample.Normal * cornerY[corner];
                vertices[lastCapStart + corner] = lastSample.Position +
                    lastSample.Lateral * cornerX[corner] + lastSample.Normal * cornerY[corner];
                uv[capVertexStart + corner] = new Vector2(cornerX[corner] / 3f, stations[0] / 3f);
                uv[lastCapStart + corner] = new Vector2(cornerX[corner] / 3f,
                    stations[stations.Length - 1] / 3f);
            }

            int[] caps =
            {
                capVertexStart, capVertexStart + 2, capVertexStart + 1,
                capVertexStart, capVertexStart + 3, capVertexStart + 2,
                lastCapStart, lastCapStart + 1, lastCapStart + 2,
                lastCapStart, lastCapStart + 2, lastCapStart + 3
            };
            Array.Copy(caps, 0, triangles, triangleIndex, caps.Length);
            return CreateMesh(name, vertices, uv, triangles);
        }

        private static Mesh CreateMesh(string name, Vector3[] vertices, Vector2[] uv, int[] triangles)
        {
            var mesh = new Mesh { name = name };
            try
            {
                if (vertices.Length > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
                mesh.vertices = vertices;
                mesh.uv = uv;
                mesh.triangles = triangles;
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

        private static void ValidateStations(float[] stations, Func<float, RoadPathSample> evaluate)
        {
            if (evaluate == null) throw new ArgumentNullException(nameof(evaluate));
            if (stations == null || stations.Length < 2)
                throw new ArgumentException("At least two sample stations are required.", nameof(stations));
            for (int i = 0; i < stations.Length; i++)
                if (!Finite(stations[i]) || (i > 0 && stations[i] <= stations[i - 1]))
                    throw new ArgumentException("Sample stations must be finite and strictly increasing.", nameof(stations));
        }

        private static void ValidateSample(RoadPathSample sample)
        {
            if (!Finite(sample.Position) || !Finite(sample.Lateral) || !Finite(sample.Normal) ||
                sample.Lateral.sqrMagnitude < 0.99f || sample.Normal.sqrMagnitude < 0.99f)
                throw new ArgumentException("The sampler returned an invalid road frame.");
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);

        private static float GetDrivewayTransitionWeight(float station, float rampStart,
            float openingStart, float openingEnd, float rampEnd)
        {
            if (station < openingStart)
            {
                float span = openingStart - rampStart;
                if (span <= 0.0001f)
                    return 1f;
                float t = Mathf.Clamp01((station - rampStart) / span);
                return t * t * (3f - 2f * t);
            }
            if (station > openingEnd)
            {
                float span = rampEnd - openingEnd;
                if (span <= 0.0001f)
                    return 1f;
                float t = Mathf.Clamp01((rampEnd - station) / span);
                return t * t * (3f - 2f * t);
            }
            return 1f;
        }
    }
}
