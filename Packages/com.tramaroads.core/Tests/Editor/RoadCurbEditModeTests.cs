using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TramaRoads;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadCurbEditModeTests
    {
        private const float CurbWidth = 0.16f;
        private const float CurbHeight = 0.12f;
        private GameObject sectionObject;
        private RoadSection section;
        private Material sidewalkMaterial;
        private Material curbMaterial;

        [SetUp]
        public void SetUp()
        {
            sectionObject = new GameObject("Road curb edit mode test");
            section = sectionObject.AddComponent<RoadSection>();
            section.length = 30f;
        }

        [TearDown]
        public void TearDown()
        {
            if (sectionObject != null)
                Object.DestroyImmediate(sectionObject);
            if (sidewalkMaterial != null)
                Object.DestroyImmediate(sidewalkMaterial);
            if (curbMaterial != null)
                Object.DestroyImmediate(curbMaterial);
        }

        [Test]
        public void Rebuild_BothCurbBandsAreExclusiveAndKeepOuterProfileAndConnectorIds()
        {
            RoadConnector start = section.StartConnector;
            RoadConnector end = section.EndConnector;
            Assert.That(section.TryRebuild(out string error), Is.True, error);

            AssertNoTopAreaOverlap(RoadSectionSide.Left);
            AssertNoTopAreaOverlap(RoadSectionSide.Right);
            AssertSideProfile(RoadSectionSide.Left, CurbWidth, 2f);
            AssertSideProfile(RoadSectionSide.Right, CurbWidth, 2f);
            Assert.That(section.StartConnector.Id, Is.EqualTo(start.Id));
            Assert.That(section.EndConnector.Id, Is.EqualTo(end.Id));
            Assert.That(section.StartConnector.Position, Is.EqualTo(start.Position));
            Assert.That(section.EndConnector.Position, Is.EqualTo(end.Position));
            Assert.That(section.StartConnector.LeftSidewalkWidth, Is.EqualTo(2f));
            Assert.That(section.EndConnector.RightSidewalkWidth, Is.EqualTo(2f));
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void Rebuild_CurvedAndInclinedBandsStayExclusiveWithHardCurbFaces(bool curved, bool inclined)
        {
            section.referencePlaneNormal = new Vector3(0.02f, 1f, -0.01f).normalized;
            if (curved)
            {
                section.shape = RoadSectionShape.CircularCurve;
                section.curveRadius = 24f;
                section.curveAngleDegrees = 55f;
            }
            if (inclined)
                AddGrade(0.04f);

            Assert.That(section.TryRebuild(out string error), Is.True, error);
            AssertNoTopAreaOverlap(RoadSectionSide.Left);
            AssertNoTopAreaOverlap(RoadSectionSide.Right);
            AssertSideProfile(RoadSectionSide.Left, CurbWidth, 2f);
            AssertSideProfile(RoadSectionSide.Right, CurbWidth, 2f);
            AssertHardCurbFaceNormals(RoadSectionSide.Left);
            AssertHardCurbFaceNormals(RoadSectionSide.Right);
        }

        [Test]
        public void Rebuild_NarrowSidewalkAndDrivewayKeepExclusiveAreasTransitionsCollidersAndBatches()
        {
            section.leftSidewalkWidth = 0.10f;
            section.rightSidewalkWidth = 0.25f;
            var driveway = new RoadDrivewayFeature
            {
                side = RoadSectionSide.Right,
                station = 15f,
                width = 3f,
                transitionLength = 1f,
                height = 0.04f
            };
            section.driveways.Add(driveway);
            CreateBatchMaterials();
            section.sidewalkMaterial = sidewalkMaterial;
            section.curbMaterial = curbMaterial;
            sectionObject.AddComponent<RoadColliderSettings>();

            Assert.That(section.TryRebuild(out string error), Is.True, error);
            AssertNoTopAreaOverlap(RoadSectionSide.Left);
            AssertNoTopAreaOverlap(RoadSectionSide.Right);
            AssertSideProfile(RoadSectionSide.Left, 0.10f, 0.10f);
            AssertSideProfile(RoadSectionSide.Right, CurbWidth, 0.25f);
            AssertDrivewayContinuity(driveway);
            AssertCurbsStopAtRamp(driveway);
            AssertSourceCollidersMatchMeshes();
            Assert.That(HasBatch("Sidewalk"), Is.True,
                "Driveway and sidewalk source renderers should remain batchable.");
            Assert.That(HasBatch("Curb"), Is.True,
                "Curb source renderers should remain batchable across both sides.");
        }

        private void AddGrade(float grade)
        {
            float end = section.PathLength;
            section.verticalProfile = new RoadVerticalProfile
            {
                keys = new List<RoadVerticalKey>
                {
                    new RoadVerticalKey { station = 0f, elevation = 0f,
                        tangentMode = RoadVerticalTangentMode.Manual, gradePercent = grade * 100f },
                    new RoadVerticalKey { station = end, elevation = end * grade,
                        tangentMode = RoadVerticalTangentMode.Manual, gradePercent = grade * 100f }
                }
            };
        }

        private void AssertSideProfile(RoadSectionSide side, float curbWidth, float sidewalkWidth)
        {
            float edge = side == RoadSectionSide.Left ? -section.RoadWidth * 0.5f : section.RoadWidth * 0.5f;
            float sign = side == RoadSectionSide.Left ? -1f : 1f;
            float curbOuter = edge + sign * curbWidth;
            float walkOuter = edge + sign * sidewalkWidth;
            MeshFilter[] curbs = FindFilters(side, true);
            Assert.That(curbs, Is.Not.Empty);
            foreach (MeshFilter curb in curbs)
            {
                Vector2[] top = GetTopTriangles(curb, true).SelectMany(triangle => triangle).ToArray();
                Assert.That(top, Is.Not.Empty, "The curb should have an upward-facing top face.");
                Assert.That(top.Min(point => point.x), Is.EqualTo(Mathf.Min(edge, curbOuter)).Within(0.001f));
                Assert.That(top.Max(point => point.x), Is.EqualTo(Mathf.Max(edge, curbOuter)).Within(0.001f));
            }

            float walkWidth = sidewalkWidth - curbWidth;
            MeshFilter[] sidewalks = FindFilters(side, false);
            if (walkWidth <= 0.001f)
            {
                Assert.That(sidewalks, Is.Empty,
                    "A narrow curb must remain inside the connector profile even when it consumes the sidewalk.");
                return;
            }
            Assert.That(sidewalks, Is.Not.Empty);
            foreach (MeshFilter sidewalk in sidewalks.Where(filter => filter.sharedMesh.name.EndsWith("sidewalk")))
            {
                Vector2[] points = GetParameterVertices(sidewalk);
                Assert.That(points.Min(point => point.x), Is.EqualTo(Mathf.Min(curbOuter, walkOuter)).Within(0.001f));
                Assert.That(points.Max(point => point.x), Is.EqualTo(Mathf.Max(curbOuter, walkOuter)).Within(0.001f),
                    "The sidewalk outer edge must stay fixed at its connector profile.");
            }
        }

        private void AssertNoTopAreaOverlap(RoadSectionSide side)
        {
            Vector2[][] walk = FindFilters(side, false).SelectMany(filter => GetTopTriangles(filter, false)).ToArray();
            Vector2[][] curb = FindFilters(side, true).SelectMany(filter => GetTopTriangles(filter, true)).ToArray();
            float largestArea = 0f;
            foreach (Vector2[] walkTriangle in walk)
            foreach (Vector2[] curbTriangle in curb)
            {
                if (!BoundsOverlap(walkTriangle, curbTriangle))
                    continue;
                largestArea = Mathf.Max(largestArea, TriangleIntersectionArea(walkTriangle, curbTriangle));
            }
            Assert.That(largestArea, Is.LessThan(0.00001f),
                "The top surfaces may share an edge, but their triangles must have no shared area.");
        }

        private void AssertHardCurbFaceNormals(RoadSectionSide side)
        {
            float edge = side == RoadSectionSide.Left ? -section.RoadWidth * 0.5f : section.RoadWidth * 0.5f;
            float sign = side == RoadSectionSide.Left ? -1f : 1f;
            float outerX = edge + sign * CurbWidth;
            foreach (MeshFilter filter in FindFilters(side, true))
            {
                Mesh mesh = filter.sharedMesh;
                Assert.That(mesh.name, Is.Not.EqualTo("Cube"));
                Vector2[] uv = mesh.uv;
                float station = uv.OrderBy(value => Mathf.Abs(value.y * 3f - section.PathLength * 0.5f))
                    .Select(value => value.y * 3f).First();
                RoadPathSample sample = section.CreatePathSampler().EvaluateLocal(station);
                var normals = new List<Vector3>();
                for (int i = 0; i < uv.Length; i++)
                {
                    if (Mathf.Abs(uv[i].x * 3f - outerX) > 0.001f ||
                        Mathf.Abs(uv[i].y * 3f - station) > 0.001f)
                        continue;
                    Vector3 point = ToSectionLocal(filter, mesh.vertices[i]);
                    float height = Vector3.Dot(point - sample.Position, sample.Normal);
                    if (Mathf.Abs(height - CurbHeight) < 0.001f)
                        normals.Add(mesh.normals[i].normalized);
                }
                Assert.That(normals.Any(normal => Vector3.Dot(normal, sample.Normal) > 0.95f), Is.True,
                    "The curb top should keep an upward normal.");
                Assert.That(normals.Any(normal => Mathf.Abs(Vector3.Dot(normal, sample.Lateral)) > 0.95f), Is.True,
                    "The outer curb face should keep a separate lateral normal.");
            }
        }

        private void AssertDrivewayContinuity(RoadDrivewayFeature driveway)
        {
            float rampStart = driveway.station - driveway.width * 0.5f - driveway.transitionLength;
            float rampEnd = driveway.station + driveway.width * 0.5f + driveway.transitionLength;
            MeshFilter ramp = FindFilters(RoadSectionSide.Right, false)
                .Single(filter => filter.sharedMesh.name.Contains("driveway ramp"));
            AssertSurfaceRowHeight(ramp, rampStart, CurbHeight);
            AssertSurfaceRowHeight(ramp, rampEnd, CurbHeight);

            float inner = section.RoadWidth * 0.5f + CurbWidth;
            float outer = section.RoadWidth * 0.5f + section.EffectiveRightSidewalkWidth;
            AssertRegularWalkRow(rampStart, inner, outer);
            AssertRegularWalkRow(rampEnd, inner, outer);
        }

        private void AssertSurfaceRowHeight(MeshFilter filter, float station, float height)
        {
            Mesh mesh = filter.sharedMesh;
            Vector2[] uv = mesh.uv;
            Vector3[] vertices = mesh.vertices;
            RoadPathSample sample = section.CreatePathSampler().EvaluateLocal(station);
            int rowCount = 0;
            for (int i = 0; i < uv.Length; i++)
            {
                if (Mathf.Abs(uv[i].y * 3f - station) > 0.0001f)
                    continue;
                rowCount++;
                Vector3 expected = sample.Position + sample.Lateral * (uv[i].x * 3f) + sample.Normal * height;
                Assert.That(Vector3.Distance(ToSectionLocal(filter, vertices[i]), expected), Is.LessThan(0.001f));
            }
            Assert.That(rowCount, Is.GreaterThan(1), "The ramp must have an explicit transition row.");
        }

        private void AssertRegularWalkRow(float station, float inner, float outer)
        {
            MeshFilter boundary = FindFilters(RoadSectionSide.Right, false)
                .Where(filter => filter.sharedMesh.name == "Right sidewalk")
                .FirstOrDefault(filter => filter.sharedMesh.uv.Any(uv => Mathf.Abs(uv.y * 3f - station) < 0.0001f));
            Assert.That(boundary, Is.Not.Null,
                "A regular sidewalk segment must meet each driveway ramp at its transition station.");
            Vector2[] uv = boundary.sharedMesh.uv;
            Vector3[] vertices = boundary.sharedMesh.vertices;
            RoadPathSample sample = section.CreatePathSampler().EvaluateLocal(station);
            var rowX = new List<float>();
            for (int i = 0; i < uv.Length; i++)
            {
                if (Mathf.Abs(uv[i].y * 3f - station) > 0.0001f)
                    continue;
                rowX.Add(uv[i].x * 3f);
                Vector3 expected = sample.Position + sample.Lateral * (uv[i].x * 3f) + sample.Normal * CurbHeight;
                Assert.That(Vector3.Distance(ToSectionLocal(boundary, vertices[i]), expected), Is.LessThan(0.001f));
            }
            Assert.That(rowX.Any(x => Mathf.Abs(x - inner) < 0.001f), Is.True);
            Assert.That(rowX.Any(x => Mathf.Abs(x - outer) < 0.001f), Is.True);
        }

        private void AssertCurbsStopAtRamp(RoadDrivewayFeature driveway)
        {
            float rampStart = driveway.station - driveway.width * 0.5f - driveway.transitionLength;
            float rampEnd = driveway.station + driveway.width * 0.5f + driveway.transitionLength;
            foreach (MeshFilter curb in FindFilters(RoadSectionSide.Right, true))
            {
                Vector2[] points = GetParameterVertices(curb);
                Assert.That(points.Max(point => point.y) <= rampStart + 0.001f ||
                            points.Min(point => point.y) >= rampEnd - 0.001f,
                    Is.True, "No curb mesh may enter the driveway ramp interval.");
            }
        }

        private void AssertSourceCollidersMatchMeshes()
        {
            foreach (MeshFilter filter in section.GetComponentsInChildren<MeshFilter>(true)
                         .Where(filter => IsRoadSurfaceName(filter.name)))
            {
                MeshCollider collider = filter.GetComponent<MeshCollider>();
                Assert.That(collider, Is.Not.Null, "Every curb and sidewalk source must keep its collider.");
                Assert.That(collider.sharedMesh, Is.SameAs(filter.sharedMesh));
            }
        }

        private bool HasBatch(string category)
        {
            return section.GetComponentsInChildren<MeshRenderer>(true)
                .Any(renderer => renderer.name.StartsWith("__TramaBatch " + category));
        }

        private MeshFilter[] FindFilters(RoadSectionSide side, bool curb)
        {
            string prefix = side == RoadSectionSide.Left ? "Left" : "Right";
            string target = prefix + (curb ? " curb" : " sidewalk");
            return section.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.name == target && filter.sharedMesh != null)
                .ToArray();
        }

        private Vector2[][] GetTopTriangles(MeshFilter filter, bool curb)
        {
            Mesh mesh = filter.sharedMesh;
            int[] triangles = mesh.triangles;
            var result = new List<Vector2[]>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var points = new Vector2[3];
                bool isTop = true;
                for (int corner = 0; corner < 3; corner++)
                {
                    int vertex = triangles[i + corner];
                    points[corner] = GetParameterPoint(filter, vertex);
                    if (curb && GetHeight(filter, vertex, points[corner].y) < CurbHeight - 0.001f)
                        isTop = false;
                }
                if (isTop && TriangleArea(points) > 0.0000001f)
                    result.Add(points);
            }
            return result.ToArray();
        }

        private Vector2[] GetParameterVertices(MeshFilter filter)
        {
            Mesh mesh = filter.sharedMesh;
            var points = new Vector2[mesh.vertexCount];
            for (int i = 0; i < points.Length; i++)
                points[i] = GetParameterPoint(filter, i);
            return points;
        }

        private Vector2 GetParameterPoint(MeshFilter filter, int vertexIndex)
        {
            Mesh mesh = filter.sharedMesh;
            if (mesh.name == "Cube")
            {
                Vector3 point = ToSectionLocal(filter, mesh.vertices[vertexIndex]);
                return new Vector2(point.x, point.z);
            }
            Vector2 uv = mesh.uv[vertexIndex];
            return new Vector2(uv.x * 3f, uv.y * 3f);
        }

        private float GetHeight(MeshFilter filter, int vertexIndex, float station)
        {
            Mesh mesh = filter.sharedMesh;
            Vector3 point = ToSectionLocal(filter, mesh.vertices[vertexIndex]);
            if (mesh.name == "Cube")
                return point.y;
            RoadPathSample sample = section.CreatePathSampler().EvaluateLocal(station);
            return Vector3.Dot(point - sample.Position, sample.Normal);
        }

        private Vector3 ToSectionLocal(MeshFilter filter, Vector3 meshPoint)
        {
            return section.transform.InverseTransformPoint(filter.transform.TransformPoint(meshPoint));
        }

        private void CreateBatchMaterials()
        {
            Shader shader = Shader.Find("Sprites/Default");
            Assert.That(shader, Is.Not.Null, "The built-in sprite shader is needed for the batch test.");
            sidewalkMaterial = new Material(shader) { name = "Road curb test sidewalk" };
            curbMaterial = new Material(shader) { name = "Road curb test curb" };
        }

        private static bool IsRoadSurfaceName(string name)
        {
            return name == "Left sidewalk" || name == "Right sidewalk" ||
                   name == "Left curb" || name == "Right curb";
        }

        private static bool BoundsOverlap(Vector2[] a, Vector2[] b)
        {
            const float tolerance = 0.000001f;
            return a.Max(point => point.x) >= b.Min(point => point.x) - tolerance &&
                   b.Max(point => point.x) >= a.Min(point => point.x) - tolerance &&
                   a.Max(point => point.y) >= b.Min(point => point.y) - tolerance &&
                   b.Max(point => point.y) >= a.Min(point => point.y) - tolerance;
        }

        private static float TriangleIntersectionArea(Vector2[] subject, Vector2[] clip)
        {
            var polygon = new List<Vector2>(subject);
            float orientation = SignedArea(clip) >= 0f ? 1f : -1f;
            for (int edge = 0; edge < 3 && polygon.Count > 0; edge++)
            {
                Vector2 a = clip[edge];
                Vector2 b = clip[(edge + 1) % 3];
                var output = new List<Vector2>();
                Vector2 previous = polygon[polygon.Count - 1];
                float previousDistance = orientation * Cross(b - a, previous - a);
                foreach (Vector2 current in polygon)
                {
                    float currentDistance = orientation * Cross(b - a, current - a);
                    bool previousInside = previousDistance >= -0.000001f;
                    bool currentInside = currentDistance >= -0.000001f;
                    if (previousInside != currentInside)
                    {
                        float denominator = previousDistance - currentDistance;
                        float t = Mathf.Abs(denominator) < 0.0000001f
                            ? 0.5f
                            : Mathf.Clamp01(previousDistance / denominator);
                        output.Add(Vector2.Lerp(previous, current, t));
                    }
                    if (currentInside)
                        output.Add(current);
                    previous = current;
                    previousDistance = currentDistance;
                }
                polygon = output;
            }
            return polygon.Count < 3 ? 0f : Mathf.Abs(SignedArea(polygon));
        }

        private static float TriangleArea(Vector2[] points) => Mathf.Abs(SignedArea(points));

        private static float SignedArea(IReadOnlyList<Vector2> points)
        {
            float twiceArea = 0f;
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 current = points[i];
                Vector2 next = points[(i + 1) % points.Count];
                twiceArea += current.x * next.y - next.x * current.y;
            }
            return twiceArea * 0.5f;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
