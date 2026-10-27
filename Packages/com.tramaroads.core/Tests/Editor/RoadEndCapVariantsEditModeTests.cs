using System;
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
    public sealed class RoadEndCapVariantsEditModeTests
    {
        private Scene testScene;
        private SceneSetup[] previousSceneSetup;
        private string testAssetFolder;
        private string testScenePath;
        private readonly List<GameObject> objects = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            previousSceneSetup = EditorSceneManager.GetSceneManagerSetup();
            testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            testAssetFolder = "Assets/TramaRoadsEndCapVariantTests_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", testAssetFolder.Substring("Assets/".Length));
            testScenePath = testAssetFolder + "/EndCapVariantPersistence.unity";
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            for (int i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null)
                    Object.DestroyImmediate(objects[i]);
            objects.Clear();
            if (previousSceneSetup != null && previousSceneSetup.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(previousSceneSetup);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!string.IsNullOrEmpty(testScenePath))
                AssetDatabase.DeleteAsset(testScenePath);
            if (!string.IsNullOrEmpty(testAssetFolder))
                AssetDatabase.DeleteAsset(testAssetFolder);
            AssetDatabase.Refresh();
        }

        [Test]
        public void RubbleBerm_CoversCarriagewayWithCollidersAndKeepsSidewalkClosures()
        {
            (RoadSection section, RoadEndCap cap) = CreateBuiltCap(RoadEndCapKind.RubbleBerm);
            RoadPathSample sample = section.EvaluatePath(section.PathLength);
            float halfRoad = section.RoadWidth * 0.5f;

            // The earth mound must block the full carriageway: lateral bounds reach at least
            // the road width, and the mound rises well above curb height.
            MeshFilter baseFilter = FindFilter(cap, "Rubble berm base");
            (float min, float max) lateral = GetLateralRange(baseFilter, sample);
            Assert.That(lateral.min, Is.LessThanOrEqualTo(-halfRoad + 0.001f),
                "The mound must reach the left carriageway edge.");
            Assert.That(lateral.max, Is.GreaterThanOrEqualTo(halfRoad - 0.001f),
                "The mound must reach the right carriageway edge.");
            Bounds baseBounds = baseFilter.GetComponent<MeshRenderer>().bounds;
            Assert.That(baseBounds.size.y, Is.GreaterThan(0.3f),
                "The mound must rise above 0.3 m to block vehicles.");

            MeshCollider baseCollider = baseFilter.GetComponent<MeshCollider>();
            Assert.That(baseCollider, Is.Not.Null, "The earth mound needs a MeshCollider.");
            Assert.That(baseCollider.convex, Is.False);
            Assert.That(baseCollider.isTrigger, Is.False);
            Assert.That(baseCollider.sharedMesh, Is.SameAs(baseFilter.sharedMesh));

            List<MeshFilter> blocks = FindFilters(cap, "Rubble berm block ");
            Assert.That(blocks, Is.Not.Empty, "The default rubble amount must generate blocks.");
            foreach (MeshFilter block in blocks)
            {
                MeshCollider collider = block.GetComponent<MeshCollider>();
                Assert.That(collider, Is.Not.Null, block.name + " needs its own MeshCollider.");
                Assert.That(collider.convex, Is.False);
                Assert.That(collider.isTrigger, Is.False);
                Assert.That(collider.sharedMesh, Is.SameAs(block.sharedMesh));
                Vector3 size = block.sharedMesh.bounds.size;
                Assert.That(size.x, Is.InRange(0.2f, 0.8f), block.name + " size X");
                Assert.That(size.y, Is.InRange(0.2f, 0.8f), block.name + " size Y");
                Assert.That(size.z, Is.InRange(0.2f, 0.8f), block.name + " size Z");
            }

            // The legacy curb bar and both sidewalk closures stay in place.
            Assert.That(FindFilter(cap, "Road end curb"), Is.Not.Null, "The curb closure must remain.");
            Assert.That(FindFilter(cap, "Left sidewalk end"), Is.Not.Null);
            Assert.That(FindFilter(cap, "Right sidewalk end"), Is.Not.Null);
        }

        [Test]
        public void RubbleBerm_ConsecutiveRebuildsAreDeterministic()
        {
            (RoadSection _, RoadEndCap cap) = CreateBuiltCap(RoadEndCapKind.RubbleBerm);
            Dictionary<string, Vector3[]> first = CaptureLocalVertices(cap.GeneratedRoot);
            Assert.That(first.Keys, Has.Some.StartsWith("Rubble berm block "),
                "The captured layout must include the deterministic rubble blocks.");

            Assert.That(cap.TryRebuild(out string reason), Is.True, reason);
            Dictionary<string, Vector3[]> second = CaptureLocalVertices(cap.GeneratedRoot);

            Assert.That(second.Keys, Is.EquivalentTo(first.Keys),
                "The same input must regenerate exactly the same piece names.");
            foreach (KeyValuePair<string, Vector3[]> entry in first)
            {
                Assert.That(second[entry.Key].Length, Is.EqualTo(entry.Value.Length),
                    "Vertex count changed for " + entry.Key);
                for (int i = 0; i < entry.Value.Length; i++)
                    Assert.That(second[entry.Key][i], Is.EqualTo(entry.Value[i]).Within(1e-4f),
                        "Vertex " + i + " moved for " + entry.Key);
            }
        }

        [Test]
        public void CurbBar_IsTheDefaultKindAndKeepsLegacyGeometryWithoutRubblePieces()
        {
            RoadSection section = CreateSource("CurbBar regression section", new Vector3(30f, 1f, 40f), 23f);
            GameObject capObject = Track(new GameObject("Road End Cap"));
            SceneManager.MoveGameObjectToScene(capObject, testScene);
            RoadEndCap cap = capObject.AddComponent<RoadEndCap>();
            Assert.That(cap.CapKind, Is.EqualTo(RoadEndCapKind.CurbBar),
                "Existing scenes must keep the curb bar as the default kind.");
            cap.Section = section;
            cap.End = RoadConnectorEnd.End;

            Assert.That(cap.TryRebuild(out string reason), Is.True, reason);

            List<string> names = cap.GeneratedRoot.GetComponentsInChildren<MeshFilter>(true)
                .Select(filter => filter.name).ToList();
            Assert.That(names, Is.EquivalentTo(new[]
            {
                "Road end curb", "Left sidewalk end", "Right sidewalk end"
            }));
            Assert.That(names, Has.None.StartsWith("Rubble berm"),
                "The curb bar must not grow rubble pieces.");
            foreach (MeshFilter filter in cap.GeneratedRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                MeshCollider collider = filter.GetComponent<MeshCollider>();
                Assert.That(collider, Is.Not.Null);
                Assert.That(collider.convex, Is.False);
            }
        }

        [Test]
        public void Rebuild_RegeneratesWhenTheKindChanges()
        {
            (RoadSection _, RoadEndCap cap) = CreateBuiltCap(RoadEndCapKind.CurbBar);
            Assert.That(FindFilters(cap, "Rubble berm "), Is.Empty);

            cap.CapKind = RoadEndCapKind.RubbleBerm;
            Assert.That(cap.TryRebuild(out string reason), Is.True, reason);
            Assert.That(FindFilter(cap, "Rubble berm base"), Is.Not.Null);
            Assert.That(FindFilters(cap, "Rubble berm block "), Is.Not.Empty);

            cap.CapKind = RoadEndCapKind.CurbBar;
            Assert.That(cap.TryRebuild(out reason), Is.True, reason);
            Assert.That(FindFilters(cap, "Rubble berm "), Is.Empty,
                "Switching back must remove the berm pieces.");
        }

        [Test]
        public void RubbleBerm_FailedRebuildKeepsThePreviousGeometry()
        {
            (RoadSection section, RoadEndCap cap) = CreateBuiltCap(RoadEndCapKind.RubbleBerm);
            GameObject oldRoot = cap.GeneratedRoot;
            Mesh[] oldMeshes = cap.GetGeneratedMeshesSnapshot();
            Dictionary<string, Vector3[]> pieces = CaptureLocalVertices(oldRoot);

            section.length = float.NaN;
            Assert.That(cap.TryRebuild(out string reason), Is.False);
            Assert.That(reason, Does.Contain("finite"));
            Assert.That(cap.GeneratedRoot, Is.SameAs(oldRoot),
                "A failed rebuild must keep the previous generated hierarchy.");
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(oldMeshes));
            Assert.That(CaptureLocalVertices(cap.GeneratedRoot).Keys, Is.EquivalentTo(pieces.Keys));
        }

        [Test]
        public void RubbleBerm_InvalidRubbleAmountIsRejectedWithoutLosingTheCap()
        {
            (RoadSection _, RoadEndCap cap) = CreateBuiltCap(RoadEndCapKind.RubbleBerm);
            GameObject oldRoot = cap.GeneratedRoot;
            Mesh[] oldMeshes = cap.GetGeneratedMeshesSnapshot();

            cap.RubbleAmount = float.NaN;
            Assert.That(cap.TryRebuild(out string reason), Is.False);
            Assert.That(reason, Does.Contain("rubble amount"));
            Assert.That(cap.GeneratedRoot, Is.SameAs(oldRoot));
            Assert.That(cap.GetGeneratedMeshesSnapshot(), Is.EqualTo(oldMeshes));
        }

        [Test]
        public void MenuCreation_AssignsRubbleBermKindWithSingleUndoAndRedo()
        {
            RoadSection source = CreateSource("Rubble cap source", new Vector3(5f, 2f, -3f), 17f);

            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                RoadConnectionCreationType.EndCap, out GameObject created, out string reason,
                capKind: RoadEndCapKind.RubbleBerm), Is.True, reason);

            RoadEndCap cap = created.GetComponent<RoadEndCap>();
            Assert.That(cap, Is.Not.Null);
            Assert.That(cap.CapKind, Is.EqualTo(RoadEndCapKind.RubbleBerm),
                "The menu creation must assign the rubble berm kind.");
            Assert.That(cap.Section, Is.SameAs(source));
            Assert.That(cap.End, Is.EqualTo(RoadConnectorEnd.End));
            Assert.That(cap.GeneratedRoot, Is.Not.Null);
            Assert.That(FindFilter(cap, "Rubble berm base"), Is.Not.Null);
            Assert.That(FindFilters(cap, "Rubble berm block "), Is.Not.Empty);
            Assert.That(FindObjects<RoadNetwork>(), Is.Empty,
                "An end cap must not add network topology.");

            Undo.PerformUndo();
            Assert.That(created == null, Is.True, "One Undo must remove the whole creation.");
            Assert.That(FindObjects<RoadEndCap>(), Is.Empty);

            Undo.PerformRedo();
            RoadEndCap restored = FindObjects<RoadEndCap>().Single();
            Assert.That(restored.CapKind, Is.EqualTo(RoadEndCapKind.RubbleBerm));
            Assert.That(restored.GeneratedRoot, Is.Not.Null);
            Assert.That(FindFilter(restored, "Rubble berm base"), Is.Not.Null);
            Assert.That(FindFilters(restored, "Rubble berm block "), Is.Not.Empty);
        }

        [Test]
        public void MenuCreation_AssignsTheKindWhenReusingACapWithoutGeometry()
        {
            RoadSection source = CreateSource("Reusable cap source", new Vector3(-6f, 2f, 11f), 24f);
            GameObject capObject = new GameObject("Reusable empty cap");
            SceneManager.MoveGameObjectToScene(capObject, testScene);
            RoadEndCap existingCap = capObject.AddComponent<RoadEndCap>();
            existingCap.Section = source;
            existingCap.End = RoadConnectorEnd.End;

            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                RoadConnectionCreationType.EndCap, out GameObject created, out string reason,
                capKind: RoadEndCapKind.RubbleBerm), Is.True, reason);

            Assert.That(created, Is.SameAs(capObject), "The empty cap must be reused, not duplicated.");
            Assert.That(FindObjects<RoadEndCap>(), Has.Length.EqualTo(1));
            Assert.That(existingCap.CapKind, Is.EqualTo(RoadEndCapKind.RubbleBerm));
            Assert.That(existingCap.GeneratedRoot, Is.Not.Null);
            Assert.That(FindFilter(existingCap, "Rubble berm base"), Is.Not.Null);
        }

        [Test]
        public void MenuCreation_RejectsAnOccupiedPort()
        {
            RoadSection source = CreateSource("Occupied rubble source", new Vector3(-40f, 0f, 6f), 0f);
            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                RoadConnectionCreationType.EndCap, out _, out string firstReason,
                capKind: RoadEndCapKind.RubbleBerm), Is.True, firstReason);

            Assert.That(RoadConnectionCreationUtility.GetPortStatus(source, RoadConnectorEnd.End),
                Does.Contain("cerrado"), "The occupied port must be reported as closed.");
            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                RoadConnectionCreationType.EndCap, out _, out string occupiedReason,
                capKind: RoadEndCapKind.RubbleBerm), Is.False);
            Assert.That(occupiedReason, Does.Contain("cerrado"));
        }

        [Test]
        public void MenuCreation_RejectsCapKindsOnNonEndCapCreations()
        {
            RoadSection source = CreateSource("Straight with cap kind", new Vector3(120f, 0f, -30f), 41f);
            Assert.That(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End,
                RoadConnectionCreationType.Straight, out _, out string reason,
                capKind: RoadEndCapKind.RubbleBerm), Is.False);
            Assert.That(reason, Does.Contain("solo aplica"));
        }

        [Test]
        public void RubbleBerm_CapKindSurvivesSaveAndReload()
        {
            (RoadSection _, RoadEndCap cap) = CreateBuiltCap(RoadEndCapKind.RubbleBerm);
            string capName = cap.name;
            Assert.That(cap.RubbleAmount, Is.EqualTo(0.7f).Within(0.0001f));

            Assert.That(EditorSceneManager.SaveScene(testScene, testScenePath), Is.True);
            testScene = EditorSceneManager.OpenScene(testScenePath, OpenSceneMode.Single);

            RoadEndCap restored = FindObjects<RoadEndCap>().Single(item => item.name == capName);
            Assert.That(restored.CapKind, Is.EqualTo(RoadEndCapKind.RubbleBerm),
                "The serialized kind must survive saving and reloading the scene.");
            Assert.That(restored.RubbleAmount, Is.EqualTo(0.7f).Within(0.0001f));
            Assert.That(restored.End, Is.EqualTo(RoadConnectorEnd.End));
            Assert.That(restored.GeneratedRoot, Is.Not.Null,
                "The generated hierarchy reference must survive the reload.");
        }

        [TestCase(RoadEndCapKind.CurbBar)]
        [TestCase(RoadEndCapKind.RubbleBerm)]
        public void ClosurePrisms_HaveNoDegenerateTrianglesAndUseTheConnectorFrame(RoadEndCapKind kind)
        {
            (RoadSection section, RoadEndCap cap) = CreateBuiltCap(kind);
            section.verticalProfile.keys.Add(new RoadVerticalKey { station = 0,
                tangentMode = RoadVerticalTangentMode.Manual, gradePercent = 5f });
            cap.transform.rotation = Quaternion.Euler(10, -27, 5);
            Assert.That(cap.TryRebuild(out string error), Is.True, error);
            foreach (MeshFilter filter in cap.GeneratedRoot.GetComponentsInChildren<MeshFilter>())
            {
                Vector3[] vertices = filter.sharedMesh.vertices;
                int[] triangles = filter.sharedMesh.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                    Assert.That(Vector3.Cross(vertices[triangles[i + 1]] - vertices[triangles[i]],
                        vertices[triangles[i + 2]] - vertices[triangles[i]]).sqrMagnitude,
                        Is.GreaterThan(0.00000001f), "Degenerate triangle in " + filter.name);
            }
        }

        private (RoadSection section, RoadEndCap cap) CreateBuiltCap(RoadEndCapKind kind)
        {
            RoadSection section = CreateSource("Variant section " + kind, new Vector3(30f, 1f, 40f), 23f);
            GameObject capObject = new GameObject("Road End Cap " + kind);
            SceneManager.MoveGameObjectToScene(capObject, testScene);
            Track(capObject);
            RoadPathSample sample = section.EvaluatePath(section.PathLength);
            capObject.transform.SetPositionAndRotation(sample.Position,
                Quaternion.LookRotation(sample.Tangent.normalized, sample.Normal));
            RoadEndCap cap = capObject.AddComponent<RoadEndCap>();
            cap.Section = section;
            cap.End = RoadConnectorEnd.End;
            cap.CapKind = kind;
            Assert.That(cap.TryRebuild(out string error), Is.True, error);
            return (section, cap);
        }

        private RoadSection CreateSource(string name, Vector3 position, float yaw)
        {
            GameObject roadObject = Track(new GameObject(name));
            SceneManager.MoveGameObjectToScene(roadObject, testScene);
            RoadSection source = roadObject.AddComponent<RoadSection>();
            source.length = 24f;
            source.laneCount = 2;
            source.laneWidth = 3f;
            source.leftSidewalkWidth = 1f;
            source.rightSidewalkWidth = 2.5f;
            roadObject.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            return source;
        }

        private static T[] FindObjects<T>() where T : Object
        {
            return Object.FindObjectsByType<T>(FindObjectsInactive.Include);
        }

        private static MeshFilter FindFilter(RoadEndCap cap, string exactName)
        {
            return cap.GeneratedRoot.GetComponentsInChildren<MeshFilter>(true)
                .SingleOrDefault(filter => filter.name == exactName);
        }

        private static List<MeshFilter> FindFilters(RoadEndCap cap, string namePrefix)
        {
            return cap.GeneratedRoot.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.name.StartsWith(namePrefix)).ToList();
        }

        private static (float min, float max) GetLateralRange(MeshFilter filter, RoadPathSample sample)
        {
            float min = float.PositiveInfinity;
            float max = float.NegativeInfinity;
            foreach (Vector3 localVertex in filter.sharedMesh.vertices)
            {
                float offset = Vector3.Dot(filter.transform.TransformPoint(localVertex) - sample.Position,
                    sample.Lateral);
                min = Mathf.Min(min, offset);
                max = Mathf.Max(max, offset);
            }
            return (min, max);
        }

        private static Dictionary<string, Vector3[]> CaptureLocalVertices(GameObject root)
        {
            var pieces = new Dictionary<string, Vector3[]>();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
                pieces[filter.name] = filter.sharedMesh != null
                    ? filter.sharedMesh.vertices
                    : Array.Empty<Vector3>();
            return pieces;
        }

        private GameObject Track(GameObject value)
        {
            objects.Add(value);
            return value;
        }
    }
}
