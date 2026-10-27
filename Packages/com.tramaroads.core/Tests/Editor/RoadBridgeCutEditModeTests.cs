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
    public sealed class RoadBridgeCutEditModeTests
    {
        private const string KitFolder = "Assets/TramaRoadsUser/Kits";
        private static readonly string SlabKitPath = KitFolder + "/RoadBridgeKit_Slab.asset";

        private readonly List<GameObject> objects = new List<GameObject>();
        private readonly List<Object> assets = new List<Object>();
        private Scene testScene;
        private SceneSetup[] previousSceneSetup;
        private string testAssetFolder;
        private string testScenePath;
        private bool slabKitExisted;
        private Material concreteMaterial;
        private Material steelMaterial;
        private Material rubbleMaterial;
        private Material rebarMaterial;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            previousSceneSetup = EditorSceneManager.GetSceneManagerSetup();
            testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            testAssetFolder = "Assets/TramaRoadsBridgeCutTests_" + System.Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", testAssetFolder.Substring("Assets/".Length));
            testScenePath = testAssetFolder + "/BridgeCutPersistence.unity";
            slabKitExisted = AssetDatabase.LoadAssetAtPath<Object>(SlabKitPath) != null;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("HDRP/Lit") ??
                Shader.Find("Standard");
            Assert.That(shader, Is.Not.Null);
            concreteMaterial = Track(new Material(shader) { name = "Bridge cut test concrete" });
            steelMaterial = Track(new Material(shader) { name = "Bridge cut test steel" });
            rubbleMaterial = Track(new Material(shader) { name = "Bridge cut test rubble" });
            rebarMaterial = Track(new Material(shader) { name = "Bridge cut test rebar" });
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            for (int i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            for (int i = assets.Count - 1; i >= 0; i--)
                if (assets[i] != null) Object.DestroyImmediate(assets[i]);
            objects.Clear();
            assets.Clear();
            if (previousSceneSetup != null && previousSceneSetup.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(previousSceneSetup);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!string.IsNullOrEmpty(testScenePath))
                AssetDatabase.DeleteAsset(testScenePath);
            if (!string.IsNullOrEmpty(testAssetFolder))
                AssetDatabase.DeleteAsset(testAssetFolder);
            if (!slabKitExisted && AssetDatabase.LoadAssetAtPath<Object>(SlabKitPath) != null)
                AssetDatabase.DeleteAsset(SlabKitPath);
            AssetDatabase.Refresh();
        }

        [Test]
        public void CutAtEnd_OmitsEndSupportsAndGeneratesBreakEdgeRebarAndRubble()
        {
            RoadStructureSpan span = CreateBuiltSpan(RoadBridgeCutEnds.End, 0.6f);
            Transform root = span.GeneratedRoot.transform;
            Assert.That(root, Is.Not.Null);

            // The cut end loses its abutment and bearings; the supported end keeps them.
            List<Transform> abutments = FindPieces(root, "Bridge abutment");
            List<Transform> bearings = FindPieces(root, "Elastomeric bearing");
            Assert.That(abutments.Count, Is.EqualTo(1), "Only the supported start keeps an abutment.");
            Assert.That(bearings.Count, Is.GreaterThanOrEqualTo(2));
            RoadSection road = span.EffectiveSection;
            Vector3 start = road.EvaluatePath(0f).Position;
            foreach (Transform abutment in abutments)
                Assert.That(Vector3.Distance(abutment.position, start), Is.LessThan(2.5f),
                    "The remaining abutment must sit on the supported start station.");
            foreach (Transform bearing in bearings)
                Assert.That(Mathf.Abs(Vector3.Dot(bearing.position - start, road.EvaluatePath(0f).Tangent)), Is.LessThan(0.001f),
                    "Every remaining bearing must sit on the supported start station.");

            // Break edge: irregular mesh closing the deck cross-section, deck material.
            List<Transform> edges = FindPieces(root, "Bridge cut break edge (end)");
            Assert.That(edges.Count, Is.EqualTo(1));
            MeshFilter edgeFilter = edges[0].GetComponent<MeshFilter>();
            Assert.That(edgeFilter, Is.Not.Null);
            Assert.That(edgeFilter.sharedMesh, Is.Not.Null);
            Assert.That(edgeFilter.sharedMesh.vertexCount, Is.GreaterThan(8),
                "The break face needs an irregular polygonal outline.");
            Assert.That(edges[0].GetComponent<MeshRenderer>().sharedMaterial, Is.EqualTo(concreteMaterial));

            // Exposed rebar: thin protruding boxes with the rebar material.
            List<Transform> rebar = FindPieces(root, name => name.StartsWith("Bridge cut rebar (end)"));
            Assert.That(rebar.Count, Is.InRange(2, 6));
            foreach (Transform bar in rebar)
            {
                Assert.That(bar.GetComponent<MeshRenderer>().sharedMaterial, Is.EqualTo(rebarMaterial));
                Vector3 lossyScale = bar.lossyScale;
                Assert.That(Mathf.Max(lossyScale.x, lossyScale.y), Is.LessThanOrEqualTo(0.06f),
                    "Rebar bars are thin protrusions.");
            }

            // Rubble pile under the break, resting near the base surface height.
            List<Transform> rubble = FindPieces(root, name => name.StartsWith("Bridge cut rubble (end)"));
            Assert.That(rubble.Count, Is.InRange(4, 16));
            foreach (Transform block in rubble)
            {
                Assert.That(block.GetComponent<MeshRenderer>().sharedMaterial, Is.EqualTo(rubbleMaterial));
                Assert.That(block.GetComponent<Collider>(), Is.Null, "Bridge debris is decorative.");
            }
            float lowestRubble = rubble.Min(block => block.position.y);
            float highestRubble = rubble.Max(block => block.position.y);
            Assert.That(lowestRubble, Is.GreaterThanOrEqualTo(-0.2f),
                "Rubble rests on the ground below the break (fallback base elevation).");
            Assert.That(highestRubble, Is.LessThan(1.5f),
                "Rubble stays near the ground instead of floating at deck height.");

            // Barriers stop short of the break face; the deck itself still reaches the end.
            float deckMaxZ = MaxBoundsExtent(FindPieces(root, "Deck module"), true);
            float barrierMaxZ = MaxBoundsExtent(FindPieces(root, "Concrete safety barrier"), true);
            Assert.That(barrierMaxZ, Is.LessThan(deckMaxZ - 0.3f),
                "Barriers must end before the broken edge at the cut end.");
            Assert.That(deckMaxZ, Is.GreaterThanOrEqualTo(road.EvaluatePath(road.PathLength).Position.z - 0.1f));

            // No start-side cut pieces are generated.
            Assert.That(FindPieces(root, "Bridge cut break edge (start)"), Is.Empty);
            Assert.That(FindPieces(root, name => name.StartsWith("Bridge cut rebar (start)")), Is.Empty);
            Assert.That(FindPieces(root, name => name.StartsWith("Bridge cut rubble (start)")), Is.Empty);
        }

        [Test]
        public void NoCut_KeepsCurrentAbutmentsBearingsAndNoCutPieces()
        {
            RoadStructureSpan span = CreateBuiltSpan(RoadBridgeCutEnds.None, 0.6f);
            Transform root = span.GeneratedRoot.transform;
            Assert.That(root, Is.Not.Null);
            Assert.That(FindPieces(root, "Bridge abutment").Count, Is.EqualTo(2));
            Assert.That(FindPieces(root, "Elastomeric bearing").Count, Is.GreaterThanOrEqualTo(4));
            Assert.That(FindPieces(root, name => name.StartsWith("Bridge cut ")), Is.Empty,
                "Without a cut the bridge must be identical to the previous behaviour.");
        }

        [Test]
        public void CutAtBothEnds_StripsAllSupportsAndBreaksBothFaces()
        {
            RoadStructureSpan span = CreateBuiltSpan(RoadBridgeCutEnds.Both, 1f);
            Transform root = span.GeneratedRoot.transform;
            Assert.That(root, Is.Not.Null);
            Assert.That(FindPieces(root, "Bridge abutment"), Is.Empty);
            Assert.That(FindPieces(root, "Elastomeric bearing"), Is.Empty);
            Assert.That(FindPieces(root, "Bridge cut break edge (start)").Count, Is.EqualTo(1));
            Assert.That(FindPieces(root, "Bridge cut break edge (end)").Count, Is.EqualTo(1));
            Assert.That(FindPieces(root, name => name.StartsWith("Bridge cut rebar (start)")).Count,
                Is.EqualTo(6), "cutRubbleAmount 1 raises rebar density to the maximum.");
            Assert.That(FindPieces(root, name => name.StartsWith("Bridge cut rebar (end)")).Count, Is.EqualTo(6));
            Assert.That(FindPieces(root, name => name.StartsWith("Bridge cut rubble (start)")).Count,
                Is.EqualTo(16), "cutRubbleAmount 1 raises rubble density to the maximum.");
            Assert.That(FindPieces(root, name => name.StartsWith("Bridge cut rubble (end)")).Count, Is.EqualTo(16));

            // Both ends are trimmed: no barrier reaches either break face.
            float deckMinZ = MaxBoundsExtent(FindPieces(root, "Deck module"), false);
            float deckMaxZ = MaxBoundsExtent(FindPieces(root, "Deck module"), true);
            float barrierMinZ = MaxBoundsExtent(FindPieces(root, "Concrete safety barrier"), false);
            float barrierMaxZ = MaxBoundsExtent(FindPieces(root, "Concrete safety barrier"), true);
            Assert.That(barrierMaxZ, Is.LessThan(deckMaxZ - 0.3f));
            Assert.That(barrierMinZ, Is.GreaterThan(deckMinZ + 0.3f));
        }

        [Test]
        public void ConsecutiveRebuilds_ProduceIdenticalGeometryPerPieceName()
        {
            RoadStructureSpan span = CreateBuiltSpan(RoadBridgeCutEnds.Both, 0.6f);
            Dictionary<string, PieceSnapshot> first = CapturePieces(span.GeneratedRoot.transform);
            Assert.That(first.Keys, Has.Some.StartsWith("Bridge cut break edge"));
            Assert.That(first.Keys, Has.Some.StartsWith("Bridge cut rebar"));
            Assert.That(first.Keys, Has.Some.StartsWith("Bridge cut rubble"));

            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string rebuildError), Is.True, rebuildError);
            Dictionary<string, PieceSnapshot> second = CapturePieces(span.GeneratedRoot.transform);

            Assert.That(second.Keys, Is.EquivalentTo(first.Keys),
                "The same input must regenerate exactly the same piece names.");
            foreach (KeyValuePair<string, PieceSnapshot> entry in first)
            {
                PieceSnapshot before = entry.Value;
                PieceSnapshot after = second[entry.Key];
                Assert.That(after.count, Is.EqualTo(before.count), "Piece count changed for " + entry.Key);
                Assert.That(after.vertexCount, Is.EqualTo(before.vertexCount),
                    "Vertex count changed for " + entry.Key);
                Assert.That(after.boundsMin, Is.EqualTo(before.boundsMin).Within(1e-4f),
                    "Bounds changed for " + entry.Key);
                Assert.That(after.boundsMax, Is.EqualTo(before.boundsMax).Within(1e-4f),
                    "Bounds changed for " + entry.Key);
                Assert.That(after.worldVertices.Count, Is.EqualTo(before.worldVertices.Count));
                for (int i = 0; i < before.worldVertices.Count; i++)
                    Assert.That(Vector3.Distance(after.worldVertices[i], before.worldVertices[i]), Is.LessThan(0.0001f),
                        "World vertex " + i + " changed for " + entry.Key);
                CollectionAssert.AreEqual(before.triangles, after.triangles, "Topology changed for " + entry.Key);
            }
        }

        [Test]
        public void TunnelWithCutEnds_IsRejectedWithDiagnosisAndKeepsPreviousGeometry()
        {
            RoadStructureSpan span = CreateBuiltSpan(RoadBridgeCutEnds.None, 0.6f);
            Transform bridgeRoot = span.GeneratedRoot.transform;
            Dictionary<string, PieceSnapshot> bridgePieces = CapturePieces(bridgeRoot);

            span.Kind = RoadStructureKind.Tunnel;
            span.BridgeCutEnds = RoadBridgeCutEnds.Both;
            span.TunnelKit = Track(RoadStructurePresets.CreateTunnel(RoadTunnelStyle.Box));

            Assert.That(span.TryGetEffectiveStations(out _, out _, out string stationReason), Is.False);
            Assert.That(stationReason, Does.Contain("Cut ends only apply to bridge spans"));

            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string buildReason), Is.False);
            Assert.That(buildReason, Does.Contain("Cut ends only apply to bridge spans"));
            Assert.That(span.GeneratedRoot, Is.SameAs(bridgeRoot.gameObject),
                "A rejected build must keep the previous generated hierarchy alive.");
            Dictionary<string, PieceSnapshot> keptPieces = CapturePieces(span.GeneratedRoot.transform);
            Assert.That(keptPieces.Keys, Is.EquivalentTo(bridgePieces.Keys));

            span.BridgeCutEnds = RoadBridgeCutEnds.None;
            Assert.That(span.TryGetEffectiveStations(out _, out _, out _), Is.True,
                "Tunnels accept the default None value.");
        }

        [Test]
        public void InvalidRebuildWithCutEnds_FailsAndKeepsLastValidGeometry()
        {
            RoadStructureSpan span = CreateBuiltSpan(RoadBridgeCutEnds.End, 0.6f);
            Transform previousRoot = span.GeneratedRoot.transform;
            Dictionary<string, PieceSnapshot> previousPieces = CapturePieces(previousRoot);

            span.BridgeKit.deckThickness = float.NaN;
            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string reason), Is.False);
            Assert.That(reason, Does.Contain("RoadBridgeKit.deckThickness"));
            Assert.That(span.GeneratedRoot, Is.SameAs(previousRoot.gameObject));
            Dictionary<string, PieceSnapshot> keptPieces = CapturePieces(previousRoot);
            Assert.That(keptPieces.Keys, Is.EquivalentTo(previousPieces.Keys));
        }

        [Test]
        public void BuildUndoRedo_RestoresTheCompleteCutBridgeHierarchy()
        {
            RoadStructureSpan span = CreateBuiltSpan(RoadBridgeCutEnds.End, 0.6f);
            Transform root = span.GeneratedRoot.transform;
            int pieceCountBefore = root.GetComponentsInChildren<Transform>(true).Length;
            Assert.That(pieceCountBefore, Is.GreaterThan(10));

            Undo.PerformUndo();
            Assert.That(span.GeneratedRoot, Is.Null);
            Assert.That(span.transform.Find("__TramaRoadStructure"), Is.Null,
                "Undo must remove the whole generated hierarchy.");
            Assert.That(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)
                .Count(t => t != null && (t.name.StartsWith("Bridge cut break edge") ||
                    t.name.StartsWith("Bridge cut rebar") || t.name.StartsWith("Bridge cut rubble"))), Is.EqualTo(0));

            Undo.PerformRedo();
            Assert.That(span.GeneratedRoot, Is.Not.Null);
            Assert.That(span.GeneratedRoot.GetComponentsInChildren<Transform>(true).Length,
                Is.EqualTo(pieceCountBefore), "Redo must restore the complete hierarchy.");
            Assert.That(FindPieces(span.GeneratedRoot.transform, "Bridge cut break edge (end)").Count, Is.EqualTo(1));
            Assert.That(FindPieces(span.GeneratedRoot.transform, name => name.StartsWith("Bridge cut rubble (end)")),
                Is.Not.Empty);
        }

        [TestCase(RoadConnectorEnd.End, RoadBridgeCutEnds.End)]
        [TestCase(RoadConnectorEnd.Start, RoadBridgeCutEnds.Start)]
        public void BridgeCutCreation_BuildsSectionWithCutAtTheFreeEndAndUndoRedo(
            RoadConnectorEnd growthEnd, RoadBridgeCutEnds expectedCut)
        {
            RoadSection source = CreateSource("Bridge cut source " + growthEnd,
                new Vector3(growthEnd == RoadConnectorEnd.End ? 0f : 200f, 2f, 0f), 13f);

            Assert.That(RoadConnectionCreationUtility.TryCreate(source, growthEnd,
                RoadConnectionCreationType.Bridge, out GameObject created, out string reason,
                RoadBridgeStyle.Slab, RoadTunnelStyle.Box, true), Is.True, reason);
            RoadStructureSpan span = created.GetComponent<RoadStructureSpan>();
            Assert.That(span, Is.Not.Null);
            Assert.That(span.Kind, Is.EqualTo(RoadStructureKind.Bridge));
            Assert.That(span.BridgeCutEnds, Is.EqualTo(expectedCut),
                "The cut must sit on the free end pointing away from the source.");
            Assert.That(span.GeneratedRoot, Is.Not.Null, "The menu creation must leave the span built.");
            Assert.That(FindPieces(span.GeneratedRoot.transform,
                "Bridge cut break edge (" + (expectedCut == RoadBridgeCutEnds.End ? "end" : "start") + ")").Count,
                Is.EqualTo(1));
            Assert.That(FindPieces(span.GeneratedRoot.transform, "Bridge abutment").Count, Is.EqualTo(1),
                "Only the end connected to the source keeps its abutment.");

            Undo.PerformUndo();
            Assert.That(created == null, Is.True, "A single Undo must remove the whole creation transaction.");
            Assert.That(Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include)
                .Count(s => s != null && s.gameObject.scene == testScene), Is.EqualTo(0));

            Undo.PerformRedo();
            RoadStructureSpan restored = Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include)
                .Single(s => s != null && s.gameObject.scene == testScene);
            Assert.That(restored.BridgeCutEnds, Is.EqualTo(expectedCut));
            Assert.That(restored.GeneratedRoot, Is.Not.Null);
            Assert.That(FindPieces(restored.GeneratedRoot.transform,
                "Bridge cut break edge (" + (expectedCut == RoadBridgeCutEnds.End ? "end" : "start") + ")").Count,
                Is.EqualTo(1));
        }

        [Test]
        public void BridgeCutCreation_RejectsOccupiedPortsAndNonBridgeTypes()
        {
            RoadSection source = CreateSource("Occupied bridge cut source", new Vector3(400f, 0f, 0f), 0f);
            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                RoadConnectionCreationType.Bridge, out GameObject first, out string firstReason,
                RoadBridgeStyle.Slab, RoadTunnelStyle.Box, true), Is.True, firstReason);

            Assert.That(RoadConnectionCreationUtility.GetPortStatus(source, RoadConnectorEnd.End),
                Does.Contain("ya alimenta"), "The occupied port must be reported as unavailable.");
            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                RoadConnectionCreationType.Bridge, out _, out string occupiedReason,
                RoadBridgeStyle.Slab, RoadTunnelStyle.Box, true), Is.False);
            Assert.That(occupiedReason, Does.Contain("alimenta"));

            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.Start,
                RoadConnectionCreationType.Straight, out _, out string straightReason,
                RoadBridgeStyle.Slab, RoadTunnelStyle.Box, true), Is.False);
            Assert.That(straightReason, Does.Contain("corte de puente solo aplica"));
        }

        [Test]
        public void CutEdge_OnRotatedSlopingCurveUsesConnectorFrameOnce()
        {
            RoadStructureSpan span = CreateBuiltSpan(RoadBridgeCutEnds.End, 0.6f);
            RoadSection road = span.EffectiveSection;
            road.transform.rotation = Quaternion.Euler(0f, 37f, 0f);
            road.shape = RoadSectionShape.CircularCurve;
            road.curveRadius = 50f; road.curveAngleDegrees = 35f;
            road.verticalProfile.keys.Add(new RoadVerticalKey { station = 0,
                tangentMode = RoadVerticalTangentMode.Manual, gradePercent = 5f });
            span.EndStation = road.PathLength;
            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string error), Is.True, error);
            RoadPathSample frame = road.EvaluatePath(road.PathLength);
            MeshFilter edge = FindPieces(span.GeneratedRoot.transform, "Bridge cut break edge (end)")
                .Single().GetComponent<MeshFilter>();
            Vector3[] vertices = edge.sharedMesh.vertices.Select(edge.transform.TransformPoint).ToArray();
            float[] normalOffsets = vertices.Select(v => Vector3.Dot(v - frame.Position, frame.Normal)).ToArray();
            float[] stationOffsets = vertices.Select(v => Vector3.Dot(v - frame.Position, frame.Tangent)).ToArray();
            Assert.That(normalOffsets.Max(), Is.LessThan(0.001f));
            Assert.That(normalOffsets.Min(), Is.GreaterThan(-span.BridgeKit.deckThickness - 0.001f));
            Assert.That(stationOffsets.Max(), Is.EqualTo(0.06f).Within(0.001f));
            Assert.That(stationOffsets.Min(), Is.GreaterThan(-0.3f));
        }

        [Test]
        public void SecondRebuildUndo_RestoresPreviousBreakMeshAndRedoRestoresReplacement()
        {
            RoadStructureSpan span = CreateBuiltSpan(RoadBridgeCutEnds.End, 0.6f);
            Mesh previous = FindPieces(span.GeneratedRoot.transform, "Bridge cut break edge (end)")
                .Single().GetComponent<MeshFilter>().sharedMesh;
            var previousId = previous.GetEntityId();
            Vector3[] vertices = previous.vertices;
            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string error), Is.True, error);
            var replacementId = FindPieces(span.GeneratedRoot.transform, "Bridge cut break edge (end)")
                .Single().GetComponent<MeshFilter>().sharedMesh.GetEntityId();
            Assert.That(replacementId, Is.Not.EqualTo(previousId));
            Undo.PerformUndo();
            Mesh restored = FindPieces(span.GeneratedRoot.transform, "Bridge cut break edge (end)")
                .Single().GetComponent<MeshFilter>().sharedMesh;
            Assert.That(restored.GetEntityId(), Is.EqualTo(previousId));
            CollectionAssert.AreEqual(vertices, restored.vertices);
            Undo.PerformRedo();
            Assert.That(FindPieces(span.GeneratedRoot.transform, "Bridge cut break edge (end)")
                .Single().GetComponent<MeshFilter>().sharedMesh.GetEntityId(), Is.EqualTo(replacementId));
        }

        private RoadStructureSpan CreateBuiltSpan(RoadBridgeCutEnds cutEnds, float rubbleAmount)
        {
            GameObject roadObject = Track(new GameObject("Bridge cut road " + cutEnds));
            RoadSection road = roadObject.AddComponent<RoadSection>();
            road.length = 30f;
            RoadStructureSpan span = roadObject.AddComponent<RoadStructureSpan>();
            span.Section = road;
            span.Kind = RoadStructureKind.Bridge;
            span.StartStation = 0f;
            span.EndStation = 30f;
            span.BridgeCutEnds = cutEnds;
            RoadBridgeKit kit = Track(RoadStructurePresets.CreateBridge(RoadBridgeStyle.Slab));
            kit.concreteMaterial = concreteMaterial;
            kit.steelMaterial = steelMaterial;
            kit.rubbleMaterial = rubbleMaterial;
            kit.rebarMaterial = rebarMaterial;
            kit.cutRubbleAmount = rubbleAmount;
            span.BridgeKit = kit;
            Assert.That(RoadStructureBuildUtility.TryBuild(span, out string buildError), Is.True, buildError);
            return span;
        }

        private RoadSection CreateSource(string name, Vector3 position, float yaw)
        {
            var roadObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(roadObject, testScene);
            Track(roadObject);
            RoadSection source = roadObject.AddComponent<RoadSection>();
            source.length = 24f;
            source.laneCount = 2;
            source.laneWidth = 3f;
            source.leftSidewalkWidth = 1f;
            source.rightSidewalkWidth = 2.5f;
            source.verticalProfile = new RoadVerticalProfile();
            source.verticalProfile.keys.Add(new RoadVerticalKey
            {
                station = 0f,
                elevation = 0f,
                tangentMode = RoadVerticalTangentMode.Manual,
                gradePercent = 1.5f
            });
            roadObject.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            return source;
        }

        private List<Transform> FindPieces(Transform root, string exactName)
        {
            return FindPieces(root, name => name == exactName);
        }

        private static List<Transform> FindPieces(Transform root, System.Func<string, bool> predicate)
        {
            var pieces = new List<Transform>();
            Transform[] children = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
                if (children[i] != root && predicate(children[i].name))
                    pieces.Add(children[i]);
            return pieces;
        }

        private static float MaxBoundsExtent(List<Transform> pieces, bool max)
        {
            Assert.That(pieces, Is.Not.Empty);
            float value = max ? float.NegativeInfinity : float.PositiveInfinity;
            foreach (Transform piece in pieces)
            {
                Bounds bounds = piece.GetComponent<Renderer>().bounds;
                value = max ? Mathf.Max(value, bounds.max.z) : Mathf.Min(value, bounds.min.z);
            }
            return value;
        }

        private static Dictionary<string, PieceSnapshot> CapturePieces(Transform root)
        {
            var snapshots = new Dictionary<string, PieceSnapshot>();
            Transform[] children = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform child in children)
            {
                if (child == root)
                    continue;
                MeshFilter filter = child.GetComponent<MeshFilter>();
                Renderer renderer = child.GetComponent<Renderer>();
                PieceSnapshot snapshot = snapshots.TryGetValue(child.name, out PieceSnapshot existing)
                    ? existing
                    : new PieceSnapshot();
                snapshot.count++;
                snapshot.vertexCount += filter != null && filter.sharedMesh != null
                    ? filter.sharedMesh.vertexCount
                    : 0;
                if (filter != null && filter.sharedMesh != null)
                {
                    snapshot.worldVertices.AddRange(filter.sharedMesh.vertices.Select(child.TransformPoint));
                    snapshot.triangles.AddRange(filter.sharedMesh.triangles);
                }
                if (renderer != null)
                {
                    Bounds bounds = renderer.bounds;
                    if (snapshot.hasBounds)
                    {
                        snapshot.boundsMin = Vector3.Min(snapshot.boundsMin, bounds.min);
                        snapshot.boundsMax = Vector3.Max(snapshot.boundsMax, bounds.max);
                    }
                    else
                    {
                        snapshot.boundsMin = bounds.min;
                        snapshot.boundsMax = bounds.max;
                        snapshot.hasBounds = true;
                    }
                }
                snapshots[child.name] = snapshot;
            }
            return snapshots;
        }

        private sealed class PieceSnapshot
        {
            public readonly List<Vector3> worldVertices = new List<Vector3>();
            public readonly List<int> triangles = new List<int>();
            public int count;
            public int vertexCount;
            public Vector3 boundsMin;
            public Vector3 boundsMax;
            public bool hasBounds;
        }

        private GameObject Track(GameObject value)
        {
            objects.Add(value);
            return value;
        }

        private T Track<T>(T value) where T : Object
        {
            assets.Add(value);
            return value;
        }
    }
}
