using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TramaRoads;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadColliderPhysicsEditModeTests
    {
        private static readonly Vector3 TestOrigin = new Vector3(1000f, 0f, 1000f);
        private readonly List<GameObject> roadObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject roadObject in roadObjects)
            {
                if (roadObject != null)
                    Object.DestroyImmediate(roadObject);
            }
            roadObjects.Clear();
            Physics.SyncTransforms();
        }

        [Test]
        public void StraightRoad_RaycastsHitRoadAndBothSidewalksButNotVisualMarkingsOrSign()
        {
            RoadSection section = CreateSection("Straight collision test", TestOrigin, Quaternion.Euler(0f, 23f, 0f));
            section.length = 24f;
            section.laneCount = 2;
            section.laneWidth = 3f;
            section.leftSidewalkWidth = 2f;
            section.rightSidewalkWidth = 2f;
            section.centerLine = CenterLineStyle.Dashed;
            section.crosswalks.Add(new CrosswalkFeature { distance = 8f, depth = 2.5f });
            section.speedLimits.Add(new SpeedLimitFeature { kilometersPerHour = 40, distance = 12f });

            section.Rebuild();
            Physics.SyncTransforms();

            AssertRayHits(section.transform.TransformPoint(new Vector3(0f, 0f, 12f)), "Asphalt");
            AssertRayHits(section.transform.TransformPoint(new Vector3(-4f, 0f, 12f)), "Left sidewalk");
            AssertRayHits(section.transform.TransformPoint(new Vector3(4f, 0f, 12f)), "Right sidewalk");

            // These points are visually covered by a center dash and a crosswalk stripe.
            // The physical hit must remain on the underlying asphalt surface.
            AssertRayHits(section.transform.TransformPoint(new Vector3(0f, 0f, 1f)), "Asphalt");
            AssertRayHits(section.transform.TransformPoint(new Vector3(-2.5f, 0f, 9f)), "Asphalt");

            Transform generatedRoot = section.transform.Find("__TramaGenerated");
            Assert.That(generatedRoot, Is.Not.Null);
            Transform[] children = generatedRoot.GetComponentsInChildren<Transform>(true);
            GameObject[] markings = children
                .Where(item => item.name.StartsWith("Center dash") || item.name.StartsWith("Crosswalk 0"))
                .Select(item => item.gameObject)
                .ToArray();
            Assert.That(markings, Is.Not.Empty);
            Assert.That(markings.All(marking => marking.GetComponents<Collider>().Length == 0), Is.True,
                "Paint meshes must not receive road colliders.");

            Transform sign = children.Single(item => item.name == "Speed limit 0 (km/h)");
            Assert.That(sign.GetComponentsInChildren<Collider>(true), Is.Empty,
                "The visual speed sign must not receive a collider.");
            // The ray goes through the post's footprint; absent a sign collider it reaches the sidewalk.
            AssertRayHits(section.transform.TransformPoint(new Vector3(4f, 0f, 12f)), "Right sidewalk");
        }

        [Test]
        public void CircularCurve_RaycastsHitRoadAndBothCurvedSidewalks()
        {
            RoadSection section = CreateSection("Curved collision test", TestOrigin, Quaternion.Euler(0f, -17f, 0f));
            section.shape = RoadSectionShape.CircularCurve;
            section.curveRadius = 28f;
            section.curveAngleDegrees = -70f;
            section.laneCount = 2;
            section.laneWidth = 3f;
            section.leftSidewalkWidth = 2f;
            section.rightSidewalkWidth = 2f;

            section.Rebuild();
            Physics.SyncTransforms();

            float distance = section.PathLength * 0.43f;
            Vector3 center = GetCurveCenter(section, distance);
            Quaternion frameRotation = Quaternion.Euler(0f,
                section.curveAngleDegrees * (distance / section.PathLength), 0f);
            Vector3 right = frameRotation * Vector3.right;

            AssertRayHits(section.transform.TransformPoint(center), "Asphalt");
            AssertRayHits(section.transform.TransformPoint(center + right * -4f), "Left sidewalk");
            AssertRayHits(section.transform.TransformPoint(center + right * 4f), "Right sidewalk");
        }

        [Test]
        public void ConnectedCurveAndStraight_RaycastRemainsContinuousAcrossTheirJoin()
        {
            RoadSection curve = CreateSection("Connected curve", TestOrigin, Quaternion.Euler(0f, 31f, 0f));
            curve.shape = RoadSectionShape.CircularCurve;
            curve.curveRadius = 30f;
            curve.curveAngleDegrees = 52f;
            curve.laneCount = 2;
            curve.laneWidth = 3f;
            curve.leftSidewalkWidth = 0f;
            curve.rightSidewalkWidth = 0f;

            RoadSection straight = CreateSection("Connected straight", TestOrigin, Quaternion.identity);
            straight.shape = RoadSectionShape.Straight;
            straight.length = 12f;
            straight.laneCount = 2;
            straight.laneWidth = 3f;
            straight.leftSidewalkWidth = 0f;
            straight.rightSidewalkWidth = 0f;

            Assert.That(straight.TryConnectStartTo(curve, out string reason), Is.True, reason);
            curve.Rebuild();
            Physics.SyncTransforms();

            Assert.That(straight.ConnectedFrom, Is.SameAs(curve));
            RoadConnector end = curve.EndConnector;
            Assert.That(Vector3.Distance(straight.StartConnector.Position, end.Position), Is.LessThan(0.001f));

            foreach (float offset in new[] { -0.4f, -0.1f, 0.1f, 0.4f })
            {
                Vector3 point = end.Position + end.OutwardDirection * offset;
                AssertRayHits(point, "Asphalt");
            }
        }

        private RoadSection CreateSection(string name, Vector3 position, Quaternion rotation)
        {
            var roadObject = new GameObject(name);
            roadObjects.Add(roadObject);
            roadObject.transform.SetPositionAndRotation(position, rotation);

            RoadSection section = roadObject.AddComponent<RoadSection>();
            section.length = 24f;
            section.laneCount = 2;
            section.laneWidth = 3f;
            section.leftSidewalkWidth = 2f;
            section.rightSidewalkWidth = 2f;
            roadObject.AddComponent<RoadColliderSettings>();
            return section;
        }

        private static Vector3 GetCurveCenter(RoadSection section, float distance)
        {
            float angle = section.curveAngleDegrees * Mathf.Deg2Rad;
            float progress = Mathf.Clamp01(distance / section.PathLength);
            float absoluteAngle = Mathf.Abs(angle) * progress;
            float direction = Mathf.Sign(angle);
            float radius = section.EffectiveCurveRadius;
            return new Vector3(
                direction * radius * (1f - Mathf.Cos(absoluteAngle)),
                0f,
                radius * Mathf.Sin(absoluteAngle));
        }

        private static void AssertRayHits(Vector3 surfacePoint, string expectedObjectName)
        {
            Ray ray = new Ray(surfacePoint + Vector3.up * 3f, Vector3.down);
            bool didHit = Physics.Raycast(ray, out RaycastHit hit, 6f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            Assert.That(didHit, Is.True, "Expected ray to hit " + expectedObjectName + " near " + surfacePoint + ".");
            Assert.That(hit.collider, Is.Not.Null);
            Assert.That(hit.collider.gameObject.name, Is.EqualTo(expectedObjectName));
        }
    }
}
