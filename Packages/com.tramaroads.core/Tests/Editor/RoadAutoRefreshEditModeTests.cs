using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TramaRoads.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadAutoRefreshEditModeTests
    {
        private SceneSetup[] previousScenes;
        private bool previousEnabled;
        private bool previousPlayOptionsEnabled;
        private EnterPlayModeOptions previousPlayOptions;
        private Material material;

        [SetUp]
        public void SetUp()
        {
            previousEnabled = RoadAutoRefresh.Enabled;
            previousPlayOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousPlayOptions = EditorSettings.enterPlayModeOptions;
            RoadAutoRefresh.Enabled = true;
            RoadAutoRefresh.ResetSession();
            Undo.ClearAll();
            previousScenes = EditorSceneManager.GetSceneManagerSetup();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            Assert.That(shader, Is.Not.Null);
            material = new Material(shader);
        }

        [TearDown]
        public void TearDown()
        {
            RoadAutoRefresh.ResetSession();
            RoadAutoRefresh.Enabled = previousEnabled;
            EditorSettings.enterPlayModeOptions = previousPlayOptions;
            EditorSettings.enterPlayModeOptionsEnabled = previousPlayOptionsEnabled;
            Undo.ClearAll();
            if (material != null) Object.DestroyImmediate(material);
            if (previousScenes != null && previousScenes.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(previousScenes);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private RoadSection Road()
        {
            RoadSection road = new GameObject("Automatic preview test").AddComponent<RoadSection>();
            road.length = 30f;
            road.crosswalks.Clear();
            road.speedLimits.Clear();
            if (material == null)
                material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("HDRP/Lit") ?? Shader.Find("Standard"));
            road.asphaltMaterial = road.sidewalkMaterial = road.curbMaterial = material;
            road.whiteMarkingMaterial = road.yellowMarkingMaterial = road.signBorderMaterial = road.signTextMaterial = material;
            road.gameObject.AddComponent<RoadColliderSettings>();
            Assert.That(road.TryRebuild(out string reason), Is.True, reason);
            RoadAutoRefresh.Observe(road);
            return road;
        }

        [Test]
        public void GeometryEdit_RebuildsCurveAndColliders_OneUndoRestoresParametersAndMeshes()
        {
            RoadSection road = Road();
            Mesh[] before = road.GetGeneratedMeshesSnapshot();
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(road, "Edit curve");
            road.shape = RoadSectionShape.CircularCurve;
            road.curveRadius = 20f;
            road.curveAngleDegrees = 90f;
            Undo.FlushUndoRecordObjects();
            RoadAutoRefresh.Request(road);
            RoadAutoRefresh.FlushPendingForTests();
            Assert.That(RoadAutoRefresh.GetDiagnostic(road), Is.Null);
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.Not.EqualTo(before));
            Mesh[] curved = road.GetGeneratedMeshesSnapshot();
            Assert.That(road.GetComponentsInChildren<MeshCollider>().Length, Is.EqualTo(5));
            foreach (MeshCollider collider in road.GetComponentsInChildren<MeshCollider>())
                Assert.That(collider.sharedMesh, Is.SameAs(collider.GetComponent<MeshFilter>().sharedMesh));
            Assert.That(road.EndConnector.Position.x, Is.GreaterThan(19f));
            Undo.PerformUndo();
            Assert.That(road.shape, Is.EqualTo(RoadSectionShape.Straight));
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.EqualTo(before));
            RoadAutoRefresh.FlushPendingForTests();
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.EqualTo(before), "Undo must not trigger a second rebuild.");
            Undo.PerformRedo();
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.EqualTo(curved));
        }

        [Test]
        public void SurfaceEdit_UpdatesPropertyBlockWithoutReplacingMeshes()
        {
            RoadSection road = Road();
            Mesh[] before = road.GetGeneratedMeshesSnapshot();
            MeshRenderer renderer = road.transform.Find("__TramaGenerated/Asphalt").GetComponent<MeshRenderer>();
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            float dry = block.GetFloat("_Smoothness");
            road.wetness = 1f;
            RoadAutoRefresh.Request(road);
            RoadAutoRefresh.FlushPendingForTests();
            renderer.GetPropertyBlock(block);
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.EqualTo(before));
            Assert.That(block.GetFloat("_Smoothness"), Is.Not.EqualTo(dry));
        }

        [Test]
        public void RepeatedRequests_CoalesceIntoSingleReplacement()
        {
            RoadSection road = Road();
            road.length = 42f;
            for (int i = 0; i < 10; i++) RoadAutoRefresh.Request(road);
            RoadAutoRefresh.FlushPendingForTests();
            Mesh[] first = road.GetGeneratedMeshesSnapshot();
            Assert.That(road.EndConnector.Position.z, Is.EqualTo(42f).Within(0.001f));
            RoadAutoRefresh.FlushPendingForTests();
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.EqualTo(first));
        }

        [Test]
        public void InvalidGeometry_RetainsLastValidMeshesAndDisplaysDiagnostic()
        {
            RoadSection road = Road();
            Mesh[] before = road.GetGeneratedMeshesSnapshot();
            road.curveRadius = float.NaN;
            RoadAutoRefresh.Request(road);
            RoadAutoRefresh.FlushPendingForTests();
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.EqualTo(before));
            Assert.That(RoadAutoRefresh.GetDiagnostic(road), Does.Contain("finite"));
        }

        [Test]
        public void FirstValidationNotification_DoesNotBuildAnUnobservedLoadedRoad()
        {
            RoadSection road = Road();
            RoadAutoRefresh.ResetSession();
            Mesh[] before = road.GetGeneratedMeshesSnapshot();
            road.length = 50f;
            RoadEditorChangeNotifications.Notify(road);
            RoadAutoRefresh.FlushPendingForTests();
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.EqualTo(before));
        }

        [Test]
        public void ValidationNotification_ObservedRoadRebuildsOnDeferredMainThread()
        {
            RoadSection road = Road();
            Mesh[] before = road.GetGeneratedMeshesSnapshot();
            road.length = 45f;
            RoadEditorChangeNotifications.Notify(road);
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.EqualTo(before));
            RoadAutoRefresh.FlushPendingForTests();
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.Not.EqualTo(before));
        }

        [Test]
        public void DisabledPreview_LeavesGeometryForManualRebuild()
        {
            RoadSection road = Road();
            Mesh[] before = road.GetGeneratedMeshesSnapshot();
            RoadAutoRefresh.Enabled = false;
            road.length = 47f;
            RoadAutoRefresh.Request(road);
            RoadAutoRefresh.FlushPendingForTests();
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.EqualTo(before));
        }

        [Test]
        public void GeometryEdit_UpdatesDependentCap_ButAClearedCapRemainsCleared()
        {
            RoadSection road = Road();
            RoadEndCap cap = new GameObject("Automatic end cap").AddComponent<RoadEndCap>();
            cap.Section = road;
            Assert.That(cap.TryRebuild(out string reason), Is.True, reason);
            GameObject oldRoot = cap.GeneratedRoot;
            road.length = 44f;
            RoadAutoRefresh.Request(road);
            RoadAutoRefresh.FlushPendingForTests();
            Assert.That(RoadAutoRefresh.GetDiagnostic(road), Is.Null);
            Assert.That(cap.GeneratedRoot, Is.Not.SameAs(oldRoot));
            Assert.That(cap.GetComponentsInChildren<MeshCollider>().Length, Is.GreaterThan(0));
            cap.ClearGeneratedWithUndo();
            RoadAutoRefresh.Observe(cap);
            cap.End = RoadConnectorEnd.Start;
            RoadAutoRefresh.Request(cap);
            RoadAutoRefresh.FlushPendingForTests();
            Assert.That(RoadAutoRefresh.GetDiagnostic(cap), Is.Null);
            Assert.That(cap.GeneratedRoot, Is.Null);
        }

        [Test]
        public void BridgeWithoutExcavation_EmptySerializedBackupDoesNotBlockAutomaticGeometry()
        {
            RoadSection road = Road();
            road.transform.position = Vector3.up * 8f;
            RoadBridgeKit kit = ScriptableObject.CreateInstance<RoadBridgeKit>().ApplyPreset(RoadBridgeStyle.Slab);
            try
            {
                RoadStructureSpan span = road.gameObject.AddComponent<RoadStructureSpan>();
                span.Section = road;
                span.BridgeKit = kit;
                span.StartStation = 5f;
                span.EndStation = 20f;
                Assert.That(RoadStructureBuildUtility.TryBuild(span, out string reason), Is.True, reason);
                RoadAutoRefresh.Observe(span);
                RoadNetwork network = new GameObject("Bridge network").AddComponent<RoadNetwork>();
                network.SynchronizeFromLegacyConnections();
                Mesh[] before = road.GetGeneratedMeshesSnapshot();
                road.length = 44f;
                RoadAutoRefresh.Request(road);
                RoadAutoRefresh.FlushPendingForTests();
                Assert.That(RoadAutoRefresh.GetDiagnostic(road), Is.Null);
                Assert.That(road.GetGeneratedMeshesSnapshot(), Is.Not.EqualTo(before));
                Assert.That(span.GeneratedRoot, Is.Not.Null);
                Assert.That(span.ExcavationSnapshot?.TerrainCount ?? 0, Is.Zero);
            }
            finally { Object.DestroyImmediate(kit); }
        }

        [Test]
        public void ActiveExcavation_BlocksAutomaticNetworkRebuildWithoutTerrainMutation()
        {
            RoadSection road = Road();
            RoadNetwork network = new GameObject("Network").AddComponent<RoadNetwork>();
            RoadStructureSpan span = road.gameObject.AddComponent<RoadStructureSpan>();
            span.Section = road;
            span.Excavation.enabled = true;
            network.SynchronizeFromLegacyConnections();
            // Unity may materialize an empty inline serializable class when the Inspector reads it.
            int terrainsBefore = span.ExcavationSnapshot?.TerrainCount ?? 0;
            Mesh[] before = road.GetGeneratedMeshesSnapshot();
            road.length = 44f;
            RoadAutoRefresh.Request(road);
            RoadAutoRefresh.FlushPendingForTests();
            Assert.That(road.GetGeneratedMeshesSnapshot(), Is.EqualTo(before));
            Assert.That(span.ExcavationSnapshot?.TerrainCount ?? 0, Is.EqualTo(terrainsBefore));
            Assert.That(RoadAutoRefresh.GetDiagnostic(road), Does.Contain("excavación"));
        }

        [UnityTest]
        public IEnumerator DomainReloadDisabled_EditorNotificationBridgeSurvivesPlayModeRoundTrip()
        {
            bool originalEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            EnterPlayModeOptions original = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            yield return new EnterPlayMode();
            bool bridgeInPlay = RoadEditorChangeNotifications.Changed != null;
            yield return new ExitPlayMode();
            EditorSettings.enterPlayModeOptions = original;
            EditorSettings.enterPlayModeOptionsEnabled = originalEnabled;
            Assert.That(bridgeInPlay, Is.True);
            Assert.That(RoadEditorChangeNotifications.Changed, Is.Not.Null);
            RoadSection road = Road();
            road.length = 40f;
            RoadAutoRefresh.Request(road);
            RoadAutoRefresh.FlushPendingForTests();
            Assert.That(RoadAutoRefresh.GetDiagnostic(road), Is.Null);
        }
    }
}
