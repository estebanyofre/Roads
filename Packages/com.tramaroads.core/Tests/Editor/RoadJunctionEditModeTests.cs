using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TramaRoads;
using TramaRoads.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadJunctionEditModeTests
    {
        private const float InclinedTestMouthDistance = 5.5f; // 3 m half-road + 2.5 m shared corner radius.
        private readonly List<GameObject> createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            foreach (GameObject item in createdObjects)
            {
                if (item != null)
                    Object.DestroyImmediate(item);
            }
            createdObjects.Clear();
        }

        [Test]
        public void Geometry_CrossProducesProfileDerivedMouthsAndUpwardTriangulatedSurface()
        {
            var profiles = new[]
            {
                Profile(RoadJunctionDirection.West, 4),
                Profile(RoadJunctionDirection.North, 2),
                Profile(RoadJunctionDirection.East, 2),
                Profile(RoadJunctionDirection.South, 2)
            };

            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, profiles, 2f,
                out RoadJunctionGeometryData geometry, out string reason), Is.True, reason);

            Assert.That(geometry.Accesses.Select(access => access.Direction),
                Is.EqualTo(new[]
                {
                    RoadJunctionDirection.West,
                    RoadJunctionDirection.North,
                    RoadJunctionDirection.East,
                    RoadJunctionDirection.South
                }));
            Assert.That(geometry.Accesses[0].MouthLocalPosition, Is.EqualTo(new Vector3(-5f, 0f, 0f)));
            Assert.That(geometry.Accesses[1].MouthLocalPosition, Is.EqualTo(new Vector3(0f, 0f, 8f)));
            Assert.That(geometry.Accesses[2].MouthLocalPosition, Is.EqualTo(new Vector3(5f, 0f, 0f)));
            Assert.That(geometry.Accesses[3].MouthLocalPosition, Is.EqualTo(new Vector3(0f, 0f, -8f)));
            Assert.That(geometry.Asphalt.IsEmpty, Is.False);
            Assert.That(geometry.Asphalt.Vertices.Length, Is.GreaterThan(20));
            Assert.That(geometry.Asphalt.Triangles.Length % 3, Is.Zero);
            Assert.That(geometry.Asphalt.Uv.Length, Is.EqualTo(geometry.Asphalt.Vertices.Length));

            Vector3[] vertices = geometry.Asphalt.Vertices;
            int[] triangles = geometry.Asphalt.Triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 b = vertices[triangles[i + 1]];
                Vector3 c = vertices[triangles[i + 2]];
                Assert.That(Vector3.Cross(b - a, c - a).y, Is.GreaterThan(0f));
            }
            Bounds bounds = BoundsOf(vertices);
            Assert.That(bounds.min.x, Is.EqualTo(-5f).Within(0.001f));
            Assert.That(bounds.max.x, Is.EqualTo(5f).Within(0.001f));
            Assert.That(bounds.min.z, Is.EqualTo(-8f).Within(0.001f));
            Assert.That(bounds.max.z, Is.EqualTo(8f).Within(0.001f));
        }

        [Test]
        public void Geometry_RoundedReturnsShareFineArcContoursAndExclusiveCurbBand()
        {
            RoadJunctionAccessProfile[] profiles =
            {
                Profile(RoadJunctionDirection.North, 2, sidewalk: 1f),
                Profile(RoadJunctionDirection.East, 2, sidewalk: 1f),
                Profile(RoadJunctionDirection.South, 2, sidewalk: 1f),
                Profile(RoadJunctionDirection.West, 2, sidewalk: 1f)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, profiles, 2f,
                out RoadJunctionGeometryData geometry, out string reason), Is.True, reason);

            Vector2 cornerCenter = new Vector2(5f, 5f);
            List<Vector2> roadArc = GetArcVertices(geometry.Asphalt, 0f, cornerCenter, 2f);
            List<Vector2> curbRoadArc = GetArcVertices(geometry.Curbs, 0.12f, cornerCenter, 2f);
            List<Vector2> curbWalkArc = GetArcVertices(geometry.Curbs, 0.12f, cornerCenter, 1.84f);
            List<Vector2> sidewalkArc = GetArcVertices(geometry.Sidewalks, 0.12f, cornerCenter, 1.84f);

            Assert.That(roadArc.Count, Is.GreaterThanOrEqualTo(30), "The corner should be represented by a fine circular return.");
            Assert.That(CountSharedPoints(roadArc, curbRoadArc, 0.00001f), Is.GreaterThanOrEqualTo(30),
                "The asphalt edge and curb inner edge must reuse the same arc contour.");
            Assert.That(CountSharedPoints(curbWalkArc, sidewalkArc, 0.00001f), Is.GreaterThanOrEqualTo(30),
                "The curb outer edge and sidewalk edge must meet without a gap.");

            Vector2 roadSample = PointOnCornerCircle(cornerCenter, 2.05f);
            Vector2 curbSample = PointOnCornerCircle(cornerCenter, 1.92f);
            Vector2 walkSample = PointOnCornerCircle(cornerCenter, 1.72f);
            Assert.That(CountTopTrianglesContaining(geometry.Asphalt, roadSample, 0f), Is.EqualTo(1));
            Assert.That(CountTopTrianglesContaining(geometry.Curbs, roadSample, 0.12f), Is.Zero);
            Assert.That(CountTopTrianglesContaining(geometry.Curbs, curbSample, 0.12f), Is.EqualTo(1));
            Assert.That(CountTopTrianglesContaining(geometry.Sidewalks, curbSample, 0.12f), Is.Zero);
            Assert.That(CountTopTrianglesContaining(geometry.Sidewalks, walkSample, 0.12f), Is.EqualTo(1));

            AssertValidMeshData(geometry.Asphalt, requireUpward: true);
            AssertValidMeshData(geometry.Sidewalks, requireUpward: true);
            AssertValidMeshData(geometry.Curbs, requireUpward: false);
        }

        [Test]
        public void Geometry_AsymmetricCornerRadiiJoinCurvedCurbToStraightMouthBand()
        {
            RoadJunctionAccessProfile[] profiles =
            {
                RoundedProfile(RoadJunctionDirection.North, 1f),
                RoundedProfile(RoadJunctionDirection.East, 3f),
                RoundedProfile(RoadJunctionDirection.South, 2f),
                RoundedProfile(RoadJunctionDirection.West, 1.5f)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, profiles, 2f,
                out RoadJunctionGeometryData geometry, out string reason), Is.True, reason);

            Assert.That(geometry.Accesses[1].MouthDistance, Is.EqualTo(5f).Within(0.001f));
            Vector2 curveToStraightSample = new Vector2(4.53f, 3.071f);
            Assert.That(CountTopTrianglesContaining(geometry.Curbs, curveToStraightSample, 0.12f), Is.EqualTo(1),
                "The 1 m return must continue as the exclusive curb band up to the 5 m connector mouth.");
            Vector2 mouthOuterEdge = new Vector2(5f, 4f);
            Assert.That(ContainsProjectedPoint(geometry.Sidewalks, mouthOuterEdge), Is.True,
                "The outer sidewalk profile at the mouth must remain unchanged.");
            AssertValidMeshData(geometry.Curbs, requireUpward: false);

            RoadJunctionAccessProfile[] insufficientCornerWalk =
            {
                RoundedProfile(RoadJunctionDirection.North, 3f, 2.9f),
                RoundedProfile(RoadJunctionDirection.East, 3f, 2.9f),
                RoundedProfile(RoadJunctionDirection.South, 3f, 2.9f),
                RoundedProfile(RoadJunctionDirection.West, 3f, 2.9f)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, insufficientCornerWalk, 3f,
                out _, out string sidewalkReason), Is.False);
            Assert.That(sidewalkReason, Does.Contain("sidewalk corner radius"));
        }

        [Test]
        public void Geometry_ThinSidewalkIsConsumedByCurbAndTooSmallRoundedReturnIsRejected()
        {
            RoadJunctionAccessProfile[] thinSidewalks =
            {
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.North, 2f, 0.1f),
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.East, 2f, 0.1f),
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.South, 2f, 0.1f),
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.West, 2f, 0.1f)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, thinSidewalks, 2f,
                out RoadJunctionGeometryData thinGeometry, out string reason), Is.True, reason);
            Assert.That(thinGeometry.Sidewalks.IsEmpty, Is.True,
                "A 0.1 m sidewalk is fully used by its 0.1 m exclusive curb band.");
            Assert.That(thinGeometry.Curbs.IsEmpty, Is.False);

            RoadJunctionAccessProfile[] undersizedReturns =
            {
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.North, 0.05f, 0.1f),
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.East, 0.05f, 0.1f),
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.South, 0.05f, 0.1f),
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.West, 0.05f, 0.1f)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, undersizedReturns, 0.05f,
                out _, out string cornerReason), Is.False);
            Assert.That(cornerReason, Does.Contain("exclusive curb band"));
        }

        [Test]
        public void Geometry_TeeBuildsThreeExactMouthsAndAccessMarkings()
        {
            RoadJunctionAccessProfile[] profiles =
            {
                Profile(RoadJunctionDirection.South, 2, sidewalk: 2f, crosswalk: true, stopLine: true),
                Profile(RoadJunctionDirection.East, 2, sidewalk: 2f, crosswalk: true, stopLine: true),
                Profile(RoadJunctionDirection.North, 2, sidewalk: 2f, crosswalk: false, stopLine: false)
            };

            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Tee, profiles, 2f,
                out RoadJunctionGeometryData geometry, out string reason), Is.True, reason);

            Assert.That(geometry.Accesses[0].MouthLocalPosition, Is.EqualTo(new Vector3(0f, 0f, -5f)));
            Assert.That(geometry.Accesses[1].MouthLocalPosition, Is.EqualTo(new Vector3(5f, 0f, 0f)));
            Assert.That(geometry.Accesses[2].MouthLocalPosition, Is.EqualTo(new Vector3(0f, 0f, 5f)));
            Assert.That(geometry.Sidewalks.IsEmpty, Is.False);
            Assert.That(geometry.Curbs.IsEmpty, Is.False);
            Assert.That(geometry.Crosswalks.IsEmpty, Is.False);
            Assert.That(geometry.StopLines.IsEmpty, Is.False);
            Assert.That(geometry.EffectiveCornerRadius, Is.EqualTo(2f).Within(0.001f));
        }

        [Test]
        public void Geometry_SidewalkReturnRadiusCanBeConfiguredIndependentlyFromRoadCurb()
        {
            RoadJunctionAccessProfile[] profiles =
            {
                Profile(RoadJunctionDirection.North, 2, sidewalk: 2f),
                Profile(RoadJunctionDirection.East, 2, sidewalk: 2f),
                Profile(RoadJunctionDirection.South, 2, sidewalk: 2f),
                Profile(RoadJunctionDirection.West, 2, sidewalk: 2f)
            };

            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, profiles, 2f,
                out RoadJunctionGeometryData automatic, out string autoReason), Is.True, autoReason);
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, profiles, 2f, 1f,
                out RoadJunctionGeometryData custom, out string customReason), Is.True, customReason);

            Assert.That(custom.EffectiveCornerRadius, Is.EqualTo(2f).Within(0.001f));
            Assert.That(custom.EffectiveSidewalkCornerRadius, Is.EqualTo(1f).Within(0.001f));
            Assert.That(ContainsProjectedPoint(automatic.Sidewalks, new Vector2(4.5f, 4.5f)), Is.True);
            Assert.That(ContainsProjectedPoint(custom.Sidewalks, new Vector2(4.5f, 4.5f)), Is.False);
            Assert.That(custom.Accesses[0].MouthDistance, Is.EqualTo(6f).Within(0.001f),
                "The explicit inner return needs one extra metre so its smooth bridge reaches the full connector profile.");
            Vector2 customNorthMouth = LateralBoundsAtMouth(custom.Sidewalks,
                custom.Accesses[0].MouthLocalPosition, RoadJunctionDirection.North);
            Assert.That(customNorthMouth.x, Is.EqualTo(-5f).Within(0.001f));
            Assert.That(customNorthMouth.y, Is.EqualTo(5f).Within(0.001f),
                "A circular sidewalk override must preserve the full sidewalk width at the mouth.");
        }

        [Test]
        public void Geometry_CustomReturnBridgeKeepsNarrowSidewalkBandContinuousToMouth()
        {
            RoadJunctionAccessProfile[] profiles =
            {
                Profile(RoadJunctionDirection.North, 2, sidewalk: 0.3f, sidewalkCornerRadius: 1f),
                Profile(RoadJunctionDirection.East, 2, sidewalk: 0.3f, sidewalkCornerRadius: 1f),
                Profile(RoadJunctionDirection.South, 2, sidewalk: 0.3f, sidewalkCornerRadius: 1f),
                Profile(RoadJunctionDirection.West, 2, sidewalk: 0.3f, sidewalkCornerRadius: 1f)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, profiles, 3f,
                out RoadJunctionGeometryData geometry, out string reason), Is.True, reason);

            Assert.That(geometry.Accesses.All(access => Mathf.Abs(access.MouthDistance - 7.7f) <= 0.001f), Is.True,
                "The extended bridge must still reach each unchanged connector mouth.");
            Vector2 bridgeSidewalkSample = new Vector2(6.31f, 4.23f);
            Assert.That(CountTopTrianglesContaining(geometry.Sidewalks, bridgeSidewalkSample, 0.12f), Is.EqualTo(1),
                "The rounded return must fill the continuous sidewalk band between the 0.3 m arm and its bridge.");
            Vector2 northMouthBounds = LateralBoundsAtMouth(geometry.Sidewalks,
                geometry.Accesses[0].MouthLocalPosition, RoadJunctionDirection.North);
            Assert.That(northMouthBounds.x, Is.EqualTo(-3.3f).Within(0.001f));
            Assert.That(northMouthBounds.y, Is.EqualTo(3.3f).Within(0.001f),
                "The sidewalk's outer profile must remain present at the exact mouth.");
            AssertValidMeshData(geometry.Sidewalks, requireUpward: true);
        }

        [Test]
        public void Geometry_AsymmetricAutomaticReturnsShareCurbsAndPreserveBothMouthWidths()
        {
            RoadJunctionAccessProfile[] profiles =
            {
                new RoadJunctionAccessProfile(RoadJunctionDirection.North, 2, 3f, 1f, 0.3f, 3f),
                new RoadJunctionAccessProfile(RoadJunctionDirection.East, 2, 3f, 0.4f, 1f, 3f),
                new RoadJunctionAccessProfile(RoadJunctionDirection.South, 2, 3f, 1f, 1f, 3f),
                new RoadJunctionAccessProfile(RoadJunctionDirection.West, 2, 3f, 1f, 1f, 3f)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, profiles, 3f,
                out RoadJunctionGeometryData geometry, out string reason), Is.True, reason);

            Assert.That(geometry.Accesses[0].MouthDistance, Is.EqualTo(6f).Within(0.001f));
            Assert.That(geometry.Accesses[1].MouthDistance, Is.EqualTo(6f).Within(0.001f));
            Vector2 northBounds = LateralBoundsAtMouth(geometry.Sidewalks,
                geometry.Accesses[0].MouthLocalPosition, RoadJunctionDirection.North);
            Vector2 eastBounds = LateralBoundsAtMouth(geometry.Sidewalks,
                geometry.Accesses[1].MouthLocalPosition, RoadJunctionDirection.East);
            Assert.That(northBounds.y, Is.EqualTo(3.3f).Within(0.001f));
            Assert.That(eastBounds.x, Is.EqualTo(-3.4f).Within(0.001f));

            List<Vector2> curbInner = GetEllipseArcVertices(geometry.Curbs, 0.12f,
                new Vector2(6f, 6f), 2.84f, 2.84f);
            List<Vector2> sidewalkInner = GetEllipseArcVertices(geometry.Sidewalks, 0.12f,
                new Vector2(6f, 6f), 2.84f, 2.84f);
            Assert.That(CountSharedPoints(curbInner, sidewalkInner, 0.00001f), Is.GreaterThanOrEqualTo(25),
                "The asymmetric curb and sidewalk contours must use identical ellipse vertices.");
            List<Vector2> sidewalkReturn = GetEllipseArcVertices(geometry.Sidewalks, 0.12f,
                new Vector2(6f, 6f), 2.7f, 2.6f);
            Assert.That(sidewalkReturn.Count, Is.GreaterThanOrEqualTo(25),
                "The automatic sidewalk return must follow each access width independently.");

            Assert.That(CountTopTrianglesContaining(geometry.Curbs, new Vector2(5.93f, 3.071f), 0.12f), Is.EqualTo(1));
            Assert.That(CountTopTrianglesContaining(geometry.Sidewalks, new Vector2(5.93f, 3.071f), 0.12f), Is.Zero);
            Assert.That(CountTopTrianglesContaining(geometry.Sidewalks, new Vector2(5.93f, 3.23f), 0.12f), Is.EqualTo(1));
            AssertValidMeshData(geometry.Asphalt, requireUpward: true);
            AssertValidMeshData(geometry.Sidewalks, requireUpward: true);
            AssertValidMeshData(geometry.Curbs, requireUpward: false);
        }

        [Test]
        public void Geometry_NarrowAsymmetricSidewalksKeepExactCurbOnlyMouths()
        {
            RoadJunctionAccessProfile[] profiles =
            {
                new RoadJunctionAccessProfile(RoadJunctionDirection.North, 2, 3f, 1f, 0.1f, 3f),
                new RoadJunctionAccessProfile(RoadJunctionDirection.East, 2, 3f, 0.16f, 1f, 3f),
                new RoadJunctionAccessProfile(RoadJunctionDirection.South, 2, 3f, 1f, 1f, 3f),
                new RoadJunctionAccessProfile(RoadJunctionDirection.West, 2, 3f, 1f, 1f, 3f)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, profiles, 3f,
                out RoadJunctionGeometryData geometry, out string reason), Is.True, reason);

            Assert.That(geometry.Accesses[0].MouthDistance, Is.EqualTo(6f).Within(0.001f));
            Assert.That(geometry.Accesses[1].MouthDistance, Is.EqualTo(6f).Within(0.001f));
            Vector2 northCurb = LateralBoundsAtMouth(geometry.Curbs,
                geometry.Accesses[0].MouthLocalPosition, RoadJunctionDirection.North);
            Vector2 eastCurb = LateralBoundsAtMouth(geometry.Curbs,
                geometry.Accesses[1].MouthLocalPosition, RoadJunctionDirection.East);
            Assert.That(northCurb.y, Is.EqualTo(3.1f).Within(0.001f));
            Assert.That(eastCurb.x, Is.EqualTo(-3.16f).Within(0.001f));
            Assert.That(geometry.Sidewalks.IsEmpty, Is.False,
                "Other approaches retain their wider sidewalks while the narrow corner profiles are consumed by curb.");
            Assert.That(CountTopTrianglesContaining(geometry.Curbs, new Vector2(5.93f, 3.071f), 0.12f), Is.EqualTo(1));
            Assert.That(CountTopTrianglesContaining(geometry.Sidewalks, new Vector2(5.93f, 3.071f), 0.12f), Is.Zero);
            AssertValidMeshData(geometry.Curbs, requireUpward: false);
        }

        [Test]
        public void Geometry_SquareCornerMovesMouthPastPerpendicularSidewalksWithoutSurfaceOverlap()
        {
            RoadJunctionAccessProfile[] profiles =
            {
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.North, 0f, 2f),
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.East, 0f, 2f),
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.South, 0f, 2f),
                ProfileWithRadiusAndSidewalk(RoadJunctionDirection.West, 0f, 2f)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, profiles, 0f,
                out RoadJunctionGeometryData geometry, out string reason), Is.True, reason);

            Assert.That(geometry.Accesses.All(access => Mathf.Abs(access.MouthDistance - 5f) <= 0.001f), Is.True);
            Assert.That(CountTopTrianglesContaining(geometry.Sidewalks, new Vector2(4f, 4f), 0.12f), Is.EqualTo(1),
                "Overlapping external sidewalk arms must be unioned into one surface at a square corner.");
            Assert.That(CountTopTrianglesContaining(geometry.Curbs, new Vector2(4f, 3.08f), 0.12f), Is.EqualTo(1));
            Assert.That(CountTopTrianglesContaining(geometry.Sidewalks, new Vector2(4f, 3.08f), 0.12f), Is.Zero);
            AssertValidMeshData(geometry.Sidewalks, requireUpward: true);
            AssertValidMeshData(geometry.Curbs, requireUpward: false);
        }

        [Test]
        public void Geometry_CrosswalkStripesRunAlongAccessAndRepeatAcrossRoadWidth()
        {
            RoadJunctionAccessProfile[] profiles =
            {
                Profile(RoadJunctionDirection.North, 2, crosswalk: true),
                Profile(RoadJunctionDirection.East, 2),
                Profile(RoadJunctionDirection.South, 2)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Tee, profiles, 2f,
                out RoadJunctionGeometryData geometry, out string reason), Is.True, reason);

            Vector3[] vertices = geometry.Crosswalks.Vertices;
            Assert.That(vertices.Length % 4, Is.Zero);
            Assert.That(vertices.Length / 4, Is.GreaterThanOrEqualTo(7));
            var stripeCenters = new List<float>();
            for (int i = 0; i < vertices.Length; i += 4)
            {
                float minX = Mathf.Min(vertices[i].x, vertices[i + 1].x, vertices[i + 2].x, vertices[i + 3].x);
                float maxX = Mathf.Max(vertices[i].x, vertices[i + 1].x, vertices[i + 2].x, vertices[i + 3].x);
                float minZ = Mathf.Min(vertices[i].z, vertices[i + 1].z, vertices[i + 2].z, vertices[i + 3].z);
                float maxZ = Mathf.Max(vertices[i].z, vertices[i + 1].z, vertices[i + 2].z, vertices[i + 3].z);
                Assert.That(maxX - minX, Is.EqualTo(0.4f).Within(0.001f));
                Assert.That(maxZ - minZ, Is.EqualTo(2.5f).Within(0.001f));
                stripeCenters.Add((minX + maxX) * 0.5f);
            }
            stripeCenters.Sort();
            for (int i = 1; i < stripeCenters.Count; i++)
                Assert.That(stripeCenters[i] - stripeCenters[i - 1], Is.EqualTo(0.8f).Within(0.001f));
        }

        [Test]
        public void JunctionAccesses_PreserveAsymmetricSidewalkSeamsForEndAndStartWithinOneMillimetre()
        {
            RoadJunction junction = CreateJunction(RoadJunctionShape.Tee,
                RoadJunctionDirection.North, RoadJunctionDirection.South, RoadJunctionDirection.East);
            RoadSection northEnd = junction.accesses[0].section;
            northEnd.leftSidewalkWidth = 1f;
            northEnd.rightSidewalkWidth = 2f;
            RoadSection southStart = junction.accesses[1].section;
            southStart.leftSidewalkWidth = 2f;
            southStart.rightSidewalkWidth = 1f;
            RoadSection east = junction.accesses[2].section;
            east.leftSidewalkWidth = 0f;
            east.rightSidewalkWidth = 0f;

            Assert.That(junction.TryBuildGeometry(out RoadJunctionGeometryData geometry, out string reason), Is.True, reason);

            Vector2 northBounds = LateralBoundsAtMouth(geometry.Sidewalks,
                geometry.Accesses[0].MouthLocalPosition, RoadJunctionDirection.North);
            Vector2 southBounds = LateralBoundsAtMouth(geometry.Sidewalks,
                geometry.Accesses[1].MouthLocalPosition, RoadJunctionDirection.South);
            Assert.That(northBounds.x, Is.EqualTo(-5f).Within(0.001f));
            Assert.That(northBounds.y, Is.EqualTo(4f).Within(0.001f));
            Assert.That(southBounds.x, Is.EqualTo(-5f).Within(0.001f));
            Assert.That(southBounds.y, Is.EqualTo(4f).Within(0.001f));
        }

        [Test]
        public void LaneMovements_RejectUnknownAccessesAndLaneIndicesOutsideConnectorRange()
        {
            RoadJunction junction = CreateJunction(RoadJunctionShape.Tee,
                RoadJunctionDirection.North, RoadJunctionDirection.East, RoadJunctionDirection.South);
            string fromId = junction.accesses[0].StableId;
            string toId = junction.accesses[1].StableId;
            var movement = new RoadLaneMovement
            {
                fromAccessId = fromId,
                fromLaneIndex = 2,
                toAccessId = toId,
                toLaneIndex = 0
            };
            junction.laneMovements.Add(movement);

            Assert.That(junction.TryValidateLaneMovements(out string fromReason), Is.False);
            Assert.That(fromReason, Does.Contain("from-lane index"));

            movement.fromLaneIndex = 0;
            movement.toLaneIndex = -1;
            Assert.That(junction.TryValidateLaneMovements(out string toReason), Is.False);
            Assert.That(toReason, Does.Contain("to-lane index"));

            movement.toLaneIndex = 0;
            movement.fromAccessId = "missing-access";
            Assert.That(junction.TryValidateLaneMovements(out string accessReason), Is.False);
            Assert.That(accessReason, Does.Contain("unknown from-access"));
        }

        [Test]
        public void LaneMovementStableIdsSurviveRebuildAndSerialization()
        {
            RoadJunction junction = CreateJunction(RoadJunctionShape.Tee,
                RoadJunctionDirection.North, RoadJunctionDirection.East, RoadJunctionDirection.South);
            var movement = new RoadLaneMovement
            {
                fromAccessId = junction.accesses[0].StableId,
                fromLaneIndex = 1,
                toAccessId = junction.accesses[1].StableId,
                toLaneIndex = 0
            };
            junction.laneMovements.Add(movement);
            string stableId = movement.StableId;

            Assert.That(junction.TryValidateLaneMovements(out string validationReason), Is.True, validationReason);
            Assert.That(junction.GetLaneMovements().Count, Is.EqualTo(1));
            Assert.That(junction.TryRebuild(out string firstBuildReason), Is.True, firstBuildReason);
            Assert.That(junction.GetLaneMovements()[0].StableId, Is.EqualTo(stableId));
            Assert.That(junction.TryRebuild(out string secondBuildReason), Is.True, secondBuildReason);
            Assert.That(junction.GetLaneMovements()[0].StableId, Is.EqualTo(stableId));

            string json = JsonUtility.ToJson(movement);
            RoadLaneMovement restored = JsonUtility.FromJson<RoadLaneMovement>(json);
            Assert.That(restored, Is.Not.Null);
            Assert.That(restored.StableId, Is.EqualTo(stableId));
            Assert.That(restored.fromAccessId, Is.EqualTo(movement.fromAccessId));
            Assert.That(restored.fromLaneIndex, Is.EqualTo(movement.fromLaneIndex));
            Assert.That(restored.toAccessId, Is.EqualTo(movement.toAccessId));
            Assert.That(restored.toLaneIndex, Is.EqualTo(movement.toLaneIndex));
        }

        [Test]
        public void Geometry_RejectsDuplicateDirectionsUnsupportedLaneCountsAndMarkingsOutsideSurface()
        {
            RoadJunctionAccessProfile[] duplicateDirections =
            {
                Profile(RoadJunctionDirection.North, 2),
                Profile(RoadJunctionDirection.North, 2),
                Profile(RoadJunctionDirection.East, 2)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Tee, duplicateDirections, 2f,
                out _, out string duplicateReason), Is.False);
            Assert.That(duplicateReason, Does.Contain("Only one access"));

            RoadJunctionAccessProfile[] tooManyLanes =
            {
                Profile(RoadJunctionDirection.North, 13),
                Profile(RoadJunctionDirection.East, 2),
                Profile(RoadJunctionDirection.South, 2)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Tee, tooManyLanes, 2f,
                out _, out string laneReason), Is.False);
            Assert.That(laneReason, Does.Contain("twelve lanes"));

            RoadJunctionAccessProfile[] outsideCrosswalk =
            {
                Profile(RoadJunctionDirection.North, 2, crosswalk: true, crosswalkOffset: 2.5f, crosswalkDepth: 2.5f),
                Profile(RoadJunctionDirection.East, 2),
                Profile(RoadJunctionDirection.South, 2)
            };
            Assert.That(RoadJunctionGeometry.TryBuild(RoadJunctionShape.Tee, outsideCrosswalk, 2f,
                out _, out string markingReason), Is.False);
            Assert.That(markingReason, Does.Contain("crosswalk falls outside"));
        }

        [Test]
        public void Rebuild_PreservesPreviousMeshesWhenAConnectorNoLongerMatchesItsMouth()
        {
            RoadJunction junction = CreateJunction(RoadJunctionShape.Tee,
                RoadJunctionDirection.North, RoadJunctionDirection.East, RoadJunctionDirection.South);
            Assert.That(junction.TryRebuild(out string buildReason), Is.True, buildReason);
            Transform previousRoot = junction.transform.Find("__TramaJunctionGenerated");
            Mesh previousMesh = junction.GetGeneratedMeshesSnapshot().Single(mesh => mesh.name == "Asphalt");
            RoadJunctionAccess access = junction.accesses[0];
            Vector3 previousSectionPosition = access.section.transform.position;
            access.section.transform.position += junction.transform.TransformDirection(Vector3.right) * 0.1f;

            Assert.That(junction.TryRebuild(out string reason), Is.False);
            Assert.That(reason, Is.Not.Empty);
            Assert.That(junction.transform.Find("__TramaJunctionGenerated"), Is.SameAs(previousRoot));
            Assert.That(previousMesh, Is.Not.Null);
            Assert.That(previousRoot.GetComponentInChildren<MeshFilter>().sharedMesh, Is.SameAs(previousMesh));

            access.section.transform.position = previousSectionPosition;
        }

        [Test]
        public void Rebuild_ReplacesOwnedMeshesAndCreatesSurfaceCollidersWithoutAccumulatingRoots()
        {
            RoadJunction junction = CreateJunction(RoadJunctionShape.Tee,
                RoadJunctionDirection.North, RoadJunctionDirection.East, RoadJunctionDirection.South);
            Assert.That(junction.TryRebuild(out string firstReason), Is.True, firstReason);
            Transform firstRoot = junction.transform.Find("__TramaJunctionGenerated");
            Mesh[] oldMeshes = junction.GetGeneratedMeshesSnapshot();
            Assert.That(oldMeshes.Length, Is.GreaterThanOrEqualTo(4));

            Assert.That(junction.TryRebuild(out string secondReason), Is.True, secondReason);

            Assert.That(firstRoot == null, Is.True);
            Assert.That(oldMeshes.All(mesh => mesh == null), Is.True);
            Assert.That(junction.transform.Cast<Transform>().Count(child => child.name == "__TramaJunctionGenerated"), Is.EqualTo(1));
            Assert.That(junction.GetComponentsInChildren<MeshFilter>(true).Select(filter => filter.name),
                Does.Contain("Asphalt").And.Contain("Sidewalks").And.Contain("Curbs"));
            MeshCollider[] colliders = junction.GetComponentsInChildren<MeshCollider>(true);
            Assert.That(colliders.Length, Is.EqualTo(3));
            Assert.That(colliders.All(collider => collider.sharedMesh != null && !collider.convex && !collider.isTrigger), Is.True);
            Assert.That(junction.GetGeneratedMeshesSnapshot().All(mesh => mesh.bounds.size.sqrMagnitude > 0f), Is.True);
        }

        [Test]
        public void EditorRebuild_IsUndoableAndRestoresThePreviousGeneratedRoot()
        {
            RoadJunction junction = CreateJunction(RoadJunctionShape.Tee,
                RoadJunctionDirection.North, RoadJunctionDirection.East, RoadJunctionDirection.South);
            Assert.That(RoadJunctionEditor.RebuildWithUndo(junction, out string initialReason), Is.True, initialReason);
            GameObject initialRoot = junction.transform.Find("__TramaJunctionGenerated").gameObject;
            Mesh initialMesh = junction.GetGeneratedMeshesSnapshot().Single(mesh => mesh.name == "Asphalt");
            Mesh initialCrosswalk = junction.GetGeneratedMeshesSnapshot().Single(mesh => mesh.name == "Crosswalks");
            Vector3[] initialAsphaltVertices = initialMesh.vertices;
            Vector3[] initialCrosswalkVertices = initialCrosswalk.vertices;
            junction.accesses[0].crosswalkStripeDepth = 0.8f;

            Assert.That(RoadJunctionEditor.RebuildWithUndo(junction, out string rebuildReason), Is.True, rebuildReason);
            Assert.That(junction.transform.Find("__TramaJunctionGenerated").gameObject, Is.Not.SameAs(initialRoot));
            Assert.That(junction.GetGeneratedMeshesSnapshot().Single(mesh => mesh.name == "Crosswalks"), Is.Not.SameAs(initialCrosswalk));
            Undo.PerformUndo();

            Transform restoredRoot = junction.transform.Find("__TramaJunctionGenerated");
            Assert.That(restoredRoot, Is.Not.Null);
            Assert.That(junction.transform.Cast<Transform>().Count(child => child.name == "__TramaJunctionGenerated"), Is.EqualTo(1));
            Assert.That(junction.transform.Find("__TramaJunctionStaging"), Is.Null);
            Mesh restoredAsphalt = junction.GetGeneratedMeshesSnapshot().Single(mesh => mesh.name == "Asphalt");
            Mesh restoredCrosswalk = junction.GetGeneratedMeshesSnapshot().Single(mesh => mesh.name == "Crosswalks");
            Assert.That(restoredAsphalt.vertices, Is.EqualTo(initialAsphaltVertices));
            Assert.That(restoredCrosswalk.vertices, Is.EqualTo(initialCrosswalkVertices));
            Assert.That(restoredRoot.GetComponentInChildren<MeshFilter>().sharedMesh, Is.Not.Null);
        }

        [Test]
        public void JunctionGeometry_SyntheticAccessFramesCanUseARotatedPlane()
        {
            GameObject junctionObject = NewObject("Tilted junction");
            junctionObject.transform.SetPositionAndRotation(new Vector3(12f, 4f, -7f), Quaternion.Euler(17f, 32f, -4f));
            RoadJunction junction = junctionObject.AddComponent<RoadJunction>();
            junction.shape = RoadJunctionShape.Tee;
            junction.cornerRadius = 2f;
            AddAccess(junction, RoadJunctionDirection.North, RoadConnectorEnd.Start, 5f);
            AddAccess(junction, RoadJunctionDirection.East, RoadConnectorEnd.End, 5f);
            AddAccess(junction, RoadJunctionDirection.South, RoadConnectorEnd.End, 5f);

            Assert.That(junction.TryRebuild(out string reason), Is.True, reason);
            Mesh asphalt = junction.GetGeneratedMeshesSnapshot().Single(mesh => mesh.name == "Asphalt");
            Assert.That(asphalt.bounds.size.x, Is.GreaterThan(0f));
            Assert.That(asphalt.bounds.size.z, Is.GreaterThan(0f));
            Assert.That(junction.transform.Find("__TramaJunctionGenerated"), Is.Not.Null);
        }

        [Test]
        public void RebuiltTee_RoadSectionsShareAnInclinedPlaneAndMeetEveryMouthWithinOneMillimetre()
        {
            AssertRebuiltInclinedJunction(RoadJunctionShape.Tee,
                RoadJunctionDirection.North, RoadJunctionDirection.East, RoadJunctionDirection.South);
        }

        [Test]
        public void RebuiltCross_RoadSectionsShareAnInclinedPlaneAndMeetEveryMouthWithinOneMillimetre()
        {
            AssertRebuiltInclinedJunction(RoadJunctionShape.Cross,
                RoadJunctionDirection.North, RoadJunctionDirection.East,
                RoadJunctionDirection.South, RoadJunctionDirection.West);
        }

        [Test]
        public void RebuiltTiltedJunction_RejectsResidualProfileGradeAtAMouth()
        {
            RoadJunction junction = CreateRebuiltInclinedJunctionShell(RoadJunctionShape.Tee);
            RoadSection first = AddRebuiltInclinedAccess(junction, RoadJunctionDirection.North, InclinedTestMouthDistance);
            RoadSection second = AddRebuiltInclinedAccess(junction, RoadJunctionDirection.East, InclinedTestMouthDistance);
            RoadSection third = AddRebuiltInclinedAccess(junction, RoadJunctionDirection.South, InclinedTestMouthDistance);
            first.verticalProfile.keys[0].gradePercent = 4f;
            first.verticalProfile.keys[1].gradePercent = 4f;
            first.Rebuild();
            second.Rebuild();
            third.Rebuild();
            Assert.That(first.GetGeneratedMeshesSnapshot().Length, Is.GreaterThan(0));
            Assert.That(second.GetGeneratedMeshesSnapshot().Length, Is.GreaterThan(0));
            Assert.That(third.GetGeneratedMeshesSnapshot().Length, Is.GreaterThan(0));

            Assert.That(junction.TryBuildGeometry(out RoadJunctionGeometryData _, out string reason), Is.False);
            Assert.That(reason, Does.Contain("zero residual vertical-profile grade"));
        }

        private RoadJunction CreateJunction(RoadJunctionShape shape, params RoadJunctionDirection[] directions)
        {
            GameObject junctionObject = NewObject("Junction test");
            RoadJunction junction = junctionObject.AddComponent<RoadJunction>();
            junction.shape = shape;
            junction.cornerRadius = 2f;
            foreach (RoadJunctionDirection direction in directions)
                AddAccess(junction, direction, DirectionEnd(direction), 5f);
            return junction;
        }

        private void AssertRebuiltInclinedJunction(RoadJunctionShape shape,
            params RoadJunctionDirection[] directions)
        {
            RoadJunction junction = CreateRebuiltInclinedJunctionShell(shape);
            foreach (RoadJunctionDirection direction in directions)
            {
                bool compensatedElevationCase = direction == RoadJunctionDirection.East;
                RoadSection section = AddRebuiltInclinedAccess(junction, direction, InclinedTestMouthDistance,
                    compensatedElevationCase ? 2f : 0f, compensatedElevationCase);
                Assert.That(section.TryValidateForRebuild(out string validationReason, out _),
                    Is.True, validationReason);
                section.Rebuild();
                Assert.That(section.GetGeneratedMeshesSnapshot().Length, Is.GreaterThan(0),
                    "The access must have real generated road geometry before the junction is built.");

                if (compensatedElevationCase)
                {
                    float mouthStation = DirectionEnd(direction) == RoadConnectorEnd.Start
                        ? 0f
                        : section.PathLength;
                    section.verticalProfile.Evaluate(mouthStation, section.PathLength,
                        out float profileElevation, out float profileGrade);
                    Assert.That(profileElevation, Is.EqualTo(2f).Within(0.001f));
                    Assert.That(profileGrade, Is.EqualTo(0f).Within(0.001f));
                }

                for (int sampleIndex = 0; sampleIndex <= 24; sampleIndex++)
                {
                    float station = section.PathLength * sampleIndex / 24f;
                    RoadPathSample sample = section.EvaluatePath(station);
                    Assert.That(Mathf.Abs(sample.GradePercent), Is.LessThanOrEqualTo(20f),
                        "The inclined reference plane plus vertical transition must stay under the technical grade limit.");
                }
            }

            Assert.That(junction.TryBuildGeometry(out RoadJunctionGeometryData data, out string reason),
                Is.True, reason);
            AssertRoadMouthEdgesMeetJunction(junction, data);
            AssertGeneratedRoadSurfaceVerticesMeetJunction(junction, data);
            Assert.That(junction.TryRebuild(out reason), Is.True, reason);
            Assert.That(junction.GetGeneratedMeshesSnapshot().Length, Is.GreaterThan(0));
        }

        private RoadJunction CreateRebuiltInclinedJunctionShell(RoadJunctionShape shape)
        {
            GameObject junctionObject = NewObject("Inclined " + shape + " junction");
            junctionObject.transform.SetPositionAndRotation(new Vector3(12f, 4f, -7f),
                Quaternion.Euler(4f, 27f, -2f));
            RoadJunction junction = junctionObject.AddComponent<RoadJunction>();
            junction.shape = shape;
            junction.cornerRadius = 2.5f;
            junction.sidewalkCornerRadius = -1f; // Derive the sidewalk inner return from the 1.25 m sidewalk width.
            junction.generateColliders = false;
            return junction;
        }

        private RoadSection AddRebuiltInclinedAccess(RoadJunction junction,
            RoadJunctionDirection direction, float mouthDistance, float profileElevationOffset = 0f,
            bool constantProfileElevation = false)
        {
            RoadConnectorEnd end = DirectionEnd(direction);
            GameObject roadObject = NewObject("Inclined road " + direction);
            RoadSection section = roadObject.AddComponent<RoadSection>();
            section.shape = RoadSectionShape.Straight;
            section.length = 24f;
            section.laneCount = 2;
            section.laneWidth = 3f;
            section.leftSidewalkWidth = 1.25f;
            section.rightSidewalkWidth = 1.25f;
            section.referencePlaneNormal = junction.transform.up;
            section.verticalProfile = new RoadVerticalProfile();
            section.verticalProfile.keys.Add(new RoadVerticalKey
            {
                station = 0f,
                elevation = profileElevationOffset +
                            (constantProfileElevation || end == RoadConnectorEnd.Start ? 0f : 1f),
                tangentMode = RoadVerticalTangentMode.Manual,
                gradePercent = 0f
            });
            section.verticalProfile.keys.Add(new RoadVerticalKey
            {
                station = section.PathLength,
                elevation = profileElevationOffset +
                            (constantProfileElevation || end == RoadConnectorEnd.End ? 0f : 1f),
                tangentMode = RoadVerticalTangentMode.Manual,
                gradePercent = 0f
            });

            Vector2 axis = RoadJunctionGeometry.DirectionVector(direction);
            Vector3 outward = junction.transform.TransformDirection(new Vector3(axis.x, 0f, axis.y)).normalized;
            Vector3 horizontalOutward = Vector3.ProjectOnPlane(outward, Vector3.up).normalized;
            Vector3 sectionForward = end == RoadConnectorEnd.End ? -horizontalOutward : horizontalOutward;
            roadObject.transform.SetPositionAndRotation(
                junction.transform.position - Vector3.up * profileElevationOffset,
                Quaternion.LookRotation(sectionForward, Vector3.up));

            Vector3 targetMouth = junction.transform.TransformPoint(
                new Vector3(axis.x * mouthDistance, 0f, axis.y * mouthDistance));
            section.transform.position += targetMouth - section.GetConnector(end).Position;
            junction.accesses.Add(new RoadJunctionAccess
            {
                section = section,
                end = end,
                direction = direction
            });
            return section;
        }

        private static void AssertRoadMouthEdgesMeetJunction(RoadJunction junction,
            RoadJunctionGeometryData data)
        {
            for (int i = 0; i < junction.accesses.Count; i++)
            {
                RoadJunctionAccess access = junction.accesses[i];
                RoadConnector connector = access.section.GetConnector(access.end);
                Vector3 localCenter = junction.transform.InverseTransformPoint(connector.Position);
                Assert.That(Vector3.Distance(localCenter, data.Accesses[i].MouthLocalPosition),
                    Is.LessThanOrEqualTo(0.001f), "Access " + i + " centre mouth must meet within 1 mm.");

                Vector3 localNormal = junction.transform.InverseTransformDirection(
                    connector.Rotation * Vector3.up).normalized;
                Assert.That(Vector3.Distance(localNormal, Vector3.up), Is.LessThanOrEqualTo(0.001f),
                    "Access " + i + " surface normal must match the inclined junction plane.");

                Vector2 axis = RoadJunctionGeometry.DirectionVector(access.direction);
                Vector3 expectedLateral = new Vector3(axis.y, 0f, -axis.x);
                Vector3 worldLateral = connector.Rotation * Vector3.right;
                Vector3 localLateral = junction.transform.InverseTransformDirection(worldLateral).normalized;
                float orientationSign = Vector3.Dot(localLateral, expectedLateral) >= 0f ? 1f : -1f;
                float roadHalfWidth = connector.LaneCount * connector.LaneWidth * 0.5f;
                float sidewalkEdge = roadHalfWidth + connector.LeftSidewalkWidth;
                float[] edgeExtents = { roadHalfWidth, sidewalkEdge };
                foreach (float extent in edgeExtents)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 actual = junction.transform.InverseTransformPoint(
                            connector.Position + worldLateral * (orientationSign * side * extent));
                        Vector3 expected = data.Accesses[i].MouthLocalPosition +
                                           expectedLateral * (side * extent);
                        Assert.That(Vector3.Distance(actual, expected), Is.LessThanOrEqualTo(0.001f),
                            "Access " + i + " road/sidewalk edge must meet the junction within 1 mm.");
                    }
                }
            }
        }

        private static void AssertGeneratedRoadSurfaceVerticesMeetJunction(RoadJunction junction,
            RoadJunctionGeometryData data)
        {
            for (int i = 0; i < junction.accesses.Count; i++)
            {
                RoadJunctionAccess access = junction.accesses[i];
                RoadSection section = access.section;
                RoadConnector connector = section.GetConnector(access.end);
                float station = access.end == RoadConnectorEnd.Start ? 0f : section.PathLength;
                RoadPathSample sample = section.EvaluatePath(station);
                float halfRoad = connector.LaneCount * connector.LaneWidth * 0.5f;

                Vector3[] roadVertices = GetGeneratedSurfaceWorldVertices(section, "Asphalt");
                Vector3[] junctionRoadVertices = ToWorldVertices(junction.transform, data.Asphalt.Vertices);
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 point = sample.Position + sample.Lateral * (side * halfRoad);
                    Assert.That(NearestDistance(point, roadVertices), Is.LessThanOrEqualTo(0.001f),
                        "The rebuilt road asphalt must contain each mouth edge vertex within 1 mm.");
                    Assert.That(NearestDistance(point, junctionRoadVertices), Is.LessThanOrEqualTo(0.001f),
                        "The generated junction asphalt must contain each matching mouth edge vertex within 1 mm.");
                }

                float leftWidth = connector.LeftSidewalkWidth;
                float rightWidth = connector.RightSidewalkWidth;
                if (leftWidth > 0f)
                {
                    Vector3 point = sample.Position - sample.Lateral * (halfRoad + leftWidth) +
                                    sample.Normal * 0.12f;
                    Vector3[] sectionVertices = GetGeneratedSurfaceWorldVertices(section, "Left sidewalk");
                    Vector3[] junctionVertices = ToWorldVertices(junction.transform, data.Sidewalks.Vertices);
                    Assert.That(NearestDistance(point, sectionVertices), Is.LessThanOrEqualTo(0.001f),
                        "The rebuilt road sidewalk must contain its outer mouth vertex within 1 mm.");
                    Assert.That(NearestDistance(point, junctionVertices), Is.LessThanOrEqualTo(0.001f),
                        "The generated junction sidewalk must contain the matching outer mouth vertex within 1 mm.");
                }
                if (rightWidth > 0f)
                {
                    Vector3 point = sample.Position + sample.Lateral * (halfRoad + rightWidth) +
                                    sample.Normal * 0.12f;
                    Vector3[] sectionVertices = GetGeneratedSurfaceWorldVertices(section, "Right sidewalk");
                    Vector3[] junctionVertices = ToWorldVertices(junction.transform, data.Sidewalks.Vertices);
                    Assert.That(NearestDistance(point, sectionVertices), Is.LessThanOrEqualTo(0.001f),
                        "The rebuilt road sidewalk must contain its outer mouth vertex within 1 mm.");
                    Assert.That(NearestDistance(point, junctionVertices), Is.LessThanOrEqualTo(0.001f),
                        "The generated junction sidewalk must contain the matching outer mouth vertex within 1 mm.");
                }
            }
        }

        private static Vector3[] GetGeneratedSurfaceWorldVertices(RoadSection section, string surfaceName)
        {
            Transform generatedRoot = section.transform.Find("__TramaGenerated");
            Assert.That(generatedRoot, Is.Not.Null, "The RoadSection must have a committed generated hierarchy.");
            MeshFilter filter = generatedRoot.GetComponentsInChildren<MeshFilter>(true)
                .FirstOrDefault(candidate => candidate.gameObject.name == surfaceName);
            Assert.That(filter, Is.Not.Null, "The generated RoadSection is missing its " + surfaceName + " surface.");
            Vector3[] vertices = filter.sharedMesh.vertices;
            var worldVertices = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                worldVertices[i] = filter.transform.TransformPoint(vertices[i]);
            return worldVertices;
        }

        private static Vector3[] ToWorldVertices(Transform target, Vector3[] localVertices)
        {
            var worldVertices = new Vector3[localVertices.Length];
            for (int i = 0; i < localVertices.Length; i++)
                worldVertices[i] = target.TransformPoint(localVertices[i]);
            return worldVertices;
        }

        private static float NearestDistance(Vector3 point, Vector3[] vertices)
        {
            float nearest = float.PositiveInfinity;
            foreach (Vector3 vertex in vertices)
                nearest = Mathf.Min(nearest, Vector3.Distance(point, vertex));
            return nearest;
        }

        private void AddAccess(RoadJunction junction, RoadJunctionDirection direction, RoadConnectorEnd end, float mouthDistance)
        {
            var roadObject = NewObject("Road " + direction);
            RoadSection section = roadObject.AddComponent<RoadSection>();
            section.shape = RoadSectionShape.Straight;
            section.length = 20f;
            section.laneCount = 2;
            section.laneWidth = 3f;
            section.leftSidewalkWidth = 2f;
            section.rightSidewalkWidth = 2f;
            section.referencePlaneNormal = junction.transform.up;

            Vector2 axis = RoadJunctionGeometry.DirectionVector(direction);
            Vector3 outwardFromJunction = junction.transform.TransformDirection(new Vector3(axis.x, 0f, axis.y));
            Vector3 mouth = junction.transform.TransformPoint(new Vector3(axis.x * mouthDistance, 0f, axis.y * mouthDistance));
            Quaternion connectorRotation = Quaternion.LookRotation(-outwardFromJunction, junction.transform.up);
            Quaternion sectionRotation = end == RoadConnectorEnd.End
                ? connectorRotation
                : connectorRotation * Quaternion.Euler(0f, 180f, 0f);
            Vector3 position = end == RoadConnectorEnd.End
                ? mouth - sectionRotation * Vector3.forward * section.length
                : mouth;
            roadObject.transform.SetPositionAndRotation(position, sectionRotation);

            var access = new RoadJunctionAccess
            {
                section = section,
                end = end,
                direction = direction,
                crosswalkEnabled = true,
                stopLineEnabled = true,
                crosswalkOffsetFromMouth = 0.8f,
                crosswalkDepth = 2.5f,
                stopLineDistanceFromMouth = 3.5f
            };
            junction.accesses.Add(access);
        }

        private static RoadConnectorEnd DirectionEnd(RoadJunctionDirection direction)
        {
            return direction == RoadJunctionDirection.North || direction == RoadJunctionDirection.East
                ? RoadConnectorEnd.End
                : RoadConnectorEnd.Start;
        }

        private GameObject NewObject(string name)
        {
            var created = new GameObject(name);
            createdObjects.Add(created);
            return created;
        }

        private static RoadJunctionAccessProfile Profile(RoadJunctionDirection direction, int lanes,
            float sidewalk = 0f, bool crosswalk = false, bool stopLine = false,
            float crosswalkOffset = 0.8f, float crosswalkDepth = 2.5f,
            float sidewalkCornerRadius = -1f)
        {
            return new RoadJunctionAccessProfile(direction, lanes, 3f, sidewalk, sidewalk,
                -1f, float.NaN, crosswalk, crosswalkOffset, crosswalkDepth, 0.4f, 0.4f,
                stopLine, 3.5f, 0.16f, sidewalkCornerRadius);
        }

        private static RoadJunctionAccessProfile RoundedProfile(RoadJunctionDirection direction, float radius,
            float sidewalkRadius = -1f)
        {
            return new RoadJunctionAccessProfile(direction, 2, 3f, 1f, 1f, radius,
                sidewalkCornerRadius: sidewalkRadius);
        }

        private static RoadJunctionAccessProfile ProfileWithRadiusAndSidewalk(RoadJunctionDirection direction,
            float radius, float sidewalkWidth)
        {
            return new RoadJunctionAccessProfile(direction, 2, 3f, sidewalkWidth, sidewalkWidth, radius);
        }

        private static List<Vector2> GetArcVertices(RoadJunctionMeshData mesh, float height,
            Vector2 center, float radius)
        {
            var result = new List<Vector2>();
            foreach (Vector3 vertex in mesh.Vertices)
            {
                if (Mathf.Abs(vertex.y - height) > 0.00001f ||
                    vertex.x < center.x - radius - 0.0001f || vertex.x > center.x + 0.0001f ||
                    vertex.z < center.y - radius - 0.0001f || vertex.z > center.y + 0.0001f)
                    continue;
                float distance = Vector2.Distance(new Vector2(vertex.x, vertex.z), center);
                if (Mathf.Abs(distance - radius) > 0.0005f)
                    continue;
                Vector2 point = new Vector2(vertex.x, vertex.z);
                if (result.All(existing => Vector2.Distance(existing, point) > 0.00001f))
                    result.Add(point);
            }
            return result;
        }

        private static List<Vector2> GetEllipseArcVertices(RoadJunctionMeshData mesh, float height,
            Vector2 center, float radiusX, float radiusZ)
        {
            var result = new List<Vector2>();
            foreach (Vector3 vertex in mesh.Vertices)
            {
                if (Mathf.Abs(vertex.y - height) > 0.00001f)
                    continue;
                float dx = vertex.x - center.x;
                float dz = vertex.z - center.y;
                if (dx < -radiusX - 0.0001f || dx > 0.0001f ||
                    dz < -radiusZ - 0.0001f || dz > 0.0001f)
                    continue;
                float ellipse = dx * dx / (radiusX * radiusX) + dz * dz / (radiusZ * radiusZ);
                if (Mathf.Abs(ellipse - 1f) > 0.0005f)
                    continue;
                Vector2 point = new Vector2(vertex.x, vertex.z);
                if (result.All(existing => Vector2.Distance(existing, point) > 0.00001f))
                    result.Add(point);
            }
            return result;
        }

        private static int CountSharedPoints(List<Vector2> first, List<Vector2> second, float tolerance)
        {
            return first.Count(point => second.Any(candidate => Vector2.Distance(point, candidate) <= tolerance));
        }

        private static Vector2 PointOnCornerCircle(Vector2 center, float radius)
        {
            return center - new Vector2(0.6f, 0.8f) * radius;
        }

        private static int CountTopTrianglesContaining(RoadJunctionMeshData mesh, Vector2 point, float height)
        {
            int count = 0;
            for (int i = 0; i < mesh.Triangles.Length; i += 3)
            {
                Vector3 a3 = mesh.Vertices[mesh.Triangles[i]];
                Vector3 b3 = mesh.Vertices[mesh.Triangles[i + 1]];
                Vector3 c3 = mesh.Vertices[mesh.Triangles[i + 2]];
                if (Mathf.Abs(a3.y - height) > 0.00001f || Mathf.Abs(b3.y - height) > 0.00001f ||
                    Mathf.Abs(c3.y - height) > 0.00001f)
                    continue;
                Vector2 a = new Vector2(a3.x, a3.z);
                Vector2 b = new Vector2(b3.x, b3.z);
                Vector2 c = new Vector2(c3.x, c3.z);
                float ab = Cross(b - a, point - a);
                float bc = Cross(c - b, point - b);
                float ca = Cross(a - c, point - c);
                if ((ab > 0f && bc > 0f && ca > 0f) || (ab < 0f && bc < 0f && ca < 0f))
                    count++;
            }
            return count;
        }

        private static void AssertValidMeshData(RoadJunctionMeshData mesh, bool requireUpward)
        {
            Assert.That(mesh.IsEmpty, Is.False);
            Assert.That(mesh.Uv.Length, Is.EqualTo(mesh.Vertices.Length));
            Assert.That(mesh.Triangles.Length % 3, Is.Zero);
            if (mesh.Normals != null)
                Assert.That(mesh.Normals.Length, Is.EqualTo(mesh.Vertices.Length));
            for (int i = 0; i < mesh.Triangles.Length; i += 3)
            {
                int ia = mesh.Triangles[i];
                int ib = mesh.Triangles[i + 1];
                int ic = mesh.Triangles[i + 2];
                Assert.That(ia, Is.InRange(0, mesh.Vertices.Length - 1));
                Assert.That(ib, Is.InRange(0, mesh.Vertices.Length - 1));
                Assert.That(ic, Is.InRange(0, mesh.Vertices.Length - 1));
                Vector3 cross = Vector3.Cross(mesh.Vertices[ib] - mesh.Vertices[ia],
                    mesh.Vertices[ic] - mesh.Vertices[ia]);
                Assert.That(cross.sqrMagnitude, Is.GreaterThan(1e-12f), "Meshes must not contain degenerate triangles.");
                if (requireUpward)
                    Assert.That(cross.y, Is.GreaterThan(0f), "Top-surface triangles must face upward.");
                if (mesh.Normals != null)
                {
                    Vector3 normalSum = mesh.Normals[ia] + mesh.Normals[ib] + mesh.Normals[ic];
                    float normalSumLength = Mathf.Sqrt(normalSum.sqrMagnitude);
                    float crossLength = Mathf.Sqrt(cross.sqrMagnitude);
                    Assert.That(normalSumLength, Is.GreaterThan(0f),
                        "Explicit curb normals must not cancel across a face.");
                    Vector3 averageNormal = normalSum / normalSumLength;
                    Vector3 faceNormal = cross / crossLength;
                    Assert.That(Vector3.Dot(faceNormal, averageNormal), Is.GreaterThan(0.99f),
                        "Explicit curb normals must follow cap and analytic wall winding.");
                }
            }
        }

        private static bool ContainsProjectedPoint(RoadJunctionMeshData mesh, Vector2 point)
        {
            Vector3[] vertices = mesh.Vertices;
            int[] triangles = mesh.Triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector2 a = new Vector2(vertices[triangles[i]].x, vertices[triangles[i]].z);
                Vector2 b = new Vector2(vertices[triangles[i + 1]].x, vertices[triangles[i + 1]].z);
                Vector2 c = new Vector2(vertices[triangles[i + 2]].x, vertices[triangles[i + 2]].z);
                float ab = Cross(b - a, point - a);
                float bc = Cross(c - b, point - b);
                float ca = Cross(a - c, point - c);
                if ((ab >= -0.0001f && bc >= -0.0001f && ca >= -0.0001f) ||
                    (ab <= 0.0001f && bc <= 0.0001f && ca <= 0.0001f))
                    return true;
            }
            return false;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static Bounds BoundsOf(Vector3[] vertices)
        {
            var bounds = new Bounds(vertices[0], Vector3.zero);
            for (int i = 1; i < vertices.Length; i++)
                bounds.Encapsulate(vertices[i]);
            return bounds;
        }

        private static Vector2 LateralBoundsAtMouth(RoadJunctionMeshData sidewalks, Vector3 mouth,
            RoadJunctionDirection direction)
        {
            Vector2 axis2 = RoadJunctionGeometry.DirectionVector(direction);
            Vector3 axis = new Vector3(axis2.x, 0f, axis2.y);
            Vector3 right = new Vector3(axis2.y, 0f, -axis2.x);
            float minimum = float.PositiveInfinity;
            float maximum = float.NegativeInfinity;
            foreach (Vector3 vertex in sidewalks.Vertices)
            {
                float along = Vector3.Dot(vertex - mouth, axis);
                if (Mathf.Abs(along) > RoadJunctionGeometry.ConnectorPositionTolerance)
                    continue;
                float lateral = Vector3.Dot(vertex - mouth, right);
                minimum = Mathf.Min(minimum, lateral);
                maximum = Mathf.Max(maximum, lateral);
            }
            Assert.That(minimum, Is.Not.EqualTo(float.PositiveInfinity), "Sidewalk mesh must reach the connector mouth.");
            return new Vector2(minimum, maximum);
        }
    }
}
