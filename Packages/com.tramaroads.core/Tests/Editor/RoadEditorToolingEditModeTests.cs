using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TramaRoads;
using TramaRoads.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    /// <summary>Road Builder tooling: presets, drawing, topology edits, standalone pieces and features.</summary>
    public sealed class RoadEditorToolingEditModeTests
    {
        private const float Millimetre = 0.001f;
        private const string FallbackMaterials = "Assets/TramaRoadsUser/StarterMaterials";
        private Scene scene;
        private SceneSetup[] previousSetup;
        private bool fallbackMaterialsExisted;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            previousSetup = EditorSceneManager.GetSceneManagerSetup();
            scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            fallbackMaterialsExisted = AssetDatabase.IsValidFolder(FallbackMaterials);
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            if (previousSetup != null && previousSetup.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(previousSetup);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Core-only consumers receive Starter Lit materials; remove the ones these tests created.
            if (!fallbackMaterialsExisted && AssetDatabase.IsValidFolder(FallbackMaterials))
                AssetDatabase.DeleteAsset(FallbackMaterials);
        }

        [Test]
        public void Localization_EveryKeyHasEnglishAndSpanishTextWithMatchingPlaceholders()
        {
            var english = RoadText.EnglishTable;
            var spanish = RoadText.SpanishTable;
            CollectionAssert.AreEquivalent(english.Keys, spanish.Keys);
            var placeholder = new Regex(@"\{(\d+)[^}]*\}");
            foreach (string key in english.Keys)
            {
                var en = placeholder.Matches(english[key]).Cast<Match>().Select(m => m.Groups[1].Value).Distinct().OrderBy(v => v);
                var es = placeholder.Matches(spanish[key]).Cast<Match>().Select(m => m.Groups[1].Value).Distinct().OrderBy(v => v);
                CollectionAssert.AreEqual(en, es, key);
            }
        }

        [Test]
        public void CreationSettings_DefaultsMatchTheOriginalFixedValues()
        {
            RoadCreationSettings defaults = RoadCreationSettings.Default;
            Assert.That(defaults.straightLength, Is.EqualTo(30f));
            Assert.That(defaults.curveAngleDegrees, Is.EqualTo(35f));
            Assert.That(defaults.ResolveCurveRadius(6.4f), Is.EqualTo(35f));
            Assert.That(defaults.ResolveCurveRadius(40f), Is.EqualTo(50f));
            Assert.That(defaults.junctionCornerRadius, Is.EqualTo(3f));
            Assert.That(defaults.junctionBranchLength, Is.EqualTo(30f));
            Assert.That(defaults.gradeRampLength, Is.EqualTo(60f));
            Assert.That(defaults.gradeRampHeight, Is.EqualTo(3f));
        }

        [Test]
        public void CreationSettings_CustomValuesDriveConnectorCreation()
        {
            RoadSection source = Straight(Vector3.zero, 0f, 40f);
            var settings = new RoadCreationSettings { straightLength = 52f, curveAngleDegrees = 20f, curveRadius = 60f };
            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End, RoadConnectionCreationType.Straight,
                out GameObject straight, out string reason, RoadBridgeStyle.Slab, RoadTunnelStyle.Box,
                RoadConnectionVerticalPreset.Level, false, RoadEndCapKind.CurbBar, settings), Is.True, reason);
            RoadSection added = straight.GetComponent<RoadSection>();
            Assert.That(added.length, Is.EqualTo(52f));
            Assert.That(RoadConnectionCreationUtility.TryCreate(added, RoadConnectorEnd.End, RoadConnectionCreationType.CurveRight,
                out GameObject curve, out reason, RoadBridgeStyle.Slab, RoadTunnelStyle.Box,
                RoadConnectionVerticalPreset.Level, false, RoadEndCapKind.CurbBar, settings), Is.True, reason);
            RoadSection curved = curve.GetComponent<RoadSection>();
            Assert.That(curved.curveAngleDegrees, Is.EqualTo(20f));
            Assert.That(curved.curveRadius, Is.EqualTo(60f));
        }

        [Test]
        public void Presets_EveryBuiltInProducesAValidSection()
        {
            foreach (var entry in RoadTypePresetLibrary.GetAll().Where(item => item.IsBuiltIn))
            {
                var go = new GameObject(entry.Id);
                RoadSection section = go.AddComponent<RoadSection>();
                entry.Preset.ApplyTo(section);
                Assert.That(section.TryValidateForRebuild(out string error, out _), Is.True, entry.Id + ": " + error);
                Assert.That(section.laneCount, Is.EqualTo(entry.Preset.laneCount));
                int expectedDirections = entry.Preset.trafficLayout == RoadTrafficLayout.OneWay ? section.laneCount : 0;
                Assert.That(section.crossSection.directions.Count, Is.EqualTo(expectedDirections), entry.Id);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void PathBuilder_RoundsCornersAndEndsExactlyOnTheLastPoint()
        {
            var input = new RoadPathBuildInput { CornerRadius = 30f, MinimumRadius = 6f };
            input.Points.AddRange(new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 100f), new Vector3(80f, 0f, 100f), new Vector3(80f, 0f, 180f) });
            Assert.That(RoadPathBuilder.TryBuild(input, out RoadPathBuildResult result, out string error), Is.True, error);
            Assert.That(result.Alignment.TryValidate(out error), Is.True, error);
            Assert.That(result.EndError, Is.LessThan(Millimetre));
            Assert.That(Vector3.Distance(result.Evaluate(0f), input.Points[0]), Is.LessThan(Millimetre));
            Assert.That(Vector3.Distance(result.Evaluate(result.Length), input.Points[3]), Is.LessThan(Millimetre));
            Assert.That(result.SmallestRadius, Is.LessThanOrEqualTo(30f + Millimetre));
            Assert.That(result.Length, Is.LessThan(260f), "Rounded corners are shorter than the polyline.");
            Assert.That(result.VerticalProfile.IsFlat, Is.True);
        }

        [Test]
        public void PathBuilder_ShrinksOverlappingCurvesAndRejectsCornersTighterThanTheRoad()
        {
            var input = new RoadPathBuildInput { CornerRadius = 200f, MinimumRadius = 6f };
            input.Points.AddRange(new[] { Vector3.zero, new Vector3(0f, 0f, 40f), new Vector3(40f, 0f, 40f) });
            Assert.That(RoadPathBuilder.TryBuild(input, out RoadPathBuildResult result, out string error), Is.True, error);
            Assert.That(result.SmallestRadius, Is.LessThan(200f));

            input.MinimumRadius = 60f;
            Assert.That(RoadPathBuilder.TryBuild(input, out _, out error), Is.False);
            Assert.That(error, Does.Contain("too tight"));
        }

        [Test]
        public void PathBuilder_FollowsPointHeightsAndHonoursFixedEndHeadings()
        {
            var input = new RoadPathBuildInput { CornerRadius = 25f, MinimumRadius = 6f, StartHeading = Vector3.right, StartGradePercent = 0f };
            input.Points.AddRange(new[] { Vector3.zero, new Vector3(30f, 0f, 60f), new Vector3(30f, 4f, 140f) });
            Assert.That(RoadPathBuilder.TryBuild(input, out RoadPathBuildResult result, out string error), Is.True, error);
            Assert.That(result.YawDegrees, Is.EqualTo(90f).Within(0.01f));
            Assert.That(result.Evaluate(result.Length).y, Is.EqualTo(4f).Within(0.01f));
            Assert.That(result.VerticalProfile.IsFlat, Is.False);
        }

        [Test]
        public void DrawnRoad_CreatesAnEditableSectionWithNetworkAndUndo()
        {
            var points = new List<Vector3> { Vector3.zero, new Vector3(0f, 0f, 80f), new Vector3(60f, 0f, 120f) };
            Assert.That(RoadPathUtility.TryCreateRoad(scene, points, null, null, RoadTypePresetLibrary.GetBuiltIn("local"),
                30f, 0f, true, false, 4f, out List<RoadSection> created, out string message), Is.True, message);
            RoadSection road = created.Single();
            Assert.That(road.shape, Is.EqualTo(RoadSectionShape.Composite));
            Assert.That(road.GetComponent<RoadPathAuthoring>(), Is.Not.Null);
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.Not.Empty);
            Assert.That(Vector3.Distance(road.EndConnector.Position, points[2]), Is.LessThan(0.01f));
            Assert.That(Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include).Length, Is.EqualTo(1));

            RoadPathAuthoring authoring = road.GetComponent<RoadPathAuthoring>();
            authoring.localPoints[2] += new Vector3(10f, 0f, 0f);
            Vector3 movedEnd = authoring.GetWorldPoint(2);
            Assert.That(RoadPathUtility.TryApplyAuthoring(authoring, out message), Is.True, message);
            Assert.That(Vector3.Distance(road.EndConnector.Position, movedEnd), Is.LessThan(0.01f));

            Undo.PerformUndo();
            Undo.PerformUndo();
            Assert.That(road == null, Is.True, "Undo removes the drawn road.");
        }

        [Test]
        public void DrawnRoad_TwoPointsBecomeAStraightSection()
        {
            var points = new List<Vector3> { new Vector3(5f, 0f, 5f), new Vector3(5f, 0f, 65f) };
            Assert.That(RoadPathUtility.TryCreateRoad(scene, points, null, null, null, 30f, 0f, true, false, 4f,
                out List<RoadSection> created, out string message), Is.True, message);
            Assert.That(created[0].shape, Is.EqualTo(RoadSectionShape.Straight));
            Assert.That(created[0].length, Is.EqualTo(60f).Within(Millimetre));
        }

        [Test]
        public void DrawnRoad_SnapsToFreeEndsAndChainsBothRoads()
        {
            RoadSection upstream = Straight(Vector3.zero, 0f, 30f);
            RoadSection downstream = Straight(new Vector3(100f, 0f, 100f), 90f, 30f);
            List<RoadDrawSnap> free = RoadPathUtility.FindFreeConnectors(scene);
            RoadDrawSnap start = free.Single(snap => snap.Section == upstream && snap.End == RoadConnectorEnd.End);
            RoadDrawSnap end = free.Single(snap => snap.Section == downstream && snap.End == RoadConnectorEnd.Start);
            var points = new List<Vector3> { start.Connector.Position, new Vector3(0f, 0f, 100f), end.Connector.Position };

            Assert.That(RoadPathUtility.TryCreateRoad(scene, points, start, end, null, 25f, 0f, true, false, 4f,
                out List<RoadSection> created, out string message), Is.True, message);
            RoadSection road = created.Single();
            Assert.That(road.ConnectedFrom, Is.SameAs(upstream));
            Assert.That(downstream.ConnectedFrom, Is.SameAs(road), message);
            Assert.That(Vector3.Distance(road.StartConnector.Position, upstream.EndConnector.Position), Is.LessThan(Millimetre));
            Assert.That(Vector3.Angle(road.StartConnector.Tangent, upstream.EndConnector.Tangent), Is.LessThan(0.5f));
            Assert.That(Vector3.Distance(road.EndConnector.Position, downstream.StartConnector.Position), Is.LessThan(Millimetre));
        }

        [Test]
        public void DrawnRoad_DualCarriagewayCreatesOppositeOneWayRoads()
        {
            var points = new List<Vector3> { Vector3.zero, new Vector3(0f, 0f, 200f), new Vector3(150f, 0f, 350f) };
            RoadTypePreset highway = RoadTypePresetLibrary.GetBuiltIn("highway2");
            Assert.That(RoadPathUtility.TryCreateRoad(scene, points, null, null, highway, 120f, 0f, true, true, 4f,
                out List<RoadSection> created, out string message), Is.True, message);
            Assert.That(created.Count, Is.EqualTo(2));
            Assert.That(created.All(road => road.crossSection.directions.All(d => d == RoadLaneDirection.IncreasingStation)), Is.True);
            Vector3 forward = created[0].StartConnector.Tangent;
            Vector3 opposite = created[1].EndConnector.Tangent;
            Assert.That(Vector3.Dot(forward, opposite), Is.LessThan(-0.99f), "The second carriageway runs the other way.");
        }

        [Test]
        public void Split_KeepsIdentityConnectsPartsAndMovesFeatures()
        {
            RoadSection road = Straight(Vector3.zero, 0f, 100f);
            RoadSection next = Straight(Vector3.zero, 0f, 20f);
            Assert.That(next.TryConnectStartTo(road, out string reason), Is.True, reason);
            road.speedLimits.Add(new SpeedLimitFeature { distance = 80f });
            string id = road.StableId;

            Assert.That(RoadSectionEditingUtility.TrySplit(road, 40f, out RoadSection second, out string message), Is.True, message);
            Assert.That(road.StableId, Is.EqualTo(id));
            Assert.That(road.length, Is.EqualTo(40f));
            Assert.That(second.length, Is.EqualTo(60f));
            Assert.That(second.ConnectedFrom, Is.SameAs(road));
            Assert.That(next.ConnectedFrom, Is.SameAs(second));
            Assert.That(second.speedLimits.Single().distance, Is.EqualTo(40f).Within(Millimetre));
            Assert.That(road.speedLimits, Is.Empty);
            Assert.That(Vector3.Distance(second.EndConnector.Position, next.StartConnector.Position), Is.LessThan(Millimetre));

            Undo.PerformUndo();
            Assert.That(second == null, Is.True);
            Assert.That(road.length, Is.EqualTo(100f));
            Assert.That(next.ConnectedFrom, Is.SameAs(road));
        }

        [Test]
        public void SplitAndJoin_RoundTripPreservesLengthOfACompositeRoad()
        {
            var points = new List<Vector3> { Vector3.zero, new Vector3(0f, 0f, 120f), new Vector3(90f, 0f, 200f) };
            Assert.That(RoadPathUtility.TryCreateRoad(scene, points, null, null, null, 40f, 10f, true, false, 4f,
                out List<RoadSection> created, out string message), Is.True, message);
            RoadSection road = created[0];
            float length = road.PathLength;
            Vector3 end = road.EndConnector.Position;

            Assert.That(RoadSectionEditingUtility.TrySplit(road, length * 0.6f, out RoadSection second, out message), Is.True, message);
            Assert.That(road.PathLength + second.PathLength, Is.EqualTo(length).Within(0.01f));
            Assert.That(Vector3.Distance(second.EndConnector.Position, end), Is.LessThan(0.01f));

            Assert.That(RoadSectionEditingUtility.TryJoinWithNext(road, out message), Is.True, message);
            Assert.That(second == null, Is.True);
            Assert.That(road.PathLength, Is.EqualTo(length).Within(0.01f));
            Assert.That(Vector3.Distance(road.EndConnector.Position, end), Is.LessThan(0.01f));
        }

        [Test]
        public void Join_TwoStraightsBecomeOneAndShiftFeatures()
        {
            RoadSection first = Straight(Vector3.zero, 0f, 30f);
            RoadSection second = Straight(Vector3.zero, 0f, 50f);
            Assert.That(second.TryConnectStartTo(first, out string reason), Is.True, reason);
            second.crosswalks.Add(new CrosswalkFeature { distance = 10f });
            Assert.That(RoadSectionEditingUtility.TryJoinWithNext(first, out string message), Is.True, message);
            Assert.That(first.length, Is.EqualTo(80f));
            Assert.That(first.crosswalks.Single().distance, Is.EqualTo(40f));
        }

        [TestCase(RoadConnectionCreationType.TeeLeft, 3)]
        [TestCase(RoadConnectionCreationType.Cross, 4)]
        public void InsertJunction_CutsTheRoadAndReattachesTheDownstreamChain(RoadConnectionCreationType type, int accesses)
        {
            RoadSection road = Straight(Vector3.zero, 0f, 120f);
            RoadSection next = Straight(Vector3.zero, 0f, 20f);
            Assert.That(next.TryConnectStartTo(road, out string reason), Is.True, reason);
            Vector3 originalEnd = road.EndConnector.Position;

            Assert.That(RoadSectionEditingUtility.TryInsertJunction(road, 60f, type, RoadCreationSettings.Default,
                out RoadJunction junction, out string message), Is.True, message);
            Assert.That(junction.accesses.Count, Is.EqualTo(accesses));
            Assert.That(junction.accesses.All(access => access.section != null), Is.True);
            RoadSection far = junction.accesses.Single(access => access.direction == RoadJunctionDirection.North).section;
            Assert.That(next.ConnectedFrom, Is.SameAs(far));
            Assert.That(Vector3.Distance(far.EndConnector.Position, originalEnd), Is.LessThan(0.01f));
            Assert.That(Vector3.Distance(junction.transform.position, new Vector3(0f, 0f, 60f)), Is.LessThan(0.01f));
        }

        [Test]
        public void StandaloneJunctionAndRoundabout_HaveARoadOnEveryAccess()
        {
            Assert.That(RoadStandaloneCreationUtility.TryCreateJunction(scene, Vector3.zero, 0f, RoadConnectionCreationType.Cross,
                null, RoadCreationSettings.Default, out RoadJunction junction, out string message), Is.True, message);
            Assert.That(junction.accesses.Count, Is.EqualTo(4));
            Assert.That(junction.accesses.All(access => access.section != null), Is.True);

            Assert.That(RoadRoundaboutCreationUtility.TryCreate(scene, new Vector3(300f, 0f, 0f), 5, 2, 15f, 30f, null,
                out RoadRoundabout roundabout, out message), Is.True, message);
            Assert.That(roundabout.accesses.Count, Is.EqualTo(5));
            Assert.That(roundabout.accesses.All(access => access.section != null), Is.True);
            Assert.That(roundabout.TryValidate(out string error), Is.True, error);
            Assert.That(RoadBuilderActions.ValidateScene(scene).Where(issue => issue.Context is RoadNetworkPiece || issue.Context is RoadJunction), Is.Empty);
        }

        [TestCase(RoadFeatureKind.Driveway)]
        [TestCase(RoadFeatureKind.DamagePatch)]
        [TestCase(RoadFeatureKind.Crosswalk)]
        [TestCase(RoadFeatureKind.SpeedLimit)]
        public void AddFeature_PlacesAValidFeatureAndUndoRemovesIt(RoadFeatureKind kind)
        {
            RoadSection road = Straight(Vector3.zero, 0f, 60f);
            Assert.That(RoadBuilderActions.TryAddFeature(road, kind, out string message), Is.True, message);
            Assert.That(FeatureCount(road), Is.EqualTo(1));
            Assert.That(road.TryValidateForRebuild(out string error, out _), Is.True, error);
            Undo.PerformUndo();
            Assert.That(FeatureCount(road), Is.EqualTo(0));
        }

        private RoadSection Straight(Vector3 start, float yaw, float length)
        {
            Assert.That(RoadStandaloneCreationUtility.TryCreateStraight(scene, start, yaw, length,
                RoadTypePresetLibrary.GetBuiltIn("local"), out RoadSection section, out string message), Is.True, message);
            return section;
        }

        private static int FeatureCount(RoadSection road) =>
            road.driveways.Count + road.damagePatches.Count + road.crosswalks.Count + road.speedLimits.Count;
    }
}
