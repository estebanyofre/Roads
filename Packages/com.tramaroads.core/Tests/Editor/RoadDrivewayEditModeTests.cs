using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TramaRoads;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadDrivewayEditModeTests
    {
        private GameObject sectionObject;
        private RoadSection section;
        private Material sidewalkMaterial;

        [SetUp]
        public void SetUp()
        {
            sectionObject = new GameObject("Road driveway edit mode test");
            section = sectionObject.AddComponent<RoadSection>();
            section.length = 30f;
            Shader shader = Shader.Find("Sprites/Default");
            Assert.That(shader, Is.Not.Null, "The built-in sprite shader is needed to create a test material.");
            sidewalkMaterial = new Material(shader) { name = "Road driveway test sidewalk" };
            section.sidewalkMaterial = sidewalkMaterial;
        }

        [TearDown]
        public void TearDown()
        {
            if (sectionObject != null)
                Object.DestroyImmediate(sectionObject);
            if (sidewalkMaterial != null)
                Object.DestroyImmediate(sidewalkMaterial);
        }

        [Test]
        public void Rebuild_CreatesIndependentOpeningsWithSidewalkColliders()
        {
            RoadDrivewayFeature left = CreateDriveway(RoadSectionSide.Left, 8f, 2f, 1f, 0.04f);
            RoadDrivewayFeature rightNear = CreateDriveway(RoadSectionSide.Right, 10f, 4f, 1f, 0.06f);
            RoadDrivewayFeature rightFar = CreateDriveway(RoadSectionSide.Right, 21f, 3f, 0.5f, 0.10f);
            section.driveways.Add(left);
            section.driveways.Add(rightNear);
            section.driveways.Add(rightFar);
            sectionObject.AddComponent<RoadColliderSettings>();

            Assert.That(section.TryRebuild(out string error), Is.True, error);

            MeshFilter[] ramps = FindRampFilters();
            Assert.That(ramps, Has.Length.EqualTo(3));
            Assert.That(ramps.Select(filter => filter.sharedMesh).Distinct().Count(), Is.EqualTo(3));
            MeshFilter[] sidewalkSources = FindFiltersNamed("Left sidewalk")
                .Concat(FindFiltersNamed("Right sidewalk"))
                .ToArray();
            Assert.That(ramps.All(ramp => sidewalkSources.Contains(ramp)), Is.True,
                "Every ramp remains available as a semantic source mesh after batching.");
            MeshFilter sidewalkBatch = FindSidewalkBatch();
            Assert.That(sidewalkBatch.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(sidewalkMaterial));
            Assert.That(ramps.All(filter => filter.GetComponent<MeshRenderer>() == null), Is.True,
                "Ramp source renderers are replaced by the sidewalk material batch.");
            AssertBatchContainsSourceGeometry(sidewalkBatch, sidewalkSources,
                section.transform.Find("__TramaGenerated"));
            Assert.That(CountNamed("Left curb"), Is.EqualTo(2));
            Assert.That(CountNamed("Right curb"), Is.EqualTo(3));
            AssertThatCollidersMatchTheirMeshes(FindFiltersNamed("Left sidewalk"));
            AssertThatCollidersMatchTheirMeshes(FindFiltersNamed("Right sidewalk"));

            AssertCurbSegmentsStayOutsideDrivewayRamps(RoadSectionSide.Right,
                rightNear.station - rightNear.width * 0.5f - rightNear.transitionLength,
                rightNear.station + rightNear.width * 0.5f + rightNear.transitionLength,
                rightFar.station - rightFar.width * 0.5f - rightFar.transitionLength,
                rightFar.station + rightFar.width * 0.5f + rightFar.transitionLength);
            Assert.That(left, Is.Not.SameAs(rightNear));
            Assert.That(rightNear.height, Is.EqualTo(0.06f).Within(0.0001f));
            Assert.That(rightFar.height, Is.EqualTo(0.10f).Within(0.0001f));
        }

        [Test]
        public void Rebuild_RampMeetsRaisedWalkAtEndsAndUsesConfiguredHeightAtRoadOpening()
        {
            RoadDrivewayFeature driveway = CreateDriveway(RoadSectionSide.Right, 12f, 4f, 2f, 0.04f);
            section.driveways.Add(driveway);

            Assert.That(section.TryRebuild(out string error), Is.True, error);

            Mesh ramp = FindRampFilters().Single().sharedMesh;
            AssertRampMatchesSampler(ramp, driveway, section.RoadWidth * 0.5f, 1f);
            AssertRampHasFiniteUvAndNondegenerateTriangles(ramp);
        }

        [Test]
        public void Rebuild_EmptyOrNullDrivewayListKeepsTheOriginalFullSidewalkMeshes()
        {
            section.driveways.Clear();
            Assert.That(section.TryRebuild(out string emptyError), Is.True, emptyError);
            Assert.That(CountNamed("Left sidewalk"), Is.EqualTo(1));
            Assert.That(CountNamed("Right sidewalk"), Is.EqualTo(1));
            Assert.That(CountNamed("Left curb"), Is.EqualTo(1));
            Assert.That(CountNamed("Right curb"), Is.EqualTo(1));
            Vector3[] leftVertices = FindFiltersNamed("Left sidewalk").Single().sharedMesh.vertices;
            Vector3[] rightVertices = FindFiltersNamed("Right sidewalk").Single().sharedMesh.vertices;

            section.driveways = null;
            Assert.That(section.TryRebuild(out string nullError), Is.True, nullError);

            Assert.That(CountNamed("Left sidewalk"), Is.EqualTo(1));
            Assert.That(CountNamed("Right sidewalk"), Is.EqualTo(1));
            Assert.That(FindFiltersNamed("Left sidewalk").Single().sharedMesh.vertices, Is.EqualTo(leftVertices));
            Assert.That(FindFiltersNamed("Right sidewalk").Single().sharedMesh.vertices, Is.EqualTo(rightVertices));
        }

        [Test]
        public void Rebuild_RampsFollowCurvedAlignmentReferencePlaneAndVerticalProfile()
        {
            section.shape = RoadSectionShape.CircularCurve;
            section.curveRadius = 22f;
            section.curveAngleDegrees = 48f;
            section.referencePlaneNormal = new Vector3(0.025f, 1f, -0.035f).normalized;
            section.verticalProfile = new RoadVerticalProfile
            {
                keys = new List<RoadVerticalKey>
                {
                    new RoadVerticalKey { station = 0f, elevation = 0f },
                    new RoadVerticalKey { station = section.PathLength, elevation = 0.35f }
                }
            };
            float station = section.PathLength * 0.5f;
            RoadDrivewayFeature left = CreateDriveway(RoadSectionSide.Left, station, 2f, 1f, 0.08f);
            RoadDrivewayFeature right = CreateDriveway(RoadSectionSide.Right, station, 2f, 1f, 0.05f);
            section.driveways.Add(left);
            section.driveways.Add(right);

            Assert.That(section.TryRebuild(out string error), Is.True, error);

            AssertRampMatchesSampler(FindRamp("Left driveway ramp").sharedMesh,
                left, -section.RoadWidth * 0.5f, -1f);
            AssertRampMatchesSampler(FindRamp("Right driveway ramp").sharedMesh,
                right, section.RoadWidth * 0.5f, 1f);
            foreach (MeshFilter filter in FindRampFilters())
                AssertRampHasFiniteUvAndNondegenerateTriangles(filter.sharedMesh);
        }

        [Test]
        public void TryRebuild_RejectsActiveOverlapAndNonFiniteSettingsWithoutReplacingLastGeometry()
        {
            RoadDrivewayFeature active = CreateDriveway(RoadSectionSide.Right, 12f, 4f, 1f, 0.06f);
            section.driveways.Add(active);
            sectionObject.AddComponent<RoadColliderSettings>();
            Assert.That(section.TryRebuild(out string initialError), Is.True, initialError);

            var disabledOverlap = CreateDriveway(RoadSectionSide.Right, 13f, 4f, 1f, 0.04f);
            disabledOverlap.enabled = false;
            section.driveways.Add(disabledOverlap);
            Assert.That(section.TryRebuild(out string disabledError), Is.True, disabledError,
                "Disabled entries do not cut or conflict with active driveway geometry.");
            Assert.That(FindRampFilters(), Has.Length.EqualTo(1));
            AssertThatCollidersMatchTheirMeshes(FindFiltersNamed("Right sidewalk"));

            Transform currentRoot = section.transform.Find("__TramaGenerated");
            Mesh currentRamp = FindRampFilters().Single().sharedMesh;
            active.transitionLength = 0f;
            Assert.That(section.TryRebuild(out string zeroTransitionError), Is.False);
            Assert.That(zeroTransitionError, Does.Contain("transition"));
            Assert.That(section.transform.Find("__TramaGenerated"), Is.SameAs(currentRoot));
            Assert.That(FindRampFilters().Single().sharedMesh, Is.SameAs(currentRamp));
            active.transitionLength = 1f;

            section.driveways.Add(CreateDriveway(RoadSectionSide.Right, 17.9995f, 4f, 1f, 0.05f));
            Assert.That(section.TryRebuild(out string overlapError), Is.False);
            Assert.That(overlapError, Does.Contain("overlap"));
            Assert.That(section.transform.Find("__TramaGenerated"), Is.SameAs(currentRoot));
            Assert.That(FindRampFilters().Single().sharedMesh, Is.SameAs(currentRamp));

            section.driveways.RemoveAt(section.driveways.Count - 1);
            active.height = float.NaN;
            Assert.That(section.TryRebuild(out string finiteError), Is.False);
            Assert.That(finiteError, Does.Contain("finite"));
            Assert.That(section.transform.Find("__TramaGenerated"), Is.SameAs(currentRoot));
            Assert.That(FindRampFilters().Single().sharedMesh, Is.SameAs(currentRamp));
        }

        [Test]
        public void TryRebuild_RejectsMissingSidewalkAndOutOfSectionRampWithoutMovingExistingObjects()
        {
            section.leftSidewalkWidth = 0f;
            section.driveways.Add(CreateDriveway(RoadSectionSide.Left, 12f, 3f, 1f, 0.08f));
            Assert.That(section.TryRebuild(out string noSidewalkError), Is.False);
            Assert.That(noSidewalkError, Does.Contain("sidewalk"));
            Assert.That(section.transform.Find("__TramaGenerated"), Is.Null);

            section.driveways.Clear();
            section.leftSidewalkWidth = 2f;
            RoadDrivewayFeature outOfBounds = CreateDriveway(RoadSectionSide.Left, 1f, 3f, 1f, 0.08f);
            section.driveways.Add(outOfBounds);
            Assert.That(section.TryRebuild(out string rangeError), Is.False);
            Assert.That(rangeError, Does.Contain("fit inside"));
            Assert.That(section.transform.Find("__TramaGenerated"), Is.Null);
        }

        private static RoadDrivewayFeature CreateDriveway(RoadSectionSide side,
            float station, float width, float transitionLength, float height)
        {
            return new RoadDrivewayFeature
            {
                side = side,
                station = station,
                width = width,
                transitionLength = transitionLength,
                height = height
            };
        }

        private MeshFilter[] FindRampFilters()
        {
            return section.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.sharedMesh != null && filter.sharedMesh.name.Contains("driveway ramp"))
                .ToArray();
        }

        private MeshFilter FindRamp(string prefix)
        {
            return FindRampFilters().Single(filter => filter.sharedMesh.name.StartsWith(prefix));
        }

        private MeshFilter FindSidewalkBatch()
        {
            return section.GetComponentsInChildren<MeshRenderer>(true)
                .Where(renderer => renderer.sharedMaterial == sidewalkMaterial)
                .Where(renderer => renderer.name.StartsWith("__TramaBatch Sidewalk "))
                .Select(renderer => renderer.GetComponent<MeshFilter>())
                .Single();
        }

        private MeshFilter[] FindFiltersNamed(string name)
        {
            return section.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.name == name && filter.sharedMesh != null && filter.sharedMesh.name != "Cube")
                .ToArray();
        }

        private static void AssertThatCollidersMatchTheirMeshes(IEnumerable<MeshFilter> filters)
        {
            foreach (MeshFilter filter in filters)
            {
                MeshCollider collider = filter.GetComponent<MeshCollider>();
                Assert.That(collider, Is.Not.Null);
                Assert.That(collider.sharedMesh, Is.SameAs(filter.sharedMesh));
            }
        }

        private static void AssertBatchContainsSourceGeometry(MeshFilter batchFilter,
            IReadOnlyList<MeshFilter> sourceFilters, Transform generatedRoot)
        {
            Assert.That(generatedRoot, Is.Not.Null);
            var expectedVertices = new List<Vector3>();
            int expectedIndexCount = 0;
            Matrix4x4 worldToRoot = generatedRoot.worldToLocalMatrix;
            foreach (MeshFilter sourceFilter in sourceFilters)
            {
                Mesh sourceMesh = sourceFilter.sharedMesh;
                Assert.That(sourceMesh, Is.Not.Null);
                Matrix4x4 sourceToRoot = worldToRoot * sourceFilter.transform.localToWorldMatrix;
                foreach (Vector3 vertex in sourceMesh.vertices)
                    expectedVertices.Add(sourceToRoot.MultiplyPoint3x4(vertex));
                expectedIndexCount += sourceMesh.triangles.Length;
            }

            Mesh batchMesh = batchFilter.sharedMesh;
            Matrix4x4 batchToRoot = worldToRoot * batchFilter.transform.localToWorldMatrix;
            Vector3[] actualVertices = batchMesh.vertices
                .Select(batchToRoot.MultiplyPoint3x4)
                .ToArray();
            Assert.That(actualVertices.Length, Is.EqualTo(expectedVertices.Count),
                "The sidewalk batch must retain every source vertex, including ramp vertices.");
            Assert.That(batchMesh.triangles.Length, Is.EqualTo(expectedIndexCount),
                "The sidewalk batch must retain every source triangle.");

            var unmatched = new List<Vector3>(actualVertices);
            foreach (Vector3 expected in expectedVertices)
            {
                int match = unmatched.FindIndex(actual => Vector3.Distance(actual, expected) <= 0.002f);
                Assert.That(match, Is.GreaterThanOrEqualTo(0),
                    "The sidewalk batch must contain each ramp and sidewalk source vertex.");
                unmatched.RemoveAt(match);
            }
            Assert.That(unmatched, Is.Empty);
        }

        private int CountNamed(string name)
        {
            return section.GetComponentsInChildren<Transform>(true).Count(item => item.name == name);
        }

        private void AssertRampMatchesSampler(Mesh mesh, RoadDrivewayFeature driveway,
            float roadEdgeX, float outwardSign)
        {
            Vector2[] uv = mesh.uv;
            Vector3[] vertices = mesh.vertices;
            float rampStart = driveway.station - driveway.width * 0.5f - driveway.transitionLength;
            float rampEnd = driveway.station + driveway.width * 0.5f + driveway.transitionLength;
            AssertRampRowMatches(mesh, rampStart, 0.12f);
            AssertRampRowMatches(mesh, rampEnd, 0.12f);

            var centerIndices = Enumerable.Range(0, uv.Length)
                .Where(index => Mathf.Abs(uv[index].y * 3f - driveway.station) < 0.0001f)
                .OrderBy(index => uv[index].x)
                .ToArray();
            Assert.That(centerIndices.Length, Is.GreaterThan(1));
            int roadEdgeIndex = centerIndices.OrderBy(index => Mathf.Abs(uv[index].x * 3f - roadEdgeX)).First();
            float sidewalkWidth = outwardSign < 0f
                ? section.EffectiveLeftSidewalkWidth
                : section.EffectiveRightSidewalkWidth;
            float outerX = roadEdgeX + outwardSign * sidewalkWidth;
            int outerIndex = centerIndices.OrderBy(index => Mathf.Abs(uv[index].x * 3f - outerX)).First();
            RoadPathSample sample = section.CreatePathSampler().EvaluateLocal(driveway.station);
            AssertVertexAtOffset(vertices[roadEdgeIndex], sample, roadEdgeX, 0f);
            AssertVertexAtOffset(vertices[outerIndex], sample, outerX, driveway.height);
            foreach (int index in centerIndices)
            {
                float x = uv[index].x * 3f;
                float lateralProgress = Mathf.Clamp01((x - roadEdgeX) * outwardSign / sidewalkWidth);
                AssertVertexAtOffset(vertices[index], sample, x, driveway.height * lateralProgress);
            }
        }

        private void AssertRampRowMatches(Mesh mesh, float station, float sidewalkHeight)
        {
            Vector2[] uv = mesh.uv;
            Vector3[] vertices = mesh.vertices;
            int[] row = Enumerable.Range(0, uv.Length)
                .Where(index => Mathf.Abs(uv[index].y * 3f - station) < 0.0001f)
                .ToArray();
            Assert.That(row.Length, Is.GreaterThan(1), "The mesh should include an explicit row at each ramp boundary.");
            RoadPathSample sample = section.CreatePathSampler().EvaluateLocal(station);
            foreach (int index in row)
            {
                float x = uv[index].x * 3f;
                Vector3 expected = sample.Position + sample.Lateral * x + sample.Normal * sidewalkHeight;
                Assert.That(Vector3.Distance(vertices[index], expected), Is.LessThan(0.001f));
            }
        }

        private static void AssertVertexAtOffset(Vector3 vertex, RoadPathSample sample,
            float lateralOffset, float expectedHeight)
        {
            Vector3 expected = sample.Position + sample.Lateral * lateralOffset + sample.Normal * expectedHeight;
            Assert.That(Vector3.Distance(vertex, expected), Is.LessThan(0.001f));
        }

        private void AssertCurbSegmentsStayOutsideDrivewayRamps(RoadSectionSide side,
            float firstStart, float firstEnd, float secondStart, float secondEnd)
        {
            string curbName = side == RoadSectionSide.Left ? "Left curb" : "Right curb";
            MeshFilter[] curbs = section.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.name == curbName)
                .ToArray();
            foreach (MeshFilter curb in curbs)
            {
                float start = curb.transform.localPosition.z - curb.transform.localScale.z * 0.5f;
                float end = curb.transform.localPosition.z + curb.transform.localScale.z * 0.5f;
                bool outsideFirst = end <= firstStart + 0.001f || start >= firstEnd - 0.001f;
                bool outsideSecond = end <= secondStart + 0.001f || start >= secondEnd - 0.001f;
                Assert.That(outsideFirst && outsideSecond,
                    Is.True, "A curb collider must not occupy an active driveway ramp interval.");
            }
        }

        private void AssertRampHasFiniteUvAndNondegenerateTriangles(Mesh mesh)
        {
            foreach (Vector2 uvValue in mesh.uv)
                Assert.That(float.IsNaN(uvValue.x) || float.IsInfinity(uvValue.x) ||
                            float.IsNaN(uvValue.y) || float.IsInfinity(uvValue.y), Is.False);

            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            Vector2[] uv = mesh.uv;
            RoadPathSampler sampler = section.CreatePathSampler();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 cross = Vector3.Cross(vertices[triangles[i + 1]] - vertices[triangles[i]],
                    vertices[triangles[i + 2]] - vertices[triangles[i]]);
                Assert.That(cross.sqrMagnitude, Is.GreaterThan(1e-12f),
                    "Driveway geometry must not contain degenerate faces.");
                float station = (uv[triangles[i]].y + uv[triangles[i + 1]].y +
                                 uv[triangles[i + 2]].y) * 1f;
                RoadPathSample sample = sampler.EvaluateLocal(station);
                Assert.That(Vector3.Dot(cross.normalized, sample.Normal), Is.GreaterThan(0.5f),
                    "Driveway faces must point toward the road frame's upward normal.");
            }
        }
    }
}
