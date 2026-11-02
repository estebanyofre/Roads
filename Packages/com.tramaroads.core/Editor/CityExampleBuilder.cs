using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace TramaRoads.Editor
{
    /// <summary>
    /// Example city built only from library pieces: a dual-carriageway highway with collector roads, a bridge
    /// over an avenue and twin tunnels under a hill; two avenues; a commercial district; a neighbourhood with
    /// houses, driveways, cul-de-sacs and a roundabout; river bridges and a cut-and-cover tunnel under a park.
    /// A <see cref="RoadWeatherPresets"/> object switches the whole network between normal, rain and dry dust.
    /// </summary>
    public static class CityExampleBuilder
    {
        private const string Root = "Assets/TramaRoadsCity";
        public const string ScenePath = Root + "/Scenes/CityExample.unity";

        // Grid of X junctions. Columns run north–south, rows east–west (x east, z north).
        private static readonly float[] ColumnX = { 40f, 140f, 240f };
        private static readonly float[] RowZ = { -150f, 0f, 120f, 220f };
        private static readonly string[] ColumnNames = { "Calle Los Pinos", "Avenida del Parque", "Calle Las Lomas" };
        private static readonly string[] RowNames = { "Calle del Mercado", "Avenida Central", "Calle Los Alamos", "Calle Las Acacias" };
        private const float RiverX = -45f, RiverHalfWidth = 26f, RiverDepth = 5f;
        private const float HighwayX = -160f, HighwayStartZ = -850f, HighwayEndZ = 600f, HighwayMedian = 12f;
        private const float BridgeHeight = 8.5f;
        private static readonly Vector3 HighwayHill = new Vector3(0f, 30f, 430f);   // x is resolved from the carriageways
        private static readonly Vector2 HighwayHillRadii = new Vector2(95f, 125f);
        private static readonly Vector3 ParkHill = new Vector3(140f, 16f, 420f);
        private static readonly Vector2 ParkHillRadii = new Vector2(70f, 95f);
        private const float TerrainMinX = -450f, TerrainMinZ = -950f, TerrainSizeX = 1000f, TerrainSizeZ = 1650f;
        private const float TerrainBaseY = -20f, TerrainHeight = 60f, GroundLevel = -0.12f;
        private const int HeightmapResolution = 1025;

        private enum Kind { Avenue, Commercial, Local }

        private sealed class Context
        {
            public Scene Scene;
            public RoadNetwork Network;
            public Material[] RoadMaterials;
            public RoadSurfaceProfile Surface;
            public readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
            public readonly Dictionary<string, Transform> Folders = new Dictionary<string, Transform>();
            public readonly Random Random = new Random(20261102);
            public readonly RoadSection[,] Rows = new RoadSection[4, 4];      // [row, segment]
            public readonly RoadSection[,] Columns = new RoadSection[3, 5];   // [column, segment]
            public readonly RoadJunction[,] Junctions = new RoadJunction[3, 4];
            public readonly List<RoadSection> Highway = new List<RoadSection>();
            public readonly List<RoadSection> Collectors = new List<RoadSection>();
            public readonly List<(RoadSection road, RoadEndCapKind kind)> Caps = new List<(RoadSection, RoadEndCapKind)>();
            public readonly List<(RoadSection road, List<Vector2> excluded, float bank)> Conform =
                new List<(RoadSection, List<Vector2>, float)>();
            public readonly List<Action> Structures = new List<Action>();
            public RoadRoundabout Roundabout;
            public Terrain Terrain;
            public float HighwayCentreX;
            public Vector3 HighwayBridgeView, HighwayTunnelView, RiverBridgeView, ParkTunnelView;
        }

        [MenuItem("Tools/Trama Roads/Create City Example Scene", false, 38)]
        private static void CreateFromMenu()
        {
            if (!EditorUtility.DisplayDialog(RoadText.T("city.confirmTitle"), RoadText.T("city.confirm"),
                    RoadText.T("common.ok"), RoadText.T("common.cancel")))
                return;
            try
            {
                EditorUtility.DisplayProgressBar(RoadText.T("city.confirmTitle"), string.Empty, 0.3f);
                if (!Create()) return;
            }
            finally { EditorUtility.ClearProgressBar(); }
            Debug.Log(RoadText.T("city.done", Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include).Length,
                Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include).Length,
                Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include).Length));
            RoadWeatherPresets weather = Object.FindAnyObjectByType<RoadWeatherPresets>();
            if (weather != null) Selection.activeGameObject = weather.gameObject;
        }

        /// <summary>Creates and saves the example scene. Returns false when the user keeps the open scene.</summary>
        public static bool Create()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            EnsureFolder("Assets", "TramaRoadsCity");
            foreach (string folder in new[] { "Scenes", "Kits", "Materials", "Terrain" }) EnsureFolder(Root, folder);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            HighwayDemoBuilder.ConfigureLighting();
            var context = new Context { Scene = scene };
            if (!RoadPackageStarter.TryResolveDefaultMaterials(scene, out context.RoadMaterials, out context.Surface, out string error))
                throw new InvalidOperationException(error);
            CreateMaterials(context);

            var networkObject = new GameObject("Trama Roads Network");
            context.Network = networkObject.AddComponent<RoadNetwork>();
            foreach (string name in new[] { "Avenidas", "Zona comercial", "Barrio", "Cruces", "Rotonda", "Finales de calle" })
                context.Folders[name] = Folder(networkObject.transform, name);
            var environment = new GameObject("Entorno").transform;
            foreach (string name in new[] { "Edificios comerciales", "Casas", "Edificios de departamentos", "Arboles", "Agua", "Postes" })
                context.Folders[name] = Folder(environment, name);

            CreateHighway(context);
            CreateCityGrid(context);
            CreateRoundabout(context);
            foreach (RoadJunction junction in context.Junctions)
                if (!junction.TryRebuild(out error)) throw new InvalidOperationException(junction.name + ": " + error);
            context.Network.SynchronizeFromLegacyConnections();
            if (!RoadNetworkEditor.TryRebuildWithUndo(context.Network, false, out error))
                throw new InvalidOperationException(error);

            CreateTerrain(context);
            foreach (Action structure in context.Structures) structure();
            foreach ((RoadSection road, RoadEndCapKind kind) in context.Caps) EndCap(road, kind);
            AddRoadVfx(context);

            CreateBuildings(context);
            CreateRiver(context);
            CreateTrees(context);
            CreateStreetPoles(context);
            CreateWeatherAndViews(context);

            Camera camera = Camera.main;
            camera.farClipPlane = 3000f;
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save " + ScenePath);
            return true;
        }

        // ---------------------------------------------------------------- City grid

        private static Kind RowKind(int row) => row == 0 ? Kind.Commercial : row == 1 ? Kind.Avenue : Kind.Local;

        /// <summary>Column segment: 0 south stub, 1..3 between rows, 4 north stub.</summary>
        private static Kind ColumnKind(int column, int segment) =>
            column == 1 ? Kind.Avenue : segment <= 1 ? Kind.Commercial : Kind.Local;

        private static int Lanes(Kind kind) => kind == Kind.Avenue ? 4 : 2;
        private static float LaneWidth(Kind kind) => kind == Kind.Avenue ? 3.3f : 3.2f;
        private static float Sidewalk(Kind kind) => kind == Kind.Avenue ? 3f : kind == Kind.Commercial ? 4.5f : 2.2f;
        private static float Edge(Kind kind) => Lanes(kind) * LaneWidth(kind) * 0.5f + Sidewalk(kind);
        private static int Speed(Kind kind) => kind == Kind.Avenue ? 60 : kind == Kind.Commercial ? 40 : 30;
        private static string FolderOf(Kind kind) => kind == Kind.Avenue ? "Avenidas" : kind == Kind.Commercial ? "Zona comercial" : "Barrio";

        private static void CreateCityGrid(Context c)
        {
            const float cornerRadius = 6f;
            var mouths = new Vector3[3, 4, 4];
            var kinds = new Kind[3, 4, 4];
            for (int i = 0; i < 3; i++)
            for (int j = 0; j < 4; j++)
            {
                kinds[i, j, 0] = ColumnKind(i, j + 1);
                kinds[i, j, 1] = RowKind(j);
                kinds[i, j, 2] = ColumnKind(i, j);
                kinds[i, j, 3] = RowKind(j);
                var profiles = new RoadJunctionAccessProfile[4];
                for (int d = 0; d < 4; d++)
                {
                    Kind kind = kinds[i, j, d];
                    profiles[d] = new RoadJunctionAccessProfile((RoadJunctionDirection)d, Lanes(kind), LaneWidth(kind),
                        Sidewalk(kind), Sidewalk(kind));
                }
                if (!RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, profiles, cornerRadius,
                        out RoadJunctionGeometryData data, out string error))
                    throw new InvalidOperationException(error);
                Vector3 centre = new Vector3(ColumnX[i], 0f, RowZ[j]);
                for (int d = 0; d < 4; d++) mouths[i, j, d] = centre + data.Accesses[d].MouthLocalPosition;

                var go = new GameObject("Cruce " + ColumnNames[i] + " y " + RowNames[j]);
                go.transform.SetParent(c.Folders["Cruces"], false);
                go.transform.position = centre;
                RoadJunction junction = go.AddComponent<RoadJunction>();
                junction.shape = RoadJunctionShape.Cross;
                junction.cornerRadius = cornerRadius;
                junction.asphaltMaterial = c.RoadMaterials[0]; junction.sidewalkMaterial = c.RoadMaterials[1];
                junction.curbMaterial = c.RoadMaterials[2]; junction.whiteMarkingMaterial = c.RoadMaterials[3];
                junction.yellowMarkingMaterial = c.RoadMaterials[4]; junction.surfaceProfile = c.Surface;
                junction.generateColliders = true;
                c.Junctions[i, j] = junction;
            }

            // Rows, west to east. Segment 0 and 3 are stubs; the avenue and Los Alamos cross the river westward.
            for (int j = 0; j < 4; j++)
            for (int s = 0; s < 4; s++)
            {
                Kind kind = RowKind(j);
                string name = RowNames[j] + " " + (s + 1);
                RoadSection road;
                if (s == 0)
                {
                    Vector3 start = mouths[0, j, 3];
                    float westEnd = j == 1 ? -330f : j == 2 ? -100f : start.x - 30f;
                    road = Street(c, name, kind, start, Vector3.left, start.x - westEnd);
                    Attach(c.Junctions[0, j], RoadJunctionDirection.West, road, RoadConnectorEnd.Start);
                    c.Caps.Add((road, j == 1 ? RoadEndCapKind.RubbleBerm : j == 0 ? RoadEndCapKind.CurbBar : RoadEndCapKind.CulDeSac));
                    if (j == 1 || j == 2)
                    {
                        // The river bridge spans the channel and its banks.
                        float from = start.x - (RiverX + RiverHalfWidth + 4f), to = start.x - (RiverX - RiverHalfWidth - 4f);
                        RoadSection bridged = road;
                        RoadBridgeStyle style = j == 1 ? RoadBridgeStyle.SteelThrough : RoadBridgeStyle.Slab;
                        c.Structures.Add(() => Bridge(c, bridged, from, to, style, null));
                        c.Conform.Add((road, new List<Vector2> { new Vector2(from, to) }, 6f));
                        if (j == 1) c.RiverBridgeView = new Vector3(RiverX, 0f, RowZ[j]);
                    }
                }
                else if (s == 3)
                {
                    Vector3 start = mouths[2, j, 1];
                    if (j == 2) { c.Rows[j, s] = null; continue; }   // the roundabout street is created with the circle
                    road = Street(c, name, kind, start, Vector3.right, j == 1 ? 90f : j == 3 ? 28f : 40f);
                    Attach(c.Junctions[2, j], RoadJunctionDirection.East, road, RoadConnectorEnd.Start);
                    c.Caps.Add((road, j == 3 ? RoadEndCapKind.CulDeSac : RoadEndCapKind.CurbBar));
                }
                else
                {
                    Vector3 start = mouths[s - 1, j, 1], end = mouths[s, j, 3];
                    road = Street(c, name, kind, start, Vector3.right, end.x - start.x);
                    Attach(c.Junctions[s - 1, j], RoadJunctionDirection.East, road, RoadConnectorEnd.Start);
                    Attach(c.Junctions[s, j], RoadJunctionDirection.West, road, RoadConnectorEnd.End);
                    AddSpeedLimit(road, kind);
                }
                if (s != 0 || j != 1 && j != 2) c.Conform.Add((road, new List<Vector2>(), 6f));
                c.Rows[j, s] = road;
            }

            // Columns, south to north. Avenida del Parque runs north through the park tunnel.
            for (int i = 0; i < 3; i++)
            for (int s = 0; s < 5; s++)
            {
                Kind kind = ColumnKind(i, s);
                string name = ColumnNames[i] + " " + (s + 1);
                RoadSection road;
                if (s == 0)
                {
                    Vector3 start = mouths[i, 0, 2];
                    road = Street(c, name, kind, start, Vector3.back, i == 1 ? 60f : 30f);
                    Attach(c.Junctions[i, 0], RoadJunctionDirection.South, road, RoadConnectorEnd.Start);
                    c.Caps.Add((road, RoadEndCapKind.CurbBar));
                }
                else if (s == 4)
                {
                    Vector3 start = mouths[i, 3, 0];
                    road = Street(c, name, kind, start, Vector3.forward, i == 1 ? 330f : 40f);
                    Attach(c.Junctions[i, 3], RoadJunctionDirection.North, road, RoadConnectorEnd.Start);
                    c.Caps.Add((road, i == 1 ? RoadEndCapKind.CurbBar : RoadEndCapKind.CulDeSac));
                    if (i == 1)
                    {
                        Vector2 span = TunnelSpan(c, road, RoadTunnelStyle.CutAndCover);
                        RoadSection tunnel = road;
                        c.Structures.Add(() => Tunnel(c, tunnel, span.x, span.y, RoadTunnelStyle.CutAndCover));
                        c.Conform.Add((road, new List<Vector2> { span }, 6f));
                        c.ParkTunnelView = road.EvaluatePath(span.x).Position;
                        c.Columns[i, s] = road;
                        continue;
                    }
                }
                else
                {
                    Vector3 start = mouths[i, s - 1, 0], end = mouths[i, s, 2];
                    road = Street(c, name, kind, start, Vector3.forward, end.z - start.z);
                    Attach(c.Junctions[i, s - 1], RoadJunctionDirection.North, road, RoadConnectorEnd.Start);
                    Attach(c.Junctions[i, s], RoadJunctionDirection.South, road, RoadConnectorEnd.End);
                    AddSpeedLimit(road, kind);
                }
                c.Conform.Add((road, new List<Vector2>(), 6f));
                c.Columns[i, s] = road;
            }

            // A worn street in the neighbourhood and a severe pothole that blocks one lane.
            RoadSection worn = c.Columns[2, 3];
            worn.damagePatches.Add(new RoadDamagePatchFeature { station = worn.PathLength * 0.35f, length = 3f, width = 2.4f, lateralOffset = 0.8f });
            worn.damagePatches.Add(new RoadDamagePatchFeature { station = worn.PathLength * 0.62f, length = 3.5f, width = 2.8f,
                lateralOffset = -0.9f, depth = 0.15f, severe = true, rubbleAmount = 0.8f });
            AddNeighbourhoodDriveways(c);
            AddCommercialDriveways(c);
            foreach (RoadSection road in c.Rows.Cast<RoadSection>().Concat(c.Columns.Cast<RoadSection>()).Where(r => r != null))
                if (!road.TryRebuild(out string error)) throw new InvalidOperationException(road.name + ": " + error);
        }

        private static RoadSection Street(Context c, string name, Kind kind, Vector3 start, Vector3 direction, float length)
        {
            var go = new GameObject(name);
            go.transform.SetParent(c.Folders[FolderOf(kind)], false);
            go.transform.SetPositionAndRotation(start, Quaternion.LookRotation(direction));
            RoadSection road = go.AddComponent<RoadSection>();
            go.AddComponent<RoadColliderSettings>();
            RoadPackageStarter.ApplyMaterials(road, c.RoadMaterials, c.Surface);
            road.shape = RoadSectionShape.Straight;
            road.length = Mathf.Max(1f, length);
            road.laneCount = Lanes(kind);
            road.laneWidth = LaneWidth(kind);
            road.leftSidewalkWidth = road.rightSidewalkWidth = Sidewalk(kind);
            road.centerLine = kind == Kind.Avenue ? CenterLineStyle.DoubleSolid : CenterLineStyle.Dashed;
            road.centerLineColor = RoadLineColor.Yellow;
            road.laneDividerLines = true;
            road.edgeLines = false;
            road.referencePlaneNormal = Vector3.up;
            road.crosswalks = new List<CrosswalkFeature>();
            road.speedLimits = new List<SpeedLimitFeature>();
            return road;
        }

        private static void Attach(RoadJunction junction, RoadJunctionDirection direction, RoadSection road, RoadConnectorEnd end) =>
            junction.accesses.Add(new RoadJunctionAccess { section = road, end = end, direction = direction,
                stopLineEnabled = true, stopLineDistanceFromMouth = 3.5f, crosswalkEnabled = true });

        private static void AddSpeedLimit(RoadSection road, Kind kind)
        {
            if (road.length > 45f)
                road.speedLimits.Add(new SpeedLimitFeature { distance = 16f, kilometersPerHour = Speed(kind) });
        }

        private static IEnumerable<RoadSection> NeighbourhoodStreets(Context c)
        {
            for (int s = 1; s <= 2; s++) { yield return c.Rows[2, s]; yield return c.Rows[3, s]; }
            for (int s = 2; s <= 3; s++) { yield return c.Columns[0, s]; yield return c.Columns[2, s]; }
        }

        private static IEnumerable<float> HouseStations(RoadSection road)
        {
            for (float station = 18f; station <= road.length - 22f; station += 18f) yield return station;
        }

        private static void AddNeighbourhoodDriveways(Context c)
        {
            foreach (RoadSection road in NeighbourhoodStreets(c))
            foreach (float station in HouseStations(road))
            {
                road.driveways.Add(new RoadDrivewayFeature { side = RoadSectionSide.Left, station = station + 6f, width = 3f });
                road.driveways.Add(new RoadDrivewayFeature { side = RoadSectionSide.Right, station = station + 6f, width = 3f });
            }
        }

        private static void AddCommercialDriveways(Context c)
        {
            // Garage entries on the commercial blocks and the shopping-centre car park on Calle del Mercado.
            for (int s = 1; s <= 2; s++)
            {
                RoadSection market = c.Rows[0, s];
                market.driveways.Add(new RoadDrivewayFeature { side = RoadSectionSide.Left, station = market.length * 0.5f, width = 6f });
            }
            RoadSection mallStreet = c.Rows[0, 1];
            mallStreet.driveways.Add(new RoadDrivewayFeature { side = RoadSectionSide.Right, station = 22f, width = 7f });
            mallStreet.driveways.Add(new RoadDrivewayFeature { side = RoadSectionSide.Right, station = mallStreet.length - 22f, width = 7f });
            for (int s = 1; s <= 2; s++)
                c.Rows[0, s].crosswalks.Add(new CrosswalkFeature { distance = c.Rows[0, s].length * 0.5f - 12f, depth = 3f });
            c.Columns[0, 1].crosswalks.Add(new CrosswalkFeature { distance = c.Columns[0, 1].length * 0.5f, depth = 3f });
            c.Columns[2, 1].crosswalks.Add(new CrosswalkFeature { distance = c.Columns[2, 1].length * 0.5f, depth = 3f });
        }

        // ---------------------------------------------------------------- Roundabout

        private static void CreateRoundabout(Context c)
        {
            RoadJunction junction = c.Junctions[2, 2];
            if (!RoadJunctionGeometry.TryBuild(RoadJunctionShape.Cross, new[] {
                        Profile(RoadJunctionDirection.North, ColumnKind(2, 3)), Profile(RoadJunctionDirection.East, Kind.Local),
                        Profile(RoadJunctionDirection.South, ColumnKind(2, 2)), Profile(RoadJunctionDirection.West, Kind.Local) },
                    junction.cornerRadius, out RoadJunctionGeometryData data, out string error))
                throw new InvalidOperationException(error);
            Vector3 start = junction.transform.position + data.Accesses[1].MouthLocalPosition;

            var go = new GameObject("Rotonda del Barrio");
            go.transform.SetParent(c.Folders["Rotonda"], false);
            RoadRoundabout circle = go.AddComponent<RoadRoundabout>();
            circle.laneCount = 2; circle.laneWidth = LaneWidth(Kind.Local); circle.islandRadius = 11f;
            circle.asphaltMaterial = c.RoadMaterials[0]; circle.markingMaterial = c.RoadMaterials[3];
            circle.curbMaterial = c.RoadMaterials[2]; circle.islandMaterial = c.Materials["Grass"];
            go.transform.position = new Vector3(start.x + 45f + circle.OuterRadius, 0f, start.z);
            c.Roundabout = circle;

            foreach (RoadRoundaboutAccess access in circle.accesses)
            {
                RoadConnector port = circle.GetPortConnector(circle.AccessPortId(access));
                RoadSection road;
                if (Mathf.Approximately(access.angleDegrees, 270f))
                {
                    road = Street(c, RowNames[2] + " 4", Kind.Local, start, Vector3.right, port.Position.x - start.x);
                    Attach(junction, RoadJunctionDirection.East, road, RoadConnectorEnd.Start);
                    access.section = road; access.end = RoadConnectorEnd.End;
                    c.Rows[2, 3] = road;
                }
                else
                {
                    road = Street(c, "Acceso rotonda " + access.angleDegrees.ToString("0"), Kind.Local, Vector3.zero, Vector3.forward, 32f);
                    road.transform.SetParent(c.Folders["Rotonda"], false);
                    RoadAdvancedEditingUtility.AlignRoadPort(road, RoadConnectorEnd.Start, port);
                    access.section = road; access.end = RoadConnectorEnd.Start;
                    c.Caps.Add((road, RoadEndCapKind.CulDeSac));
                }
                // One lane enters the circle and one leaves it, for either port end.
                road.crossSection.directions.Clear();
                road.crossSection.directions.Add(RoadLaneDirection.DecreasingStation);
                road.crossSection.directions.Add(RoadLaneDirection.IncreasingStation);
                road.centerLine = CenterLineStyle.Solid;
                if (!road.TryRebuild(out error)) throw new InvalidOperationException(road.name + ": " + error);
                c.Conform.Add((road, new List<Vector2>(), 6f));
            }
        }

        private static RoadJunctionAccessProfile Profile(RoadJunctionDirection direction, Kind kind) =>
            new RoadJunctionAccessProfile(direction, Lanes(kind), LaneWidth(kind), Sidewalk(kind), Sidewalk(kind));

        // ---------------------------------------------------------------- Highway

        private static void CreateHighway(Context c)
        {
            if (!RoadHighwayCreationUtility.TryCreateHighway(c.Scene, new Vector3(HighwayX, 0f, HighwayStartZ), 0f,
                    HighwayEndZ - HighwayStartZ, 3, HighwayMedian, out List<RoadSection> carriageways, out string error))
                throw new InvalidOperationException(error);
            c.Highway.AddRange(carriageways);
            c.HighwayCentreX = carriageways.Average(road => road.EvaluatePath(road.PathLength * 0.5f).Position.x);
            for (int index = 0; index < carriageways.Count; index++)
            {
                RoadSection road = carriageways[index];
                road.name = index == 0 ? "Autopista - calzada A" : "Autopista - calzada B";
                // Climb over Avenida Central, then return to grade before the hill.
                road.verticalProfile.keys = new[] { (-280f, 0f), (-70f, BridgeHeight), (70f, BridgeHeight), (280f, 0f) }
                    .Select(key => Key(StationAtZ(road, key.Item1), key.Item2))
                    .Concat(new[] { Key(0f, 0f), Key(road.PathLength, 0f) })
                    .OrderBy(key => key.station).ToList();
                if (!road.TryRebuild(out error)) throw new InvalidOperationException(road.name + ": " + error);
            }

            var exclusion = new Bounds(new Vector3(c.HighwayCentreX, 4f, RowZ[1]), new Vector3(80f, 30f, 30f));
            foreach (RoadSection road in carriageways)
            {
                float a = StationAtZ(road, -60f), b = StationAtZ(road, 60f);
                Vector2 bridge = new Vector2(Mathf.Min(a, b), Mathf.Max(a, b));
                Vector2 tunnel = TunnelSpan(c, road, RoadTunnelStyle.Arched);
                RoadSection captured = road;
                c.Structures.Add(() => Bridge(c, captured, bridge.x, bridge.y, RoadBridgeStyle.PrecastGirder, exclusion));
                c.Structures.Add(() => Tunnel(c, captured, tunnel.x, tunnel.y, RoadTunnelStyle.Arched));
                c.Conform.Add((road, new List<Vector2> { bridge, tunnel }, 14f));
                if (road == carriageways[0])
                    c.HighwayTunnelView = road.EvaluatePath(Mathf.Min(tunnel.x, tunnel.y)).Position;
            }
            c.HighwayBridgeView = new Vector3(c.HighwayCentreX, BridgeHeight, 0f);

            // Collector roads on the outer side of each carriageway, on the level stretch south of the climb.
            float footprint = RoadHighwayCreationUtility.RampFootprint;
            foreach (RoadSection road in carriageways)
            {
                RoadSection other = carriageways.First(item => item != road);
                RoadPathSample sample = road.EvaluatePath(0f);
                Vector3 towardOther = other.EvaluatePath(other.PathLength * 0.5f).Position - sample.Position;
                RoadSectionSide outer = Vector3.Dot(towardOther, sample.Lateral) > 0f ? RoadSectionSide.Left : RoadSectionSide.Right;
                float levelStart = Mathf.Min(StationAtZ(road, HighwayStartZ + 40f), StationAtZ(road, -295f));
                float levelEnd = Mathf.Max(StationAtZ(road, HighwayStartZ + 40f), StationAtZ(road, -295f));
                float collectorLength = 140f;
                float station = Mathf.Max(levelStart, (levelStart + levelEnd - 2f * footprint - collectorLength) * 0.5f);
                if (!RoadHighwayCreationUtility.TryCreateCollector(road, outer, 1, collectorLength, station,
                        out RoadSection collector, out error))
                    throw new InvalidOperationException("Collector on " + road.name + ": " + error);
                collector.name = "Colectora " + (road == carriageways[0] ? "A" : "B");
                c.Collectors.Add(collector);
                c.Conform.Add((collector, new List<Vector2>(), 8f));
            }
        }

        private static float StationAtZ(RoadSection road, float z)
        {
            RoadPathSample start = road.EvaluatePath(0f);
            Vector3 flatTangent = new Vector3(start.Tangent.x, 0f, start.Tangent.z).normalized;
            return Mathf.Clamp(Vector3.Dot(new Vector3(start.Position.x, 0f, z) - new Vector3(start.Position.x, 0f, start.Position.z), flatTangent),
                0f, road.PathLength);
        }

        private static RoadVerticalKey Key(float station, float elevation) => new RoadVerticalKey {
            station = station, elevation = elevation, tangentMode = RoadVerticalTangentMode.Manual, gradePercent = 0 };

        /// <summary>
        /// Stations where the hill rises above the tunnel crown. Portals sit where the cover is still thin, so the
        /// short terrain hole cut at each portal does not open a window in the hillside above the frame.
        /// </summary>
        private static Vector2 TunnelSpan(Context c, RoadSection road, RoadTunnelStyle style)
        {
            RoadTunnelKit probe = ScriptableObject.CreateInstance<RoadTunnelKit>().ApplyPreset(style);
            float cover = probe.clearHeight + probe.shellThickness + 0.3f;
            Object.DestroyImmediate(probe);
            float first = -1f, last = -1f;
            for (float station = 0f; station <= road.PathLength; station += 1f)
            {
                Vector3 position = road.EvaluatePath(station).Position;
                if (NaturalHeight(c, position.x, position.z) < position.y + cover) continue;
                if (first < 0f) first = station;
                last = station;
            }
            if (first < 0f) throw new InvalidOperationException(road.name + " does not pass under a hill.");
            return new Vector2(first, last);
        }

        // ---------------------------------------------------------------- Structures

        private static void Bridge(Context c, RoadSection road, float start, float end, RoadBridgeStyle style, Bounds? exclusion)
        {
            string path = Root + "/Kits/Bridge" + style + ".asset";
            RoadBridgeKit kit = AssetDatabase.LoadAssetAtPath<RoadBridgeKit>(path);
            if (kit == null) { kit = ScriptableObject.CreateInstance<RoadBridgeKit>(); AssetDatabase.CreateAsset(kit, path); }
            kit.ApplyPreset(style);
            kit.concreteMaterial = kit.deckMaterial = c.Materials["Concrete"];
            kit.steelMaterial = kit.drainMaterial = c.Materials["Steel"];
            kit.jointMaterial = c.Materials["Joint"];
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
            RoadStructureSpan span = SpanObject(road, "Puente").AddComponent<RoadStructureSpan>();
            span.Section = road; span.Kind = RoadStructureKind.Bridge;
            span.StartStation = start; span.EndStation = end; span.BridgeKit = kit;
            if (exclusion.HasValue) span.BridgeSupportSettings.worldExclusionZones.Add(exclusion.Value);
            if (!RoadStructureBuildUtility.TryBuild(span, out string error)) throw new InvalidOperationException(road.name + " bridge: " + error);
        }

        private static void Tunnel(Context c, RoadSection road, float start, float end, RoadTunnelStyle style)
        {
            string path = Root + "/Kits/Tunnel" + style + ".asset";
            RoadTunnelKit kit = AssetDatabase.LoadAssetAtPath<RoadTunnelKit>(path);
            if (kit == null) { kit = ScriptableObject.CreateInstance<RoadTunnelKit>(); AssetDatabase.CreateAsset(kit, path); }
            kit.ApplyPreset(style);
            kit.concreteMaterial = kit.liningMaterial = kit.portalMaterial = c.Materials["Concrete"];
            kit.lightMaterial = c.Materials["Steel"];
            kit.buildVentHousings = true;
            kit.buildTechnicalExits = true;
            kit.boxModulePrefab = Model("Tunnel_Underpass_5m");
            kit.cutCoverModulePrefab = Model("Tunnel_CutCover_5m");
            kit.archedModulePrefab = Model("Tunnel_Arched_5m");
            kit.serviceWalkPrefab = Model("Tunnel_ServiceWalk_5m");
            kit.lightHousingPrefab = Model("Tunnel_LightHousing");
            kit.ventHousingPrefab = Model("Tunnel_VentHousing");
            EditorUtility.SetDirty(kit);
            RoadStructureSpan span = SpanObject(road, "Tunel").AddComponent<RoadStructureSpan>();
            span.Section = road; span.Kind = RoadStructureKind.Tunnel;
            span.StartStation = start; span.EndStation = end; span.TunnelKit = kit;
            span.Excavation.enabled = true; span.Excavation.cutTerrainHoles = false;
            span.Excavation.cutPortalHoles = true;
            span.Excavation.portalExcavationLength = 1.5f;
            span.Excavation.clearanceWidth = road.RoadWidth + road.EffectiveLeftSidewalkWidth + road.EffectiveRightSidewalkWidth + 4f;
            if (!RoadStructureBuildUtility.TryBuild(span, out string error)) throw new InvalidOperationException(road.name + " tunnel: " + error);
            // A terrain heightmap cannot overhang, so a concrete headwall closes the hillside above each portal.
            float crown = kit.clearHeight + kit.shellThickness;
            float width = span.Excavation.clearanceWidth + 2f * (kit.sideClearance + kit.shellThickness) + 2f;
            foreach ((float station, float outward) in new[] { (start, -1f), (end, 1f) })
            {
                RoadPathSample sample = road.EvaluatePath(station);
                Vector3 centre = sample.Position - sample.Tangent * outward * 0.6f + Vector3.up * (crown + 2.4f);
                Box(span.transform, "Muro de portal", centre, new Vector3(width, 6f, 1.2f),
                    Quaternion.LookRotation(sample.Tangent), c.Materials["Concrete"]);
            }
        }

        /// <summary>A road can carry several structures, one span component per child object.</summary>
        private static GameObject SpanObject(RoadSection road, string name)
        {
            var go = new GameObject(name + " - " + road.name);
            go.transform.SetParent(road.transform, false);
            return go;
        }

        private static GameObject Model(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(
            "Packages/com.tramaroads.core/Runtime/Art/Structures/" + name + ".fbx");

        private static void EndCap(RoadSection road, RoadEndCapKind kind)
        {
            RoadEndCap cap = road.gameObject.AddComponent<RoadEndCap>();
            cap.Section = road; cap.End = RoadConnectorEnd.End; cap.CapKind = kind;
            if (!cap.TryRebuild(out string error)) throw new InvalidOperationException(road.name + " end: " + error);
        }

        private static void AddRoadVfx(Context c)
        {
            // Rain ripples, spray and dust on the busiest pieces; surfaces everywhere follow the weather.
            var hosts = new List<Component>();
            for (int s = 1; s <= 2; s++) { hosts.Add(c.Rows[0, s]); hosts.Add(c.Rows[1, s]); hosts.Add(c.Rows[2, s]); }
            hosts.Add(c.Columns[1, 1]); hosts.Add(c.Columns[1, 2]); hosts.Add(c.Columns[0, 1]); hosts.Add(c.Columns[2, 1]);
            hosts.Add(c.Junctions[1, 0]); hosts.Add(c.Junctions[1, 1]); hosts.Add(c.Junctions[0, 1]); hosts.Add(c.Junctions[2, 1]);
            hosts.Add(c.Roundabout);
            foreach (Component host in hosts)
                if (!RoadVfxSetupUtility.TryAdd(host, out _, out string reason))
                {
                    Debug.LogWarning("City example: road VFX not added (" + reason + "). Surfaces still change with the weather.");
                    return;
                }
        }

        // ---------------------------------------------------------------- Terrain

        private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        private static float Hill(float x, float z, Vector3 centre, Vector2 radii)
        {
            float dx = (x - centre.x) / radii.x, dz = (z - centre.z) / radii.y;
            float e = dx * dx + dz * dz;
            if (e >= 1f) return 0f;
            float ridge = Mathf.PerlinNoise(x * 0.02f + 3.1f, z * 0.02f + 7.7f) * 0.25f + 0.85f;
            return centre.y * Smooth(1f - e) * ridge;
        }

        /// <summary>Ground before roads are stamped: flat city, river channel, two hills and rolling land outside.</summary>
        private static float NaturalHeight(Context c, float x, float z)
        {
            float height = GroundLevel;
            float river = Mathf.Abs(x - RiverX) / RiverHalfWidth;
            if (river < 1f) height -= RiverDepth * Smooth(1f - river);
            Vector3 highwayHill = HighwayHill; highwayHill.x = c.HighwayCentreX;
            height += Hill(x, z, highwayHill, HighwayHillRadii);
            height += Hill(x, z, ParkHill, ParkHillRadii);
            // Outside the city, the river and the highway corridor the land rolls gently.
            float outside = Mathf.Max(Smooth((Mathf.Abs(x - 165f) - 240f) / 80f), Smooth((Mathf.Abs(z - 15f) - 300f) / 80f));
            float away = Smooth((Mathf.Abs(x - c.HighwayCentreX) - 45f) / 40f) * Smooth(river - 1.1f);
            float rolling = Mathf.Max(0f, Mathf.PerlinNoise(x * 0.008f + 11f, z * 0.008f + 5f) - 0.35f) * 6f;
            height += rolling * outside * away;
            return height;
        }

        private static void CreateTerrain(Context c)
        {
            string dataPath = Root + "/Terrain/CityTerrain.asset";
            // A fresh asset each time: reusing one would keep the tunnel holes cut by an earlier build.
            AssetDatabase.DeleteAsset(dataPath);
            var data = new TerrainData();
            AssetDatabase.CreateAsset(data, dataPath);
            data.heightmapResolution = HeightmapResolution;
            data.size = new Vector3(TerrainSizeX, TerrainHeight, TerrainSizeZ);
            int r = data.heightmapResolution;
            var heights = new float[r, r];
            float stepX = TerrainSizeX / (r - 1), stepZ = TerrainSizeZ / (r - 1);
            for (int iz = 0; iz < r; iz++)
            for (int ix = 0; ix < r; ix++)
                heights[iz, ix] = NaturalHeight(c, TerrainMinX + ix * stepX, TerrainMinZ + iz * stepZ);
            StampRoads(c, heights, r, stepX, stepZ);
            for (int iz = 0; iz < r; iz++)
            for (int ix = 0; ix < r; ix++)
                heights[iz, ix] = Mathf.Clamp01((heights[iz, ix] - TerrainBaseY) / TerrainHeight);
            data.SetHeights(0, 0, heights);

            TerrainLayer grass = Layer("Grass", GrassTexture(), new Vector2(6f, 6f), 0.05f);
            TerrainLayer earth = Layer("Earth", AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Packages/com.tramaroads.core/Runtime/Art/Textures/terrain-earth-basecolor-v1.png"), new Vector2(3f, 3f), 0.15f);
            data.terrainLayers = new[] { grass, earth };
            data.alphamapResolution = 512;
            int a = data.alphamapResolution;
            var weights = new float[a, a, 2];
            for (int z = 0; z < a; z++)
            for (int x = 0; x < a; x++)
            {
                float u = x / (float)(a - 1), v = z / (float)(a - 1);
                float steep = data.GetSteepness(u, v);
                float height = data.GetInterpolatedHeight(u, v) + TerrainBaseY;
                float soil = Mathf.Max(Mathf.InverseLerp(14f, 30f, steep), Mathf.InverseLerp(-1f, -2.5f, height));
                weights[z, x, 0] = 1f - soil;
                weights[z, x, 1] = soil;
            }
            data.SetAlphamaps(0, 0, weights);
            EditorUtility.SetDirty(data);

            GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
            terrainObject.name = "Terreno";
            terrainObject.transform.SetParent(c.Folders["Agua"].parent, false);
            terrainObject.transform.position = new Vector3(TerrainMinX, TerrainBaseY, TerrainMinZ);
            c.Terrain = terrainObject.GetComponent<Terrain>();
            c.Terrain.heightmapPixelError = 3f;
            c.Terrain.basemapDistance = 400f;
        }

        /// <summary>Cuts and fills the ground so every road sits on it: embankments, trenches and level streets.</summary>
        private static void StampRoads(Context c, float[,] heights, int r, float stepX, float stepZ)
        {
            foreach ((RoadSection road, List<Vector2> excluded, float bank) in c.Conform)
            {
                float half = road.RoadWidth * 0.5f + Mathf.Max(road.EffectiveLeftSidewalkWidth, road.EffectiveRightSidewalkWidth) + 0.5f;
                for (float station = 0f; station <= road.PathLength; station += 0.7f)
                {
                    if (excluded.Any(span => station > span.x && station < span.y)) continue;
                    RoadPathSample sample = road.EvaluatePath(station);
                    float bed = sample.Position.y - 0.15f;
                    for (float offset = -(half + bank); offset <= half + bank; offset += 0.6f)
                    {
                        Vector3 world = sample.Position + sample.Lateral * offset;
                        int ix = Mathf.RoundToInt((world.x - TerrainMinX) / stepX), iz = Mathf.RoundToInt((world.z - TerrainMinZ) / stepZ);
                        if (ix < 0 || iz < 0 || ix >= r || iz >= r) continue;
                        float natural = NaturalHeight(c, TerrainMinX + ix * stepX, TerrainMinZ + iz * stepZ);
                        float blend = Smooth((Mathf.Abs(offset) - half) / bank);
                        float target = Mathf.Lerp(bed, natural, blend);
                        heights[iz, ix] = bed < natural ? Mathf.Min(heights[iz, ix], target) : Mathf.Max(heights[iz, ix], target);
                    }
                }
            }
        }

        private static Texture2D GrassTexture()
        {
            string path = Root + "/Terrain/Grass.png";
            if (!File.Exists(path))
            {
                var texture = new Texture2D(256, 256, TextureFormat.RGB24, true);
                for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                {
                    float n = Mathf.PerlinNoise(x * 0.09f, y * 0.09f) * 0.6f + Mathf.PerlinNoise(x * 0.4f, y * 0.4f) * 0.4f;
                    texture.SetPixel(x, y, Color.Lerp(new Color(0.2f, 0.3f, 0.12f), new Color(0.36f, 0.45f, 0.2f), n));
                }
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static TerrainLayer Layer(string name, Texture2D texture, Vector2 tile, float smoothness)
        {
            string path = Root + "/Terrain/" + name + ".terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null) { layer = new TerrainLayer(); AssetDatabase.CreateAsset(layer, path); }
            layer.diffuseTexture = texture; layer.tileSize = tile; layer.metallic = 0f; layer.smoothness = smoothness;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        private static float GroundAt(Context c, Vector3 position) =>
            c.Terrain != null ? c.Terrain.SampleHeight(position) + c.Terrain.transform.position.y : 0f;

        // ---------------------------------------------------------------- Buildings and props

        private static void CreateMaterials(Context c)
        {
            void Add(string name, Color color, float smoothness = 0.2f, float metallic = 0f)
            {
                string path = Root + "/Materials/" + name + ".mat";
                RenderPipelineAsset pipeline = QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline : GraphicsSettings.defaultRenderPipeline;
                string type = pipeline != null ? pipeline.GetType().Name : string.Empty;
                Shader shader = Shader.Find(type.Contains("HDRenderPipeline") ? "HDRP/Lit"
                    : type.Contains("Universal") ? "Universal Render Pipeline/Lit" : "Standard");
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
                else material.shader = shader;
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
                if (material.HasProperty("_Color")) material.SetColor("_Color", color);
                if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
                if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
                if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
                EditorUtility.SetDirty(material);
                c.Materials[name] = material;
            }
            Add("Concrete", new Color(0.42f, 0.43f, 0.43f), 0.25f);
            Add("Steel", new Color(0.14f, 0.2f, 0.25f), 0.45f, 0.75f);
            Add("Joint", new Color(0.03f, 0.03f, 0.035f));
            Add("Grass", new Color(0.24f, 0.36f, 0.15f), 0.05f);
            Add("Water", new Color(0.08f, 0.16f, 0.18f), 0.92f);
            Add("Trunk", new Color(0.27f, 0.18f, 0.1f), 0.1f);
            Add("Leaves", new Color(0.16f, 0.32f, 0.12f), 0.1f);
            Add("LeavesDark", new Color(0.1f, 0.24f, 0.11f), 0.1f);
            Add("GlassBlue", new Color(0.18f, 0.27f, 0.36f), 0.85f, 0.3f);
            Add("GlassDark", new Color(0.1f, 0.12f, 0.15f), 0.9f, 0.4f);
            Add("Sandstone", new Color(0.68f, 0.6f, 0.48f), 0.2f);
            Add("Office", new Color(0.55f, 0.57f, 0.6f), 0.35f);
            Add("Storefront", new Color(0.62f, 0.32f, 0.16f), 0.4f);
            Add("Brick", new Color(0.5f, 0.24f, 0.17f), 0.15f);
            Add("Stucco", new Color(0.86f, 0.82f, 0.72f), 0.1f);
            Add("StuccoBlue", new Color(0.55f, 0.66f, 0.74f), 0.1f);
            Add("StuccoOchre", new Color(0.8f, 0.64f, 0.36f), 0.1f);
            Add("RoofRed", new Color(0.48f, 0.16f, 0.11f), 0.2f);
            Add("RoofDark", new Color(0.18f, 0.18f, 0.2f), 0.2f);
            Add("Parking", new Color(0.17f, 0.17f, 0.18f), 0.2f);
            Add("Pole", new Color(0.22f, 0.24f, 0.26f), 0.4f, 0.6f);
        }

        private static GameObject Box(Transform parent, string name, Vector3 centre, Vector3 size, Quaternion rotation, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.SetPositionAndRotation(centre, rotation);
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            return box;
        }

        private static void CreateBuildings(Context c)
        {
            string[] walls = { "Stucco", "StuccoBlue", "StuccoOchre", "Brick" };
            string[] roofs = { "RoofRed", "RoofDark" };
            Transform houses = c.Folders["Casas"];
            foreach (RoadSection road in NeighbourhoodStreets(c))
            {
                float edge = road.RoadWidth * 0.5f + road.EffectiveLeftSidewalkWidth;
                foreach (float station in HouseStations(road))
                foreach (int side in new[] { -1, 1 })
                {
                    RoadPathSample sample = road.EvaluatePath(station);
                    Vector3 outward = sample.Lateral * side;
                    Quaternion facing = Quaternion.LookRotation(-outward);
                    int floors = c.Random.Next(1, 3);
                    float width = 8f, depth = 9f, height = 3f * floors;
                    Vector3 centre = sample.Position + outward * (edge + 5f + depth * 0.5f);
                    var house = new GameObject("Casa").transform;
                    house.SetParent(houses, false);
                    house.SetPositionAndRotation(centre, facing);
                    Material wall = c.Materials[walls[c.Random.Next(walls.Length)]];
                    Box(house, "Cuerpo", centre + Vector3.up * height * 0.5f, new Vector3(width, height, depth), facing, wall);
                    // A rotated cube under a flattened parent reads as a gable roof.
                    var roof = new GameObject("Techo").transform;
                    roof.SetParent(house, false);
                    roof.SetPositionAndRotation(centre + Vector3.up * height, facing);
                    roof.localScale = new Vector3(1f, 0.55f, 1f);
                    GameObject gable = Box(roof, "Faldon", roof.position, Vector3.one, facing * Quaternion.Euler(45f, 0f, 0f),
                        c.Materials[roofs[c.Random.Next(roofs.Length)]]);
                    gable.transform.localScale = new Vector3(width + 0.6f, depth * 0.74f, depth * 0.74f);
                    // Carport beside the house, at the end of its driveway.
                    Vector3 carport = road.EvaluatePath(station + 6f).Position + outward * (edge + 5f + 3f);
                    Box(house, "Cochera", carport + Vector3.up * 1.3f, new Vector3(3.4f, 2.6f, 5.5f), facing, c.Materials["RoofDark"]);
                }
            }

            // Apartment blocks along both avenues in the neighbourhood.
            Transform apartments = c.Folders["Edificios de departamentos"];
            var avenues = new List<(RoadSection road, int[] sides)> {
                (c.Rows[1, 1], null), (c.Rows[1, 2], null), (c.Columns[1, 2], new[] { -1, 1 }), (c.Columns[1, 3], new[] { -1, 1 }) };
            foreach ((RoadSection road, int[] sides) in avenues)
            {
                // On Avenida Central only the north side is residential; the south side is the commercial district.
                int north = Vector3.Dot(road.EvaluatePath(0f).Lateral, Vector3.forward) > 0f ? 1 : -1;
                float edge = road.RoadWidth * 0.5f + road.EffectiveLeftSidewalkWidth;
                foreach (int side in sides ?? new[] { north })
                for (float station = 22f; station <= road.length - 34f; station += 24f)
                {
                    RoadPathSample sample = road.EvaluatePath(station + 6f);
                    Vector3 outward = sample.Lateral * side;
                    float height = 9f + 3f * c.Random.Next(1, 6);
                    Vector3 centre = sample.Position + outward * (edge + 2.5f + 7f) + Vector3.up * height * 0.5f;
                    Box(apartments, "Edificio de departamentos", centre, new Vector3(16f, height, 14f),
                        Quaternion.LookRotation(-outward), c.Materials[c.Random.Next(2) == 0 ? "Sandstone" : "Brick"]);
                }
            }

            // Commercial towers filling the two blocks between Calle del Mercado and Avenida Central.
            Transform towers = c.Folders["Edificios comerciales"];
            string[] facades = { "GlassBlue", "GlassDark", "Office", "Sandstone" };
            for (int i = 0; i < 2; i++)
            {
                float minX = ColumnX[i] + Edge(ColumnKind(i, 1)) + 2f, maxX = ColumnX[i + 1] - Edge(ColumnKind(i + 1, 1)) - 2f;
                float minZ = RowZ[0] + Edge(Kind.Commercial) + 2f, maxZ = RowZ[1] - Edge(Kind.Avenue) - 2f;
                const int columns = 2, rows = 3;
                const float gap = 9f;
                float cellX = (maxX - minX - gap * (columns - 1)) / columns, cellZ = (maxZ - minZ - gap * (rows - 1)) / rows;
                for (int x = 0; x < columns; x++)
                for (int z = 0; z < rows; z++)
                {
                    float sizeX = cellX * (0.78f + 0.22f * (float)c.Random.NextDouble());
                    float sizeZ = cellZ * (0.7f + 0.3f * (float)c.Random.NextDouble());
                    float height = 18f + 52f * (float)c.Random.NextDouble() * (z == 1 ? 1f : 0.65f);
                    Vector3 cell = new Vector3(minX + cellX * (x + 0.5f) + gap * x, 0f, minZ + cellZ * (z + 0.5f) + gap * z);
                    Vector3 front = new Vector3(cell.x + (x == 0 ? -1f : 1f) * (cellX - sizeX) * 0.5f, 0f, cell.z);
                    var tower = new GameObject("Torre comercial").transform;
                    tower.SetParent(towers, false);
                    tower.position = front;
                    Box(tower, "Locales", front + Vector3.up * 2.5f, new Vector3(sizeX + 1f, 5f, sizeZ + 1f), Quaternion.identity, c.Materials["Storefront"]);
                    Box(tower, "Torre", front + Vector3.up * (5f + height * 0.5f), new Vector3(sizeX, height, sizeZ), Quaternion.identity,
                        c.Materials[facades[c.Random.Next(facades.Length)]]);
                    Box(tower, "Remate", front + Vector3.up * (5f + height + 1.2f), new Vector3(sizeX * 0.4f, 2.4f, sizeZ * 0.4f),
                        Quaternion.identity, c.Materials["Concrete"]);
                }
            }

            // Shopping centre with its car park south of Calle del Mercado.
            RoadSection market = c.Rows[0, 1];
            float marketEdge = RowZ[0] - Edge(Kind.Commercial);
            float mallMinX = market.EvaluatePath(14f).Position.x, mallMaxX = market.EvaluatePath(market.length - 14f).Position.x;
            Vector3 park = new Vector3((mallMinX + mallMaxX) * 0.5f, 0.02f, marketEdge - 13f);
            Box(towers, "Estacionamiento del centro comercial", park, new Vector3(mallMaxX - mallMinX, 0.1f, 24f), Quaternion.identity, c.Materials["Parking"]);
            Vector3 mall = new Vector3(park.x, 7f, marketEdge - 25f - 22f);
            Box(towers, "Centro comercial", mall, new Vector3(mallMaxX - mallMinX, 14f, 44f), Quaternion.identity, c.Materials["Office"]);
            Box(towers, "Marquesina del centro comercial", mall + new Vector3(0f, -3.5f, 23f), new Vector3((mallMaxX - mallMinX) * 0.6f, 0.6f, 4f),
                Quaternion.identity, c.Materials["Storefront"]);
        }

        private static void CreateRiver(Context c)
        {
            Box(c.Folders["Agua"], "Rio", new Vector3(RiverX, -2.7f, TerrainMinZ + TerrainSizeZ * 0.5f),
                new Vector3(RiverHalfWidth * 1.6f, 0.1f, TerrainSizeZ), Quaternion.identity, c.Materials["Water"]);
        }

        private static void CreateTrees(Context c)
        {
            Transform folder = c.Folders["Arboles"];
            int planted = 0;
            void Plant(Vector3 at, float scale)
            {
                at.y = GroundAt(c, at);
                var tree = new GameObject("Arbol").transform;
                tree.SetParent(folder, false);
                tree.position = at;
                GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                trunk.name = "Tronco"; trunk.transform.SetParent(tree, false);
                trunk.transform.localPosition = Vector3.up * 1.6f * scale; trunk.transform.localScale = new Vector3(0.35f, 1.6f, 0.35f) * scale;
                trunk.GetComponent<MeshRenderer>().sharedMaterial = c.Materials["Trunk"];
                Object.DestroyImmediate(trunk.GetComponent<Collider>());
                GameObject crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                crown.name = "Copa"; crown.transform.SetParent(tree, false);
                crown.transform.localPosition = Vector3.up * 4.2f * scale; crown.transform.localScale = new Vector3(3.6f, 3.8f, 3.6f) * scale;
                crown.GetComponent<MeshRenderer>().sharedMaterial = c.Materials[c.Random.Next(2) == 0 ? "Leaves" : "LeavesDark"];
                Object.DestroyImmediate(crown.GetComponent<Collider>());
                planted++;
            }

            // Back gardens behind the houses.
            foreach (RoadSection road in NeighbourhoodStreets(c))
            {
                float edge = road.RoadWidth * 0.5f + road.EffectiveLeftSidewalkWidth;
                foreach (float station in HouseStations(road))
                foreach (int side in new[] { -1, 1 })
                    if (c.Random.Next(3) != 0)
                    {
                        RoadPathSample sample = road.EvaluatePath(station + (float)c.Random.NextDouble() * 6f - 3f);
                        Plant(sample.Position + sample.Lateral * side * (edge + 18f + (float)c.Random.NextDouble() * 3f), 0.8f + (float)c.Random.NextDouble() * 0.5f);
                    }
            }
            // Woods on both hills and along the river, away from roads.
            var roads = Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include);
            bool NearRoad(Vector3 point) => roads.Any(road =>
            {
                Vector3 local = road.transform.InverseTransformPoint(point);
                return road.shape == RoadSectionShape.Straight
                    ? local.z > -12f && local.z < road.length + 12f && Mathf.Abs(local.x) < road.RoadWidth * 0.5f + 12f
                    : Vector3.Distance(road.EvaluatePath(Mathf.Clamp(Vector3.Dot(point - road.transform.position, road.transform.forward), 0f, road.PathLength)).Position, point) < 25f;
            }) || Mathf.Abs(point.x - c.HighwayCentreX) < 45f;
            for (int attempt = 0; attempt < 2400 && planted < 900; attempt++)
            {
                int zone = attempt % 3;
                Vector3 centre = zone == 0 ? new Vector3(c.HighwayCentreX, 0f, HighwayHill.z)
                    : zone == 1 ? new Vector3(ParkHill.x, 0f, ParkHill.z) : new Vector3(RiverX, 0f, 0f);
                Vector2 radii = zone == 0 ? HighwayHillRadii : zone == 1 ? ParkHillRadii : new Vector2(RiverHalfWidth + 12f, 700f);
                float angle = (float)c.Random.NextDouble() * Mathf.PI * 2f, distance = Mathf.Sqrt((float)c.Random.NextDouble()) * 0.95f;
                Vector3 point = centre + new Vector3(Mathf.Cos(angle) * radii.x * distance, 0f, Mathf.Sin(angle) * radii.y * distance);
                if (zone == 2 && Mathf.Abs(point.x - RiverX) < RiverHalfWidth * 0.75f) continue;
                if (NearRoad(point)) continue;
                Plant(point, 0.9f + (float)c.Random.NextDouble() * 0.6f);
            }
        }

        private static void CreateStreetPoles(Context c)
        {
            Transform folder = c.Folders["Postes"];
            foreach (RoadSection road in new[] { c.Rows[1, 1], c.Rows[1, 2], c.Columns[1, 1], c.Columns[1, 2], c.Columns[1, 3] })
            {
                float edge = road.RoadWidth * 0.5f + road.EffectiveLeftSidewalkWidth - 0.6f;
                for (float station = 12f; station < road.length - 8f; station += 28f)
                foreach (int side in new[] { -1, 1 })
                {
                    RoadPathSample sample = road.EvaluatePath(station + (side > 0 ? 14f : 0f));
                    Vector3 foot = sample.Position + sample.Lateral * side * edge;
                    var pole = new GameObject("Poste de luz").transform;
                    pole.SetParent(folder, false);
                    pole.position = foot;
                    Box(pole, "Columna", foot + Vector3.up * 4f, new Vector3(0.18f, 8f, 0.18f), Quaternion.identity, c.Materials["Pole"]);
                    Box(pole, "Brazo", foot + Vector3.up * 8f - sample.Lateral * side * 1.1f, new Vector3(0.12f, 0.12f, 2.4f),
                        Quaternion.LookRotation(sample.Lateral), c.Materials["Pole"]);
                }
            }
        }

        // ---------------------------------------------------------------- Weather and views

        private static void CreateWeatherAndViews(Context c)
        {
            Light sun = Object.FindObjectsByType<Light>(FindObjectsInactive.Include).FirstOrDefault(light => light.type == LightType.Directional);
            if (sun != null) { sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f); sun.shadows = LightShadows.Soft; }
            var go = new GameObject("Clima y vistas");
            RoadWeatherPresets weather = go.AddComponent<RoadWeatherPresets>();
            weather.title = RoadText.T("city.weatherTitle");
            weather.normal.label = RoadText.T("city.normal");
            weather.rain.label = RoadText.T("city.rain");
            weather.dryDusty.label = RoadText.T("city.dryDusty");
            weather.sun = sun;
            weather.rainEffect = CreateRainEffect(go.transform);

            RoadDemoCameraViews views = go.AddComponent<RoadDemoCameraViews>();
            views.title = RoadText.T("city.viewsTitle");
            views.targetCamera = Camera.main;
            views.views = Views(c);
            views.Show(0);
            weather.followCamera = Camera.main;
        }

        private static List<RoadDemoCameraViews.View> Views(Context c)
        {
            RoadDemoCameraViews.View View(string key, Vector3 position, Vector3 lookAt, float fov = 55f) =>
                new RoadDemoCameraViews.View { label = RoadText.T(key), position = position, lookAt = lookAt, fieldOfView = fov };
            Vector3 commercial = c.Rows[0, 1].EvaluatePath(c.Rows[0, 1].length * 0.5f).Position;
            Vector3 barrio = c.Rows[2, 1].EvaluatePath(c.Rows[2, 1].length * 0.4f).Position;
            RoadPathSample barrioSample = c.Rows[2, 1].EvaluatePath(c.Rows[2, 1].length * 0.4f);
            Vector3 tunnel = c.HighwayTunnelView;
            Vector3 tunnelForward = c.Highway[0].EvaluatePath(StationAtZ(c.Highway[0], tunnel.z)).Tangent;
            Vector3 bridge = c.HighwayBridgeView;
            return new List<RoadDemoCameraViews.View>
            {
                View("city.view.overview", new Vector3(420f, 260f, -420f), new Vector3(20f, 0f, 60f)),
                View("city.view.highwayBridge", new Vector3(c.HighwayCentreX + 55f, 6f, -45f), bridge + Vector3.down * 2f),
                View("city.view.highwayTunnel", tunnel - tunnelForward * 70f + Vector3.up * 9f + Vector3.right * 18f, tunnel + Vector3.up * 3f),
                View("city.view.commercial", commercial + new Vector3(-30f, 1.7f, -5.6f), commercial + new Vector3(20f, 4f, 6f)),
                View("city.view.neighbourhood", barrio - barrioSample.Lateral * 6f + Vector3.up * 14f - barrioSample.Tangent * 30f,
                    barrio + barrioSample.Tangent * 20f),
                View("city.view.riverBridges", c.RiverBridgeView + new Vector3(32f, 14f, -55f), c.RiverBridgeView + new Vector3(0f, -1f, 25f)),
                View("city.view.parkTunnel", c.ParkTunnelView + new Vector3(10f, 7f, -45f), c.ParkTunnelView + Vector3.up * 3f),
                View("city.view.roundabout", c.Roundabout.transform.position + new Vector3(-30f, 35f, -40f), c.Roundabout.transform.position),
            };
        }

        /// <summary>Falling rain for URP when the Particle System module is enabled; otherwise null.</summary>
        private static GameObject CreateRainEffect(Transform parent)
        {
#if TRAMA_ROADS_PARTICLES
            const string urpParticles = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/ParticlesUnlit.mat";
            Material source = AssetDatabase.LoadAssetAtPath<Material>(urpParticles);
            if (source == null)
                return null;   // HDRP and Built-in keep wet surfaces and road VFX without falling rain.
            string path = Root + "/Materials/Rain.mat";
            Material rain = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (rain == null) { rain = new Material(source); AssetDatabase.CreateAsset(rain, path); }
            if (rain.HasProperty("_BaseColor")) rain.SetColor("_BaseColor", new Color(0.75f, 0.8f, 0.88f, 0.45f));
            EditorUtility.SetDirty(rain);

            var go = new GameObject("Lluvia");
            go.transform.SetParent(parent, false);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // the box emits along local +Z, here straight down
            ParticleSystem particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = particles.main;
            main.playOnAwake = true;   // the weather presets activate the object only while it rains
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = 1.3f;
            main.startSpeed = 24f;
            main.startSize = 0.035f;
            main.startColor = new Color(0.78f, 0.82f, 0.9f, 0.5f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 12000;
            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 7000f;
            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(90f, 90f, 1f);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.035f;
            renderer.lengthScale = 1f;
            renderer.sharedMaterial = rain;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            go.SetActive(false);
            return go;
#else
            return null;
#endif
        }

        // ---------------------------------------------------------------- Validation and capture

        /// <summary>Batch entry point: create, validate and render the example in each weather preset.</summary>
        public static void CreateValidateCapture()
        {
            Create();
            Validate();
            Capture();
        }

        public static void Validate()
        {
            EditorSceneManager.OpenScene(ScenePath);
            var errors = new List<string>();
            RoadNetwork network = Object.FindAnyObjectByType<RoadNetwork>();
            string topology = "missing network";
            if (network == null || !network.TryValidateTopology(out topology)) errors.Add("Topology: " + topology);
            if (network != null && !network.TryRebuildLaneGraph(out string graph)) errors.Add("Lane graph: " + graph);
            foreach (RoadNetworkIssue issue in RoadBuilderActions.ValidateScene(SceneManager.GetActiveScene()))
                errors.Add((issue.Context != null ? issue.Context.name + ": " : string.Empty) + issue.Message);
            RoadStructureSpan[] structures = Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include);
            foreach (RoadStructureSpan span in structures)
                if (span.GeneratedRoot == null) errors.Add(span.name + ": structure not generated");
            int bridges = structures.Count(span => span.Kind == RoadStructureKind.Bridge);
            int tunnels = structures.Count(span => span.Kind == RoadStructureKind.Tunnel);
            if (bridges < 4 || tunnels < 3) errors.Add("Expected at least four bridges and three tunnels, found " + bridges + " and " + tunnels);
            foreach (MeshRenderer renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
                if (renderer.sharedMaterial == null || renderer.sharedMaterial.shader == null ||
                    renderer.sharedMaterial.shader.name == "Hidden/InternalErrorShader")
                    errors.Add(PathOf(renderer.transform) + ": missing or error material (" +
                        (renderer.sharedMaterial == null ? "none" : renderer.sharedMaterial.name + " / " + renderer.sharedMaterial.shader?.name) + ")");
            RoadWeatherPresets weather = Object.FindAnyObjectByType<RoadWeatherPresets>();
            if (weather == null) errors.Add("Weather presets missing");
            else
            {
                weather.Apply(RoadWeatherPreset.Rain);
                if (weather.LastAppliedCount < 40) errors.Add("Weather reached only " + weather.LastAppliedCount + " pieces");
                weather.Apply(RoadWeatherPreset.Normal);
            }
            string report = "# City example — " + Pipeline + "\n\n- Result: " + (errors.Count == 0 ? "PASS" : "FAIL") +
                "\n- Road sections: " + Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include).Length +
                "\n- Junctions: " + Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include).Length +
                "\n- Ramps: " + Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include).Length +
                "\n- Bridges: " + bridges + "\n- Tunnels: " + tunnels +
                "\n- End caps: " + Object.FindObjectsByType<RoadEndCap>(FindObjectsInactive.Include).Length +
                "\n- Weather pieces: " + (weather != null ? weather.LastAppliedCount : 0) + "\n" +
                string.Concat(errors.Select(error => "- ERROR " + error + "\n"));
            string path = RoadPackagePaths.GetOutputPath("Reports", "Validation", "city-example-" + Pipeline + ".md");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, report);
            if (errors.Count != 0) throw new InvalidOperationException("City example validation failed:\n" + string.Join("\n", errors));
            Debug.Log("TRAMA CITY EXAMPLE: PASS");
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(ScenePath);
            Camera camera = Camera.main;
            RoadWeatherPresets weather = Object.FindAnyObjectByType<RoadWeatherPresets>();
            RoadDemoCameraViews views = Object.FindAnyObjectByType<RoadDemoCameraViews>();
            string folder = RoadPackagePaths.GetOutputPath("Reports", "VisualQA");
            Directory.CreateDirectory(folder);
            bool async = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            try
            {
                foreach (RoadWeatherPreset preset in (RoadWeatherPreset[])Enum.GetValues(typeof(RoadWeatherPreset)))
                {
                    weather.Apply(preset);
                    for (int index = 0; index < views.views.Count; index++)
                    {
                        if (preset != RoadWeatherPreset.Normal && index != 0 && index != 3 && index != 4) continue;
                        views.Show(index);
                        CaptureView(camera, Path.Combine(folder, "city-" + Pipeline + "-" + preset + "-" + index + ".png"));
                    }
                }
            }
            finally { ShaderUtil.allowAsyncCompilation = async; }
            EditorSceneManager.OpenScene(ScenePath);
        }

        private static void CaptureView(Camera camera, string file)
        {
            const int width = 1600, height = 900;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var encoded = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previous = camera.targetTexture, active = RenderTexture.active; bool srgb = GL.sRGBWrite;
            try
            {
                camera.targetTexture = target; camera.aspect = (float)width / height;
                camera.Render(); camera.Render(); camera.Render();
                GL.sRGBWrite = true; Graphics.Blit(target, encoded); RenderTexture.active = encoded;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
                File.WriteAllBytes(file, image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previous; RenderTexture.active = active; GL.sRGBWrite = srgb;
                Object.DestroyImmediate(image); Object.DestroyImmediate(target); Object.DestroyImmediate(encoded);
            }
        }

        private static string Pipeline
        {
            get
            {
                RenderPipelineAsset pipeline = GraphicsSettings.defaultRenderPipeline;
                return pipeline != null && pipeline.GetType().Name.Contains("HDRenderPipeline") ? "hdrp" : "urp";
            }
        }

        private static string PathOf(Transform item) => item.parent == null ? item.name : PathOf(item.parent) + "/" + item.name;

        private static Transform Folder(Transform parent, string name)
        {
            var folder = new GameObject(name).transform;
            folder.SetParent(parent, false);
            return folder;
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }
    }
}
