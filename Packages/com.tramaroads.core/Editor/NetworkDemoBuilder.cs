using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>One logical network fixture shared by both render-pipeline consumers.</summary>
    public static class NetworkDemoBuilder
    {
        private const string Root = "Assets/TramaRoadsNetwork";
        private static bool IsHdrp => GraphicsSettings.defaultRenderPipeline != null &&
            GraphicsSettings.defaultRenderPipeline.GetType().Name.Contains("HDRenderPipeline");
        private static string Pipeline => IsHdrp ? "hdrp" : "urp";
        private static Type HdrpBuilder => Type.GetType("TramaRoads.HDRP.Editor.HdrpVisualDemoBuilder, Assembly-CSharp-Editor")
            ?? throw new InvalidOperationException("HDRP consumer demo builder unavailable.");

        public static void BuildValidateAndCapture()
        {
            Create();
            Validate();
            ValidateConnectionCreationWorkflow();
            RoadJunctionWorkflowAcceptance.ValidateAndWrite(Pipeline, RepositoryPath("Reports", "Validation"));
            Capture();
        }

        private static void ValidateConnectionCreationWorkflow()
        {
            RoadSection[] baseline = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include);
            int junctionCount = Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include).Length;
            RoadSection source = baseline.FirstOrDefault(road => {
                if (!RoadConnectionCreationUtility.TryValidateSource(road, RoadConnectorEnd.End, out _)) return false;
                float residualGrade = 0f;
                if (road.verticalProfile != null)
                    road.verticalProfile.Evaluate(road.PathLength, road.PathLength, out _, out residualGrade);
                return Mathf.Abs(residualGrade) <= 0.01f;
            });
            Require(source != null, "The consumer fixture needs a free, planar endpoint for the creation workflow.");
            foreach (RoadConnectionCreationType kind in new[] {
                RoadConnectionCreationType.Straight, RoadConnectionCreationType.Cross })
            {
                Require(RoadConnectionCreationUtility.TryCreate(source, RoadConnectorEnd.End, kind,
                    out GameObject created, out string reason), "Connection menu " + kind + ": " + reason);
                Require(Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include).All(renderer =>
                    renderer.sharedMaterial != null && renderer.sharedMaterial.shader != null &&
                    renderer.sharedMaterial.shader.name != "Hidden/InternalErrorShader"),
                    "Connection menu produced a missing/error material in " + Pipeline);
                Undo.PerformUndo();
                Require(created == null &&
                    Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include).Length == baseline.Length &&
                    Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include).Length == junctionCount,
                    "Connection menu undo did not restore the consumer fixture.");
                Require(baseline.All(road => road != null && road.GetGeneratedMeshesSnapshot().Length > 0),
                    "Connection menu undo damaged an existing road's mesh ownership.");
            }
            File.WriteAllText(RepositoryPath("Reports", "Validation", "connection-workflow-" + Pipeline + ".md"),
                "# Conexiones en consumidor " + Pipeline.ToUpperInvariant() + "\n\nPASS: creación de calle y X desde un extremo libre, materiales heredados sin shader de error y Undo que restaura el barrio y sus mallas. La interfaz de editor no fue capturada automáticamente.\n");
        }

        [MenuItem("Tools/Trama Roads/Create Network and Structures Demo")]
        public static void Create()
        {
            RoadPackagePaths.RequireWorkspaceDemo();
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            // Let each consumer own pipeline configuration, lights and surface materials.
            if (IsHdrp)
            {
                HdrpBuilder.GetMethod("CreateDemo", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
            }
            else VisualDemoBuilder.CreateVisualDemo();

            RoadSection template = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)[0];
            Material[] materials = { template.asphaltMaterial, template.sidewalkMaterial, template.curbMaterial,
                template.whiteMarkingMaterial, template.yellowMarkingMaterial, template.signBorderMaterial, template.signTextMaterial };
            RoadSurfaceProfile surface = template.surfaceProfile;
            foreach (RoadSection road in Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)) Object.DestroyImmediate(road.gameObject);
            var networkObject = new GameObject("Trama Roads Network and Structures");
            RoadNetwork network = networkObject.AddComponent<RoadNetwork>();
            networkObject.AddComponent<RoadRuntimeBenchmark>();
            EnsureFolder("Assets", "TramaRoadsNetwork");
            EnsureFolder(Root, "Scenes");
            EnsureFolder(Root, "Kits");
            EnsureFolder(Root, "Terrain");
            if (IsHdrp) HdrpBuilder.GetMethod("UseNetworkLightingProfile").Invoke(null, null);
            Material concrete = CreateMaterial("StructureConcrete", new Color(0.38f, 0.4f, 0.41f));
            Material steel = CreateMaterial("StructureSteel", new Color(0.12f, 0.19f, 0.24f), 0.75f);
            Material dark = CreateMaterial("StructureJoint", new Color(0.025f, 0.03f, 0.035f));

            CreateJunction(networkObject.transform, "01 - Cruce T", new Vector3(0, 0, 0),
                RoadJunctionShape.Tee, materials, surface);
            CreateJunction(networkObject.transform, "02 - Cruce X", new Vector3(90, 0, 0),
                RoadJunctionShape.Cross, materials, surface);

            RoadSection elevated = Road(networkObject.transform, "03 - Elevacion y puente", new Vector3(-30, 0, 115),
                Quaternion.Euler(0, 90, 0), 140, 2, materials, surface);
            elevated.verticalProfile.keys = new List<RoadVerticalKey> {
                Key(0, 0), Key(65, 7.5f), Key(90, 7.5f), Key(140, 2f) };
            elevated.centerLine = CenterLineStyle.DoubleSolid;
            elevated.driveways.Add(new RoadDrivewayFeature { side = RoadSectionSide.Left, station = 20, width = 3.5f });
            elevated.driveways.Add(new RoadDrivewayFeature { side = RoadSectionSide.Right, station = 30, width = 4 });
            elevated.Rebuild();
            RoadSection lowerRoad = Road(networkObject.transform, "04 - Via bajo puente sin conexion", new Vector3(45, 0, 90),
                Quaternion.identity, 60, 2, materials, surface);
            lowerRoad.driveways.Add(new RoadDrivewayFeature { side = RoadSectionSide.Left, station = 18, width = 3.5f });
            lowerRoad.driveways.Add(new RoadDrivewayFeature { side = RoadSectionSide.Right, station = 18, width = 3.5f });
            lowerRoad.driveways.Add(new RoadDrivewayFeature { side = RoadSectionSide.Right, station = 43, width = 4 });
            lowerRoad.Rebuild();
            Bridge(elevated, 63, 95, RoadBridgeStyle.PrecastGirder, concrete, steel, dark,
                new Bounds(new Vector3(45, 3, 115), new Vector3(12, 20, 20)));

            RoadSection depression = Road(networkObject.transform, "05 - Depresion y tunel", new Vector3(130, 0, 45),
                Quaternion.identity, 140, 2, materials, surface);
            depression.verticalProfile.keys = new List<RoadVerticalKey> {
                Key(0, 0), Key(55, -3f), Key(85, -3f), Key(140, 0) };
            depression.wetness = 0.65f;
            depression.Rebuild();
            CreateTerrain();
            // Portals meet the Terrain boundaries, so the approaches remain free of soil.
            Tunnel(depression, 40, 130, RoadTunnelStyle.Arched, concrete, steel, true);

            // Catalog uses all procedural styles; every example is independently editable.
            for (int i = 0; i < 4; i++)
            {
                RoadSection road = Road(networkObject.transform, "06 - Catalogo puente " + i,
                    new Vector3(-75 + i * 32, 7.5f, 145), Quaternion.identity, 36, 2, materials, surface);
                road.Rebuild();
                Bridge(road, 0, 36, (RoadBridgeStyle)i, concrete, steel, dark);
            }
            for (int i = 0; i < 3; i++)
            {
                RoadSection road = Road(networkObject.transform, "07 - Catalogo tunel " + i,
                    new Vector3(80 + i * 28, 0, 205), Quaternion.identity, 30, 2, materials, surface);
                road.Rebuild();
                Tunnel(road, 0, 30, (RoadTunnelStyle)i, concrete, steel, false);
            }
            RoadSection rubbleEnd = Road(networkObject.transform, "08 - Final con escombros",
                new Vector3(-170, 0, 10), Quaternion.identity, 26, 2, materials, surface);
            rubbleEnd.Rebuild();
            EndCap(rubbleEnd, RoadEndCapKind.RubbleBerm);
            RoadSection turnaround = Road(networkObject.transform, "09 - Retorno cul-de-sac",
                new Vector3(-130, 0, 15), Quaternion.identity, 26, 2, materials, surface);
            turnaround.Rebuild();
            EndCap(turnaround, RoadEndCapKind.CulDeSac);
            RoadSection cutBridge = Road(networkObject.transform, "10 - Puente cortado",
                new Vector3(-170, 6, 80), Quaternion.identity, 30, 2, materials, surface);
            cutBridge.Rebuild();
            Bridge(cutBridge, 0, 30, RoadBridgeStyle.Slab, concrete, steel, dark,
                cutEnds: RoadBridgeCutEnds.End);
            RoadSection damaged = Road(networkObject.transform, "11 - Calle con pavimento roto",
                new Vector3(-90, 0, 15), Quaternion.identity, 28, 2, materials, surface);
            damaged.damagePatches.Add(new RoadDamagePatchFeature { station = 8, length = 3, width = 2.5f });
            damaged.damagePatches.Add(new RoadDamagePatchFeature { station = 19, length = 4,
                width = 5.5f, depth = 0.2f, severe = true, blockTraffic = true, rubbleAmount = 1f });
            damaged.centerLine = CenterLineStyle.None;
            damaged.Rebuild();
            network.SynchronizeFromLegacyConnections();
            AddDemoLights(networkObject.transform, steel);
            GameObject ground = GameObject.Find("Context ground");
            if (ground != null)
            {
                Material groundMaterial = ground.GetComponent<Renderer>().sharedMaterial;
                Object.DestroyImmediate(ground);
                // A flat context plane would bury the depressed road. Leave a corridor for it.
                // Leave clearance below the additive damaged street so context does not fill its craters.
                GroundPatch(-255, -96, -215, 385, -0.1f, groundMaterial);
                GroundPatch(-84, 119, -215, 385, -0.1f, groundMaterial);
                GroundPatch(-96, -84, -215, 14, -0.1f, groundMaterial);
                GroundPatch(-96, -84, 44, 385, -0.1f, groundMaterial);
                GroundPatch(-96, -84, 14, 44, -0.65f, groundMaterial);
                GroundPatch(141, 345, -215, 385, -0.1f, groundMaterial);
                GroundPatch(119, 141, -215, 45, -0.1f, groundMaterial);
                GroundPatch(119, 141, 185, 385, -0.1f, groundMaterial);
                GroundPatch(119, 141, 45, 185, -4.5f, groundMaterial);
            }
            Camera.main.transform.position = new Vector3(250, 190, -150);
            Camera.main.transform.LookAt(new Vector3(45, 2, 80));
            Camera.main.farClipPlane = 1200;
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), Root + "/Scenes/NetworkDemo.unity");
        }

        private static RoadVerticalKey Key(float station, float elevation) => new RoadVerticalKey {
            station = station, elevation = elevation, tangentMode = RoadVerticalTangentMode.Manual, gradePercent = 0 };

        private static void EndCap(RoadSection road, RoadEndCapKind kind)
        {
            RoadEndCap cap = road.gameObject.AddComponent<RoadEndCap>();
            cap.Section = road; cap.End = RoadConnectorEnd.End; cap.CapKind = kind;
            if (!cap.TryRebuild(out string error)) throw new InvalidOperationException(error);
        }

        private static void GroundPatch(float minX, float maxX, float minZ, float maxZ, float top, Material material)
        {
            GameObject patch = GameObject.CreatePrimitive(PrimitiveType.Cube); patch.name = "Context ground patch";
            patch.transform.position = new Vector3((minX + maxX) * 0.5f, top - 0.1f, (minZ + maxZ) * 0.5f);
            patch.transform.localScale = new Vector3(maxX - minX, 0.2f, maxZ - minZ);
            patch.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static RoadSection Road(Transform parent, string name, Vector3 position, Quaternion rotation,
            float length, int lanes, Material[] m, RoadSurfaceProfile profile)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.transform.SetPositionAndRotation(position, rotation);
            RoadSection section = obj.AddComponent<RoadSection>();
            obj.AddComponent<RoadColliderSettings>();
            section.length = length; section.laneCount = lanes; section.laneWidth = 3;
            section.leftSidewalkWidth = section.rightSidewalkWidth = 2;
            section.asphaltMaterial = m[0]; section.sidewalkMaterial = m[1]; section.curbMaterial = m[2];
            section.whiteMarkingMaterial = m[3]; section.yellowMarkingMaterial = m[4];
            section.signBorderMaterial = m[5]; section.signTextMaterial = m[6]; section.surfaceProfile = profile;
            return section;
        }

        private static void CreateJunction(Transform parent, string name, Vector3 center, RoadJunctionShape shape,
            Material[] m, RoadSurfaceProfile surface)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false); obj.transform.position = center;
            RoadJunction junction = obj.AddComponent<RoadJunction>();
            junction.shape = shape;
            junction.asphaltMaterial = m[0]; junction.sidewalkMaterial = m[1]; junction.curbMaterial = m[2];
            junction.whiteMarkingMaterial = m[3]; junction.yellowMarkingMaterial = m[4];
            junction.surfaceProfile = surface;
            junction.generateColliders = true;
            var directions = shape == RoadJunctionShape.Tee ? new[] { 0, 1, 3 } : new[] { 0, 1, 2, 3 };
            var profiles = directions.Select(d => new RoadJunctionAccessProfile((RoadJunctionDirection)d,
                d % 2 == 0 ? 4 : 2, 3, 2, 2)).ToArray();
            if (!RoadJunctionGeometry.TryBuild(shape, profiles, junction.cornerRadius, out RoadJunctionGeometryData data, out string geometryError))
                throw new InvalidOperationException(geometryError);
            for (int index = 0; index < directions.Length; index++)
            {
                int d = directions[index];
                Vector3 outward = Quaternion.Euler(0, d * 90, 0) * Vector3.forward;
                // Main N/S avenue has four lanes; E/W streets have two lanes.
                int lanes = d % 2 == 0 ? 4 : 2;
                RoadSection road;
                RoadConnectorEnd end = RoadConnectorEnd.Start;
                if (shape == RoadJunctionShape.Cross && d == 3)
                {
                    // One street joins both junctions, using its two distinct ports.
                    road = parent.GetComponentsInChildren<RoadSection>().Single(r => r.name == "01 - Cruce T acceso 1");
                    road.length = Vector3.Distance(road.StartConnector.Position, center + data.Accesses[index].MouthLocalPosition);
                    road.Rebuild(); end = RoadConnectorEnd.End;
                }
                else
                {
                    road = Road(parent, name + " acceso " + d, center + data.Accesses[index].MouthLocalPosition,
                        Quaternion.LookRotation(outward), 70, lanes, m, surface);
                    road.referencePlaneNormal = junction.transform.up;
                    road.crosswalks.Add(new CrosswalkFeature { distance = 4, depth = 2.5f });
                    road.speedLimits.Add(new SpeedLimitFeature { distance = 15, kilometersPerHour = 40 });
                    road.Rebuild();
                }
                junction.accesses.Add(new RoadJunctionAccess { section = road, end = end,
                    direction = (RoadJunctionDirection)d, stopLineEnabled = true, stopLineDistanceFromMouth = 0.35f });
            }
            if (!junction.TryRebuild(out string error)) throw new InvalidOperationException(name + ": " + error);
        }

        private static void Bridge(RoadSection road, float start, float end, RoadBridgeStyle style,
            Material concrete, Material steel, Material dark, Bounds? exclusion = null,
            RoadBridgeCutEnds cutEnds = RoadBridgeCutEnds.None)
        {
            string path = Root + "/Kits/Bridge" + style + (cutEnds == RoadBridgeCutEnds.None ? "" : "Cut") + ".asset";
            RoadBridgeKit kit = AssetDatabase.LoadAssetAtPath<RoadBridgeKit>(path);
            if (kit == null) { kit = ScriptableObject.CreateInstance<RoadBridgeKit>(); AssetDatabase.CreateAsset(kit, path); }
            kit.ApplyPreset(style); kit.concreteMaterial = kit.deckMaterial = concrete;
            kit.steelMaterial = kit.drainMaterial = steel; kit.jointMaterial = dark;
            kit.bearingPrefab = Model("Bridge_Bearing");
            kit.precastGirderPrefab = Model("Bridge_PrecastGirder_5m");
            kit.steelGirderPrefab = Model("Bridge_SteelGirder_5m");
            kit.deckModulePrefab = Model(style == RoadBridgeStyle.Slab ? "Bridge_UrbanSlab_5m" : "Bridge_ConcreteDeck_5m");
            kit.barrierModulePrefab = Model("Bridge_Barrier_5m");
            kit.railingModulePrefab = Model("Bridge_Railing_5m");
            kit.abutmentPrefab = Model("Bridge_Abutment");
            kit.pierCapPrefab = Model("Bridge_PierCap");
            kit.pierPrefab = Model("Bridge_PierWall");
            kit.expansionJointPrefab = Model("Bridge_ExpansionJoint");
            EditorUtility.SetDirty(kit);
            RoadStructureSpan span = road.gameObject.AddComponent<RoadStructureSpan>();
            span.Section = road; span.Kind = RoadStructureKind.Bridge;
            span.StartStation = start; span.EndStation = end; span.BridgeKit = kit;
            span.BridgeCutEnds = cutEnds;
            if (exclusion.HasValue) span.BridgeSupportSettings.worldExclusionZones.Add(exclusion.Value);
            if (!RoadStructureBuildUtility.TryBuild(span, out string error)) throw new InvalidOperationException(error);
        }

        private static void Tunnel(RoadSection road, float start, float end, RoadTunnelStyle style,
            Material concrete, Material steel, bool excavate)
        {
            string path = Root + "/Kits/Tunnel" + style + ".asset";
            RoadTunnelKit kit = AssetDatabase.LoadAssetAtPath<RoadTunnelKit>(path);
            if (kit == null) { kit = ScriptableObject.CreateInstance<RoadTunnelKit>(); AssetDatabase.CreateAsset(kit, path); }
            kit.ApplyPreset(style); kit.concreteMaterial = kit.liningMaterial = kit.portalMaterial = concrete;
            kit.lightMaterial = steel;
            kit.buildVentHousings = true;
            kit.buildTechnicalExits = true;
            kit.boxModulePrefab = Model("Tunnel_Underpass_5m");
            kit.cutCoverModulePrefab = Model("Tunnel_CutCover_5m");
            kit.archedModulePrefab = Model("Tunnel_Arched_5m");
            kit.serviceWalkPrefab = Model("Tunnel_ServiceWalk_5m");
            kit.lightHousingPrefab = Model("Tunnel_LightHousing");
            kit.ventHousingPrefab = Model("Tunnel_VentHousing");
            EditorUtility.SetDirty(kit);
            RoadStructureSpan span = road.gameObject.AddComponent<RoadStructureSpan>();
            span.Section = road; span.Kind = RoadStructureKind.Tunnel;
            span.StartStation = start; span.EndStation = end; span.TunnelKit = kit;
            span.Excavation.enabled = excavate; span.Excavation.cutTerrainHoles = false;
            span.Excavation.cutPortalHoles = true;
            span.Excavation.clearanceWidth = 11;
            if (!RoadStructureBuildUtility.TryBuild(span, out string error)) throw new InvalidOperationException(error);
        }

        private static void CreateTerrain()
        {
            const string path = Root + "/Terrain/DemoHill.asset";
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            if (data == null) { data = new TerrainData(); AssetDatabase.CreateAsset(data, path); }
            data.heightmapResolution = 129; data.size = new Vector3(55, 30, 90);
            var heights = new float[129, 129];
            for (int z = 0; z < 129; z++) for (int x = 0; x < 129; x++)
                heights[z, x] = 0.38f * Mathf.Sin(Mathf.PI * z / 128) * Mathf.Sin(Mathf.PI * x / 128);
            data.SetHeights(0, 0, heights);
            const string texturePath = "Packages/com.tramaroads.core/Runtime/Art/Textures/terrain-earth-basecolor-v1.png";
            AssetDatabase.ImportAsset(texturePath);
            TextureImporter importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
            if (importer != null)
            {
                importer.sRGBTexture = true; importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true; importer.filterMode = FilterMode.Trilinear; importer.anisoLevel = 8;
                importer.maxTextureSize = 2048; importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
            }
            string layerPath = Root + "/Terrain/Soil.terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer == null) { layer = new TerrainLayer(); AssetDatabase.CreateAsset(layer, layerPath); }
            layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            layer.tileSize = new Vector2(2, 2); layer.metallic = 0; layer.smoothness = 0.15f;
            data.terrainLayers = new[] { layer };
            var weights = new float[data.alphamapResolution, data.alphamapResolution, 1];
            for (int z = 0; z < data.alphamapResolution; z++) for (int x = 0; x < data.alphamapResolution; x++) weights[z, x, 0] = 1;
            data.SetAlphamaps(0, 0, weights); EditorUtility.SetDirty(layer);
            GameObject obj = Terrain.CreateTerrainGameObject(data); obj.name = "Excavated demo hill";
            obj.transform.position = new Vector3(103, -1, 85);
            EditorUtility.SetDirty(data);
        }

        private static GameObject Model(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(
            "Packages/com.tramaroads.core/Runtime/Art/Structures/" + name + ".fbx");

        private static void AddDemoLights(Transform parent, Material poleMaterial)
        {
            foreach (RoadStructureSpan span in Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include))
            {
                if (span.Kind != RoadStructureKind.Tunnel) continue;
                // Shorter spacing lets neighboring pools overlap along the full tunnel interior.
                for (float station = span.StartStation + 3; station < span.EndStation; station += 6)
                {
                    RoadPathSample sample = span.Section.EvaluatePath(station);
                    float height = span.TunnelKit.clearHeight - span.TunnelKit.shellThickness - 0.2f;
                    AddPointLight(parent, "Tunnel illumination", sample.Position + sample.Normal * height, 16, 9000);
                }
            }

            // Two low-output pools under the deck reveal the road and soffit while retaining
            // a darker underpass than the open junctions.
            RoadSection underbridge = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .FirstOrDefault(road => road.name == "04 - Via bajo puente sin conexion");
            if (underbridge != null)
            {
                foreach (float station in new[] { 17f, 33f })
                {
                    RoadPathSample sample = underbridge.EvaluatePath(station);
                    AddPointLight(parent, "Underbridge illumination", sample.Position + Vector3.up * 5.5f, 18, 7000);
                }
            }

            var streetlightPositions = new[] {
                new Vector3(-9, 0, 10), new Vector3(9, 0, 22),
                new Vector3(80, 0, -10), new Vector3(100, 0, 10),
                new Vector3(80, 0, 30), new Vector3(100, 0, 30)
            };
            foreach (Vector3 position in streetlightPositions)
            {
                GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pole.name = "Streetlight pole"; pole.transform.SetParent(parent, false);
                pole.transform.position = position + Vector3.up * 3;
                pole.transform.localScale = new Vector3(0.16f, 3, 0.16f);
                pole.GetComponent<MeshRenderer>().sharedMaterial = poleMaterial;
                AddPointLight(parent, "Street illumination", position + Vector3.up * 6, 30, 18000);
            }
        }

        private static void AddPointLight(Transform parent, string name, Vector3 position, float range, float lumens)
        {
            var obj = new GameObject(name); obj.transform.SetParent(parent, false); obj.transform.position = position;
            Light light = obj.AddComponent<Light>(); light.type = LightType.Point;
            light.range = range; light.color = new Color(1, 0.85f, 0.65f); light.shadows = LightShadows.None;
            if (IsHdrp)
            {
                Type data = Type.GetType("UnityEngine.Rendering.HighDefinition.HDAdditionalLightData, Unity.RenderPipelines.HighDefinition.Runtime", true);
                obj.AddComponent(data);
                // Unity stores punctual-light intensity in candela; the selected unit is for display.
                light.lightUnit = LightUnit.Lumen; light.intensity = lumens / (4f * Mathf.PI);
            }
            // URP exposes this demo point light as a unitless intensity, so this is a tuned
            // visual conversion (1 intensity per 2500 lm), not a claim of photometric equivalence.
            else light.intensity = lumens / 2500f;
        }

        private static Material CreateMaterial(string name, Color color, float metallic = 0)
        {
            string path = Root + "/Kits/" + name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(IsHdrp ? "HDRP/Lit" : "Universal Render Pipeline/Lit");
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.SetColor("_BaseColor", color); mat.SetFloat("_Smoothness", 0.3f); mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat); return mat;
        }

        public static void Validate()
        {
            EditorSceneManager.OpenScene(Root + "/Scenes/NetworkDemo.unity");
            RoadSection[] roads = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include).OrderBy(r => r.name).ToArray();
            RoadJunction[] junctions = Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include);
            RoadStructureSpan[] structures = Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include);
            Require(junctions.Length == 2 && structures.Length == 10, "Expected T/X and ten structure samples.");
            RoadSection[] baselineRoads = roads.Where(r => string.CompareOrdinal(r.name, "08 -") < 0).ToArray();
            Require(roads.Length == 20 && baselineRoads.Length == 16, "Expected sixteen baseline roads and four additive samples.");
            RoadEndCap[] caps = Object.FindObjectsByType<RoadEndCap>(FindObjectsInactive.Include);
            Require(caps.Any(c => c.CapKind == RoadEndCapKind.RubbleBerm && c.GeneratedRoot != null), "Missing rubble end cap.");
            Require(caps.Any(c => c.CapKind == RoadEndCapKind.CulDeSac && c.GeneratedRoot != null), "Missing cul-de-sac.");
            Require(structures.Any(s => s.BridgeCutEnds == RoadBridgeCutEnds.End && s.GeneratedRoot != null), "Missing cut bridge.");
            int damageCount = roads.Sum(r => r.damagePatches?.Count(p => p != null && p.enabled) ?? 0);
            Require(damageCount == 2 && roads.Any(r => r.damagePatches.Any(p => p.severe && p.blockTraffic)),
                "Expected two damage patches, including a severe physical blockage.");
            RoadNetwork network = Object.FindAnyObjectByType<RoadNetwork>();
            Require(network != null && network.SchemaVersion == RoadNetwork.CurrentSchemaVersion &&
                network.TryValidateTopology(out _), "Network schema/topology invalid");
            foreach (RoadSection road in roads) {
                Require(road.TryValidateForRebuild(out string error, out _), road.name + ": " + error);
                Require(road.GetComponentsInChildren<MeshCollider>().Length >= 1, road.name + " missing collider"); }
            int drivewayCount = roads.Sum(road => road.driveways?.Count(driveway => driveway != null && driveway.enabled) ?? 0);
            Require(drivewayCount == 5, "Expected five independently configured driveway samples.");
            foreach (RoadStructureSpan span in structures) Require(span.GeneratedRoot != null, "Missing structure root");
            Require(structures.Any(s => s.ExcavationSnapshot != null && s.ExcavationSnapshot.TerrainCount > 0), "Tunnel excavation snapshot missing");
            Require(Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include).All(r =>
                r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name != "Hidden/InternalErrorShader"), "Missing/error material");
            if (IsHdrp)
            {
                HdrpBuilder.GetMethod("ValidateLightingAfterReload").Invoke(null, null);
            }
            var fingerprint = new StringBuilder();
            foreach (RoadSection road in baselineRoads) {
                fingerprint.Append(road.name).Append('|').Append(road.EffectiveLaneCount).Append('|');
                for (int i = 0; i <= 10; i++) {
                    RoadPathSample sample = road.EvaluatePath(road.PathLength * i / 10);
                    fingerprint.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0:F4},{1:F4},{2:F4};", sample.Position.x, sample.Position.y, sample.Position.z); }
            }
            string hash; using (SHA256 sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(fingerprint.ToString()))).Replace("-", "");
            Require(hash == "0BD02E43C8EFA81F0E1C5A94CF1A45CD1D929B39230B255A2EB19771B43EB83E",
                "The sixteen baseline road centrelines changed.");
            string report = "# Red y estructuras — " + Pipeline.ToUpperInvariant() + "\n\n- Resultado: PASS.\n- Unity: " + Application.unityVersion +
                "\n- Secciones: " + roads.Length + "\n- Longitud horizontal: " + roads.Sum(r => r.PathLength).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) +
                " m\n- Cruces: T y X.\n- Estructuras: " + structures.Length + "\n- Entradas de cochera: " + drivewayCount +
                "\n- Final con escombros: 1\n- Cul-de-sac: 1\n- Puente cortado: 1\n- Parches de daño: " + damageCount +
                " (uno severo con bloqueo)\n- Secciones base conservadas: " + baselineRoads.Length +
                "\n- Fingerprint centrolinea (base): " + hash + "\n\nAlcance: prototipo funcional. Arte final, QA de circulacion, accesibilidad y presupuestos de GPU pendientes. La respuesta localizada HDRP se verifica por separado.\n";
            string folder = RepositoryPath("Reports", "Validation"); Directory.CreateDirectory(folder);
            WritePerformanceEvidence(network, structures, folder);
            RoadGeometryAcceptance.ValidateAndWrite(Pipeline, folder);
            File.WriteAllText(Path.Combine(folder, "network-structures-" + Pipeline + ".md"), report);
            File.WriteAllText(Path.Combine(folder, "network-fingerprint-" + Pipeline + ".txt"), fingerprint.ToString());
            Debug.Log("TRAMA NETWORK STRUCTURES: PASS " + hash);
        }

        private static void WritePerformanceEvidence(RoadNetwork network, RoadStructureSpan[] structures, string folder)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            network.Rebuild(); clock.Stop(); double roadsMs = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            foreach (RoadStructureSpan span in structures)
                Require(RoadStructureBuildUtility.TryBuild(span, out string error), "Idempotent structure rebuild: " + error);
            clock.Stop();
            MeshFilter[] filters = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
            Mesh[] unique = filters.Select(f => f.sharedMesh).Where(m => m != null).Distinct().ToArray();
            long memory = unique.Sum(m => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(m));
            long instantiatedTriangles = filters.Where(f => f.sharedMesh != null).Sum(f => TriangleCount(f.sharedMesh));
            int renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include).Length;
            string report = "# Complejidad de red — " + Pipeline + "\n\n" +
                "- Reconstrucción de red con dependencias y Undo (una muestra editor): " + roadsMs.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " ms.\n" +
                "- Reconstrucción explícita de " + structures.Length + " estructuras/excavación: " + clock.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " ms.\n" +
                "- MeshRenderers, incluyendo LOD/proxies: " + renderers + ".\n- Instancias de triángulos, incluyendo geometría fuente y todos los LOD: " + instantiatedTriangles +
                ".\n- Mallas únicas: " + unique.Length + ".\n- Memoria de mallas únicas registrada por Unity: " + memory + " bytes.\n\n" +
                "Conteos de escena, no draw calls ni GPU. Una muestra editor sin control de carga externa; los tiempos no constituyen un presupuesto AAA. El perfil en build registra hardware y disponibilidad de contadores.\n";
            File.WriteAllText(Path.Combine(folder, "network-complexity-" + Pipeline + ".md"), report);
        }

        private static long TriangleCount(Mesh mesh)
        {
            long count = 0;
            for (int index = 0; index < mesh.subMeshCount; index++)
                if (mesh.GetTopology(index) == MeshTopology.Triangles) count += (long)mesh.GetIndexCount(index) / 3;
            return count;
        }

        public static void BuildPlayer()
        {
            EditorSceneManager.OpenScene(Root + "/Scenes/NetworkDemo.unity");
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                new[] { GraphicsDeviceType.Direct3D11 });
            string directory = RepositoryPath("Unity", "Builds", Pipeline);
            Directory.CreateDirectory(directory);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { Root + "/Scenes/NetworkDemo.unity" },
                locationPathName = Path.Combine(directory, "TramaRoadsDemo.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            });
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new InvalidOperationException("Network sample build failed: " + report.summary.result);
            string folder = RepositoryPath("Reports", "Validation"); Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "network-build-" + Pipeline + ".md"),
                "# Build de muestra — " + Pipeline + "\n\n- Resultado: PASS.\n- Target: StandaloneWindows64 Development.\n- Unity: " +
                Application.unityVersion + "\n- Bytes: " + report.summary.totalSize +
                "\n- Tiempo: " + report.summary.totalTime + "\n- Advertencias: " + report.summary.totalWarnings + "\n");
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(Root + "/Scenes/NetworkDemo.unity");
            foreach (RoadSection road in Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)) road.RefreshSurfacePreview();
            Camera camera = Camera.main;
            bool async = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            try {
                ValidateCaptureEncoding();
                CaptureSurfaceStates(camera);
                CaptureViews(camera, "day");
                if (IsHdrp)
                {
                    HdrpBuilder.GetMethod("ConfigureNetworkNight").Invoke(null, null);
                }
                else
                {
                    Light sun = GameObject.Find("Sun").GetComponent<Light>(); sun.intensity = 0.12f;
                    sun.color = new Color(0.45f, 0.56f, 0.9f);
                    RenderSettings.ambientMode = AmbientMode.Flat;
                    RenderSettings.ambientLight = new Color(0.04f, 0.05f, 0.09f);
                    RenderSettings.skybox = null; camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(0.015f, 0.02f, 0.04f);
                }
                CaptureViews(camera, "night");
            } finally { ShaderUtil.allowAsyncCompilation = async; }
            // Captures change only temporary scene state. The saved scene remains the day fixture.
            EditorSceneManager.OpenScene(Root + "/Scenes/NetworkDemo.unity");
        }

        private static void CaptureViews(Camera camera, string time)
        {
            CaptureAt(camera, time + "-overview", new Vector3(250, 190, -150), new Vector3(45, 2, 80));
            CaptureAt(camera, time + "-junctions", new Vector3(42, 43, -40), new Vector3(30, 0, 0));
            CaptureAt(camera, time + "-pedestrian", new Vector3(-8, 1.7f, 13), new Vector3(0, 1, 0));
            CaptureAt(camera, time + "-driving", new Vector3(88.5f, 1.3f, 40), new Vector3(88.5f, 1, 0));
            CaptureAt(camera, time + "-cross", new Vector3(115, 32, -30), new Vector3(90, 0, 0));
            // Close views expose silhouette defects and coplanar curb/sidewalk faces hidden in the overview.
            CaptureAt(camera, time + "-tee-corner", new Vector3(11, 1.6f, 7), new Vector3(6.9f, 0.12f, 3.9f));
            CaptureAt(camera, time + "-cross-corner", new Vector3(101, 1.6f, 7), new Vector3(96.9f, 0.12f, 3.9f));
            CaptureAt(camera, time + "-bridge", new Vector3(46.5f, 1.7f, 105), new Vector3(45, 3, 117));
            CaptureAt(camera, time + "-tunnel", new Vector3(130, -1.3f, 106), new Vector3(130, -1.3f, 135));
            CaptureAt(camera, time + "-rubble-end", new Vector3(-163, 4, 29), new Vector3(-170, 0.5f, 36));
            CaptureAt(camera, time + "-cul-de-sac", new Vector3(-112, 22, 29), new Vector3(-130, 0, 48));
            CaptureAt(camera, time + "-cut-bridge", new Vector3(-157, 11, 122), new Vector3(-170, 5, 110));
            CaptureAt(camera, time + "-road-damage", new Vector3(-83, 10, 24), new Vector3(-90, 0, 29));
            RoadSection drivewayRoad = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Single(section => section.name == "04 - Via bajo puente sin conexion");
            RoadPathSample driveway = drivewayRoad.EvaluatePath(18f);
            RoadPathSample curb = drivewayRoad.EvaluatePath(8f);
            CaptureAt(camera, time + "-curb-close",
                curb.Position - curb.Lateral * (drivewayRoad.RoadWidth * 0.5f + 0.8f) + curb.Normal * 0.7f,
                curb.Position + curb.Tangent * 3f - curb.Lateral * (drivewayRoad.RoadWidth * 0.5f + 0.16f) + curb.Normal * 0.12f);
            CaptureAt(camera, time + "-driveways",
                driveway.Position - driveway.Tangent * 6f - driveway.Lateral + driveway.Normal * 0.9f,
                driveway.Position - driveway.Lateral * (drivewayRoad.RoadWidth * 0.5f + 0.7f) + driveway.Normal * 0.06f);
        }

        private static void CaptureSurfaceStates(Camera camera)
        {
            RoadSection road = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Single(section => section.name == "04 - Via bajo puente sin conexion");
            float originalWetness = road.wetness, originalDirt = road.dirtAmount, originalPuddles = road.puddleCoverage;
            RoadPathSample sample = road.EvaluatePath(8f);
            Vector3 position = sample.Position - sample.Tangent * 2.5f + sample.Normal * 1.6f;
            Vector3 lookAt = sample.Position + sample.Tangent * 1.5f;
            try
            {
                foreach (var state in new[] {
                    (name: "dry", wetness: 0f, dirt: 0f, puddles: 0f),
                    (name: "wet", wetness: 0.85f, dirt: 0f, puddles: 0f),
                    (name: "dirt", wetness: 0f, dirt: 0.7f, puddles: 0f),
                    (name: "puddles", wetness: 0.85f, dirt: 0f, puddles: 0.85f) })
                {
                    road.wetness = state.wetness; road.dirtAmount = state.dirt; road.puddleCoverage = state.puddles;
                    road.RefreshSurfacePreview();
                    CaptureAt(camera, "surface-" + state.name, position, lookAt);
                }
            }
            finally
            {
                road.wetness = originalWetness; road.dirtAmount = originalDirt; road.puddleCoverage = originalPuddles;
                road.RefreshSurfacePreview();
            }
        }

        private static void CaptureAt(Camera camera, string view, Vector3 position, Vector3 lookAt)
        {
            camera.transform.position = position; camera.transform.LookAt(lookAt); camera.fieldOfView = 55;
            var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var encoded = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = camera.targetTexture; var active = RenderTexture.active; bool previousSrgb = GL.sRGBWrite;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try { camera.targetTexture = target; camera.aspect = 1280f / 720; camera.Render(); camera.Render(); camera.Render();
                // Readback must encode the linear render target for PNG's sRGB display convention.
                GL.sRGBWrite = true; Graphics.Blit(target, encoded); RenderTexture.active = encoded;
                image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
                string folder = RepositoryPath("Reports", "VisualQA"); Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "network-" + Pipeline + "-" + view + ".png"), image.EncodeToPNG());
            } finally { camera.targetTexture = previous; RenderTexture.active = active; GL.sRGBWrite = previousSrgb;
                Object.DestroyImmediate(image); Object.DestroyImmediate(target); Object.DestroyImmediate(encoded); }
        }

        private static void ValidateCaptureEncoding()
        {
            var linear = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var encoded = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var pixel = new Texture2D(4, 4, TextureFormat.RGB24, false, true);
            RenderTexture previous = RenderTexture.active; bool previousSrgb = GL.sRGBWrite;
            try
            {
                linear.Create(); encoded.Create(); RenderTexture.active = linear;
                GL.Clear(false, true, new Color(0.18f, 0.18f, 0.18f));
                GL.sRGBWrite = true; Graphics.Blit(linear, encoded); RenderTexture.active = encoded;
                pixel.ReadPixels(new Rect(0, 0, 4, 4), 0, 0); pixel.Apply();
                float actual = pixel.GetPixel(1, 1).r, expected = Mathf.LinearToGammaSpace(0.18f);
                Require(Mathf.Abs(actual - expected) < 0.02f, "Capture linear-to-sRGB calibration failed: " + actual);
                File.WriteAllText(RepositoryPath("Reports", "Validation", "capture-encoding-" + Pipeline + ".md"),
                    "# Calibración de captura\n\nPASS: gris lineal 0,18 → sRGB " + actual.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) +
                    "; esperado " + expected.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) + ".\n");
            }
            finally
            {
                RenderTexture.active = previous; GL.sRGBWrite = previousSrgb;
                Object.DestroyImmediate(linear); Object.DestroyImmediate(encoded); Object.DestroyImmediate(pixel);
            }
        }

        private static string RepositoryPath(params string[] parts)
        {
            return RoadPackagePaths.GetOutputPath(parts);
        }
        [MenuItem("Tools/Trama Roads/Create Network and Structures Demo", true)]
        private static bool CanCreateWorkspaceDemo() => RoadPackagePaths.IsWorkspaceConsumer;
        private static void Require(bool condition, string error) { if (!condition) throw new InvalidOperationException(error); }
        private static void EnsureFolder(string parent, string name) { if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name); }
    }
}
