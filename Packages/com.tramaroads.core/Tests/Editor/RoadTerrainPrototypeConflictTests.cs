using System.Collections.Generic;
using NUnit.Framework;
using TramaRoads.Editor;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Tests
{
    public sealed class RoadTerrainPrototypeConflictTests
    {
        private readonly List<GameObject> objects = new List<GameObject>();
        private readonly List<Object> transientAssets = new List<Object>();
        private TerrainData terrainData;

        [SetUp]
        public void SetUp() => Undo.ClearAll();

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            for (int i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            for (int i = transientAssets.Count - 1; i >= 0; i--)
                if (transientAssets[i] != null) Object.DestroyImmediate(transientAssets[i]);
            if (terrainData != null) Object.DestroyImmediate(terrainData);
            objects.Clear();
            transientAssets.Clear();
            terrainData = null;
        }

        [Test]
        public void RestoreRejectsReorderedTreePrototypesBeforeWritingTerrainArrays()
        {
            SetUpTerrain(withTrees: true);
            float[,] originalHeights = terrainData.GetHeights(0, 0, terrainData.heightmapResolution, terrainData.heightmapResolution);
            RoadTerrainExcavationSnapshot snapshot = BuildExcavation();
            Assert.That(snapshot.Terrains[0].savedTreePrototypeIdentities.Count, Is.EqualTo(2));

            float[,] appliedHeights = terrainData.GetHeights(0, 0, terrainData.heightmapResolution, terrainData.heightmapResolution);
            TreeInstance[] appliedTrees = terrainData.treeInstances;
            Assert.That(appliedHeights, Is.Not.EqualTo(originalHeights));
            Assert.That(appliedTrees.Length, Is.EqualTo(0));
            TreePrototype[] prototypes = terrainData.treePrototypes;
            terrainData.treePrototypes = new[] { prototypes[1], prototypes[0] };

            float[,] beforeRestoreHeights = terrainData.GetHeights(0, 0, terrainData.heightmapResolution, terrainData.heightmapResolution);
            bool[,] beforeRestoreHoles = terrainData.GetHoles(0, 0, terrainData.holesResolution, terrainData.holesResolution);
            int[,] beforeRestoreDetails = terrainData.GetDetailLayer(0, 0, terrainData.detailResolution, terrainData.detailResolution, 0);
            TreeInstance[] beforeRestoreTrees = terrainData.treeInstances;
            Assert.That(RoadTerrainExcavationUtility.TryRestore(snapshot, "Reject reordered tree prototypes", out string reason), Is.False);
            Assert.That(reason, Does.Contain("tree prototype"));
            AssertTerrainArraysEqual(beforeRestoreHeights, beforeRestoreHoles, beforeRestoreDetails, beforeRestoreTrees);
            Assert.That(snapshot.IsRestored, Is.False);
        }

        [Test]
        public void RestoreRejectsSameCountDetailTextureReplacementBeforeWritingTerrainArrays()
        {
            SetUpTerrain(withTrees: false);
            float[,] originalHeights = terrainData.GetHeights(0, 0, terrainData.heightmapResolution, terrainData.heightmapResolution);
            RoadTerrainExcavationSnapshot snapshot = BuildExcavation();
            Assert.That(snapshot.Terrains[0].savedDetailPrototypeIdentities.Count, Is.EqualTo(1));
            Assert.That(terrainData.GetHeights(0, 0, terrainData.heightmapResolution, terrainData.heightmapResolution),
                Is.Not.EqualTo(originalHeights));

            Texture2D replacementTexture = Track(new Texture2D(2, 2));
            DetailPrototype replacement = new DetailPrototype
            {
                prototypeTexture = replacementTexture,
                healthyColor = Color.white,
                dryColor = Color.gray,
                minWidth = 1f,
                maxWidth = 2f,
                minHeight = 1f,
                maxHeight = 2f,
                noiseSpread = 0.1f
            };
            terrainData.detailPrototypes = new[] { replacement };

            float[,] beforeRestoreHeights = terrainData.GetHeights(0, 0, terrainData.heightmapResolution, terrainData.heightmapResolution);
            bool[,] beforeRestoreHoles = terrainData.GetHoles(0, 0, terrainData.holesResolution, terrainData.holesResolution);
            int[,] beforeRestoreDetails = terrainData.GetDetailLayer(0, 0, terrainData.detailResolution, terrainData.detailResolution, 0);
            TreeInstance[] beforeRestoreTrees = terrainData.treeInstances;
            Assert.That(RoadTerrainExcavationUtility.TryRestore(snapshot, "Reject replaced detail texture", out string reason), Is.False);
            Assert.That(reason, Does.Contain("detail prototype"));
            AssertTerrainArraysEqual(beforeRestoreHeights, beforeRestoreHoles, beforeRestoreDetails, beforeRestoreTrees);
            Assert.That(snapshot.IsRestored, Is.False);
        }

        [Test]
        public void RestoreRejectsLegacySnapshotWithoutPrototypeIdentityMetadataBeforeWriting()
        {
            SetUpTerrain(withTrees: false);
            RoadTerrainExcavationSnapshot snapshot = BuildExcavation();
            RoadTerrainExcavationTerrainSnapshot record = snapshot.Terrains[0];
            record.prototypeIdentityVersion = 0;
            float[,] beforeRestoreHeights = terrainData.GetHeights(0, 0, terrainData.heightmapResolution, terrainData.heightmapResolution);
            bool[,] beforeRestoreHoles = terrainData.GetHoles(0, 0, terrainData.holesResolution, terrainData.holesResolution);
            int[,] beforeRestoreDetails = terrainData.GetDetailLayer(0, 0, terrainData.detailResolution, terrainData.detailResolution, 0);
            TreeInstance[] beforeRestoreTrees = terrainData.treeInstances;

            Assert.That(RoadTerrainExcavationUtility.TryRestore(snapshot, "Reject legacy terrain snapshot", out string reason), Is.False);
            Assert.That(reason, Does.Contain("prototype identity metadata"));
            AssertTerrainArraysEqual(beforeRestoreHeights, beforeRestoreHoles, beforeRestoreDetails, beforeRestoreTrees);
            Assert.That(snapshot.IsRestored, Is.False);
        }

        private void SetUpTerrain(bool withTrees)
        {
            terrainData = new TerrainData { heightmapResolution = 33, size = new Vector3(32f, 16f, 32f) };
            terrainData.SetHeights(0, 0, FillHeights(33, 33, 0.5f));
            terrainData.SetHoles(0, 0, FillHoles(terrainData.holesResolution, true));
            terrainData.SetDetailResolution(16, 8);
            Texture2D grassTexture = Track(new Texture2D(2, 2));
            terrainData.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = grassTexture,
                    healthyColor = Color.white,
                    dryColor = Color.gray,
                    minWidth = 1f,
                    maxWidth = 2f,
                    minHeight = 1f,
                    maxHeight = 2f,
                    noiseSpread = 0.1f
                }
            };
            terrainData.SetDetailLayer(0, 0, 0, FillDetails(16, 3));
            if (withTrees)
            {
                GameObject firstTree = Track(GameObject.CreatePrimitive(PrimitiveType.Cylinder));
                firstTree.name = "Prototype tree A";
                GameObject secondTree = Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
                secondTree.name = "Prototype tree B";
                terrainData.treePrototypes = new[]
                {
                    new TreePrototype { prefab = firstTree, bendFactor = 0.2f },
                    new TreePrototype { prefab = secondTree, bendFactor = 0.7f }
                };
                terrainData.treeInstances = new[]
                {
                    MakeTree(0, 0.125f, 0.2f),
                    MakeTree(1, 0.125f, 0.5f),
                    MakeTree(0, 0.125f, 0.7f)
                };
            }
            GameObject terrainObject = Track(Terrain.CreateTerrainGameObject(terrainData));
            terrainObject.name = "Prototype conflict terrain";
            terrainObject.transform.position = new Vector3(-4f, 0f, -4f);
            Assert.That(terrainObject.GetComponent<Terrain>(), Is.Not.Null);
            GameObject roadObject = Track(new GameObject("Prototype conflict road"));
            road = roadObject.AddComponent<RoadSection>();
            road.length = 20f;
        }

        private RoadSection road;

        private RoadTerrainExcavationSnapshot BuildExcavation()
        {
            var settings = new RoadTerrainExcavationSettings
            {
                enabled = true,
                clearanceWidth = 8f,
                pathSampleSpacing = 2f,
                lowerHeightmap = true,
                excavationDepth = 2f,
                cutTerrainHoles = false,
                cutPortalHoles = false,
                clearDetails = true,
                removeTrees = terrainData.treePrototypes.Length > 0
            };
            Assert.That(RoadTerrainExcavationUtility.TryBuild(road, 0f, 20f, RoadStructureKind.Tunnel,
                settings, "Build prototype conflict fixture", out RoadTerrainExcavationSnapshot snapshot,
                out string reason), Is.True, reason);
            Assert.That(snapshot.TerrainCount, Is.EqualTo(1));
            return snapshot;
        }

        private void AssertTerrainArraysEqual(float[,] expectedHeights, bool[,] expectedHoles,
            int[,] expectedDetails, TreeInstance[] expectedTrees)
        {
            Assert.That(terrainData.GetHeights(0, 0, terrainData.heightmapResolution, terrainData.heightmapResolution),
                Is.EqualTo(expectedHeights));
            Assert.That(terrainData.GetHoles(0, 0, terrainData.holesResolution, terrainData.holesResolution),
                Is.EqualTo(expectedHoles));
            Assert.That(terrainData.GetDetailLayer(0, 0, terrainData.detailResolution, terrainData.detailResolution, 0),
                Is.EqualTo(expectedDetails));
            AssertTreesEqual(expectedTrees, terrainData.treeInstances);
        }

        private T Track<T>(T value) where T : Object
        {
            transientAssets.Add(value);
            return value;
        }

        private GameObject Track(GameObject value)
        {
            objects.Add(value);
            return value;
        }

        private static float[,] FillHeights(int resolutionX, int resolutionZ, float value)
        {
            var heights = new float[resolutionZ, resolutionX];
            for (int z = 0; z < resolutionZ; z++)
                for (int x = 0; x < resolutionX; x++) heights[z, x] = value;
            return heights;
        }

        private static bool[,] FillHoles(int resolution, bool value)
        {
            var holes = new bool[resolution, resolution];
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++) holes[z, x] = value;
            return holes;
        }

        private static int[,] FillDetails(int resolution, int value)
        {
            var details = new int[resolution, resolution];
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++) details[z, x] = value;
            return details;
        }

        private static TreeInstance MakeTree(int prototypeIndex, float normalizedX, float normalizedZ)
        {
            return new TreeInstance
            {
                prototypeIndex = prototypeIndex,
                position = new Vector3(normalizedX, 0f, normalizedZ),
                widthScale = 1f,
                heightScale = 1f,
                color = Color.white,
                lightmapColor = Color.white
            };
        }

        private static void AssertTreesEqual(TreeInstance[] expected, TreeInstance[] actual)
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
    }
}
