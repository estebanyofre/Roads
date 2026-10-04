using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
    public sealed class RoadConnectionCreationEditModeTests
    {
        private const float PositionTolerance = 0.001f;
        private Scene testScene;
        private SceneSetup[] previousSceneSetup;
        private string testAssetFolder;
        private string testScenePath;
        private readonly Dictionary<string, bool> existingKitAssets = new Dictionary<string, bool>();

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            previousSceneSetup = EditorSceneManager.GetSceneManagerSetup();
            testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            testAssetFolder = "Assets/TramaRoadsCreationTests_" + System.Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", testAssetFolder.Substring("Assets/".Length));
            testScenePath = testAssetFolder + "/ConnectionPersistence.unity";
            CaptureKitAssetState();
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            if (previousSceneSetup != null && previousSceneSetup.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(previousSceneSetup);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            if (!string.IsNullOrEmpty(testScenePath))
                AssetDatabase.DeleteAsset(testScenePath);
            if (!string.IsNullOrEmpty(testAssetFolder))
                AssetDatabase.DeleteAsset(testAssetFolder);
            foreach (KeyValuePair<string, bool> entry in existingKitAssets)
                if (!entry.Value)
                    AssetDatabase.DeleteAsset(entry.Key);
            AssetDatabase.Refresh();
            existingKitAssets.Clear();
        }

        [TestCase(RoadConnectorEnd.Start)]
        [TestCase(RoadConnectorEnd.End)]
        public void StraightAddition_ConnectsEitherFreeEndAndUndoRedoKeepsMeshesAndGraph(RoadConnectorEnd end)
        {
            RoadSection source = CreateSource("Sloped source", new Vector3(11f, 5f, -8f), 37f);
            string sourceId = source.StableId;

            Assert.That(RoadConnectionCreationUtility.TryCreate(source, end,
                RoadConnectionCreationType.Straight, out GameObject created, out string reason), Is.True, reason);

            RoadSection added = created.GetComponent<RoadSection>();
            Assert.That(added.StableId, Is.Not.EqualTo(sourceId));
            AssertInheritedProfile(source, added);
            if (end == RoadConnectorEnd.End)
            {
                AssertConnectorMatch(added.StartConnector, source.EndConnector);
                Assert.That(added.ConnectedFrom, Is.SameAs(source));
                Assert.That(source.ConnectedFrom, Is.Null);
            }
            else
            {
                AssertConnectorMatch(added.EndConnector, source.StartConnector);
                Assert.That(source.ConnectedFrom, Is.SameAs(added));
                Assert.That(added.ConnectedFrom, Is.Null);
            }
            Assert.That(added.GetGeneratedMeshesSnapshot(), Is.Not.Empty);
            Assert.That(FindNetwork(), Is.Not.Null);

            Undo.PerformUndo();
            Assert.That(created == null, Is.True, "Undo should remove the created road and its owned meshes.");
            Assert.That(source.ConnectedFrom, Is.Null);
            Assert.That(FindNetwork(), Is.Null, "The new network host is part of the same creation undo.");

            Undo.PerformRedo();
            RoadSection restored = FindRoad(source, "Road Section");
            Assert.That(restored, Is.Not.Null);
            Assert.That(restored.GetGeneratedMeshesSnapshot(), Is.Not.Empty);
            if (end == RoadConnectorEnd.End)
            {
                AssertConnectorMatch(restored.StartConnector, source.EndConnector);
                Assert.That(restored.ConnectedFrom, Is.SameAs(source));
            }
            else
            {
                AssertConnectorMatch(restored.EndConnector, source.StartConnector);
                Assert.That(source.ConnectedFrom, Is.SameAs(restored));
            }
            Assert.That(FindNetwork().Nodes.Count, Is.EqualTo(2));
        }

        [TestCase(RoadConnectorEnd.Start, RoadConnectionCreationType.CurveLeft, 35f, 1f)]
        [TestCase(RoadConnectorEnd.Start, RoadConnectionCreationType.CurveRight, -35f, -1f)]
        [TestCase(RoadConnectorEnd.End, RoadConnectionCreationType.CurveLeft, -35f, 1f)]
        [TestCase(RoadConnectorEnd.End, RoadConnectionCreationType.CurveRight, 35f, -1f)]
        public void CurveAddition_ConnectsTheChosenEndWithTheRequestedTurn(
            RoadConnectorEnd end, RoadConnectionCreationType type, float expectedAngle,
            float expectedSideSign)
        {
            RoadSection source = CreateSource("Curved approach", new Vector3(4f, 2f, -10f), 71f);
            Vector3 sourcePositionBefore = source.transform.position;
            Quaternion sourceRotationBefore = source.transform.rotation;
            RoadConnector selectedConnector = source.GetConnector(end);
            Assert.That(RoadConnectionCreationUtility.TryCreate(source, end, type,
                out GameObject created, out string reason), Is.True, reason);
            RoadSection added = created.GetComponent<RoadSection>();
            Assert.That(added.shape, Is.EqualTo(RoadSectionShape.CircularCurve));
            Assert.That(added.curveAngleDegrees, Is.EqualTo(expectedAngle));
            Assert.That(Vector3.Distance(source.transform.position, sourcePositionBefore),
                Is.LessThan(PositionTolerance));
            Assert.That(Quaternion.Angle(source.transform.rotation, sourceRotationBefore),
                Is.LessThan(0.001f));
            RoadConnector freeConnector = end == RoadConnectorEnd.Start
                ? added.StartConnector
                : added.EndConnector;
            Vector3 outwardTangent = selectedConnector.OutwardDirection.normalized;
            Vector3 leftAxis = Vector3.Cross(outwardTangent, selectedConnector.Normal).normalized;
            float freeEndOffsetOnLeftAxis = Vector3.Dot(
                freeConnector.Position - selectedConnector.Position, leftAxis);
            Assert.That(freeEndOffsetOnLeftAxis * expectedSideSign, Is.GreaterThan(0.01f),
                "The free end should lie on the requested side when growing outward from the selected connector.");
            if (end == RoadConnectorEnd.End)
            {
                AssertConnectorMatch(added.StartConnector, source.EndConnector);
                Assert.That(added.ConnectedFrom, Is.SameAs(source));
            }
            else
            {
                AssertConnectorMatch(added.EndConnector, source.StartConnector);
                Assert.That(source.ConnectedFrom, Is.SameAs(added));
            }
            Assert.That(added.GetGeneratedMeshesSnapshot(), Is.Not.Empty);
        }

        [TestCase(RoadConnectionCreationType.TeeLeft, 3)]
        [TestCase(RoadConnectionCreationType.Cross, 4)]
        public void JunctionAddition_UsesInclinedRotatedFrameAndExactAsymmetricMouths(
            RoadConnectionCreationType type, int accessCount)
        {
            RoadSection source = CreateSource("Inclined junction approach", new Vector3(-13f, 7f, 21f),
                123f, 0f);
            RoadConnectorEnd end = type == RoadConnectionCreationType.TeeLeft
                ? RoadConnectorEnd.Start : RoadConnectorEnd.End;

            Assert.That(RoadConnectionCreationUtility.TryCreate(source, end, type,
                out GameObject created, out string reason), Is.True, reason);

            RoadJunction junction = created.GetComponent<RoadJunction>();
            Assert.That(junction, Is.Not.Null);
            Assert.That(junction.accesses, Has.Count.EqualTo(accessCount));
            Assert.That(Vector3.Dot(junction.transform.up, source.referencePlaneNormal.normalized),
                Is.GreaterThan(0.9999f));
            Assert.That(junction.TryBuildGeometry(out RoadJunctionGeometryData data, out reason), Is.True, reason);
            for (int i = 0; i < junction.accesses.Count; i++)
            {
                RoadJunctionAccess access = junction.accesses[i];
                Vector3 expectedMouth = junction.transform.TransformPoint(data.Accesses[i].MouthLocalPosition);
                Assert.That(Vector3.Distance(access.section.GetConnector(access.end).Position, expectedMouth),
                    Is.LessThan(PositionTolerance), "Access " + i + " should meet its generated mouth.");
            }

            RoadJunctionAccess sourceAccess = junction.accesses.Single(access => access.section == source);
            Assert.That(sourceAccess.end, Is.EqualTo(end));
            RoadNetwork network = FindNetwork();
            Assert.That(network, Is.Not.Null);
            Assert.That(network.FindNode(junction.StableId), Is.Not.Null);
            Assert.That(network.Connections.Count, Is.EqualTo(accessCount));
            Assert.That(junction.GetGeneratedMeshesSnapshot(), Is.Not.Empty);

            Undo.PerformUndo();
            Assert.That(created == null, Is.True);
            Assert.That(FindNetwork(), Is.Null);
            Undo.PerformRedo();
            RoadJunction restored = FindObjects<RoadJunction>().Single();
            Assert.That(restored.accesses, Has.Count.EqualTo(accessCount));
            Assert.That(restored.GetGeneratedMeshesSnapshot(), Is.Not.Empty);
            Assert.That(FindNetwork().Connections.Count, Is.EqualTo(accessCount));
        }

        [Test]
        public void OccupiedJunctionPort_IsRejectedWithoutAddingObjectsOrAnotherConnection()
        {
            RoadSection source = CreateSource("Occupied approach", Vector3.zero, 0f, 0f);
            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                RoadConnectionCreationType.Cross, out _, out string initialReason), Is.True, initialReason);
            int rootsBefore = testScene.rootCount;
            RoadNetwork network = FindNetwork();
            int connectionsBefore = network.Connections.Count;

            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                RoadConnectionCreationType.Straight, out GameObject rejected, out string reason), Is.False);

            Assert.That(rejected, Is.Null);
            Assert.That(reason, Does.Contain("cruce"));
            Assert.That(testScene.rootCount, Is.EqualTo(rootsBefore));
            Assert.That(network.Connections.Count, Is.EqualTo(connectionsBefore));
        }

        [Test]
        public void BridgeKitPresetMismatch_IsRejectedWithAssetAndStylesWithoutChangingKit()
        {
            string kitFolder = testAssetFolder + "/Kits";
            AssetDatabase.CreateFolder(testAssetFolder, "Kits");
            string path = kitFolder + "/RoadBridgeKit_Slab.asset";
            RoadBridgeKit kit = ScriptableObject.CreateInstance<RoadBridgeKit>();
            kit.style = RoadBridgeStyle.PrecastGirder;
            AssetDatabase.CreateAsset(kit, path);
            AssetDatabase.SaveAssetIfDirty(kit);

            bool compatible = InvokeKitCompatibilityValidator(path,
                RoadConnectionCreationType.Bridge, RoadBridgeStyle.Slab, RoadTunnelStyle.Box,
                out ScriptableObject resolvedKit, out string reason);

            Assert.That(compatible, Is.False);
            Assert.That(resolvedKit, Is.SameAs(kit));
            Assert.That(reason, Does.Contain(path));
            Assert.That(reason, Does.Contain(RoadBridgeStyle.Slab.ToString()));
            Assert.That(reason, Does.Contain(RoadBridgeStyle.PrecastGirder.ToString()));
            Assert.That(AssetDatabase.LoadMainAssetAtPath(path), Is.SameAs(kit));
            Assert.That(kit.style, Is.EqualTo(RoadBridgeStyle.PrecastGirder));
        }

        [Test]
        public void TunnelKitPresetMismatch_IsRejectedWithAssetAndStylesWithoutChangingKit()
        {
            string kitFolder = testAssetFolder + "/Kits";
            AssetDatabase.CreateFolder(testAssetFolder, "Kits");
            string path = kitFolder + "/RoadTunnelKit_Box.asset";
            RoadTunnelKit kit = ScriptableObject.CreateInstance<RoadTunnelKit>();
            kit.style = RoadTunnelStyle.Arched;
            AssetDatabase.CreateAsset(kit, path);
            AssetDatabase.SaveAssetIfDirty(kit);

            bool compatible = InvokeKitCompatibilityValidator(path,
                RoadConnectionCreationType.Tunnel, RoadBridgeStyle.Slab, RoadTunnelStyle.Box,
                out ScriptableObject resolvedKit, out string reason);

            Assert.That(compatible, Is.False);
            Assert.That(resolvedKit, Is.SameAs(kit));
            Assert.That(reason, Does.Contain(path));
            Assert.That(reason, Does.Contain(RoadTunnelStyle.Box.ToString()));
            Assert.That(reason, Does.Contain(RoadTunnelStyle.Arched.ToString()));
            Assert.That(AssetDatabase.LoadMainAssetAtPath(path), Is.SameAs(kit));
            Assert.That(kit.style, Is.EqualTo(RoadTunnelStyle.Arched));
        }

        [Test]
        public void BridgeAndTunnelPresets_CreateVisibleSpansWithPersistentKitsAndNoTerrainEdits()
        {
            RoadBridgeStyle[] bridgeStyles =
            {
                RoadBridgeStyle.Slab, RoadBridgeStyle.PrecastGirder,
                RoadBridgeStyle.SteelThrough, RoadBridgeStyle.Viaduct
            };
            RoadTunnelStyle[] tunnelStyles =
            {
                RoadTunnelStyle.Box, RoadTunnelStyle.CutAndCover, RoadTunnelStyle.Arched
            };

            foreach (RoadBridgeStyle style in bridgeStyles)
            {
                RoadSection source = CreateSource("Bridge approach " + style,
                    new Vector3((int)style * 90f, 12f, 0f), 18f);
                Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                    RoadConnectionCreationType.Bridge, out GameObject created, out string reason,
                    style), Is.True, reason);
                RoadStructureSpan span = created.GetComponent<RoadStructureSpan>();
                Assert.That(span.Kind, Is.EqualTo(RoadStructureKind.Bridge));
                Assert.That(span.BridgeKit.style, Is.EqualTo(style));
                Assert.That(AssetDatabase.GetAssetPath(span.BridgeKit), Is.Not.Empty);
                Assert.That(span.GeneratedRoot, Is.Not.Null);
                Assert.That(span.Excavation.enabled, Is.False);
                Assert.That(span.ExcavationSnapshot == null || span.ExcavationSnapshot.TerrainCount == 0,
                    Is.True, "Geometry preview must not write TerrainData.");
            }

            foreach (RoadTunnelStyle style in tunnelStyles)
            {
                RoadSection source = CreateSource("Tunnel approach " + style,
                    new Vector3(450f + (int)style * 90f, 0f, 0f), -24f);
                Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                    RoadConnectionCreationType.Tunnel, out GameObject created, out string reason,
                    tunnelStyle: style), Is.True, reason);
                RoadStructureSpan span = created.GetComponent<RoadStructureSpan>();
                Assert.That(span.Kind, Is.EqualTo(RoadStructureKind.Tunnel));
                Assert.That(span.TunnelKit.style, Is.EqualTo(style));
                Assert.That(AssetDatabase.GetAssetPath(span.TunnelKit), Is.Not.Empty);
                Assert.That(span.GeneratedRoot, Is.Not.Null);
                Assert.That(span.Excavation.enabled, Is.False);
                Assert.That(span.ExcavationSnapshot == null || span.ExcavationSnapshot.TerrainCount == 0,
                    Is.True);
            }
        }

        [Test]
        public void SavedStructureScene_RestoresConnectedRoadAndKitReferences()
        {
            RoadSection source = CreateSource("Persistent bridge approach", new Vector3(2f, 3f, -5f), 52f);
            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                RoadConnectionCreationType.Bridge, out GameObject created, out string reason,
                RoadBridgeStyle.Viaduct), Is.True, reason);
            RoadSection added = created.GetComponent<RoadSection>();
            RoadStructureSpan span = created.GetComponent<RoadStructureSpan>();
            string sourceId = source.StableId;
            string addedId = added.StableId;
            string kitPath = AssetDatabase.GetAssetPath(span.BridgeKit);

            Assert.That(EditorSceneManager.SaveScene(testScene, testScenePath), Is.True);
            testScene = EditorSceneManager.OpenScene(testScenePath, OpenSceneMode.Single);

            RoadSection restoredSource = FindObjects<RoadSection>().Single(section => section.StableId == sourceId);
            RoadSection restoredRoad = FindObjects<RoadSection>().Single(section => section.StableId == addedId);
            RoadStructureSpan restoredSpan = restoredRoad.GetComponent<RoadStructureSpan>();
            Assert.That(restoredRoad.ConnectedFrom, Is.SameAs(restoredSource));
            Assert.That(restoredSpan.BridgeKit, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(restoredSpan.BridgeKit), Is.EqualTo(kitPath));
            Assert.That(restoredSpan.GeneratedRoot, Is.Not.Null);
            Assert.That(FindNetwork().Connections.Count, Is.EqualTo(1));
        }

        private RoadSection CreateSource(string name, Vector3 position, float yaw, float residualGrade = 1.5f)
        {
            var roadObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(roadObject, testScene);
            RoadSection source = roadObject.AddComponent<RoadSection>();
            source.length = 24f;
            source.laneCount = 2;
            source.laneWidth = 3f;
            source.leftSidewalkWidth = 1f;
            source.rightSidewalkWidth = 2.5f;
            source.centerLine = CenterLineStyle.DoubleSolid;
            source.wetness = 0.25f;
            source.dirtAmount = 0.1f;
            source.puddleCoverage = 0.4f;
            source.referencePlaneNormal = new Vector3(-0.06f, 1f, -0.04f).normalized;
            source.verticalProfile = new RoadVerticalProfile();
            if (Mathf.Abs(residualGrade) > 0.0001f)
                source.verticalProfile.keys.Add(new RoadVerticalKey
                {
                    station = 0f,
                    elevation = 0f,
                    tangentMode = RoadVerticalTangentMode.Manual,
                    gradePercent = residualGrade
                });
            roadObject.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            return source;
        }

        private static void AssertInheritedProfile(RoadSection source, RoadSection added)
        {
            Assert.That(added.laneCount, Is.EqualTo(source.laneCount));
            Assert.That(added.laneWidth, Is.EqualTo(source.laneWidth));
            Assert.That(added.leftSidewalkWidth, Is.EqualTo(source.leftSidewalkWidth));
            Assert.That(added.rightSidewalkWidth, Is.EqualTo(source.rightSidewalkWidth));
            Assert.That(added.centerLine, Is.EqualTo(source.centerLine));
            Assert.That(added.referencePlaneNormal, Is.EqualTo(source.referencePlaneNormal));
            Assert.That(added.EvaluatePath(0f).GradePercent, Is.EqualTo(source.StartConnector.GradePercent).Within(0.001f));
            Assert.That(added.wetness, Is.EqualTo(source.wetness));
            Assert.That(added.dirtAmount, Is.EqualTo(source.dirtAmount));
            Assert.That(added.puddleCoverage, Is.EqualTo(source.puddleCoverage));
        }

        private static void AssertConnectorMatch(RoadConnector actual, RoadConnector expected)
        {
            Assert.That(Vector3.Distance(actual.Position, expected.Position), Is.LessThan(PositionTolerance));
            Assert.That(Vector3.Angle(actual.Tangent, expected.Tangent), Is.LessThan(0.5f));
            Assert.That(actual.LaneCount, Is.EqualTo(expected.LaneCount));
            Assert.That(actual.LeftSidewalkWidth, Is.EqualTo(expected.LeftSidewalkWidth));
            Assert.That(actual.RightSidewalkWidth, Is.EqualTo(expected.RightSidewalkWidth));
        }

        private RoadNetwork FindNetwork() => FindObjects<RoadNetwork>().SingleOrDefault();

        private static bool InvokeKitCompatibilityValidator(string path,
            RoadConnectionCreationType type, RoadBridgeStyle bridgeStyle, RoadTunnelStyle tunnelStyle,
            out ScriptableObject kit, out string reason)
        {
            MethodInfo validator = typeof(RoadConnectionCreationUtility).GetMethod(
                "TryLoadCompatibleKitAtPath", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(validator, Is.Not.Null, "The shared kit compatibility validator should exist.");
            object[] arguments = { path, type, bridgeStyle, tunnelStyle, null, null };
            bool compatible = (bool)validator.Invoke(null, arguments);
            kit = arguments[4] as ScriptableObject;
            reason = arguments[5] as string;
            return compatible;
        }

        private RoadSection FindRoad(RoadSection source, string name)
        {
            return FindObjects<RoadSection>().SingleOrDefault(section => section != source && section.name == name);
        }

        private T[] FindObjects<T>() where T : Component
        {
            return Object.FindObjectsByType<T>(FindObjectsInactive.Include)
                .Where(component => component != null && component.gameObject.scene == testScene)
                .ToArray();
        }

        private void CaptureKitAssetState()
        {
            foreach (RoadBridgeStyle style in System.Enum.GetValues(typeof(RoadBridgeStyle)))
            {
                string path = "Assets/TramaRoadsUser/Kits/RoadBridgeKit_" + style + ".asset";
                existingKitAssets[path] = AssetDatabase.LoadMainAssetAtPath(path) != null;
            }
            foreach (RoadTunnelStyle style in System.Enum.GetValues(typeof(RoadTunnelStyle)))
            {
                string path = "Assets/TramaRoadsUser/Kits/RoadTunnelKit_" + style + ".asset";
                existingKitAssets[path] = AssetDatabase.LoadMainAssetAtPath(path) != null;
            }
        }
    }
}
