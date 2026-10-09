using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TramaRoads
{
    /// <summary>
    /// Builds pipeline-independent geometric speed-limit signs and pavement markings.
    /// All returned meshes are owned by the caller.
    /// </summary>
    internal static class RoadSpeedLimitMeshBuilder
    {
        private const int CircleSegments = 48;
        private const int GlyphCurveSamples = 8;
        private const int GlyphEllipseSegments = 32;
        private const float GlyphStrokeHeightRatio = 0.22f;
        private const float GlyphMiterLimit = 2.5f;

        private sealed class StrokePath
        {
            public readonly List<Vector2> Points;
            public readonly bool Closed;

            public StrokePath(List<Vector2> points, bool closed)
            {
                Points = points;
                Closed = closed;
            }
        }

        public static Mesh BuildSignPlate(string name, float diameter, float centerHeight)
        {
            float radius = diameter * 0.5f;
            float halfDepth = diameter * 0.045f;
            var vertices = new Vector3[CircleSegments * 2 + 2];
            var triangles = new int[CircleSegments * 12];
            vertices[0] = new Vector3(0f, centerHeight, -halfDepth);
            vertices[1] = new Vector3(0f, centerHeight, halfDepth);
            int frontStart = 2;
            int backStart = frontStart + CircleSegments;
            for (int i = 0; i < CircleSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / CircleSegments;
                float x = Mathf.Cos(angle) * radius;
                float y = centerHeight + Mathf.Sin(angle) * radius;
                vertices[frontStart + i] = new Vector3(x, y, -halfDepth);
                vertices[backStart + i] = new Vector3(x, y, halfDepth);
            }

            int triangle = 0;
            for (int i = 0; i < CircleSegments; i++)
            {
                int next = (i + 1) % CircleSegments;
                int front = frontStart + i;
                int frontNext = frontStart + next;
                int back = backStart + i;
                int backNext = backStart + next;
                // The sign front faces local -Z; the back faces local +Z.
                triangles[triangle++] = 0;
                triangles[triangle++] = frontNext;
                triangles[triangle++] = front;
                triangles[triangle++] = 1;
                triangles[triangle++] = back;
                triangles[triangle++] = backNext;
                triangles[triangle++] = front;
                triangles[triangle++] = frontNext;
                triangles[triangle++] = back;
                triangles[triangle++] = frontNext;
                triangles[triangle++] = backNext;
                triangles[triangle++] = back;
            }
            return CreateMesh(name, vertices, triangles);
        }

        public static Mesh BuildSignFace(string name, float diameter, float centerHeight, float frontZ)
        {
            return BuildDisc(name, diameter * 0.5f, centerHeight, frontZ);
        }

        public static Mesh BuildSignDigit(string name, int digit, float centerX, float centerY,
            float frontZ, float width, float height)
        {
            var vertices = new List<Vector3>(28);
            var triangles = new List<int>(42);
            AddDigitStrokes(vertices, triangles, digit, width, height,
                (x, y) => new Vector3(centerX + x, centerY + y, frontZ));
            OrientGlyphFaces(vertices, triangles, Vector3.back);
            return CreateMesh(name, vertices.ToArray(), triangles.ToArray());
        }

        public static Mesh BuildRoadMarkingOutline(string name, float centerStation, float laneCenter,
            float radius, float thickness, float surfaceOffset, Func<float, RoadPathSample> evaluateLocal)
        {
            if (evaluateLocal == null)
                throw new ArgumentNullException(nameof(evaluateLocal));
            if (radius <= 0f || thickness <= 0f || thickness >= radius)
                throw new ArgumentException("Speed marking circle dimensions must be positive and compatible.");

            var vertices = new Vector3[CircleSegments * 2];
            var triangles = new int[CircleSegments * 6];
            float innerRadius = radius - thickness;
            for (int i = 0; i < CircleSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / CircleSegments;
                float across = Mathf.Sin(angle);
                float along = Mathf.Cos(angle);
                vertices[i * 2] = EvaluateRoadPoint(centerStation, laneCenter + across * radius,
                    along * radius, surfaceOffset, evaluateLocal);
                vertices[i * 2 + 1] = EvaluateRoadPoint(centerStation, laneCenter + across * innerRadius,
                    along * innerRadius, surfaceOffset, evaluateLocal);
            }

            int triangle = 0;
            for (int i = 0; i < CircleSegments; i++)
            {
                int next = (i + 1) % CircleSegments;
                int outer = i * 2;
                int inner = outer + 1;
                int nextOuter = next * 2;
                int nextInner = nextOuter + 1;
                triangles[triangle++] = outer;
                triangles[triangle++] = nextOuter;
                triangles[triangle++] = inner;
                triangles[triangle++] = nextOuter;
                triangles[triangle++] = nextInner;
                triangles[triangle++] = inner;
            }
            return CreateMesh(name, vertices, triangles);
        }

        public static Mesh BuildRoadMarkingDigit(string name, int digit, float centerStation,
            float laneCenter, int directionSign, float lateralOffset, float width, float height,
            float surfaceOffset, Func<float, RoadPathSample> evaluateLocal)
        {
            if (evaluateLocal == null)
                throw new ArgumentNullException(nameof(evaluateLocal));
            if (directionSign != -1 && directionSign != 1)
                throw new ArgumentOutOfRangeException(nameof(directionSign));
            var vertices = new List<Vector3>(28);
            var triangles = new List<int>(42);
            AddDigitStrokes(vertices, triangles, digit, width, height, (x, y) =>
            {
                float station = centerStation + directionSign * y;
                float across = laneCenter + directionSign * (lateralOffset + x);
                return EvaluateRoadPoint(centerStation, across, station - centerStation,
                    surfaceOffset, evaluateLocal);
            });
            OrientGlyphFaces(vertices, triangles, evaluateLocal(centerStation).Normal);
            return CreateMesh(name, vertices.ToArray(), triangles.ToArray());
        }

        private static void OrientGlyphFaces(List<Vector3> vertices, List<int> triangles, Vector3 front)
        {
            // Sharp sampled joins can change the signed area of a strip cell. Every glyph
            // face must keep the requested front, including caps and counter-clockwise loops.
            for (int i = 0; i < triangles.Count; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 b = vertices[triangles[i + 1]];
                Vector3 c = vertices[triangles[i + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), front) >= 0f) continue;
                int previous = triangles[i + 1];
                triangles[i + 1] = triangles[i + 2];
                triangles[i + 2] = previous;
            }
        }

        private static Mesh BuildDisc(string name, float radius, float centerHeight, float frontZ)
        {
            var vertices = new Vector3[CircleSegments + 1];
            var triangles = new int[CircleSegments * 3];
            vertices[0] = new Vector3(0f, centerHeight, frontZ);
            for (int i = 0; i < CircleSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / CircleSegments;
                vertices[i + 1] = new Vector3(Mathf.Cos(angle) * radius,
                    centerHeight + Mathf.Sin(angle) * radius, frontZ);
            }

            for (int i = 0; i < CircleSegments; i++)
            {
                int triangle = i * 3;
                int current = i + 1;
                int next = (i + 1) % CircleSegments + 1;
                triangles[triangle] = 0;
                triangles[triangle + 1] = next;
                triangles[triangle + 2] = current;
            }
            return CreateMesh(name, vertices, triangles);
        }

        private static void AddDigitStrokes(List<Vector3> vertices, List<int> triangles, int digit,
            float width, float height, Func<float, float, Vector3> map)
        {
            float strokeWidth = Mathf.Min(height * GlyphStrokeHeightRatio, width * 0.36f);
            foreach (StrokePath path in CreateDigitPaths(Mathf.Clamp(digit, 0, 9)))
            {
                var scaledPoints = new List<Vector2>(path.Points.Count);
                foreach (Vector2 point in path.Points)
                    scaledPoints.Add(new Vector2(point.x * width, point.y * height));
                AddStroke(vertices, triangles, scaledPoints, path.Closed, strokeWidth, map);
            }
        }

        private static List<StrokePath> CreateDigitPaths(int digit)
        {
            var paths = new List<StrokePath>(2);
            switch (digit)
            {
                case 0:
                    paths.Add(EllipsePath(Vector2.zero, 0.40f, 0.43f));
                    break;
                case 1:
                    paths.Add(LinePath(new Vector2(-0.12f, 0.30f), new Vector2(0f, 0.46f),
                        new Vector2(0f, -0.39f)));
                    paths.Add(LinePath(new Vector2(-0.27f, -0.43f), new Vector2(0.27f, -0.43f)));
                    break;
                case 2:
                    paths.Add(BezierPath(
                        new Vector2(-0.32f, 0.33f), new Vector2(-0.22f, 0.50f), new Vector2(0.12f, 0.52f), new Vector2(0.31f, 0.38f),
                        new Vector2(0.43f, 0.20f), new Vector2(0.28f, 0.04f), new Vector2(0.10f, -0.12f),
                        new Vector2(-0.04f, -0.26f), new Vector2(-0.22f, -0.34f), new Vector2(-0.34f, -0.42f),
                        new Vector2(-0.05f, -0.43f), new Vector2(0.17f, -0.43f), new Vector2(0.36f, -0.43f)));
                    break;
                case 3:
                    paths.Add(BezierPath(
                        new Vector2(-0.31f, 0.40f), new Vector2(-0.08f, 0.50f), new Vector2(0.30f, 0.50f), new Vector2(0.33f, 0.30f),
                        new Vector2(0.36f, 0.11f), new Vector2(0.16f, 0.04f), new Vector2(-0.01f, 0.03f),
                        new Vector2(0.18f, 0.02f), new Vector2(0.37f, -0.05f), new Vector2(0.36f, -0.24f),
                        new Vector2(0.35f, -0.47f), new Vector2(-0.06f, -0.50f), new Vector2(-0.32f, -0.39f)));
                    break;
                case 4:
                    paths.Add(LinePath(new Vector2(-0.30f, -0.02f), new Vector2(0.27f, 0.48f),
                        new Vector2(0.27f, -0.49f)));
                    paths.Add(LinePath(new Vector2(-0.35f, -0.02f), new Vector2(0.39f, -0.02f)));
                    break;
                case 5:
                    paths.Add(BezierPath(
                        new Vector2(0.33f, 0.44f), new Vector2(0.10f, 0.44f), new Vector2(-0.12f, 0.44f), new Vector2(-0.33f, 0.44f),
                        new Vector2(-0.33f, 0.31f), new Vector2(-0.33f, 0.18f), new Vector2(-0.33f, 0.06f),
                        new Vector2(-0.12f, 0.08f), new Vector2(0.15f, 0.11f), new Vector2(0.30f, -0.03f),
                        new Vector2(0.43f, -0.16f), new Vector2(0.31f, -0.38f), new Vector2(0.10f, -0.43f),
                        new Vector2(-0.08f, -0.49f), new Vector2(-0.26f, -0.45f), new Vector2(-0.35f, -0.40f)));
                    break;
                case 6:
                    paths.Add(EllipsePath(new Vector2(0f, -0.20f), 0.34f, 0.30f));
                    paths.Add(BezierPath(new Vector2(0.27f, 0.44f), new Vector2(0.07f, 0.42f),
                        new Vector2(-0.16f, 0.20f), new Vector2(-0.27f, 0.02f)));
                    break;
                case 7:
                    paths.Add(LinePath(new Vector2(-0.36f, 0.44f), new Vector2(0.36f, 0.44f),
                        new Vector2(-0.12f, -0.49f)));
                    break;
                case 8:
                    paths.Add(EllipsePath(new Vector2(0f, 0.23f), 0.32f, 0.25f));
                    paths.Add(EllipsePath(new Vector2(0f, -0.23f), 0.32f, 0.25f));
                    break;
                case 9:
                    paths.Add(EllipsePath(new Vector2(0f, 0.20f), 0.34f, 0.30f));
                    paths.Add(BezierPath(new Vector2(0.27f, -0.02f), new Vector2(0.27f, -0.20f),
                        new Vector2(0.27f, -0.37f), new Vector2(0.27f, -0.48f)));
                    break;
            }
            return paths;
        }

        private static StrokePath LinePath(params Vector2[] points)
        {
            return new StrokePath(new List<Vector2>(points), false);
        }

        private static StrokePath BezierPath(params Vector2[] controlPoints)
        {
            if (controlPoints == null || controlPoints.Length < 4 || (controlPoints.Length - 1) % 3 != 0)
                throw new ArgumentException("A glyph Bezier path needs one start and three points per curve.", nameof(controlPoints));
            var points = new List<Vector2>();
            for (int segment = 0; segment + 3 < controlPoints.Length; segment += 3)
            {
                Vector2 start = controlPoints[segment];
                Vector2 controlA = controlPoints[segment + 1];
                Vector2 controlB = controlPoints[segment + 2];
                Vector2 end = controlPoints[segment + 3];
                if (points.Count == 0)
                    points.Add(start);
                for (int sample = 1; sample <= GlyphCurveSamples; sample++)
                {
                    float t = sample / (float)GlyphCurveSamples;
                    float inverseT = 1f - t;
                    Vector2 point = inverseT * inverseT * inverseT * start +
                                    3f * inverseT * inverseT * t * controlA +
                                    3f * inverseT * t * t * controlB + t * t * t * end;
                    points.Add(point);
                }
            }
            return new StrokePath(points, false);
        }

        private static StrokePath EllipsePath(Vector2 center, float radiusX, float radiusY)
        {
            var points = new List<Vector2>(GlyphEllipseSegments);
            for (int i = 0; i < GlyphEllipseSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / GlyphEllipseSegments;
                points.Add(center + new Vector2(Mathf.Cos(angle) * radiusX,
                    Mathf.Sin(angle) * radiusY));
            }
            return new StrokePath(points, true);
        }

        private static void AddStroke(List<Vector3> vertices, List<int> triangles,
            IReadOnlyList<Vector2> points, bool closed, float strokeWidth,
            Func<float, float, Vector3> map)
        {
            if (points == null || points.Count < 2 || strokeWidth <= 0f)
                return;

            float halfWidth = strokeWidth * 0.5f;
            int pointCount = points.Count;
            int firstVertex = vertices.Count;
            for (int i = 0; i < pointCount; i++)
            {
                Vector2 previousDirection;
                Vector2 nextDirection;
                if (closed || i > 0)
                    previousDirection = (points[i] - points[(i - 1 + pointCount) % pointCount]).normalized;
                else
                    previousDirection = (points[1] - points[0]).normalized;
                if (closed || i + 1 < pointCount)
                    nextDirection = (points[(i + 1) % pointCount] - points[i]).normalized;
                else
                    nextDirection = (points[pointCount - 1] - points[pointCount - 2]).normalized;

                Vector2 previousNormal = new Vector2(-previousDirection.y, previousDirection.x);
                Vector2 nextNormal = new Vector2(-nextDirection.y, nextDirection.x);
                Vector2 miter = (previousNormal + nextNormal).normalized;
                if (miter.sqrMagnitude < 0.0001f)
                    miter = nextNormal;
                float denominator = Vector2.Dot(miter, nextNormal);
                float miterLength = denominator > 0.1f ? halfWidth / denominator : halfWidth * GlyphMiterLimit;
                miterLength = Mathf.Min(miterLength, halfWidth * GlyphMiterLimit);
                Vector2 offset = miter * miterLength;
                Vector2 left = points[i] + offset;
                Vector2 right = points[i] - offset;
                vertices.Add(map(left.x, left.y));
                vertices.Add(map(right.x, right.y));
            }

            int segmentCount = closed ? pointCount : pointCount - 1;
            for (int i = 0; i < segmentCount; i++)
            {
                int next = (i + 1) % pointCount;
                int left = firstVertex + i * 2;
                int right = left + 1;
                int nextLeft = firstVertex + next * 2;
                int nextRight = nextLeft + 1;
                // The quad strip faces local -Z on the upright sign. The road mapper's
                // across-then-along basis reverses that normal to the road's +Y surface.
                triangles.Add(left);
                triangles.Add(nextLeft);
                triangles.Add(right);
                triangles.Add(nextLeft);
                triangles.Add(nextRight);
                triangles.Add(right);
            }

            if (!closed)
            {
                AddRoundCap(vertices, triangles, points[0],
                    (points[1] - points[0]).normalized, halfWidth, firstVertex, firstVertex + 1,
                    true, map);
                int lastVertex = firstVertex + (pointCount - 1) * 2;
                AddRoundCap(vertices, triangles, points[pointCount - 1],
                    (points[pointCount - 1] - points[pointCount - 2]).normalized,
                    halfWidth, lastVertex, lastVertex + 1, false, map);
            }
        }

        private static void AddRoundCap(List<Vector3> vertices, List<int> triangles,
            Vector2 center, Vector2 tangent, float radius, int leftIndex, int rightIndex,
            bool startCap, Func<float, float, Vector3> map)
        {
            const int CapSegments = 12;
            int centerIndex = vertices.Count;
            vertices.Add(map(center.x, center.y));
            Vector2 normal = new Vector2(-tangent.y, tangent.x);
            Vector2 firstBoundary = startCap ? normal : -normal;
            int[] arcIndices = new int[CapSegments + 1];
            arcIndices[0] = startCap ? leftIndex : rightIndex;
            arcIndices[CapSegments] = startCap ? rightIndex : leftIndex;
            float startAngle = Mathf.Atan2(firstBoundary.y, firstBoundary.x);
            for (int i = 1; i < CapSegments; i++)
            {
                float angle = startAngle + Mathf.PI * i / CapSegments;
                Vector2 point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                arcIndices[i] = vertices.Count;
                vertices.Add(map(point.x, point.y));
            }
            for (int i = 0; i < CapSegments; i++)
            {
                // Join the semicircle to the quad strip along its existing cross-section.
                // Reverse the fan winding so the round cap matches the quad strip's front.
                triangles.Add(centerIndex);
                triangles.Add(arcIndices[i + 1]);
                triangles.Add(arcIndices[i]);
            }
        }

        private static Vector3 EvaluateRoadPoint(float centerStation, float across, float along,
            float surfaceOffset, Func<float, RoadPathSample> evaluateLocal)
        {
            RoadPathSample sample = evaluateLocal(centerStation + along);
            return sample.Position + sample.Lateral * across + sample.Normal * surfaceOffset;
        }

        private static Mesh CreateMesh(string name, Vector3[] vertices, int[] triangles)
        {
            var mesh = new Mesh { name = name };
            try
            {
                if (vertices.Length > ushort.MaxValue)
                    mesh.indexFormat = IndexFormat.UInt32;
                mesh.vertices = vertices;
                mesh.triangles = triangles;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
            catch
            {
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(mesh);
                else
                    UnityEngine.Object.DestroyImmediate(mesh);
                throw;
            }
        }
    }
}
