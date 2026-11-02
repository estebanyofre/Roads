using System.Collections.Generic;
using System.Linq;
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
    /// <summary>Common parent for new pieces, one-click highway pieces and the shared surface/weather.</summary>
    public sealed class RoadHierarchyAndHighwayEditModeTests
    {
        private const string FallbackMaterials = "Assets/TramaRoadsUser/StarterMaterials";
        private Scene scene;
        private SceneSetup[] previousSetup;
        private bool fallbackMaterialsExisted;
        private bool autoRefresh;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            autoRefresh = RoadAutoRefresh.Enabled;
            RoadAutoRefresh.Enabled = false;
            previousSetup = EditorSceneManager.GetSceneManagerSetup();
            scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            fallbackMaterialsExisted = AssetDatabase.IsValidFolder(FallbackMaterials);
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            RoadAutoRefresh.Enabled = autoRefresh;
            if (previousSetup != null && previousSetup.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(previousSetup);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!fallbackMaterialsExisted && AssetDatabase.IsValidFolder(FallbackMaterials))
                AssetDatabase.DeleteAsset(FallbackMaterials);
        }

        [Test]
        public void AddFromConnector_PutsEveryNewPieceUnderTheRoadsParent()
        {
            RoadSection road = Straight(Vector3.zero, 40f);
            var district = new GameObject("My district");
            district.transform.position = new Vector3(5f, 0f, -3f);
            road.transform.SetParent(district.transform, true);

            AssertCreate(road, RoadConnectorEnd.End, RoadConnectionCreationType.Straight, out GameObject straight);
            Assert.That(straight.transform.parent, Is.SameAs(district.transform));

            RoadSection next = straight.GetComponent<RoadSection>();
            AssertCreate(next, RoadConnectorEnd.End, RoadConnectionCreationType.Cross, out GameObject cross);
            Assert.That(cross.transform.parent, Is.SameAs(district.transform), "The junction joins the road's parent.");
            RoadJunction junction = cross.GetComponent<RoadJunction>();
            foreach (RoadJunctionAccess access in junction.accesses)
                Assert.That(access.section.transform.parent, Is.SameAs(district.transform), access.section.name);

            AssertCreate(road, RoadConnectorEnd.Start, RoadConnectionCreationType.EndCap, out GameObject cap);
            Assert.That(cap.transform.IsChildOf(district.transform), Is.True, "End caps stay with their road.");
            Assert.That(RoadHierarchyUtility.SceneNetworks(scene), Has.Length.EqualTo(1));
        }

        [Test]
        public void AddFromRootRoad_MovesRoadAndNewPieceIntoRoadsFolder_AndOneUndoRestoresBoth()
        {
            RoadSection road = Straight(Vector3.zero, 40f);
            road.transform.SetParent(null, true);
            Undo.ClearAll();

            AssertCreate(road, RoadConnectorEnd.End, RoadConnectionCreationType.CurveLeft, out GameObject curve);
            Transform folder = road.transform.parent;
            Assert.That(folder, Is.Not.Null);
            Assert.That(folder.GetComponent<RoadHierarchyGroup>().kind, Is.EqualTo(RoadHierarchyKind.Roads));
            Assert.That(folder.parent.GetComponent<RoadNetwork>(), Is.Not.Null);
            Assert.That(curve.transform.parent, Is.SameAs(folder));

            Undo.PerformUndo();
            Assert.That(curve == null, Is.True);
            Assert.That(road != null, Is.True, "Undo must never remove the source road.");
            Assert.That(road.transform.parent, Is.Null);
        }

        [Test]
        public void StandalonePieces_GoToTheFolderOfTheirKind_UnderOneNetwork()
        {
            RoadSection road = Straight(Vector3.zero, 30f);
            Assert.That(Kind(road.transform.parent), Is.EqualTo(RoadHierarchyKind.Roads));

            Assert.That(RoadStandaloneCreationUtility.TryCreateJunction(scene, new Vector3(200f, 0f, 0f), 0f,
                RoadConnectionCreationType.Cross, null, RoadCreationSettings.Default, out RoadJunction junction, out string message), Is.True, message);
            Assert.That(Kind(junction.transform.parent), Is.EqualTo(RoadHierarchyKind.Junctions));
            foreach (RoadJunctionAccess access in junction.accesses)
                Assert.That(access.section.transform.parent, Is.SameAs(junction.transform.parent));

            Assert.That(RoadRoundaboutCreationUtility.TryCreate(scene, new Vector3(-300f, 0f, 0f), 4, 2, 15f, 30f, null,
                out RoadRoundabout roundabout, out message), Is.True, message);
            Assert.That(Kind(roundabout.transform.parent), Is.EqualTo(RoadHierarchyKind.Roundabouts));
            foreach (RoadSection approach in RoadRoundaboutCreationUtility.GetApproaches(roundabout))
                Assert.That(approach.transform.parent, Is.SameAs(roundabout.transform.parent));

            Assert.That(RoadHierarchyUtility.SceneNetworks(scene), Has.Length.EqualTo(1));
            Assert.That(scene.GetRootGameObjects().Count(root => root.GetComponentInChildren<RoadSection>(true) != null), Is.EqualTo(1),
                "Every road lives under the network object.");
        }

        [Test]
        public void OrganizeScene_MovesRootPiecesOnce()
        {
            RoadSection first = Straight(Vector3.zero, 30f);
            RoadSection second = Straight(new Vector3(100f, 0f, 0f), 30f);
            first.transform.SetParent(null, true);
            second.transform.SetParent(null, true);
            var userFolder = new GameObject("Hand made");
            RoadSection kept = Straight(new Vector3(200f, 0f, 0f), 30f);
            kept.transform.SetParent(userFolder.transform, true);

            Assert.That(RoadHierarchyUtility.OrganizeScene(scene, out string message), Is.EqualTo(2), message);
            Assert.That(Kind(first.transform.parent), Is.EqualTo(RoadHierarchyKind.Roads));
            Assert.That(second.transform.parent, Is.SameAs(first.transform.parent));
            Assert.That(kept.transform.parent, Is.SameAs(userFolder.transform));
            Assert.That(RoadHierarchyUtility.OrganizeScene(scene, out message), Is.Zero, message);
        }

        [Test]
        public void HighwayHere_ThenExitWithLoop_StaysInHighwaysAndValidates()
        {
            RoadSection carriageway = Highway(800f);
            Assert.That(Kind(carriageway.transform.parent), Is.EqualTo(RoadHierarchyKind.Highways));
            Assert.That(RoadHighwayCreationUtility.TryGetTravelDirection(carriageway, RoadSectionSide.Right,
                out RoadTravelDirection direction, out string message), Is.True, message);
            Assert.That(direction, Is.EqualTo(RoadTravelDirection.IncreasingStation));

            Assert.That(RoadHighwayCreationUtility.TryCreateRamp(carriageway, RoadRampKind.Exit, RoadSectionSide.Right, 1, -1f,
                HighwayLoop.Right, out RoadRamp ramp, out message), Is.True, message);
            Assert.That(ramp.transform.parent, Is.SameAs(carriageway.transform.parent));
            Assert.That(ramp.branchSection, Is.Not.Null);
            Assert.That(ramp.branchSection.transform.parent, Is.SameAs(carriageway.transform.parent));
            Assert.That(ramp.TryValidate(out string error), Is.True, error);

            Assert.That(RoadHighwayCreationUtility.TryCreateRamp(carriageway, RoadRampKind.Entrance, RoadSectionSide.Right, 1, -1f,
                HighwayLoop.None, out RoadRamp entrance, out message), Is.True, message);
            Assert.That(entrance.station + entrance.taperLength + entrance.separationLength <= ramp.station ||
                        entrance.station >= ramp.EndStation, Is.True, "The free-station search must not overlap ramps.");
            RoadNetwork network = RoadHierarchyUtility.SceneNetworks(scene).Single();
            Assert.That(network.TryValidateTopology(out error), Is.True, error);
        }

        [Test]
        public void Collector_JoinsExitAndEntrance_AndAcceptsAJunctionInItsMiddle()
        {
            RoadSection carriageway = Highway(900f);
            Assert.That(RoadHighwayCreationUtility.TryCreateCollector(carriageway, RoadSectionSide.Right, 1, 200f, -1f,
                out RoadSection collector, out string message), Is.True, message);
            RoadRamp[] ramps = Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include);
            RoadRamp exit = ramps.Single(ramp => ramp.kind == RoadRampKind.Exit);
            RoadRamp entrance = ramps.Single(ramp => ramp.kind == RoadRampKind.Entrance);
            Assert.That(exit.branchSection, Is.SameAs(collector));
            Assert.That(entrance.branchSection, Is.SameAs(collector));
            Assert.That(collector.PathLength, Is.EqualTo(200f).Within(0.01f));
            Assert.That(collector.GetComponents<RoadSection>(), Has.Length.EqualTo(1), "A collector has exactly one road section.");
            Assert.That(Vector3.Distance(collector.EndConnector.Position, entrance.GetPortConnector(entrance.BranchPortId).Position),
                Is.LessThan(0.001f));
            Assert.That(collector.transform.parent, Is.SameAs(carriageway.transform.parent));
            Assert.That(exit.TryValidate(out string error) && entrance.TryValidate(out error), Is.True, error);

            Assert.That(RoadSectionEditingUtility.TryInsertJunction(collector, collector.PathLength * 0.5f,
                RoadConnectionCreationType.TeeRight, RoadCreationSettings.Default, out RoadJunction junction, out message), Is.True, message);
            Assert.That(exit.branchSection, Is.SameAs(collector));
            Assert.That(entrance.branchSection, Is.Not.SameAs(collector), "The far half takes over the entrance.");
            Assert.That(entrance.branchEnd, Is.EqualTo(RoadConnectorEnd.End));
            Assert.That(entrance.TryValidate(out error), Is.True, error);
            Assert.That(junction.transform.parent, Is.SameAs(collector.transform.parent));
        }

        [Test]
        public void ApplyToNetwork_GivesStreetsJunctionsRampsAndRoundaboutsTheSameSurface()
        {
            RoadSection carriageway = Highway(800f);
            Assert.That(RoadHighwayCreationUtility.TryCreateRamp(carriageway, RoadRampKind.Exit, RoadSectionSide.Right, 1, -1f,
                HighwayLoop.None, out RoadRamp ramp, out string message), Is.True, message);
            Assert.That(RoadStandaloneCreationUtility.TryCreateJunction(scene, new Vector3(300f, 0f, 0f), 0f,
                RoadConnectionCreationType.TeeRight, null, RoadCreationSettings.Default, out RoadJunction junction, out message), Is.True, message);
            Assert.That(RoadRoundaboutCreationUtility.TryCreate(scene, new Vector3(-300f, 0f, 0f), 3, 1, 12f, 30f, null,
                out RoadRoundabout roundabout, out message), Is.True, message);

            var settings = new RoadSurfaceSettings { wetness = 0.6f, dirtAmount = 0.4f, puddleCoverage = 0.5f, rainfall = 0.7f };
            int count = RoadSurfaceInspector.ApplyToScene(scene, settings, false, true, out message);
            List<Component> hosts = RoadSurfaceInspector.SceneHosts(scene);
            Assert.That(count, Is.EqualTo(hosts.Count), message);
            Assert.That(hosts.OfType<RoadJunction>(), Is.Not.Empty);
            Assert.That(hosts.OfType<RoadRamp>(), Is.Not.Empty);
            Assert.That(hosts.OfType<RoadRoundabout>(), Is.Not.Empty);
            foreach (IRoadSurfaceHost host in hosts.Cast<IRoadSurfaceHost>())
            {
                Assert.That(host.Wetness, Is.EqualTo(0.6f).Within(0.0001f), ((Object)host).name);
                Assert.That(host.DirtAmount, Is.EqualTo(0.4f).Within(0.0001f), ((Object)host).name);
                Assert.That(host.PuddleCoverage, Is.EqualTo(0.5f).Within(0.0001f), ((Object)host).name);
            }
            Assert.That(RoadHierarchyUtility.SceneNetworks(scene).Single().defaultSurface.dirtAmount, Is.EqualTo(0.4f).Within(0.0001f));

            // Same material and values: the ramp's asphalt looks exactly like its carriageway's.
            Color street = AsphaltColor(carriageway.transform, "Asphalt");
            Color rampColor = AsphaltColor(ramp.transform, "Ramp asphalt");
            Assert.That(Vector4.Distance(street, rampColor), Is.LessThan(0.0001f));

            Undo.PerformUndo();
            Assert.That(ramp.dirtAmount, Is.Zero.Within(0.0001f), "One Undo reverts the whole application.");
        }

        [Test]
        public void Vfx_WorksOnRampsAndJunctions()
        {
            RoadSection carriageway = Highway(800f);
            Assert.That(RoadHighwayCreationUtility.TryCreateRamp(carriageway, RoadRampKind.Exit, RoadSectionSide.Right, 1, -1f,
                HighwayLoop.None, out RoadRamp ramp, out string message), Is.True, message);
            var profile = ScriptableObject.CreateInstance<RoadVfxProfile>();
            var material = new Material(Shader.Find("Hidden/Internal-Colored"));
            var cameraObject = new GameObject("VFX camera");
            try
            {
                profile.rippleMaterial = profile.sprayMaterial = profile.dustMaterial = material;
                profile.maximumParticles = 32;
                profile.rainImpactsPerSecond = 1000f;
                profile.checkRainOcclusion = false;
                RoadVfxController controller = ramp.gameObject.AddComponent<RoadVfxController>();
                controller.surfaceHost = ramp;
                controller.profile = profile;
                controller.rainfall = 1f;
                ramp.wetness = ramp.puddleCoverage = 1f;
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                Vector3 centre = ramp.SurfacePoint(0.5f, 0.5f);
                camera.transform.position = centre + Vector3.up * 5f;

                Assert.That(controller.TryInitialize(out string reason), Is.True, reason);
                for (int i = 0; i < 30; i++) controller.Simulate(1f / 60f, camera);
                Assert.That(controller.ActiveRainParticleCount, Is.GreaterThan(0));

                controller.ClearEffects();
                Assert.That(controller.EmitWheelContact(1, centre, Vector3.up, new Vector3(0f, 0f, 20f)), Is.True);
                Assert.That(controller.ActiveParticleCount, Is.Zero, "Particles appear on the next simulation step.");
                controller.Simulate(1f / 60f, camera);
                Assert.That(controller.ActiveParticleCount, Is.GreaterThan(0));
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(material);
            }
        }

        private RoadSection Straight(Vector3 start, float length)
        {
            Assert.That(RoadStandaloneCreationUtility.TryCreateStraight(scene, start, 0f, length, null, out RoadSection section,
                out string message), Is.True, message);
            return section;
        }

        private RoadSection Highway(float length)
        {
            Assert.That(RoadHighwayCreationUtility.TryCreateHighway(scene, Vector3.zero, 0f, length, 2, 4f,
                out List<RoadSection> carriageways, out string message), Is.True, message);
            Assert.That(carriageways, Has.Count.EqualTo(2));
            return carriageways[0];
        }

        private static void AssertCreate(RoadSection source, RoadConnectorEnd end, RoadConnectionCreationType type, out GameObject created)
        {
            Assert.That(RoadConnectionCreationUtility.TryCreate(source, end, type, out created, out string reason,
                RoadBridgeStyle.Slab, RoadTunnelStyle.Box, RoadConnectionVerticalPreset.Level), Is.True, reason);
        }

        private static RoadHierarchyKind? Kind(Transform folder) =>
            folder != null && folder.TryGetComponent(out RoadHierarchyGroup group) ? group.kind : (RoadHierarchyKind?)null;

        private static Color AsphaltColor(Transform piece, string rendererName)
        {
            MeshRenderer renderer = piece.GetComponentsInChildren<MeshRenderer>(true).First(item => item.name == rendererName);
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            return block.GetColor("_BaseColor");
        }
    }
}
