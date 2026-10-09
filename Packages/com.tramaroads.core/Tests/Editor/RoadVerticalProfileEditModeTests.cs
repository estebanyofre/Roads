using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TramaRoads;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadVerticalProfileEditModeTests
    {
        [Test]
        public void EvaluationCacheDetectsMutableKeysReplacementOrderAndPathBounds()
        {
            var first = new RoadVerticalKey { station = 0, elevation = 0 };
            var last = new RoadVerticalKey { station = 40, elevation = 2 };
            var profile = new RoadVerticalProfile { keys = new List<RoadVerticalKey> { last, first } };
            profile.Evaluate(20, 40, out float elevation, out _);
            Assert.That(elevation, Is.EqualTo(1).Within(.0001f));
            last.elevation = 4;
            profile.Evaluate(20, 40, out elevation, out _);
            Assert.That(elevation, Is.EqualTo(2).Within(.0001f));
            profile.keys.Reverse();
            profile.keys[1] = new RoadVerticalKey { station = 40, elevation = 6 };
            profile.Evaluate(20, 40, out elevation, out _);
            Assert.That(elevation, Is.EqualTo(3).Within(.0001f));
            Assert.That(profile.TryValidate(30, out string error, out _), Is.False);
            Assert.That(error, Does.Contain("outside"));
            Assert.That(profile.TryValidate(40, out error, out _), Is.True, error);
            profile.keys[1].station = 0;
            Assert.That(profile.TryValidate(40, out error, out _), Is.False);
            Assert.That(error, Does.Contain("duplicate"));
            profile.keys.Clear();
            profile.Evaluate(20, 40, out elevation, out float grade);
            Assert.That(elevation, Is.Zero); Assert.That(grade, Is.Zero);
        }

        [Test]
        public void RepeatedVerticalEvaluationDoesNotAllocateAfterWarmup()
        {
            var profile = new RoadVerticalProfile { keys = new List<RoadVerticalKey> {
                new RoadVerticalKey { station = 0, elevation = 0 },
                new RoadVerticalKey { station = 40, elevation = 2 },
                new RoadVerticalKey { station = 80, elevation = 0 } } };
            for (int i = 0; i < 32; i++) profile.Evaluate(i, 80, out _, out _);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            float checksum = 0;
            for (int i = 0; i < 2000; i++)
            {
                profile.Evaluate(i % 80, 80, out float elevation, out float grade);
                checksum += elevation + grade;
            }
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero, "Stable sampling should not create a sorted list per query.");
            Assert.That(checksum, Is.GreaterThan(0));
        }

        private GameObject sectionObject;
        private RoadSection section;

        [SetUp]
        public void SetUp()
        {
            sectionObject = new GameObject("Road vertical profile EditMode test");
            section = sectionObject.AddComponent<RoadSection>();
            section.shape = RoadSectionShape.Straight;
            section.length = 100f;
            section.leftSidewalkWidth = 0f;
            section.rightSidewalkWidth = 0f;
        }

        [TearDown]
        public void TearDown()
        {
            if (sectionObject != null)
                Object.DestroyImmediate(sectionObject);
        }

        [Test]
        public void Evaluate_UsesCubicHermiteElevationAndGradeBetweenManualKeys()
        {
            RoadVerticalProfile profile = CreateProfile(
                Key(0f, 0f, 0f, RoadVerticalTangentMode.Manual),
                Key(100f, 10f, 0f, RoadVerticalTangentMode.Manual));

            profile.Evaluate(50f, 100f, out float elevation, out float gradePercent);

            Assert.That(elevation, Is.EqualTo(5f).Within(0.001f));
            Assert.That(gradePercent, Is.EqualTo(15f).Within(0.01f),
                "The derivative of the Hermite curve should be reported as percent grade.");
        }

        [Test]
        public void TryValidate_WarnsAboveEightPercentAndRejectsAboveTwentyPercent()
        {
            RoadVerticalProfile designSteep = CreateProfile(
                Key(0f, 0f, 9f, RoadVerticalTangentMode.Manual),
                Key(100f, 9f, 9f, RoadVerticalTangentMode.Manual));

            Assert.That(designSteep.TryValidate(100f, out string designError, out string designWarning),
                Is.True, designError);
            Assert.That(designWarning, Is.Not.Null.And.Not.Empty,
                "Grades above the 8% design threshold need a non-blocking warning.");

            RoadVerticalProfile technicallySteep = CreateProfile(
                Key(0f, 0f, 20.1f, RoadVerticalTangentMode.Manual),
                Key(100f, 20.1f, 20.1f, RoadVerticalTangentMode.Manual));

            Assert.That(technicallySteep.TryValidate(100f, out string technicalError, out _), Is.False);
            Assert.That(technicalError, Is.Not.Null.And.Not.Empty,
                "Grades above the 20% technical threshold must be rejected with a diagnostic.");
        }

        [Test]
        public void TryValidate_RejectsDuplicateStationsAndNonFiniteValues()
        {
            RoadVerticalProfile duplicateStations = CreateProfile(
                Key(0f, 0f, 0f, RoadVerticalTangentMode.Automatic),
                Key(0f, 1f, 0f, RoadVerticalTangentMode.Automatic));

            Assert.That(duplicateStations.TryValidate(100f, out string duplicateError, out _), Is.False);
            Assert.That(duplicateError, Is.Not.Null.And.Not.Empty);

            RoadVerticalProfile nonFinite = CreateProfile(
                Key(0f, 0f, 0f, RoadVerticalTangentMode.Automatic),
                Key(100f, float.NaN, 0f, RoadVerticalTangentMode.Automatic));

            Assert.That(nonFinite.TryValidate(100f, out string nonFiniteError, out _), Is.False);
            Assert.That(nonFiniteError, Is.Not.Null.And.Not.Empty);
        }

        [Test]
        public void TryValidate_RejectsNonzeroGradeAtInteriorConstantExtrapolationBoundaries()
        {
            RoadVerticalProfile risingBeforeFirstKey = CreateProfile(
                Key(20f, 2f, 5f, RoadVerticalTangentMode.Manual),
                Key(100f, 10f, 5f, RoadVerticalTangentMode.Manual));
            RoadVerticalProfile risingAfterLastKey = CreateProfile(
                Key(0f, 0f, 5f, RoadVerticalTangentMode.Manual),
                Key(80f, 8f, 5f, RoadVerticalTangentMode.Manual));

            Assert.That(risingBeforeFirstKey.TryValidate(100f, out string firstError, out _), Is.False);
            Assert.That(firstError, Does.Contain("before its first interior key"));
            Assert.That(risingAfterLastKey.TryValidate(100f, out string lastError, out _), Is.False);
            Assert.That(lastError, Does.Contain("after its last interior key"));
        }

        [Test]
        public void TryValidate_AllowsZeroGradeAtInteriorConstantExtrapolationBoundaries()
        {
            RoadVerticalProfile flatAtBoundaries = CreateProfile(
                Key(20f, 3f, 0f, RoadVerticalTangentMode.Manual),
                Key(80f, 3f, 0f, RoadVerticalTangentMode.Manual));

            Assert.That(flatAtBoundaries.TryValidate(100f, out string error, out _), Is.True, error);
        }

        [Test]
        public void EvaluatePath_ReturnsWorldSpaceOrthonormalFrameOnThreeDimensionalGrade()
        {
            section.verticalProfile = CreateProfile(
                Key(0f, 0f, 10f, RoadVerticalTangentMode.Manual),
                Key(24.5f, 2.45f, 10f, RoadVerticalTangentMode.Manual),
                Key(100f, 10f, 10f, RoadVerticalTangentMode.Manual));
            section.transform.SetPositionAndRotation(new Vector3(12f, 3f, -7f), Quaternion.Euler(0f, 90f, 0f));

            RoadPathSample sample = section.EvaluatePath(50f);
            Vector3 expectedWorldPosition = section.transform.TransformPoint(new Vector3(0f, 5f, 50f));

            Assert.That(Vector3.Distance(sample.Position, expectedWorldPosition), Is.LessThan(0.002f));
            Assert.That(sample.Station, Is.EqualTo(50f).Within(0.001f));
            Assert.That(sample.GradePercent, Is.EqualTo(10f).Within(0.02f));
            Assert.That(sample.Tangent.magnitude, Is.EqualTo(1f).Within(0.001f));
            Assert.That(sample.Lateral.magnitude, Is.EqualTo(1f).Within(0.001f));
            Assert.That(sample.Normal.magnitude, Is.EqualTo(1f).Within(0.001f));
            Assert.That(Mathf.Abs(Vector3.Dot(sample.Tangent, sample.Lateral)), Is.LessThan(0.001f));
            Assert.That(Mathf.Abs(Vector3.Dot(sample.Tangent, sample.Normal)), Is.LessThan(0.001f));
            Assert.That(Mathf.Abs(Vector3.Dot(sample.Lateral, sample.Normal)), Is.LessThan(0.001f));
            Assert.That(Vector3.Dot(sample.Tangent, section.transform.forward), Is.GreaterThan(0.99f));
        }

        [Test]
        public void SpatialLength_AccountsForVerticalRiseWhilePathLengthRemainsHorizontalStation()
        {
            section.verticalProfile = CreateProfile(
                Key(0f, 0f, 10f, RoadVerticalTangentMode.Manual),
                Key(24.5f, 2.45f, 10f, RoadVerticalTangentMode.Manual),
                Key(100f, 10f, 10f, RoadVerticalTangentMode.Manual));

            Assert.That(section.PathLength, Is.EqualTo(100f).Within(0.001f));
            Assert.That(section.SpatialLength, Is.EqualTo(100f * Mathf.Sqrt(1.01f)).Within(0.02f));
        }

        [Test]
        public void RoadPathSampler_IsReusableAndUsesTheSameWorldFrameAsSection()
        {
            section.verticalProfile = CreateProfile(
                Key(0f, 0f, 10f, RoadVerticalTangentMode.Manual),
                Key(24.5f, 2.45f, 10f, RoadVerticalTangentMode.Manual),
                Key(100f, 10f, 10f, RoadVerticalTangentMode.Manual));
            RoadPathSampler sampler = section.CreatePathSampler();

            RoadPathSample sectionSample = section.EvaluatePath(37.25f);
            RoadPathSample samplerSample = sampler.Evaluate(section.transform, 37.25f);

            Assert.That(Vector3.Distance(samplerSample.Position, sectionSample.Position), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(samplerSample.Tangent, sectionSample.Tangent), Is.LessThan(0.001f));
            Assert.That(samplerSample.GradePercent, Is.EqualTo(sectionSample.GradePercent).Within(0.001f));
            Assert.That(sampler.GetSampleStations(0f, section.PathLength).Any(station =>
                Mathf.Abs(station - 24.5f) < 0.001f), Is.True,
                "The reusable sampler must include fractional vertical keys in its mesh sample grid.");
        }

        [Test]
        public void EvaluatePath_UsesSharedInclinedReferencePlaneForPositionFrameAndSpatialLength()
        {
            section.referencePlaneNormal = new Vector3(0f, 1f, -0.1f).normalized;

            RoadPathSample sample = section.EvaluatePath(50f);

            Assert.That(sample.Position.y, Is.EqualTo(5f).Within(0.002f));
            Assert.That(sample.GradePercent, Is.EqualTo(10f).Within(0.02f));
            Assert.That(Vector3.Dot(sample.Tangent, sample.Lateral), Is.EqualTo(0f).Within(0.001f));
            Assert.That(Vector3.Dot(sample.Normal, section.referencePlaneNormal), Is.GreaterThan(0.999f));
            Assert.That(section.SpatialLength, Is.EqualTo(100f * Mathf.Sqrt(1.01f)).Within(0.02f));
        }

        [Test]
        public void TryValidateForRebuild_RejectsInvalidOrOversteepReferencePlanes()
        {
            section.referencePlaneNormal = new Vector3(0f, float.NaN, 0f);
            Assert.That(section.TryValidateForRebuild(out string nonFiniteError, out _), Is.False);
            Assert.That(nonFiniteError, Does.Contain("Reference-plane normal"));

            section.referencePlaneNormal = new Vector3(0f, 1f, -0.25f);
            Assert.That(section.TryValidateForRebuild(out string steepError, out _), Is.False);
            Assert.That(steepError, Does.Contain("Reference-plane slope"));
        }

        [Test]
        public void TryValidateForRebuild_CatchesCombinedGradePeakBetweenKeys()
        {
            section.referencePlaneNormal = new Vector3(0f, 1f, -0.01f).normalized;
            section.verticalProfile = CreateProfile(
                Key(0f, 0f, 15f, RoadVerticalTangentMode.Manual),
                Key(10f, 1.5f, 15f, RoadVerticalTangentMode.Manual),
                Key(10.1f, 1.518f, 15f, RoadVerticalTangentMode.Manual),
                Key(100f, 15.003f, 15f, RoadVerticalTangentMode.Manual));

            Assert.That(section.verticalProfile.TryValidate(section.PathLength,
                out string profileError, out _), Is.True, profileError,
                "The profile's own Hermite peak remains below 20%.");
            Assert.That(section.TryValidateForRebuild(out string combinedError, out _), Is.False);
            Assert.That(combinedError, Does.Contain("Combined reference-plane and vertical-profile grade"));
        }

        [Test]
        public void TryValidateForRebuild_WarnsOnPlaneGradeAllowsTwentyAndRejectsAboveTwenty()
        {
            section.referencePlaneNormal = new Vector3(0f, 1f, -0.1f).normalized;
            Assert.That(section.TryValidateForRebuild(out string planeError, out string planeWarning),
                Is.True, planeError);
            Assert.That(planeWarning, Does.Contain("8%"));

            section.verticalProfile = CreateProfile(
                Key(0f, 0f, 10f, RoadVerticalTangentMode.Manual),
                Key(100f, 10f, 10f, RoadVerticalTangentMode.Manual));

            Assert.That(section.TryValidateForRebuild(out string ceilingError, out _), Is.True, ceilingError);
            section.verticalProfile = CreateProfile(
                Key(0f, 0f, 11f, RoadVerticalTangentMode.Manual),
                Key(100f, 11f, 11f, RoadVerticalTangentMode.Manual));

            Assert.That(section.TryValidateForRebuild(out string combinedError, out _), Is.False);
            Assert.That(combinedError, Does.Contain("Combined reference-plane and vertical-profile grade"));
            Assert.That(combinedError, Does.Contain("exceeds 20%"));
        }

        [Test]
        public void Connectors_IncludeThreeDimensionalEndpointPositionAndTangent()
        {
            section.verticalProfile = CreateProfile(
                Key(0f, -2f, 10f, RoadVerticalTangentMode.Manual),
                Key(100f, 8f, 10f, RoadVerticalTangentMode.Manual));
            section.transform.position = new Vector3(4f, 3f, 6f);

            RoadPathSample startSample = section.EvaluatePath(0f);
            RoadPathSample endSample = section.EvaluatePath(section.PathLength);
            RoadConnector start = section.StartConnector;
            RoadConnector end = section.EndConnector;

            Assert.That(Vector3.Distance(start.Position, startSample.Position), Is.LessThan(0.002f));
            Assert.That(Vector3.Distance(end.Position, endSample.Position), Is.LessThan(0.002f));
            Assert.That(Mathf.Abs(Vector3.Dot(start.Tangent.normalized, startSample.Tangent)), Is.GreaterThan(0.999f));
            Assert.That(Mathf.Abs(Vector3.Dot(end.Tangent.normalized, endSample.Tangent)), Is.GreaterThan(0.999f));
            Assert.That(start.Normal.magnitude, Is.EqualTo(1f).Within(0.001f));
            Assert.That(end.Normal.magnitude, Is.EqualTo(1f).Within(0.001f));
            Assert.That(start.GradePercent, Is.EqualTo(10f).Within(0.02f));
            Assert.That(end.GradePercent, Is.EqualTo(10f).Within(0.02f));
        }

        [Test]
        public void TryConnectStartTo_PreservesGradeAndSnapsWithYawOnlyRotation()
        {
            GameObject previousObject = new GameObject("Upstream graded road");
            try
            {
                RoadSection previous = previousObject.AddComponent<RoadSection>();
                previous.length = 30f;
                previous.leftSidewalkWidth = 0f;
                previous.rightSidewalkWidth = 0f;
                previous.verticalProfile = CreateProfile(
                    Key(0f, 0f, 10f, RoadVerticalTangentMode.Manual),
                    Key(30f, 3f, 10f, RoadVerticalTangentMode.Manual));
                previousObject.transform.rotation = Quaternion.Euler(0f, 35f, 0f);

                section.verticalProfile = CreateProfile(
                    Key(0f, 0f, 10f, RoadVerticalTangentMode.Manual),
                    Key(100f, 10f, 10f, RoadVerticalTangentMode.Manual));

                Assert.That(section.TryConnectStartTo(previous, out string reason), Is.True, reason);
                Assert.That(Mathf.Abs(section.transform.eulerAngles.x), Is.LessThan(0.001f));
                Assert.That(Mathf.Abs(section.transform.eulerAngles.z), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(section.StartConnector.Position, previous.EndConnector.Position),
                    Is.LessThan(0.002f));
                Assert.That(Vector3.Dot(section.StartConnector.Tangent, previous.EndConnector.Tangent),
                    Is.GreaterThan(0.999f));
            }
            finally
            {
                Object.DestroyImmediate(previousObject);
            }
        }

        [Test]
        public void TrySnapStartTo_RejectsGradeDiscontinuityWithoutMovingSection()
        {
            GameObject previousObject = new GameObject("Upstream grade mismatch road");
            try
            {
                RoadSection previous = previousObject.AddComponent<RoadSection>();
                previous.length = 30f;
                previous.leftSidewalkWidth = 0f;
                previous.rightSidewalkWidth = 0f;
                previous.verticalProfile = CreateProfile(
                    Key(0f, 0f, 8f, RoadVerticalTangentMode.Manual),
                    Key(30f, 2.4f, 8f, RoadVerticalTangentMode.Manual));
                section.verticalProfile = CreateProfile(
                    Key(0f, 0f, 4f, RoadVerticalTangentMode.Manual),
                    Key(100f, 4f, 4f, RoadVerticalTangentMode.Manual));
                section.transform.SetPositionAndRotation(new Vector3(8f, 12f, -6f),
                    Quaternion.Euler(0f, 20f, 0f));
                Vector3 originalPosition = section.transform.position;
                Quaternion originalRotation = section.transform.rotation;

                Assert.That(section.TrySnapStartTo(previous, out string reason), Is.False);

                Assert.That(reason, Does.Contain("Endpoint grades differ"));
                Assert.That(section.transform.position, Is.EqualTo(originalPosition));
                Assert.That(Quaternion.Angle(section.transform.rotation, originalRotation), Is.LessThan(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(previousObject);
            }
        }

        [Test]
        public void Rebuild_InvalidVerticalProfileKeepsPreviousGeneratedGeometry()
        {
            section.Rebuild();
            Transform previousRoot = section.transform.Find("__TramaGenerated");
            Mesh previousAsphalt = section.GetComponentsInChildren<MeshFilter>(true)
                .Select(filter => filter.sharedMesh)
                .First(mesh => mesh != null && mesh.name == "Asphalt");
            section.verticalProfile = CreateProfile(
                Key(0f, 0f, 0f, RoadVerticalTangentMode.Automatic),
                Key(100f, 30f, 0f, RoadVerticalTangentMode.Automatic));
            LogAssert.Expect(LogType.Warning,
                "Trama Roads kept the previous road geometry because rebuild validation failed: " +
                "Vertical profile segment 0 exceeds the technical maximum grade of 20%.");

            section.Rebuild();

            Assert.That(section.transform.Find("__TramaGenerated"), Is.SameAs(previousRoot));
            Assert.That(previousAsphalt, Is.Not.Null);
            Assert.That(section.GetComponentsInChildren<MeshFilter>(true)
                .Any(filter => filter.sharedMesh == previousAsphalt), Is.True);
        }

        [Test]
        public void RebuildOnDuplicatedSection_DoesNotDestroyMeshesStillOwnedByOriginal()
        {
            section.Rebuild();
            Mesh originalAsphalt = FindMesh("Asphalt");
            GameObject duplicateObject = Object.Instantiate(sectionObject);
            try
            {
                RoadSection duplicate = duplicateObject.GetComponent<RoadSection>();
                duplicate.length = 41f;

                duplicate.Rebuild();

                Assert.That(originalAsphalt, Is.Not.Null);
                Assert.That(FindMesh("Asphalt"), Is.SameAs(originalAsphalt));
                Assert.That(originalAsphalt.vertexCount, Is.GreaterThan(0));
                Assert.That(duplicate.GetComponentsInChildren<MeshFilter>(true)
                    .Single(filter => filter.name == "Asphalt").sharedMesh, Is.Not.SameAs(originalAsphalt));
            }
            finally
            {
                Object.DestroyImmediate(duplicateObject);
            }

            Assert.That(originalAsphalt, Is.Not.Null,
                "Destroying a rebuilt duplicate must not invalidate the original section's mesh.");
            Assert.That(FindMesh("Asphalt"), Is.SameAs(originalAsphalt));
        }

        [Test]
        public void Rebuild_SamplesFractionalVerticalKeysForSurfacesCurbsAndMarkings()
        {
            section.leftSidewalkWidth = 1f;
            section.rightSidewalkWidth = 0f;
            section.centerLine = CenterLineStyle.Solid;
            section.laneDividerLines = false;
            section.verticalProfile = CreateProfile(
                Key(0f, 0f, 0f, RoadVerticalTangentMode.Manual),
                Key(24.5f, 3f, 0f, RoadVerticalTangentMode.Manual),
                Key(100f, 3f, 0f, RoadVerticalTangentMode.Manual));

            section.Rebuild();

            Mesh asphalt = FindMesh("Asphalt");
            Mesh curb = FindMesh("Left curb");
            Mesh marking = FindMesh("Center line");
            Assert.That(asphalt, Is.Not.Null);
            Assert.That(curb, Is.Not.Null);
            Assert.That(marking, Is.Not.Null);
            Assert.That(asphalt.vertices.Any(vertex => Mathf.Abs(vertex.z - 24.5f) < 0.001f), Is.True);
            Assert.That(asphalt.vertices.Any(vertex => Mathf.Abs(vertex.y - 3f) < 0.001f &&
                                                        Mathf.Abs(vertex.z - 24.5f) < 0.001f), Is.True);
            Assert.That(curb.bounds.size.y, Is.GreaterThan(2.9f));
            Assert.That(marking.bounds.size.y, Is.GreaterThan(2.9f));
        }

        [Test]
        public void TryValidateForRebuild_RejectsTiltedTransformAndNonFiniteDimensions()
        {
            section.transform.rotation = Quaternion.Euler(2f, 0f, 0f);
            Assert.That(section.TryValidateForRebuild(out string tiltError, out _), Is.False);
            Assert.That(tiltError, Does.Contain("yaw-only"));

            section.transform.rotation = Quaternion.identity;
            section.length = float.NaN;
            Assert.That(section.TryValidateForRebuild(out string dimensionError, out _), Is.False);
            Assert.That(dimensionError, Does.Contain("finite"));
        }

        private static RoadVerticalProfile CreateProfile(params RoadVerticalKey[] keys)
        {
            return new RoadVerticalProfile { keys = new List<RoadVerticalKey>(keys) };
        }

        private static RoadVerticalKey Key(float station, float elevation, float gradePercent,
            RoadVerticalTangentMode tangentMode)
        {
            return new RoadVerticalKey
            {
                station = station,
                elevation = elevation,
                gradePercent = gradePercent,
                tangentMode = tangentMode
            };
        }

        private Mesh FindMesh(string name)
        {
            return section.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.gameObject.name == name)
                .Select(filter => filter.sharedMesh)
                .FirstOrDefault(mesh => mesh != null);
        }
    }
}
