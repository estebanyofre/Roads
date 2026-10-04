using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TramaRoads.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TramaRoads.Tests
{
    public sealed class RoadStructureEditModeTests
    {
        private readonly List<GameObject> objects = new List<GameObject>();
        private readonly List<Object> assets = new List<Object>();
        private readonly List<TerrainData> terrainData = new List<TerrainData>();

        [TearDown]
        public void TearDown()
        {
            for (int i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            for (int i = assets.Count - 1; i >= 0; i--)
                if (assets[i] != null) Object.DestroyImmediate(assets[i]);
            for (int i = terrainData.Count - 1; i >= 0; i--)
                if (terrainData[i] != null) Object.DestroyImmediate(terrainData[i]);
            objects.Clear();
            assets.Clear();
            terrainData.Clear();
        }

        [Test]
        public void PresetsCoverAllRequestedFamiliesWithSafeDimensions()
        {
            RoadBridgeStyle[] bridgeStyles =
            {
                RoadBridgeStyle.Slab, RoadBridgeStyle.PrecastGirder,
                RoadBridgeStyle.SteelThrough, RoadBridgeStyle.Viaduct
            };
            for (int i = 0; i < bridgeStyles.Length; i++)
            {
                RoadBridgeKit kit = RoadStructurePresets.CreateBridge(bridgeStyles[i]);
                Assert.That(kit.style, Is.EqualTo(bridgeStyles[i]));
                Assert.That(kit.deckThickness, Is.GreaterThan(0f));
                Assert.That(kit.moduleLength, Is.GreaterThanOrEqualTo(1f));
                Assert.That(kit.barrierHeight, Is.GreaterThan(0f));
                Assert.That(kit.lod1ScreenRelativeHeight, Is.InRange(0.01f, 0.8f));
                Object.DestroyImmediate(kit);
            }

            RoadTunnelStyle[] tunnelStyles =
            {
                RoadTunnelStyle.Box, RoadTunnelStyle.CutAndCover, RoadTunnelStyle.Arched
            };
            for (int i = 0; i < tunnelStyles.Length; i++)
            {
                RoadTunnelKit kit = RoadStructurePresets.CreateTunnel(tunnelStyles[i]);
                Assert.That(kit.style, Is.EqualTo(tunnelStyles[i]));
                Assert.That(kit.shellThickness, Is.GreaterThan(0f));
                Assert.That(kit.clearHeight, Is.GreaterThan(2f));
                Assert.That(kit.moduleLength, Is.GreaterThanOrEqualTo(1f));
                Assert.That(kit.lod1ScreenRelativeHeight, Is.InRange(0.01f, 0.8f));
            Assert.That(kit.buildTechnicalExits, Is.False);
                Object.DestroyImmediate(kit);
            }
        }

        [Test]
        public void StructureStableIdsPersistAndNetworkSyncRekeysDuplicatedSpans()
        {
            GameObject originalObject = Track(new GameObject("Original structure span"));
            RoadStructureSpan original = originalObject.AddComponent<RoadStructureSpan>();
            string originalId = original.StableId;

            string json = EditorJsonUtility.ToJson(original);
            GameObject restoredObject = Track(new GameObject("Restored structure span"));
            RoadStructureSpan restored = restoredObject.AddComponent<RoadStructureSpan>();
            EditorJsonUtility.FromJsonOverwrite(json, restored);
            Assert.That(restored.StableId, Is.EqualTo(originalId));

            GameObject duplicateObject = Track(Object.Instantiate(originalObject));
            duplicateObject.name = "Duplicated structure span";
            RoadStructureSpan duplicate = duplicateObject.GetComponent<RoadStructureSpan>();
            Assert.That(duplicate, Is.Not.Null);
            Assert.That(duplicate.StableId, Is.EqualTo(originalId),
                "Unity duplication initially copies serialized identity; network migration must rekey it.");

            RoadNetwork network = Track(new GameObject("Structure network")).AddComponent<RoadNetwork>();
            network.SynchronizeFromLegacyConnections();
            Assert.That(original.StableId, Is.Not.EqualTo(duplicate.StableId));
            Assert.That(network.Structures, Does.Contain(original));
            Assert.That(network.Structures, Does.Contain(duplicate));

            string originalAfterSync = original.StableId;
            string duplicateAfterSync = duplicate.StableId;
            network.SynchronizeFromLegacyConnections();
            Assert.That(original.StableId, Is.EqualTo(originalAfterSync));
            Assert.That(duplicate.StableId, Is.EqualTo(duplicateAfterSync));
        }

        [Test]
        public void EffectiveStationsRejectNonFiniteSerializedValuesAndInvalidKind()
        {
            GameObject roadObject = Track(new GameObject("Invalid station road"));
            roadObject.AddComponent<RoadSection>().length = 20f;
            RoadStructureSpan span = roadObject.AddComponent<RoadStructureSpan>();
            span.Section = roadObject.GetComponent<RoadSection>();
            span.StartStation = 0f;
            span.EndStation = 20f;

            SerializedObject serializedSpan = new SerializedObject(span);
            serializedSpan.FindProperty("startStation").floatValue = float.NaN;
            serializedSpan.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(span.TryGetEffectiveStations(out _, out _, out string startReason), Is.False);
            Assert.That(startReason, Does.Contain("finite"));

            serializedSpan = new SerializedObject(span);
            serializedSpan.FindProperty("startStation").floatValue = 0f;
            serializedSpan.FindProperty("endStation").floatValue = float.PositiveInfinity;
            serializedSpan.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(span.TryGetEffectiveStations(out _, out _, out string endReason), Is.False);
            Assert.That(endReason, Does.Contain("finite"));

            serializedSpan = new SerializedObject(span);
            serializedSpan.FindProperty("endStation").floatValue = 20f;
            serializedSpan.FindProperty("kind").intValue = int.MaxValue;
            serializedSpan.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(span.TryGetEffectiveStations(out _, out _, out string kindReason), Is.False);
            Assert.That(kindReason, Does.Contain("valid bridge or tunnel"));
        }

        [Test]
        public void CorruptKitOrBuildSettingsFailBeforeReplacingStructureOrExcavatingTerrain()
        {
            Terrain terrain = CreateTerrain("Corrupt structure terrain", new Vector3(-16f, 0f, -16f));
            ConfigureTerrain(terrain.terrainData);
            GameObject roadObject = Track(new GameObject("Corrupt structure road"));
            RoadSection road = roadObject.AddComponent<RoadSection>();
            road.length = 20f;
            RoadStructureSpan span = roadObject.AddComponent<RoadStructureSpan>();
            span.Section = road;
            span.Kind = RoadStructureKind.Bridge;
            span.StartStation = 0f;
            span.EndStation = 20f;

            RoadBridgeKit kit = Track(RoadStructurePresets.CreateBridge(RoadBridgeStyle.Slab));
            kit.supportSpacing = 60f;
            span.BridgeKit = kit;
            RoadTerrainExcavationSettings excavation = span.Excavation;
            excavation.enabled = true;
            excavation.clearanceWidth = 8f;
            excavation.pathSampleSpacing = 2f;
            excavation.lowerHeightmap = true;
            excavation.excavationDepth = 2f;
            excavation.cutTerrainHoles = true;
            excavation.cutPortalHoles = false;
            excavation.clearDetails = true;
            excavation.removeTrees = true;

            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string initialBuildError), Is.True, initialBuildError);
            GameObject builtRoot = span.GeneratedRoot;
            RoadTerrainExcavationSnapshot builtSnapshot = span.ExcavationSnapshot;
            Assert.That(builtRoot, Is.Not.Null);
            Assert.That(builtSnapshot, Is.Not.Null);
            Assert.That(builtSnapshot.TerrainCount, Is.EqualTo(1));

            float[,] appliedHeights = terrain.terrainData.GetHeights(0, 0, 33, 33);
            bool[,] appliedHoles = terrain.terrainData.GetHoles(0, 0,
                terrain.terrainData.holesResolution, terrain.terrainData.holesResolution);
            int[,] appliedDetails = terrain.terrainData.GetDetailLayer(0, 0, 16, 16, 0);
            TreeInstance[] appliedTrees = terrain.terrainData.treeInstances;

            kit.deckThickness = float.NaN;
            AssertBuildRejectedWithoutMutation(span, builtRoot, builtSnapshot, terrain,
                appliedHeights, appliedHoles, appliedDetails, appliedTrees, "RoadBridgeKit.deckThickness");

            kit.deckThickness = 0.8f;
            span.BridgeSupportSettings.minimumClearance = float.PositiveInfinity;
            AssertBuildRejectedWithoutMutation(span, builtRoot, builtSnapshot, terrain,
                appliedHeights, appliedHoles, appliedDetails, appliedTrees, "minimumClearance");

            span.BridgeSupportSettings.minimumClearance = 5.5f;
            span.BridgeSupportSettings.manualStations.Add(float.NaN);
            AssertBuildRejectedWithoutMutation(span, builtRoot, builtSnapshot, terrain,
                appliedHeights, appliedHoles, appliedDetails, appliedTrees, "manualStations");
            span.BridgeSupportSettings.manualStations.Clear();

            span.BridgeSupportSettings.worldExclusionZones.Add(
                new Bounds(new Vector3(float.NaN, 0f, 0f), Vector3.one));
            AssertBuildRejectedWithoutMutation(span, builtRoot, builtSnapshot, terrain,
                appliedHeights, appliedHoles, appliedDetails, appliedTrees, "exclusion zone");

            span.BridgeSupportSettings.worldExclusionZones.Clear();
            excavation.pathSampleSpacing = float.NegativeInfinity;
            AssertBuildRejectedWithoutMutation(span, builtRoot, builtSnapshot, terrain,
                appliedHeights, appliedHoles, appliedDetails, appliedTrees, "pathSampleSpacing");

            excavation.pathSampleSpacing = 2f;
            kit.style = (RoadBridgeStyle)int.MaxValue;
            AssertBuildRejectedWithoutMutation(span, builtRoot, builtSnapshot, terrain,
                appliedHeights, appliedHoles, appliedDetails, appliedTrees, "valid bridge style");

            span.Kind = RoadStructureKind.Tunnel;
            RoadTunnelKit tunnelKit = Track(RoadStructurePresets.CreateTunnel(RoadTunnelStyle.Box));
            span.TunnelKit = tunnelKit;
            tunnelKit.clearHeight = float.NegativeInfinity;
            AssertBuildRejectedWithoutMutation(span, builtRoot, builtSnapshot, terrain,
                appliedHeights, appliedHoles, appliedDetails, appliedTrees, "RoadTunnelKit.clearHeight");

            tunnelKit.clearHeight = 5.2f;
            tunnelKit.style = (RoadTunnelStyle)int.MaxValue;
            AssertBuildRejectedWithoutMutation(span, builtRoot, builtSnapshot, terrain,
                appliedHeights, appliedHoles, appliedDetails, appliedTrees, "valid tunnel style");

            tunnelKit.style = RoadTunnelStyle.Box;
            road.referencePlaneNormal = Vector3.zero;
            AssertBuildRejectedWithoutMutation(span, builtRoot, builtSnapshot, terrain,
                appliedHeights, appliedHoles, appliedDetails, appliedTrees, "road section is invalid");
        }

        [Test]
        public void BridgeSupportsUseSortedManualStationsAndHonorWorldExclusions()
        {
            var settings = new RoadBridgeSupportSettings
            {
                manualStations = new List<float> { 20f, 10f, 20.05f, -1f, 39.95f, float.NaN, 1f },
                worldExclusionZones = new List<Bounds> { new Bounds(new Vector3(5f, 4f, 0f), new Vector3(10f, 4f, 10f)) }
            };
            List<float> manual = RoadStructureBuildUtility.GetBridgeSupportStations(0f, 40f, 12f, settings);
            Assert.That(manual, Is.EqualTo(new[] { 1f, 10f, 20f }));
            Assert.That(RoadStructureBuildUtility.IsBridgeSupportExcluded(new Vector3(5f, 4f, 0f), settings), Is.True);
            Assert.That(RoadStructureBuildUtility.IsBridgeSupportExcluded(new Vector3(20f, 4f, 0f), settings), Is.False);

            settings.manualStations.Clear();
            Assert.That(RoadStructureBuildUtility.GetBridgeSupportStations(0f, 40f, 12f, settings),
                Is.EqualTo(new[] { 6f, 18f, 30f }));
        }

        [Test]
        public void PrefabBoundsAndCenterCompensationHandleStartPivotUnderYaw()
        {
            GameObject module = Track(new GameObject("Start-pivot module"));
            module.transform.SetPositionAndRotation(new Vector3(20f, 3f, -15f), Quaternion.Euler(0f, 45f, 0f));
            GameObject meshObject = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            meshObject.transform.SetParent(module.transform, false);
            meshObject.transform.localPosition = new Vector3(0f, 0f, 2.5f);

            Bounds localBounds = RoadStructureBuildUtility.CalculatePrefabLocalBounds(module.transform);
            Assert.That(Vector3.Distance(localBounds.center, new Vector3(0f, 0f, 2.5f)), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(localBounds.size, Vector3.one), Is.LessThan(0.001f));

            Vector3 desiredCenter = new Vector3(-4f, 8f, 11f);
            Quaternion yaw = Quaternion.Euler(0f, 45f, 0f);
            Vector3 fittedScale = new Vector3(2f, 3f, 6f);
            Vector3 compensatedRoot = RoadStructureBuildUtility.CalculatePrefabRootPosition(
                desiredCenter, yaw, localBounds, fittedScale);
            Vector3 actualCenter = compensatedRoot + yaw * Vector3.Scale(localBounds.center, fittedScale);
            Assert.That(Vector3.Distance(actualCenter, desiredCenter), Is.LessThan(0.001f));
        }

        [Test]
        public void InclinedBridgeModulesFollowSpatialChordsAndOverlapEverySeam()
        {
            GameObject roadObject = Track(new GameObject("Inclined bridge road"));
            RoadSection road = roadObject.AddComponent<RoadSection>();
            road.length = 24f;
            road.verticalProfile = new RoadVerticalProfile
            {
                keys = new List<RoadVerticalKey>
                {
                    new RoadVerticalKey { station = 0f, elevation = 0f },
                    new RoadVerticalKey { station = 24f, elevation = 2.4f }
                }
            };
            RoadStructureSpan span = roadObject.AddComponent<RoadStructureSpan>();
            span.Section = road;
            span.Kind = RoadStructureKind.Bridge;
            span.StartStation = 0f;
            span.EndStation = 24f;
            RoadBridgeKit kit = Track(RoadStructurePresets.CreateBridge(RoadBridgeStyle.Slab));
            kit.moduleLength = 8f;
            span.BridgeKit = kit;

            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string buildError), Is.True, buildError);
            Transform[] generatedTransforms = span.GeneratedRoot.GetComponentsInChildren<Transform>(true);
            var decks = new List<Transform>();
            for (int i = 0; i < generatedTransforms.Length; i++)
                if (generatedTransforms[i].name == "Deck module") decks.Add(generatedTransforms[i]);
            Assert.That(decks.Count, Is.EqualTo(3));

            for (int i = 0; i < decks.Count; i++)
            {
                float from = i * 8f;
                float to = from + 8f;
                Vector3 start = road.EvaluatePath(from).Position;
                Vector3 end = road.EvaluatePath(to).Position;
                Transform deck = decks[i];
                Vector3 chordDirection = (end - start).normalized;
                Assert.That(Vector3.Dot(deck.forward, chordDirection), Is.GreaterThan(0.999f));
                Assert.That(deck.lossyScale.z, Is.GreaterThan(Vector3.Distance(start, end) + 0.07f));
                AssertPointWithinModule(deck, start);
                AssertPointWithinModule(deck, end);
                if (i > 0)
                {
                    Vector3 sharedStation = road.EvaluatePath(from).Position;
                    AssertPointWithinModule(decks[i - 1], sharedStation);
                    AssertPointWithinModule(deck, sharedStation);
                }
            }

            Assert.That(RoadStructureBuildUtility.TryRestore(span, out string restoreError), Is.True, restoreError);
        }

        [Test]
        public void BridgeClearanceWarningMeasuresTheBuiltGirderSoffit()
        {
            GameObject bridgeObject = Track(new GameObject("Girder clearance bridge road"));
            bridgeObject.transform.position = new Vector3(0f, 6.6f, 0f);
            RoadSection bridgeRoad = bridgeObject.AddComponent<RoadSection>();
            bridgeRoad.length = 40f;
            RoadStructureSpan span = bridgeObject.AddComponent<RoadStructureSpan>();
            span.Section = bridgeRoad;
            span.Kind = RoadStructureKind.Bridge;
            span.StartStation = 0f;
            span.EndStation = 40f;
            RoadBridgeKit kit = Track(RoadStructurePresets.CreateBridge(RoadBridgeStyle.Viaduct));
            kit.supportSpacing = 80f;
            span.BridgeKit = kit;
            Assert.That(span.BridgeSupportSettings.minimumClearance, Is.EqualTo(5.5f),
                "The default remains an advisory warning threshold.");

            GameObject crossingObject = Track(new GameObject("Lower crossing road"));
            crossingObject.transform.SetPositionAndRotation(new Vector3(-12f, 0f, 20f),
                Quaternion.Euler(0f, 90f, 0f));
            RoadSection crossingRoad = crossingObject.AddComponent<RoadSection>();
            crossingRoad.length = 24f;

            LogAssert.Expect(LogType.Warning, new Regex(
                @"^Bridge span has 5[.,]2 m estimated structural soffit clearance above road 'Lower crossing road' near station [0-9]+[.,][0-9]+ m; advisory warning threshold is 5[.,]5 m\. This estimate includes the deck, girders, bearings, abutments, and generated pier caps; it is diagnostic only and does not certify structural adequacy or code clearance\. Raise the bridge profile or lower/realign the crossing road\.$"));
            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string buildError), Is.True, buildError,
                "The 5.5 m clearance setting is an advisory warning and must not reject the build.");

            Transform girder = null;
            Transform[] generated = span.GeneratedRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < generated.Length; i++)
            {
                if (generated[i].name == "Precast girder")
                {
                    girder = generated[i];
                    break;
                }
            }
            Assert.That(girder, Is.Not.Null);
            BoxCollider girderCollider = girder.GetComponent<BoxCollider>();
            Assert.That(girderCollider, Is.Not.Null);
            Physics.SyncTransforms();
            Assert.That(girderCollider.bounds.min.y, Is.EqualTo(5.2f).Within(0.01f),
                "The warning must use the girder's lower face, below the deck soffit.");
        }

        [Test]
        public void BridgeClearanceSamplesManualPierCapsAndExcludesTheGroundedPier()
        {
            GameObject bridgeObject = Track(new GameObject("Pier cap clearance bridge road"));
            bridgeObject.transform.position = new Vector3(0f, 7.1f, 0f);
            RoadSection bridgeRoad = bridgeObject.AddComponent<RoadSection>();
            bridgeRoad.length = 40f;
            RoadStructureSpan span = bridgeObject.AddComponent<RoadStructureSpan>();
            span.Section = bridgeRoad;
            span.Kind = RoadStructureKind.Bridge;
            span.StartStation = 0f;
            span.EndStation = 40f;
            RoadBridgeKit kit = Track(RoadStructurePresets.CreateBridge(RoadBridgeStyle.Slab));
            span.BridgeKit = kit;
            span.BridgeSupportSettings.manualStations.Add(20.5f);
            span.BridgeSupportSettings.minimumClearance = 5.5f;

            GameObject crossingObject = Track(new GameObject("Elevated crossing road"));
            crossingObject.transform.SetPositionAndRotation(new Vector3(-12f, 6.2f, 20.8f),
                Quaternion.Euler(0f, 90f, 0f));
            RoadSection crossingRoad = crossingObject.AddComponent<RoadSection>();
            crossingRoad.length = 24f;

            LogAssert.Expect(LogType.Warning, new Regex(
                @"^Bridge span has -0[.,]9 m estimated structural soffit clearance above road 'Elevated crossing road' near station 20[.,]5 m; advisory warning threshold is 5[.,]5 m\. This estimate includes the deck, girders, bearings, abutments, and generated pier caps; it is diagnostic only and does not certify structural adequacy or code clearance\. Raise the bridge profile or lower/realign the crossing road\.$"));
            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string buildError), Is.True, buildError);

            Transform cap = null;
            Transform[] generated = span.GeneratedRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < generated.Length; i++)
            {
                if (generated[i].name == "Pier cap")
                {
                    cap = generated[i];
                    break;
                }
            }
            Assert.That(cap, Is.Not.Null);
            BoxCollider capCollider = cap.GetComponent<BoxCollider>();
            Assert.That(capCollider, Is.Not.Null);
            Physics.SyncTransforms();
            Assert.That(capCollider.bounds.min.y, Is.EqualTo(5.32f).Within(0.01f));
            Assert.That(Mathf.Abs(capCollider.bounds.center.z - crossingRoad.EvaluatePath(12f).Position.z),
                Is.LessThan(capCollider.bounds.extents.z),
                "The crossing lies inside the cap's longitudinal footprint.");
            Assert.That(capCollider.bounds.min.y - crossingRoad.EvaluatePath(12f).Position.y,
                Is.EqualTo(-0.88f).Within(0.01f),
                "The sampled cap soffit determines the diagnostic; the pier's ground contact is not the clearance envelope.");
        }

        [Test]
        public void FallbackArchedTunnelRoofHasArchShapedCollidersAndLeavesTheLumenClear()
        {
            GameObject roadObject = Track(new GameObject("Arched collider test road"));
            RoadSection road = roadObject.AddComponent<RoadSection>();
            road.length = 16f;
            RoadStructureSpan span = roadObject.AddComponent<RoadStructureSpan>();
            span.Section = road;
            span.Kind = RoadStructureKind.Tunnel;
            span.StartStation = 0f;
            span.EndStation = 16f;
            RoadTunnelKit kit = Track(RoadStructurePresets.CreateTunnel(RoadTunnelStyle.Arched));
            kit.archedModulePrefab = null;
            kit.buildPortalFrames = false;
            kit.buildServiceWalks = false;
            kit.buildLightHousings = false;
            kit.buildVentHousings = false;
            kit.buildTechnicalExits = false;
            span.TunnelKit = kit;

            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string buildError), Is.True, buildError);
            Transform[] generated = span.GeneratedRoot.GetComponentsInChildren<Transform>(true);
            int roofParts = 0;
            for (int i = 0; i < generated.Length; i++)
            {
                if (generated[i].name != "Arched tunnel shell") continue;
                roofParts++;
                Assert.That(generated[i].GetComponent<BoxCollider>(), Is.Not.Null,
                    "Each fallback arch segment needs a collision surface that follows the arch.");
            }
            Assert.That(roofParts, Is.GreaterThan(0));

            Physics.SyncTransforms();
            RoadPathSample sample = road.EvaluatePath(10f);
            float interiorWidth = road.RoadWidth + kit.sideClearance * 2f;
            float radius = interiorWidth * 0.5f;
            float wallHeight = Mathf.Max(0.8f, kit.clearHeight - radius);
            float lateralOffset = radius * 0.5f;
            float expectedArchHeight = wallHeight + Mathf.Sqrt(radius * radius - lateralOffset * lateralOffset);
            Vector3 origin = sample.Position + sample.Lateral * lateralOffset + Vector3.up * 0.5f;
            Assert.That(Physics.Raycast(origin, Vector3.up, out RaycastHit hit,
                kit.clearHeight + kit.shellThickness + 1f), Is.True,
                "An upward ray must contact the arch above the road.");
            Assert.That(hit.collider.transform.IsChildOf(span.GeneratedRoot.transform), Is.True);
            Assert.That(hit.point.y, Is.EqualTo(expectedArchHeight).Within(0.35f),
                "The roof contact height should fall with the arch toward the sides.");
            Assert.That(hit.point.y, Is.LessThan(kit.clearHeight - 0.2f),
                "A flat box across the arch would incorrectly reduce the lumen to the crown height.");

            Vector3 clearPoint = sample.Position + sample.Lateral * lateralOffset +
                                 Vector3.up * (expectedArchHeight - 0.35f);
            Assert.That(Physics.CheckSphere(clearPoint, 0.1f), Is.False,
                "A vehicle-sized interior point below the arch must remain free of collision.");
        }

        [Test]
        public void ArchedTunnelUsesVentPrefabAndKeepsAnArchedProxyLod()
        {
            GameObject roadObject = Track(new GameObject("Arched vent test road"));
            RoadSection road = roadObject.AddComponent<RoadSection>();
            road.length = 48f;
            RoadStructureSpan span = roadObject.AddComponent<RoadStructureSpan>();
            span.Section = road;
            span.Kind = RoadStructureKind.Tunnel;
            span.StartStation = 0f;
            span.EndStation = 48f;
            RoadTunnelKit kit = Track(RoadStructurePresets.CreateTunnel(RoadTunnelStyle.Arched));
            kit.buildPortalFrames = false;
            kit.buildServiceWalks = false;
            kit.buildLightHousings = false;
            kit.buildVentHousings = true;
            kit.ventSpacing = 12f;
            kit.ventHousingPrefab = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            span.TunnelKit = kit;

            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string buildError), Is.True, buildError);
            Transform[] generatedTransforms = span.GeneratedRoot.GetComponentsInChildren<Transform>(true);
            int vents = 0;
            int archedProxySegments = 0;
            int flatProxyRoofs = 0;
            for (int i = 0; i < generatedTransforms.Length; i++)
            {
                string name = generatedTransforms[i].name;
                if (name.StartsWith("Tunnel ventilation housing")) vents++;
                if (name.StartsWith("Tunnel LOD arched roof proxy segment")) archedProxySegments++;
                if (name == "Tunnel LOD roof proxy") flatProxyRoofs++;
            }
            Assert.That(vents, Is.EqualTo(4));
            Assert.That(archedProxySegments, Is.GreaterThan(0));
            Assert.That(flatProxyRoofs, Is.EqualTo(0));

            road.shape = RoadSectionShape.CircularCurve;
            road.curveRadius = 40f;
            road.curveAngleDegrees = 90f;
            Assert.That(RoadStructureBuildUtility.RigidModulesNeedCurveWarning(road, 0f, road.PathLength,
                20f, out float maximumTurn), Is.True);
            Assert.That(maximumTurn, Is.GreaterThan(RoadStructureBuildUtility.RigidModuleCurveWarningDegrees));
            Assert.That(RoadStructureBuildUtility.TryRestore(span, out string restoreError), Is.True, restoreError);
        }

        [Test]
        public void BridgeLodStoresKitTransitionAndKeepsDeckProxyAtSmallScreenHeights()
        {
            GameObject roadObject = Track(new GameObject("Bridge LOD contract road"));
            RoadSection road = roadObject.AddComponent<RoadSection>();
            road.length = 40f;
            RoadStructureSpan span = roadObject.AddComponent<RoadStructureSpan>();
            span.Section = road;
            span.Kind = RoadStructureKind.Bridge;
            span.StartStation = 0f;
            span.EndStation = 40f;
            RoadBridgeKit kit = Track(RoadStructurePresets.CreateBridge(RoadBridgeStyle.Slab));
            kit.lod1ScreenRelativeHeight = 0.72f;
            span.BridgeKit = kit;

            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string buildError), Is.True, buildError);
            LOD[] lods = AssertStoredTwoLevelLodContract(span, kit.lod1ScreenRelativeHeight);
            Assert.That(ContainsRendererNamed(lods[0].renderers, "Deck module"), Is.True);
            Assert.That(ContainsRendererNamed(lods[1].renderers, "Bridge LOD proxy"), Is.True);

            RoadPathSample deckSample = road.EvaluatePath(10f);
            Vector3 deckInterior = deckSample.Position - deckSample.Normal * (kit.deckThickness * 0.5f);
            Assert.That(ContainsRendererBoundsPoint(lods[1].renderers, "Bridge LOD proxy", deckInterior), Is.True,
                "The last LOD must retain the deck envelope below the configured detail-to-proxy transition.");
        }

        [Test]
        public void TunnelLodStoresKitTransitionAndKeepsArchedEnclosureAtSmallScreenHeights()
        {
            GameObject roadObject = Track(new GameObject("Tunnel LOD contract road"));
            RoadSection road = roadObject.AddComponent<RoadSection>();
            road.length = 48f;
            RoadStructureSpan span = roadObject.AddComponent<RoadStructureSpan>();
            span.Section = road;
            span.Kind = RoadStructureKind.Tunnel;
            span.StartStation = 0f;
            span.EndStation = 48f;
            RoadTunnelKit kit = Track(RoadStructurePresets.CreateTunnel(RoadTunnelStyle.Arched));
            kit.archedModulePrefab = null;
            kit.buildPortalFrames = false;
            kit.buildServiceWalks = false;
            kit.buildLightHousings = false;
            kit.buildVentHousings = false;
            kit.buildTechnicalExits = false;
            kit.lod1ScreenRelativeHeight = 0.34f;
            span.TunnelKit = kit;

            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string buildError), Is.True, buildError);
            LOD[] lods = AssertStoredTwoLevelLodContract(span, kit.lod1ScreenRelativeHeight);
            Assert.That(ContainsRendererNamed(lods[0].renderers, "Arched tunnel shell"), Is.True);
            Assert.That(ContainsRendererNamed(lods[1].renderers, "Tunnel LOD arched roof proxy segment"), Is.True);
            Assert.That(ContainsRendererNamed(lods[1].renderers, "Tunnel LOD left wall proxy"), Is.True);
            Assert.That(ContainsRendererNamed(lods[1].renderers, "Tunnel LOD right wall proxy"), Is.True);

            RoadPathSample sample = road.EvaluatePath(12f);
            Renderer leftWall = FindRendererNamed(lods[1].renderers, "Tunnel LOD left wall proxy");
            Renderer rightWall = FindRendererNamed(lods[1].renderers, "Tunnel LOD right wall proxy");
            Assert.That(Vector3.Dot(leftWall.bounds.center - sample.Position, sample.Lateral),
                Is.LessThan(-road.RoadWidth * 0.5f));
            Assert.That(Vector3.Dot(rightWall.bounds.center - sample.Position, sample.Lateral),
                Is.GreaterThan(road.RoadWidth * 0.5f));

            Renderer highestArchProxy = null;
            for (int i = 0; i < lods[1].renderers.Length; i++)
            {
                Renderer candidate = lods[1].renderers[i];
                if (candidate != null && candidate.name.StartsWith("Tunnel LOD arched roof proxy segment") &&
                    (highestArchProxy == null || candidate.bounds.max.y > highestArchProxy.bounds.max.y))
                    highestArchProxy = candidate;
            }
            Assert.That(highestArchProxy, Is.Not.Null);
            Assert.That(highestArchProxy.bounds.max.y, Is.GreaterThan(sample.Position.y + kit.clearHeight),
                "The last LOD must preserve both walls and the arch after the detailed shell switches out.");
        }

        [Test]
        public void TunnelTechnicalExitsRespectSideSpacingAndStayNonCollidableInTheWall()
        {
            GameObject roadObject = Track(new GameObject("Technical exit test road"));
            RoadSection road = roadObject.AddComponent<RoadSection>();
            road.length = 48f;
            RoadStructureSpan span = roadObject.AddComponent<RoadStructureSpan>();
            span.Section = road;
            span.Kind = RoadStructureKind.Tunnel;
            span.StartStation = 0f;
            span.EndStation = 48f;

            RoadTunnelKit kit = Track(RoadStructurePresets.CreateTunnel(RoadTunnelStyle.Box));
            kit.buildPortalFrames = false;
            kit.buildServiceWalks = false;
            kit.buildLightHousings = false;
            kit.buildTechnicalExits = true;
            kit.technicalExitSide = RoadTunnelTechnicalExitSide.Both;
            kit.technicalExitSpacing = 12f;
            kit.technicalExitWidth = 1.2f;
            kit.technicalExitHeight = 2.2f;
            kit.technicalExitDepth = 0.3f;
            span.TunnelKit = kit;

            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string buildError), Is.True, buildError);
            Transform[] parts = span.GeneratedRoot.GetComponentsInChildren<Transform>(true);
            var leftPanels = new List<Transform>();
            var rightPanels = new List<Transform>();
            Vector3 pathOrigin = road.EvaluatePath(0f).Position;
            Vector3 pathForward = road.EvaluatePath(0f).Tangent;
            for (int i = 0; i < parts.Length; i++)
            {
                string partName = parts[i].name;
                if (partName.StartsWith("Tunnel technical exit"))
                    Assert.That(parts[i].GetComponents<Collider>(), Is.Empty,
                        "Technical-exit detail must not add a collider inside the tunnel lumen.");
                if (partName == "Tunnel technical exit Left panel") leftPanels.Add(parts[i]);
                if (partName == "Tunnel technical exit Right panel") rightPanels.Add(parts[i]);
            }

            Assert.That(leftPanels, Has.Count.EqualTo(4));
            Assert.That(rightPanels, Has.Count.EqualTo(4));
            var expectedStations = new[] { 6f, 18f, 30f, 42f };
            var leftStations = new List<float>();
            var rightStations = new List<float>();
            float interiorHalfWidth = (road.RoadWidth + kit.sideClearance * 2f) * 0.5f;
            for (int i = 0; i < leftPanels.Count; i++)
            {
                float station = Vector3.Dot(leftPanels[i].position - pathOrigin, pathForward);
                leftStations.Add(station);
                RoadPathSample sample = road.EvaluatePath(station);
                float lateral = Vector3.Dot(leftPanels[i].position - sample.Position, sample.Lateral);
                Assert.That(lateral, Is.LessThan(-interiorHalfWidth), "Left door panel belongs on the left wall.");

                station = Vector3.Dot(rightPanels[i].position - pathOrigin, pathForward);
                rightStations.Add(station);
                sample = road.EvaluatePath(station);
                lateral = Vector3.Dot(rightPanels[i].position - sample.Position, sample.Lateral);
                Assert.That(lateral, Is.GreaterThan(interiorHalfWidth), "Right door panel belongs on the right wall.");
            }
            leftStations.Sort();
            rightStations.Sort();
            for (int i = 0; i < expectedStations.Length; i++)
            {
                Assert.That(Mathf.Abs(leftStations[i] - expectedStations[i]), Is.LessThan(0.01f));
                Assert.That(Mathf.Abs(rightStations[i] - expectedStations[i]), Is.LessThan(0.01f));
                if (i > 0)
                {
                    Assert.That(Mathf.Abs((leftStations[i] - leftStations[i - 1]) - kit.technicalExitSpacing), Is.LessThan(0.01f));
                    Assert.That(Mathf.Abs((rightStations[i] - rightStations[i - 1]) - kit.technicalExitSpacing), Is.LessThan(0.01f));
                }
            }

            Assert.That(RoadStructureBuildUtility.TryRestore(span, out string restoreError), Is.True, restoreError);
            kit.technicalExitSide = RoadTunnelTechnicalExitSide.Right;
            kit.technicalExitPrefab = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            Assert.That(RoadStructureBuildUtility.TryBuild(span, out buildError), Is.True, buildError);
            GameObject prefabBuildRoot = span.GeneratedRoot;
            Transform[] prefabParts = prefabBuildRoot.GetComponentsInChildren<Transform>(true);
            int prefabExitCount = 0;
            for (int i = 0; i < prefabParts.Length; i++)
            {
                if (!prefabParts[i].name.StartsWith("Tunnel technical exit Right ("))
                    continue;
                prefabExitCount++;
                Assert.That(prefabParts[i].GetComponentsInChildren<Collider>(true), Is.Empty,
                    "Optional technical-exit prefabs are rendered without colliders.");
            }
            Assert.That(prefabExitCount, Is.EqualTo(4));

            kit.technicalExitHeight = float.NaN;
            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string invalidDimensionReason), Is.False);
            Assert.That(invalidDimensionReason, Does.Contain("technicalExitHeight"));
            Assert.That(span.GeneratedRoot, Is.SameAs(prefabBuildRoot));
            Assert.That(RoadStructureBuildUtility.TryRestore(span, out restoreError), Is.True, restoreError);
        }

        [Test]
        public void TerrainExcavationRestoresMultipleTerrainsAndRejectsConflictsAtomically()
        {
            Terrain first = CreateTerrain("First terrain", new Vector3(-16f, 0f, -16f));
            Terrain second = CreateTerrain("Second terrain", new Vector3(16f, 0f, -16f));
            ConfigureTerrain(first.terrainData);
            ConfigureTerrain(second.terrainData);
            float[,] firstHeightsBefore = first.terrainData.GetHeights(0, 0, 33, 33);
            float[,] secondHeightsBefore = second.terrainData.GetHeights(0, 0, 33, 33);
            bool[,] firstHolesBefore = first.terrainData.GetHoles(0, 0, first.terrainData.holesResolution, first.terrainData.holesResolution);
            bool[,] secondHolesBefore = second.terrainData.GetHoles(0, 0, second.terrainData.holesResolution, second.terrainData.holesResolution);
            int[,] firstDetailsBefore = first.terrainData.GetDetailLayer(0, 0, 16, 16, 0);
            int[,] secondDetailsBefore = second.terrainData.GetDetailLayer(0, 0, 16, 16, 0);
            TreeInstance[] firstTreesBefore = first.terrainData.treeInstances;
            TreeInstance[] secondTreesBefore = second.terrainData.treeInstances;

            GameObject roadObject = Track(new GameObject("Terrain test road"));
            roadObject.transform.SetPositionAndRotation(new Vector3(-10f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f));
            RoadSection road = roadObject.AddComponent<RoadSection>();
            road.length = 60f;
            var settings = new RoadTerrainExcavationSettings
            {
                enabled = true,
                clearanceWidth = 8f,
                pathSampleSpacing = 2f,
                lowerHeightmap = true,
                excavationDepth = 1f,
                cutTerrainHoles = true,
                removeTrees = true,
                clearDetails = true
            };

            Assert.That(RoadTerrainExcavationUtility.TryBuild(road, 0f, 60f, settings,
                "Test structure excavation", out RoadTerrainExcavationSnapshot snapshot, out string buildError),
                Is.True, buildError);
            Assert.That(snapshot.TerrainCount, Is.EqualTo(2));
            Assert.That(first.terrainData.GetHeights(0, 0, 33, 33)[16, 16], Is.LessThan(firstHeightsBefore[16, 16]));
            Assert.That(second.terrainData.GetHeights(0, 0, 33, 33)[16, 16], Is.LessThan(secondHeightsBefore[16, 16]));
            Assert.That(first.terrainData.GetHoles(0, 0, first.terrainData.holesResolution, first.terrainData.holesResolution)[16, 16], Is.False);
            Assert.That(second.terrainData.treeInstances, Is.Empty);

            float[,] firstApplied = first.terrainData.GetHeights(0, 0, 33, 33);
            float[,] secondApplied = second.terrainData.GetHeights(0, 0, 33, 33);
            float[,] conflicting = first.terrainData.GetHeights(0, 0, 33, 33);
            conflicting[10, 10] = Mathf.Clamp01(conflicting[10, 10] + 0.03f);
            first.terrainData.SetHeights(0, 0, conflicting);

            Assert.That(RoadTerrainExcavationUtility.TryRestore(snapshot, "Conflicting restore", out string conflictReason), Is.False);
            Assert.That(conflictReason, Does.Contain("changed after excavation"));
            Assert.That(second.terrainData.GetHeights(0, 0, 33, 33), Is.EqualTo(secondApplied));

            first.terrainData.SetHeights(0, 0, firstApplied);
            Assert.That(RoadTerrainExcavationUtility.TryRestore(snapshot, "Restore exact terrain", out string restoreError),
                Is.True, restoreError);
            Assert.That(first.terrainData.GetHeights(0, 0, 33, 33), Is.EqualTo(firstHeightsBefore));
            Assert.That(second.terrainData.GetHeights(0, 0, 33, 33), Is.EqualTo(secondHeightsBefore));
            Assert.That(first.terrainData.GetHoles(0, 0, first.terrainData.holesResolution, first.terrainData.holesResolution), Is.EqualTo(firstHolesBefore));
            Assert.That(second.terrainData.GetHoles(0, 0, second.terrainData.holesResolution, second.terrainData.holesResolution), Is.EqualTo(secondHolesBefore));
            Assert.That(first.terrainData.GetDetailLayer(0, 0, 16, 16, 0), Is.EqualTo(firstDetailsBefore));
            Assert.That(second.terrainData.GetDetailLayer(0, 0, 16, 16, 0), Is.EqualTo(secondDetailsBefore));
            AssertTreeArraysEqual(firstTreesBefore, first.terrainData.treeInstances);
            AssertTreeArraysEqual(secondTreesBefore, second.terrainData.treeInstances);

            // A second restore is a no-op and remains successful.
            Assert.That(RoadTerrainExcavationUtility.TryRestore(snapshot, "Idempotent restore", out string repeatedError),
                Is.True, repeatedError);
        }

        [Test]
        public void TunnelExcavationCutsPortalHolesAndTapersAccessDepthWithExactRestore()
        {
            Terrain terrain = CreateTerrain("Tunnel portal terrain", new Vector3(-16f, 0f, -16f));
            ConfigureTerrain(terrain.terrainData);
            float[,] heightsBefore = terrain.terrainData.GetHeights(0, 0, 33, 33);
            bool[,] holesBefore = terrain.terrainData.GetHoles(0, 0,
                terrain.terrainData.holesResolution, terrain.terrainData.holesResolution);
            GameObject roadObject = Track(new GameObject("Portal ramp test road"));
            roadObject.transform.position = new Vector3(0f, 0f, -10f);
            RoadSection road = roadObject.AddComponent<RoadSection>();
            road.length = 20f;
            var settings = new RoadTerrainExcavationSettings
            {
                enabled = true,
                clearanceWidth = 8f,
                lowerHeightmap = true,
                excavationDepth = 2f,
                accessRampLength = 5f,
                cutTerrainHoles = false,
                cutPortalHoles = true,
                portalExcavationLength = 3f,
                removeTrees = false,
                clearDetails = false
            };

            Assert.That(RoadTerrainExcavationUtility.TryBuild(road, 0f, 20f, RoadStructureKind.Tunnel,
                settings, "Build tunnel portal access", out RoadTerrainExcavationSnapshot snapshot, out string buildError),
                Is.True, buildError);
            bool[,] holesAfter = terrain.terrainData.GetHoles(0, 0,
                terrain.terrainData.holesResolution, terrain.terrainData.holesResolution);
            float[,] heightsAfter = terrain.terrainData.GetHeights(0, 0, 33, 33);
            Assert.That(holesAfter[5, 16], Is.False);
            Assert.That(holesAfter[16, 16], Is.True);
            Assert.That(holesAfter[26, 16], Is.False);
            Assert.That(heightsAfter[6, 16], Is.EqualTo(heightsBefore[6, 16]).Within(0.00001f));
            Assert.That(heightsAfter[8, 16], Is.LessThan(heightsBefore[8, 16]));
            Assert.That(heightsAfter[8, 16], Is.GreaterThan(heightsAfter[16, 16]));
            Assert.That(heightsAfter[16, 16], Is.LessThan(heightsBefore[16, 16]));
            Assert.That(heightsAfter[26, 16], Is.EqualTo(heightsBefore[26, 16]).Within(0.00001f));

            Assert.That(RoadTerrainExcavationUtility.TryRestore(snapshot, "Restore tunnel portal terrain", out string restoreError),
                Is.True, restoreError);
            Assert.That(terrain.terrainData.GetHeights(0, 0, 33, 33), Is.EqualTo(heightsBefore));
            Assert.That(terrain.terrainData.GetHoles(0, 0, terrain.terrainData.holesResolution,
                terrain.terrainData.holesResolution), Is.EqualTo(holesBefore));
        }

        [Test]
        public void PortalAndTreeSnapshotSurvivesSceneSaveReopenWithoutHeightCapture()
        {
            // Unique paths avoid overwriting or cleaning up any user-created Assets.
            string uniqueStem = "Assets/__RoadStructureSnapshot_" + System.Guid.NewGuid().ToString("N");
            string terrainAssetPath = uniqueStem + "_TerrainData.asset";
            string treePrefabPath = uniqueStem + "_Tree.prefab";
            string scenePath = uniqueStem + ".unity";
            SceneSetup[] previousSceneSetup = EditorSceneManager.GetSceneManagerSetup();
            Scene buildScene = default;
            try
            {
                buildScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Assert.That(buildScene.IsValid() && buildScene.isLoaded, Is.True);

                var data = new TerrainData { heightmapResolution = 33, size = new Vector3(32f, 16f, 32f) };
                AssetDatabase.CreateAsset(data, terrainAssetPath);
                data.SetHeights(0, 0, FillHeights(33, 33, 0.5f));
                data.SetHoles(0, 0, FillBool(data.holesResolution, data.holesResolution, true));

                GameObject treeSource = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                GameObject treePrefab = PrefabUtility.SaveAsPrefabAsset(treeSource, treePrefabPath);
                Object.DestroyImmediate(treeSource);
                data.treePrototypes = new[] { new TreePrototype { prefab = treePrefab } };
                TreeInstance[] originalTrees =
                {
                    new TreeInstance
                    {
                        prototypeIndex = 0,
                        position = new Vector3(0.5f, 0f, 0.5f),
                        widthScale = 1.25f,
                        heightScale = 1.75f,
                        rotation = 0.7f,
                        color = new Color(0.82f, 0.55f, 0.31f, 1f),
                        lightmapColor = new Color(0.6f, 0.71f, 0.92f, 1f)
                    },
                    new TreeInstance
                    {
                        prototypeIndex = 0,
                        position = new Vector3(0.9f, 0f, 0.5f),
                        widthScale = 0.8f,
                        heightScale = 1.1f,
                        rotation = 2.2f,
                        color = new Color(0.35f, 0.8f, 0.42f, 1f),
                        lightmapColor = new Color(0.91f, 0.62f, 0.45f, 1f)
                    }
                };
                data.treeInstances = originalTrees;
                EditorUtility.SetDirty(data);
                AssetDatabase.SaveAssets();

                GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
                terrainObject.name = "Persistence terrain";
                terrainObject.transform.position = new Vector3(10000f, 0f, 19984f);
                Assert.That(terrainObject.GetComponent<Terrain>(), Is.Not.Null);
                bool[,] originalHoles = data.GetHoles(0, 0, data.holesResolution, data.holesResolution);

                GameObject roadObject = new GameObject("Persistence tunnel road");
                roadObject.transform.position = new Vector3(10016f, 0f, 19990f);
                RoadSection road = roadObject.AddComponent<RoadSection>();
                road.length = 20f;
                RoadStructureSpan span = roadObject.AddComponent<RoadStructureSpan>();
                span.Section = road;
                span.Kind = RoadStructureKind.Tunnel;
                span.StartStation = 0f;
                span.EndStation = 20f;
                string persistedStructureId = span.StableId;
                RoadTerrainExcavationSettings settings = span.Excavation;
                settings.enabled = true;
                settings.clearanceWidth = 8f;
                settings.pathSampleSpacing = 2f;
                settings.lowerHeightmap = false;
                settings.cutTerrainHoles = false;
                settings.cutPortalHoles = true;
                settings.portalExcavationLength = 3f;
                settings.removeTrees = true;
                settings.clearDetails = false;

                Assert.That(RoadTerrainExcavationUtility.TryBuild(road, 0f, 20f, RoadStructureKind.Tunnel,
                    settings, "Persist portal and tree snapshot", out RoadTerrainExcavationSnapshot snapshot,
                    out string buildError), Is.True, buildError);
                Assert.That(snapshot.TerrainCount, Is.EqualTo(1));
                Assert.That(snapshot.Terrains[0].capturesHeights, Is.False);
                Assert.That(snapshot.Terrains[0].capturesHoles, Is.True);
                Assert.That(snapshot.Terrains[0].capturesTrees, Is.True);
                Assert.That(data.treeInstances.Length, Is.EqualTo(1));
                Assert.That(CountTrue(data.GetHoles(0, 0, data.holesResolution, data.holesResolution)),
                    Is.LessThan(CountTrue(originalHoles)));

                span.SetEditorBuildState(null, snapshot);
                EditorUtility.SetDirty(span);
                EditorUtility.SetDirty(data);
                EditorSceneManager.MarkSceneDirty(buildScene);
                Assert.That(EditorSceneManager.SaveScene(buildScene, scenePath), Is.True);
                AssetDatabase.SaveAssets();
                Scene reopenedScene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                Assert.That(reopenedScene.IsValid() && reopenedScene.isLoaded, Is.True);
                RoadStructureSpan reopenedSpan = null;
                Terrain reopenedTerrain = null;
                foreach (GameObject root in reopenedScene.GetRootGameObjects())
                {
                    if (reopenedSpan == null) reopenedSpan = root.GetComponentInChildren<RoadStructureSpan>(true);
                    if (reopenedTerrain == null) reopenedTerrain = root.GetComponentInChildren<Terrain>(true);
                }
                Assert.That(reopenedSpan, Is.Not.Null);
                Assert.That(reopenedSpan.StableId, Is.EqualTo(persistedStructureId));
                Assert.That(reopenedTerrain, Is.Not.Null);
                Assert.That(reopenedSpan.ExcavationSnapshot, Is.Not.Null);
                RoadTerrainExcavationTerrainSnapshot reopenedRecord = reopenedSpan.ExcavationSnapshot.Terrains[0];
                Assert.That(reopenedRecord.capturesHeights, Is.False);
                Assert.That(reopenedRecord.originalHeights == null || reopenedRecord.originalHeights.Length == 0, Is.True,
                    "Uncaptured null arrays may deserialize as empty; capture flags must govern restore validation.");

                TerrainData reloadedData = reopenedTerrain.terrainData;
                Assert.That(RoadTerrainExcavationUtility.TryRestore(reopenedSpan.ExcavationSnapshot,
                    "Restore persisted tunnel terrain", out string restoreError), Is.True, restoreError);
                Assert.That(reloadedData.GetHoles(0, 0, reloadedData.holesResolution, reloadedData.holesResolution),
                    Is.EqualTo(originalHoles));
                AssertTreeArraysEqual(originalTrees, reloadedData.treeInstances);
                Assert.That(RoadTerrainExcavationUtility.TryRestore(reopenedSpan.ExcavationSnapshot,
                    "Repeat persisted terrain restore", out string repeatedError), Is.True, repeatedError);
            }
            finally
            {
                if (previousSceneSetup != null && previousSceneSetup.Length > 0)
                    EditorSceneManager.RestoreSceneManagerSetup(previousSceneSetup);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(scenePath);
                AssetDatabase.DeleteAsset(treePrefabPath);
                AssetDatabase.DeleteAsset(terrainAssetPath);
                AssetDatabase.Refresh();
            }
        }

        private Terrain CreateTerrain(string name, Vector3 position)
        {
            var data = new TerrainData { heightmapResolution = 33, size = new Vector3(32f, 16f, 32f) };
            terrainData.Add(data);
            GameObject terrainObject = Track(Terrain.CreateTerrainGameObject(data));
            terrainObject.name = name;
            terrainObject.transform.position = position;
            return terrainObject.GetComponent<Terrain>();
        }

        private static void AssertBuildRejectedWithoutMutation(RoadStructureSpan span, GameObject expectedRoot,
            RoadTerrainExcavationSnapshot expectedSnapshot, Terrain terrain, float[,] expectedHeights,
            bool[,] expectedHoles, int[,] expectedDetails, TreeInstance[] expectedTrees, string reasonFragment)
        {
            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string reason), Is.False);
            Assert.That(reason, Does.Contain(reasonFragment));
            Assert.That(span.GeneratedRoot, Is.SameAs(expectedRoot));
            Assert.That(span.ExcavationSnapshot, Is.SameAs(expectedSnapshot));
            Assert.That(terrain.terrainData.GetHeights(0, 0, 33, 33), Is.EqualTo(expectedHeights));
            Assert.That(terrain.terrainData.GetHoles(0, 0, terrain.terrainData.holesResolution,
                terrain.terrainData.holesResolution), Is.EqualTo(expectedHoles));
            Assert.That(terrain.terrainData.GetDetailLayer(0, 0, 16, 16, 0), Is.EqualTo(expectedDetails));
            AssertTreeArraysEqual(expectedTrees, terrain.terrainData.treeInstances);
        }

        private void ConfigureTerrain(TerrainData data)
        {
            var heights = new float[33, 33];
            for (int z = 0; z < 33; z++)
                for (int x = 0; x < 33; x++) heights[z, x] = 0.5f;
            data.SetHeights(0, 0, heights);

            data.SetHoles(0, 0, FillBool(data.holesResolution, data.holesResolution, true));
            var grassTexture = Track(new Texture2D(2, 2));
            data.detailPrototypes = new[] { new DetailPrototype { prototypeTexture = grassTexture, healthyColor = Color.white } };
            data.SetDetailResolution(16, 8);
            var details = new int[16, 16];
            for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++) details[z, x] = 4;
            data.SetDetailLayer(0, 0, 0, details);

            GameObject treePrefab = Track(GameObject.CreatePrimitive(PrimitiveType.Cylinder));
            data.treePrototypes = new[] { new TreePrototype { prefab = treePrefab } };
            var tree = new TreeInstance
            {
                prototypeIndex = 0,
                position = new Vector3(0.5f, 0f, 0.5f),
                widthScale = 1f,
                heightScale = 1f,
                color = Color.white,
                lightmapColor = Color.white,
                rotation = 0f
            };
            data.treeInstances = new[] { tree };
        }

        private static bool[,] FillBool(int height, int width, bool value)
        {
            var result = new bool[height, width];
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++) result[z, x] = value;
            return result;
        }

        private static void AssertTreeArraysEqual(TreeInstance[] expected, TreeInstance[] actual)
        {
            Assert.That(actual.Length, Is.EqualTo(expected.Length));
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.That(actual[i].prototypeIndex, Is.EqualTo(expected[i].prototypeIndex));
                Assert.That(actual[i].position, Is.EqualTo(expected[i].position));
                Assert.That(actual[i].widthScale, Is.EqualTo(expected[i].widthScale));
                Assert.That(actual[i].heightScale, Is.EqualTo(expected[i].heightScale));
                Assert.That(actual[i].rotation, Is.EqualTo(expected[i].rotation));
                Assert.That(actual[i].color, Is.EqualTo(expected[i].color));
                Assert.That(actual[i].lightmapColor, Is.EqualTo(expected[i].lightmapColor));
            }
        }

        private static LOD[] AssertStoredTwoLevelLodContract(RoadStructureSpan span, float detailToProxyTransition)
        {
            LODGroup group = span.GeneratedRoot.GetComponent<LODGroup>();
            Assert.That(group, Is.Not.Null, "The generated structure root must store its LOD layout.");
            LOD[] lods = group.GetLODs();
            Assert.That(lods, Has.Length.EqualTo(2));
            Assert.That(lods[0].renderers, Is.Not.Empty);
            Assert.That(lods[1].renderers, Is.Not.Empty,
                "The final LOD must carry a proxy envelope instead of disappearing at a distance.");
            Assert.That(lods[0].screenRelativeTransitionHeight, Is.EqualTo(detailToProxyTransition).Within(0.0001f));
            Assert.That(lods[0].screenRelativeTransitionHeight, Is.InRange(0.01f, 0.8f));
            Assert.That(lods[1].screenRelativeTransitionHeight, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(lods[0].screenRelativeTransitionHeight,
                Is.GreaterThan(lods[1].screenRelativeTransitionHeight),
                "The stored thresholds must descend so the proxy remains active until frustum culling.");
            return lods;
        }

        private static bool ContainsRendererNamed(Renderer[] renderers, string name)
        {
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null && renderers[i].name == name) return true;
            return false;
        }

        private static Renderer FindRendererNamed(Renderer[] renderers, string name)
        {
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null && renderers[i].name == name) return renderers[i];
            return null;
        }

        private static bool ContainsRendererBoundsPoint(Renderer[] renderers, string name, Vector3 point)
        {
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null && renderers[i].name == name && renderers[i].bounds.Contains(point))
                    return true;
            return false;
        }

        private static void AssertPointWithinModule(Transform module, Vector3 point)
        {
            float alongModule = Mathf.Abs(Vector3.Dot(point - module.position, module.forward));
            Assert.That(alongModule, Is.LessThanOrEqualTo(module.lossyScale.z * 0.5f + 0.001f));
        }

        private static float[,] FillHeights(int height, int width, float value)
        {
            var result = new float[height, width];
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++) result[z, x] = value;
            return result;
        }

        private static int CountTrue(bool[,] values)
        {
            int count = 0;
            for (int z = 0; z < values.GetLength(0); z++)
                for (int x = 0; x < values.GetLength(1); x++)
                    if (values[z, x]) count++;
            return count;
        }

        private GameObject Track(GameObject value) { objects.Add(value); return value; }
        private T Track<T>(T value) where T : Object { assets.Add(value); return value; }
    }
}
