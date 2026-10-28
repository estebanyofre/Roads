using System.Linq;
using NUnit.Framework;
using TramaRoads;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadSpeedLimitEditModeTests
    {
        private GameObject sectionObject;
        private RoadSection section;

        [SetUp]
        public void SetUp()
        {
            sectionObject = new GameObject("Road speed-limit edit mode test");
            section = sectionObject.AddComponent<RoadSection>();
            section.length = 30f;
            section.laneCount = 2;
            section.laneWidth = 3f;
            section.leftSidewalkWidth = 0f;
            section.rightSidewalkWidth = 0f;
            section.centerLine = CenterLineStyle.None;
            section.laneDividerLines = false;
        }

        [TearDown]
        public void TearDown()
        {
            if (sectionObject != null)
                Object.DestroyImmediate(sectionObject);
        }

        [Test]
        public void Rebuild_LegacyFeatureDefaultsToRoundSignWithReadableGeometricDigits()
        {
            var speed = new SpeedLimitFeature { kilometersPerHour = 135, distance = 12f };
            section.speedLimits.Add(speed);

            section.Rebuild();

            Transform sign = Find("Speed limit 0 (km/h)");
            Assert.That(sign, Is.Not.Null);
            Assert.That(speed.signEnabled, Is.True,
                "A feature saved before the new controls should keep its roadside sign.");
            Assert.That(speed.roadMarkingEnabled, Is.False);
            Mesh plate = FindMesh(sign, "Red border");
            Mesh face = FindMesh(sign, "White face");
            Assert.That(plate.bounds.size.x, Is.EqualTo(speed.signDiameter).Within(0.003f));
            Assert.That(plate.bounds.size.y, Is.EqualTo(speed.signDiameter).Within(0.003f));
            Assert.That(plate.bounds.size.x, Is.EqualTo(plate.bounds.size.y).Within(0.003f),
                "The sign backing should be circular in its upright plane.");
            Assert.That(face.bounds.size.x, Is.EqualTo(speed.signDiameter * 0.82f).Within(0.003f));
            Assert.That(FindDigitFilters(sign).Length, Is.EqualTo(3),
                "The geometric stroke font should generate every digit in an arbitrary value.");
            Assert.That(FindDigitFilters(sign).All(filter => filter.sharedMesh.vertexCount > 0), Is.True);
            foreach (Vector3 normal in FindDigitFilters(sign).SelectMany(filter => filter.sharedMesh.normals))
                Assert.That(normal.z, Is.LessThan(-0.99f),
                    "The sign glyphs should face outward from the white face.");
        }

        [Test]
        public void Rebuild_CurvedGlyphsUseContinuousSampledStrokesForRoundedAndDiagonalDigits()
        {
            section.speedLimits.Add(new SpeedLimitFeature
            {
                kilometersPerHour = 236890,
                distance = 12f
            });

            section.Rebuild();

            Transform sign = Find("Speed limit 0 (km/h)");
            MeshFilter[] digits = FindDigitFilters(sign);
            Assert.That(digits, Has.Length.EqualTo(6));
            foreach (MeshFilter digit in digits.Where(filter => filter.name != "Digit 0"))
                Assert.That(digit.sharedMesh.vertexCount, Is.GreaterThan(64),
                    "Curved strokes should be sampled into smooth quad strips rather than block segments.");
            Mesh zero = digits.Single(filter => filter.name == "Digit 0").sharedMesh;
            Assert.That(zero.vertexCount, Is.EqualTo(64),
                "Zero should use a continuous closed oval contour.");
            Assert.That(zero.triangles.Length, Is.GreaterThan(0));
        }

        [Test]
        public void Rebuild_SmallRoundSignScalesPlateDepthAndKeepsFaceAndGlyphsInFront()
        {
            section.speedLimits.Add(new SpeedLimitFeature
            {
                kilometersPerHour = 20,
                distance = 12f,
                signDiameter = 0.4f
            });

            section.Rebuild();

            Transform sign = Find("Speed limit 0 (km/h)");
            Mesh plate = FindMesh(sign, "Red border");
            Mesh face = FindMesh(sign, "White face");
            Mesh digit = FindDigitFilters(sign).First().sharedMesh;
            Assert.That(plate.bounds.size.z, Is.EqualTo(0.036f).Within(0.001f));
            Assert.That(face.bounds.center.z, Is.LessThan(plate.bounds.min.z),
                "The white face should sit in front of the scaled red backing at every sign size.");
            Assert.That(digit.bounds.center.z, Is.LessThan(face.bounds.center.z),
                "The number should sit visibly in front of the white face.");
        }

        [Test]
        public void Rebuild_RoadMarkingCanAppearWithOrWithoutTheSignAndFitsSelectedLane()
        {
            var speed = new SpeedLimitFeature
            {
                kilometersPerHour = 30,
                distance = 14f,
                signEnabled = false,
                roadMarkingEnabled = true,
                laneIndex = 1,
                markingDiameter = 1.6f,
                markingDirection = RoadTravelDirection.DecreasingStation
            };
            section.speedLimits.Add(speed);
            Assert.That(section.TryValidateForRebuild(out string validationError, out _), Is.True, validationError);

            section.Rebuild();

            Assert.That(Find("Speed limit 0 (km/h)"), Is.Null);
            Transform marking = Find("Speed marking 0 (km/h)");
            Assert.That(marking, Is.Not.Null);
            Mesh circle = FindMesh(marking, "Circle");
            Assert.That(circle.vertexCount, Is.EqualTo(96));
            Assert.That(circle.bounds.size.x, Is.EqualTo(speed.markingDiameter).Within(0.01f));
            Assert.That(circle.bounds.size.z, Is.EqualTo(speed.markingDiameter).Within(0.01f));
            Assert.That(circle.bounds.center.x, Is.EqualTo(1.5f).Within(0.01f),
                "Lane 1 is measured from the left edge in the increasing-station frame.");

            MeshFilter[] digits = FindDigitFilters(marking);
            Assert.That(digits, Has.Length.EqualTo(2));
            foreach (Vector3 normal in digits.SelectMany(filter => filter.sharedMesh.normals))
                Assert.That(normal.y, Is.GreaterThan(0.99f),
                    "The pavement glyphs should face upward on a flat section.");
            float firstDigitStation = digits[0].sharedMesh.vertices.Take(4).Average(vertex => vertex.z);
            Assert.That(firstDigitStation, Is.LessThan(speed.distance),
                "A decreasing-station marking should face its top toward the approaching traffic.");

            speed.signEnabled = true;
            section.Rebuild();
            Assert.That(Find("Speed limit 0 (km/h)"), Is.Not.Null);
            Assert.That(Find("Speed marking 0 (km/h)"), Is.Not.Null);
        }

        [Test]
        public void TryValidateForRebuild_RejectsMarkingsOutsideLaneOrOverlappingRoadFeatures()
        {
            SpeedLimitFeature speed = AddRoadMarking();
            speed.laneIndex = 2;
            Assert.That(section.TryValidateForRebuild(out string laneError, out _), Is.False);
            Assert.That(laneError, Does.Contain("lane index"));

            speed.laneIndex = 1;
            speed.markingDiameter = 3f;
            Assert.That(section.TryValidateForRebuild(out string widthError, out _), Is.False);
            Assert.That(widthError, Does.Contain("fit inside its lane"));

            speed.markingDiameter = 1.6f;
            section.crosswalks.Add(new CrosswalkFeature { distance = 14f, depth = 2f });
            Assert.That(section.TryValidateForRebuild(out string crossingError, out _), Is.False);
            Assert.That(crossingError, Does.Contain("overlaps a crosswalk"));

            section.crosswalks.Clear();
            section.laneCount = 3;
            speed.laneIndex = 1;
            section.centerLine = CenterLineStyle.Solid;
            Assert.That(section.TryValidateForRebuild(out string centerLineError, out _), Is.False);
            Assert.That(centerLineError, Does.Contain("central line"));
        }

        [Test]
        public void Rebuild_CurvedGradedRoadMarkingAndLeftSignFollowEvaluatedPath()
        {
            section.shape = RoadSectionShape.CircularCurve;
            section.curveRadius = 24f;
            section.curveAngleDegrees = 52f;
            float station = section.PathLength * 0.5f;
            section.verticalProfile.keys.Add(new RoadVerticalKey
            {
                station = 0f,
                elevation = 0f,
                tangentMode = RoadVerticalTangentMode.Manual,
                gradePercent = 4f
            });
            section.verticalProfile.keys.Add(new RoadVerticalKey
            {
                station = section.PathLength,
                elevation = section.PathLength * 0.04f,
                tangentMode = RoadVerticalTangentMode.Manual,
                gradePercent = 4f
            });
            var speed = new SpeedLimitFeature
            {
                kilometersPerHour = 80,
                distance = station,
                signSide = RoadSectionSide.Left,
                roadMarkingEnabled = true,
                laneIndex = 0
            };
            section.speedLimits.Add(speed);
            Assert.That(section.TryValidateForRebuild(out string validationError, out _), Is.True, validationError);

            section.Rebuild();

            RoadPathSample sample = section.EvaluatePath(station);
            Transform sign = Find("Speed limit 0 (km/h)");
            Vector3 expectedSignCenter = sample.Position + sample.Lateral *
                (-section.RoadWidth * 0.5f - 0.6f);
            Assert.That(Vector3.Distance(sign.position, expectedSignCenter), Is.LessThan(0.01f));
            Vector3 expectedSignForward = -sample.Tangent;
            expectedSignForward.y = 0f;
            Assert.That(Vector3.Dot(sign.forward, expectedSignForward.normalized),
                Is.GreaterThan(0.99f), "The left sign should face traffic moving toward decreasing station.");

            Mesh circle = FindMesh(Find("Speed marking 0 (km/h)"), "Circle");
            Assert.That(circle.bounds.size.y, Is.GreaterThan(0.03f),
                "The pavement circle should sample the road's grade rather than stay level in world space.");
            Assert.That(circle.vertexCount, Is.EqualTo(96));
        }

        [Test]
        public void EditorJsonRoundTrip_PreservesPerInstanceSignAndMarkingSettings()
        {
            section.speedLimits.Add(new SpeedLimitFeature
            {
                enabled = true,
                kilometersPerHour = 70,
                distance = 17f,
                signEnabled = false,
                roadMarkingEnabled = true,
                signSide = RoadSectionSide.Left,
                signDiameter = 1.1f,
                signCenterHeight = 2.6f,
                laneIndex = 1,
                markingDirection = RoadTravelDirection.DecreasingStation,
                markingDiameter = 1.8f
            });
            string json = EditorJsonUtility.ToJson(section);
            var restoredObject = new GameObject("Restored road speed-limit test");
            try
            {
                RoadSection restored = restoredObject.AddComponent<RoadSection>();
                EditorJsonUtility.FromJsonOverwrite(json, restored);
                SpeedLimitFeature restoredSpeed = restored.speedLimits.Single();
                Assert.That(restoredSpeed.signEnabled, Is.False);
                Assert.That(restoredSpeed.roadMarkingEnabled, Is.True);
                Assert.That(restoredSpeed.signSide, Is.EqualTo(RoadSectionSide.Left));
                Assert.That(restoredSpeed.signDiameter, Is.EqualTo(1.1f).Within(0.001f));
                Assert.That(restoredSpeed.signCenterHeight, Is.EqualTo(2.6f).Within(0.001f));
                Assert.That(restoredSpeed.laneIndex, Is.EqualTo(1));
                Assert.That(restoredSpeed.markingDirection, Is.EqualTo(RoadTravelDirection.DecreasingStation));
                Assert.That(restoredSpeed.markingDiameter, Is.EqualTo(1.8f).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(restoredObject);
            }
        }

        [Test]
        public void EditorJsonRoundTrip_OldSpeedLimitDataKeepsItsRoadsideSign()
        {
            section.speedLimits.Add(new SpeedLimitFeature
            {
                enabled = true,
                kilometersPerHour = 40,
                distance = 12f
            });
            string oldRoadData = EditorJsonUtility.ToJson(section);
            foreach (string property in new[]
                     {
                         "serializationVersion", "signEnabled", "roadMarkingEnabled", "signSide",
                         "signDiameter", "signCenterHeight", "laneIndex", "markingDirection", "markingDiameter"
                     })
                oldRoadData = RemoveSerializedProperty(oldRoadData, property);

            var restoredObject = new GameObject("Restored legacy speed-limit test");
            try
            {
                RoadSection restored = restoredObject.AddComponent<RoadSection>();
                EditorJsonUtility.FromJsonOverwrite(oldRoadData, restored);

                Assert.That(restored.speedLimits, Has.Count.EqualTo(1));
                Assert.That(restored.speedLimits[0].enabled, Is.True);
                Assert.That(restored.speedLimits[0].kilometersPerHour, Is.EqualTo(40));
                Assert.That(restored.speedLimits[0].distance, Is.EqualTo(12f).Within(0.001f));
                Assert.That(restored.speedLimits[0].signEnabled, Is.True);
                Assert.That(restored.speedLimits[0].roadMarkingEnabled, Is.False);
                restored.Rebuild();
                Assert.That(restored.GetComponentsInChildren<Transform>(true)
                    .Any(item => item.name == "Speed limit 0 (km/h)"), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(restoredObject);
            }
        }

        private SpeedLimitFeature AddRoadMarking()
        {
            var speed = new SpeedLimitFeature
            {
                distance = 14f,
                signEnabled = false,
                roadMarkingEnabled = true,
                laneIndex = 1,
                markingDiameter = 1.6f
            };
            section.speedLimits.Add(speed);
            return speed;
        }

        [Test]
        public void VariableProfilePlacesSpeedMarkingAndSignAtActualLaneAndShoulder()
        {
            section.crossSection.keys.Add(new RoadCrossSectionKey { station = 0, laneWidth = 4, rightShoulder = 2 });
            section.crossSection.keys.Add(new RoadCrossSectionKey { station = 30, laneWidth = 4, rightShoulder = 2 });
            section.speedLimits.Add(new SpeedLimitFeature
            {
                distance = 14, roadMarkingEnabled = true, signEnabled = true, laneIndex = 1,
                signSide = RoadSectionSide.Right, markingDiameter = 1.6f
            });
            Assert.That(section.TryRebuild(out string error), Is.True, error);
            var circle = FindMesh(Find("Speed marking 0 (km/h)"), "Circle");
            Assert.That(circle.bounds.center.x, Is.EqualTo(2f).Within(0.01f));
            Assert.That(circle.bounds.size.x, Is.EqualTo(1.6f).Within(0.01f));
            Assert.That(Find("Speed limit 0 (km/h)").localPosition.x, Is.GreaterThan(6f));
        }

        [Test]
        public void VariableProfileRejectsSpeedMarkingWiderThanLocalLane()
        {
            section.laneWidth = 4;
            section.crossSection.keys.Add(new RoadCrossSectionKey { station = 0, laneWidth = 4 });
            section.crossSection.keys.Add(new RoadCrossSectionKey { station = 14, laneWidth = 2 });
            section.crossSection.keys.Add(new RoadCrossSectionKey { station = 30, laneWidth = 4 });
            section.speedLimits.Add(new SpeedLimitFeature
            {
                distance = 14, roadMarkingEnabled = true, signEnabled = false, laneIndex = 1, markingDiameter = 2.2f
            });
            Assert.That(section.TryValidateForRebuild(out string error, out _), Is.False);
            Assert.That(error, Does.Contain("fit inside its lane"));
        }

        [Test]
        public void VariableProfileRejectsSpeedMarkingTooCloseToActualCenterLine()
        {
            section.centerLine = CenterLineStyle.DoubleSolid;
            section.crossSection.keys.Add(new RoadCrossSectionKey { station = 0, laneWidth = 2 });
            section.speedLimits.Add(new SpeedLimitFeature
            {
                distance = 14, roadMarkingEnabled = true, signEnabled = false, laneIndex = 1, markingDiameter = 1.8f
            });
            Assert.That(section.TryValidateForRebuild(out string error, out _), Is.False);
            Assert.That(error, Does.Contain("central line"));
        }

        private Transform Find(string name)
        {
            return section.GetComponentsInChildren<Transform>(true)
                .SingleOrDefault(item => item.name == name);
        }

        private static Mesh FindMesh(Transform parent, string name)
        {
            return parent.GetComponentsInChildren<MeshFilter>(true)
                .Single(filter => filter.name == name).sharedMesh;
        }

        private static MeshFilter[] FindDigitFilters(Transform parent)
        {
            return parent.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.name.StartsWith("Digit "))
                .ToArray();
        }

        private static string RemoveSerializedProperty(string json, string propertyName)
        {
            string key = "\"" + propertyName + "\":";
            int start = json.IndexOf(key, System.StringComparison.Ordinal);
            if (start < 0)
                return json;

            int valueStart = start + key.Length;
            int comma = json.IndexOf(',', valueStart);
            int close = json.IndexOf('}', valueStart);
            int end = comma >= 0 && (close < 0 || comma < close) ? comma : close;
            if (end < 0)
                return json;

            if (json[end] == ',')
            {
                end++;
            }
            else if (start > 0 && json[start - 1] == ',')
            {
                start--;
            }

            return json.Remove(start, end - start);
        }
    }
}
