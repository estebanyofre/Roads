using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TramaRoads.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadHighwayEditModeTests
    {
        private Scene scene; private HashSet<GameObject> baseline;
        private bool auto;
        [SetUp]public void SetUp()
        {auto=RoadAutoRefresh.Enabled;RoadAutoRefresh.Enabled=false;Undo.ClearAll();scene=SceneManager.GetActiveScene();baseline=new HashSet<GameObject>(scene.GetRootGameObjects());}
        [TearDown]public void TearDown()
        {Undo.ClearAll();RoadAutoRefresh.Enabled=auto;RoadAutoRefresh.ResetSession();foreach(var go in scene.GetRootGameObjects())if(!baseline.Contains(go))Object.DestroyImmediate(go);}
        private GameObject Go(string name) { var go=new GameObject(name);SceneManager.MoveGameObjectToScene(go,scene);return go; }
        private RoadSection Mainline(float length=400f)
        {
            var road=Go("Test highway").AddComponent<RoadSection>();road.length=length;road.laneCount=3;road.laneWidth=3.5f;road.leftSidewalkWidth=road.rightSidewalkWidth=0f;road.centerLine=CenterLineStyle.None;road.laneDividerLines=false;
            road.crossSection.directions.AddRange(new[]{RoadLaneDirection.IncreasingStation,RoadLaneDirection.IncreasingStation,RoadLaneDirection.IncreasingStation});return road;
        }
        private RoadRamp Ramp(RoadSection road,RoadSectionSide side=RoadSectionSide.Right,RoadRampKind kind=RoadRampKind.Exit)
        {var ramp=Go("Test ramp").AddComponent<RoadRamp>();ramp.source=road;ramp.station=40f;ramp.side=side;ramp.kind=kind;return ramp;}

        [Test] public void RampWeatherUsesRoadShaderOverridesWithoutChangingMaterialOrPaint()
        {
            bool hdrp = UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline != null && UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline.GetType().Name.Contains("HDRenderPipeline");
            string name = hdrp ? "Trama Roads/HDRP/Road Surface" : "Trama Roads/URP/Road Surface";
            Shader shader = Shader.Find(name);
            Assert.That(shader, Is.Not.Null, "Install the matching Trama road shader for this consumer.");
            var material = new Material(shader);
            try
            {
                var dry = new Color(.7f, .6f, .5f, 1f); material.SetColor("_BaseColor", dry);
                material.SetFloat("_Smoothness", .2f); material.SetFloat("_TramaPuddleCoverage", .1f);
                var road = Mainline(); var ramp = Ramp(road);
                ramp.asphaltMaterial = material; ramp.markingMaterial = material; ramp.wetness = 1f; ramp.puddleCoverage = .65f;
                Assert.That(ramp.TryRebuild(out string error), Is.True, error);
                var root = ramp.transform.Find(RoadNetworkPiece.GeneratedName);
                var asphalt = root.Find("Ramp asphalt").GetComponent<MeshRenderer>();
                var properties = new MaterialPropertyBlock(); asphalt.GetPropertyBlock(properties);
                Color actual = properties.GetColor("_BaseColor");
                Assert.That(actual.r, Is.EqualTo(dry.r * .42f).Within(.0001f));
                Assert.That(actual.g, Is.EqualTo(dry.g * .45f).Within(.0001f));
                Assert.That(actual.b, Is.EqualTo(dry.b * .50f).Within(.0001f));
                Assert.That(properties.GetFloat("_Smoothness"), Is.EqualTo(.82f).Within(.0001f));
                Assert.That(properties.GetFloat("_TramaPuddleCoverage"), Is.EqualTo(.65f).Within(.0001f));
                if (material.HasProperty("_SmoothnessRemapMin")) Assert.That(properties.GetFloat("_SmoothnessRemapMin"), Is.EqualTo(.82f).Within(.0001f));
                var paint = new MaterialPropertyBlock(); root.Find("Ramp edge 0").GetComponent<MeshRenderer>().GetPropertyBlock(paint);
                Assert.That(paint.isEmpty, Is.True, "Weather must not modify road markings.");
                root.Find("Gore hatching").GetComponent<MeshRenderer>().GetPropertyBlock(paint);
                Assert.That(paint.isEmpty, Is.True, "Weather must not modify gore hatching.");
                asphalt.SetPropertyBlock(null);ramp.enabled=false;ramp.enabled=true;
                asphalt.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_TramaPuddleCoverage"), Is.EqualTo(.65f).Within(.0001f), "Reactivation must restore non-serialized renderer overrides.");
                Assert.That(properties.GetFloat("_Smoothness"), Is.EqualTo(.82f).Within(.0001f));
                Assert.That(material.GetColor("_BaseColor"), Is.EqualTo(dry));
                Assert.That(material.GetFloat("_Smoothness"), Is.EqualTo(.2f).Within(.0001f));
                Assert.That(material.GetFloat("_TramaPuddleCoverage"), Is.EqualTo(.1f).Within(.0001f));
            }
            finally { Object.DestroyImmediate(material); }
        }
        [TestCase(270f)][TestCase(-270f)]
        public void LoopExceedsLegacyLimitAndPreservesExactTurn(float turn)
        {
            var alignment=RoadAlignment.Loop(45f,turn,20f);Assert.That(alignment.TryValidate(out string error),Is.True,error);
            alignment.Evaluate(alignment.Length,out Vector3 end,out Quaternion rotation);
            Assert.That(Vector3.Angle(rotation*Vector3.forward,Quaternion.Euler(0,turn,0)*Vector3.forward),Is.LessThan(0.01f));
            Assert.That(end.sqrMagnitude,Is.GreaterThan(10f));
            alignment.Evaluate(20f-0.001f,out _,out Quaternion before);alignment.Evaluate(20f+0.001f,out _,out Quaternion after);
            Assert.That(Quaternion.Angle(before,after),Is.LessThan(0.01f));
        }
        [Test]public void ArcIntegrationMatchesAnalyticalQuarterCircle()
        {
            var alignment=new RoadAlignment();alignment.elements.Add(new RoadAlignmentElement{length=50f*Mathf.PI*0.5f,startCurvature=0.02f,endCurvature=0.02f});
            alignment.Evaluate(alignment.Length,out Vector3 point,out _);Assert.That(Vector3.Distance(point,new Vector3(50,0,50)),Is.LessThan(0.001f));
        }
        [Test]public void AlignmentRejectsDiscontinuousCurvature()
        {
            var alignment=new RoadAlignment();alignment.elements.Add(new RoadAlignmentElement{length=20});alignment.elements.Add(new RoadAlignmentElement{length=20,startCurvature=0.02f,endCurvature=0.02f});
            Assert.That(alignment.TryValidate(out string error),Is.False);Assert.That(error,Does.Contain("discontinuous"));
        }
        [Test]public void CompositeBankWidthAndColliderShareFrame()
        {
            var road=Mainline();road.shape=RoadSectionShape.Composite;road.alignment=RoadAlignment.Loop(50,270,20);
            road.crossSection.keys.Add(new RoadCrossSectionKey{station=0,laneWidth=3f,bankDegrees=0});
            road.crossSection.keys.Add(new RoadCrossSectionKey{station=road.PathLength,laneWidth=4f,bankDegrees=8f,rightShoulder=2f});
            road.gameObject.AddComponent<RoadColliderSettings>();Assert.That(road.TryRebuild(out string error),Is.True,error);
            var end=road.EvaluatePath(road.PathLength);Assert.That(Vector3.Dot(end.Tangent,end.Normal),Is.EqualTo(0f).Within(0.0001f));
            Assert.That(Vector3.Angle(end.Normal,Vector3.up),Is.EqualTo(8f).Within(0.02f));Assert.That(road.EndConnector.LaneWidth,Is.EqualTo(4f));
            var asphalt=road.transform.Find("__TramaGenerated/Asphalt");var mesh=asphalt.GetComponent<MeshFilter>().sharedMesh;
            Vector3 expected=road.transform.InverseTransformPoint(end.Position+end.Lateral*8f);
            Assert.That(Vector3.Distance(mesh.vertices[mesh.vertexCount-1],expected),Is.LessThan(0.001f));
            Assert.That(asphalt.GetComponent<MeshCollider>().sharedMesh,Is.SameAs(mesh));
        }
        [Test]public void CompositeRejectsFoldedCrossSection()
        {var road=Mainline();road.shape=RoadSectionShape.Composite;road.alignment=RoadAlignment.Loop(3,270,1);Assert.That(road.TryValidateForRebuild(out string error,out _),Is.False);Assert.That(error,Does.Contain("fold"));}
        [TestCase(RoadSectionSide.Left,RoadRampKind.Exit,1)][TestCase(RoadSectionSide.Right,RoadRampKind.Exit,1)]
        [TestCase(RoadSectionSide.Left,RoadRampKind.Entrance,1)][TestCase(RoadSectionSide.Right,RoadRampKind.Entrance,1)]
        [TestCase(RoadSectionSide.Left,RoadRampKind.Exit,2)][TestCase(RoadSectionSide.Right,RoadRampKind.Exit,2)]
        [TestCase(RoadSectionSide.Left,RoadRampKind.Entrance,2)][TestCase(RoadSectionSide.Right,RoadRampKind.Entrance,2)]
        public void RampMeshesAndDirectedConnectionsWorkOnBothSides(RoadSectionSide side,RoadRampKind kind,int lanes)
        {
            var road=Mainline();var ramp=Ramp(road,side,kind);ramp.laneCount=lanes;
            Assert.That(ramp.TryRebuild(out string error),Is.True,error);AssertMeshes(ramp.GetGeneratedMeshesSnapshot());
            string sourceId=road.StableId;Assert.That(RoadLaneGraph.TryBuild(scene,road.transform,out var graph,out error),Is.True,error);
            Assert.That(graph.GetLane(ramp.StableId+":lane:0"),Is.Not.Null);Assert.That(road.StableId,Is.EqualTo(sourceId));
            float s=kind==RoadRampKind.Exit?0f:1f;Vector3 endpoint=ramp.EvaluateLane(s,0).Position;
            var p=road.EvaluatePath(kind==RoadRampKind.Exit?ramp.station:ramp.EndStation);float offset=(side==RoadSectionSide.Left?-1f:1f)*(road.RoadWidth*0.5f-road.laneWidth*0.5f);
            Assert.That(Vector3.Distance(endpoint,p.Position+p.Lateral*offset),Is.LessThan(0.001f));
        }
        [Test]public void RampRejectsOverlapAndKeepsLastGeometry()
        {
            var road=Mainline();var ramp=Ramp(road);Assert.That(ramp.TryRebuild(out string error),Is.True,error);var root=ramp.transform.Find(RoadNetworkPiece.GeneratedName);
            var other=Ramp(road);Assert.That(ramp.TryRebuild(out error),Is.False);Assert.That(error,Does.Contain("overlap"));Assert.That(ramp.transform.Find(RoadNetworkPiece.GeneratedName),Is.SameAs(root));Object.DestroyImmediate(other.gameObject);
        }
        [Test]public void RampRejectsDrivewaysAndUnspecifiedDirections()
        {
            var road=Mainline();var ramp=Ramp(road);road.crossSection.directions.Clear();Assert.That(ramp.TryValidate(out _),Is.False);
            road.crossSection.directions.AddRange(new[]{RoadLaneDirection.IncreasingStation,RoadLaneDirection.IncreasingStation,RoadLaneDirection.IncreasingStation});
            road.rightSidewalkWidth=2f;road.driveways.Add(new RoadDrivewayFeature{station=60,side=RoadSectionSide.Right,width=3});Assert.That(ramp.TryValidate(out string error),Is.False);Assert.That(error,Does.Contain("driveway"));
        }
        [TestCase(1,3)][TestCase(2,4)][TestCase(3,5)][TestCase(4,8)]
        public void RoundaboutBuildsValidMeshesAndCyclicLaneGraph(int lanes,int accessCount)
        {
            var circle=Go("Circle").AddComponent<RoadRoundabout>();circle.laneCount=lanes;circle.accesses.Clear();
            for(int i=0;i<accessCount;i++)circle.accesses.Add(new RoadRoundaboutAccess{angleDegrees=i*360f/accessCount});
            Assert.That(circle.TryRebuild(out string error),Is.True,error);AssertMeshes(circle.GetGeneratedMeshesSnapshot());
            Assert.That(RoadLaneGraph.TryBuild(scene,circle.transform,out var graph,out error),Is.True,error);
            var ring=graph.Lanes.First(l=>l.id.Contains(":ring:0:"));string cursor=ring.id;
            for(int i=0;i<accessCount*2;i++)cursor=graph.GetOutgoing(cursor).First(id=>id.Contains(":ring:0:")||id.Contains(":ring-mouth:0:"));
            Assert.That(cursor,Is.EqualTo(ring.id));Assert.That(graph.Lanes.Select(l=>l.id).Distinct().Count(),Is.EqualTo(graph.Lanes.Count));
        }
        [Test]public void RoundaboutRejectsOverlappingAccessAndPreservesGeometry()
        {
            var circle=Go("Circle").AddComponent<RoadRoundabout>();Assert.That(circle.TryRebuild(out string error),Is.True,error);
            var root=circle.transform.Find(RoadNetworkPiece.GeneratedName);circle.accesses[1].angleDegrees=2f;
            Assert.That(circle.TryRebuild(out error),Is.False);Assert.That(circle.transform.Find(RoadNetworkPiece.GeneratedName),Is.SameAs(root));
        }
        [Test]public void SchemaThreeSynchronizationPreservesPieceAndLegacyIds()
        {
            var network=Go("Network").AddComponent<RoadNetwork>();var road=Mainline();var ramp=Ramp(road);var circle=Go("Circle").AddComponent<RoadRoundabout>();
            network.SynchronizeFromLegacyConnections();string[] nodes=network.Nodes.Select(n=>n.Id).ToArray();string[] edges=network.Connections.Select(c=>c.Id).ToArray();
            network.SynchronizeFromLegacyConnections();Assert.That(network.SchemaVersion,Is.EqualTo(3));Assert.That(network.Nodes.Select(n=>n.Id),Is.EqualTo(nodes));Assert.That(network.Connections.Select(c=>c.Id),Is.EqualTo(edges));
            Assert.That(network.Nodes.Any(n=>n.Kind==RoadNodeKind.Ramp&&n.Id==ramp.StableId),Is.True);Assert.That(network.Nodes.Any(n=>n.Kind==RoadNodeKind.Roundabout&&n.Id==circle.StableId),Is.True);
            Assert.That(network.FindPort(road.StartConnector.Id),Is.Not.Null);Assert.That(network.TryValidateTopology(out string error),Is.True,error);
        }
        [Test]public void EditorInsertionUndoRedoRestoresObjectsIdsAndGeometry()
        {
            var road=Mainline();Assert.That(road.TryRebuild(out string error),Is.True,error);string id=road.StableId;
            Assert.That(RoadAdvancedEditingUtility.TryCreateRamp(road,40,RoadRampKind.Exit,RoadSectionSide.Right,RoadTravelDirection.IncreasingStation,1,out var ramp,out error),Is.True,error);
            string rampId=ramp.StableId;Assert.That(road.StableId,Is.EqualTo(id));Undo.PerformUndo();
            Assert.That(Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include).Any(r=>r.gameObject.scene==scene),Is.False);
            Undo.PerformRedo();ramp=Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include).Single(r=>r.gameObject.scene==scene);
            Assert.That(ramp.StableId,Is.EqualTo(rampId));Assert.That(ramp.transform.Find(RoadNetworkPiece.GeneratedName),Is.Not.Null,string.Join(",",ramp.transform.Cast<Transform>().Select(t=>t.name)));
        }
        [TestCase(1)][TestCase(2)][TestCase(3)][TestCase(4)]
        public void RoundaboutLanePathsStayOnDrivableCollision(int lanes)
        {
            var circle=Go("Drivable circle").AddComponent<RoadRoundabout>();circle.laneCount=lanes;
            Assert.That(circle.TryRebuild(out string error),Is.True,error);Physics.SyncTransforms();
            Assert.That(RoadLaneGraph.TryBuild(scene,circle.transform,out var graph,out error),Is.True,error);
            var colliders=circle.GetComponentsInChildren<MeshCollider>();
            foreach(var lane in graph.Lanes)for(float s=0.05f;s<lane.Length;s+=0.5f)
            {
                Vector3 p=graph.EvaluateLane(lane.id,s).Position;float nearest=float.PositiveInfinity;float height=0f;
                foreach(var collider in colliders)if(collider.Raycast(new Ray(p+Vector3.up*2f,Vector3.down),out var hit,3f)&&hit.distance<nearest){nearest=hit.distance;height=hit.point.y;}
                Assert.That(nearest<float.PositiveInfinity&&Mathf.Abs(height-p.y)<0.03f,Is.True,lane.id+" leaves the calzada at "+s+" ("+p+")");
            }
        }
        [Test]public void ChunkAvailabilityAndOriginShiftDoNotChangeLaneIds()
        {
            var road=Mainline();Assert.That(RoadLaneGraph.TryBuild(scene,road.transform,out var graph,out string error),Is.True,error);
            var lane=graph.Lanes[0];lane.requiredChunks.Add("A");lane.requiredChunks.Add("B");graph.SetChunkLoaded("A",true);Assert.That(lane.available,Is.False);graph.SetChunkLoaded("B",true);Assert.That(lane.available,Is.True);
            string id=lane.id;Vector3 point=graph.EvaluateLane(id,10).Position;road.transform.position+=new Vector3(-10000,0,20000);
            Assert.That(Vector3.Distance(graph.EvaluateLane(id,10).Position,point+new Vector3(-10000,0,20000)),Is.LessThan(0.001f));Assert.That(lane.id,Is.EqualTo(id));graph.SetChunkLoaded("A",false);Assert.That(lane.available,Is.False);
        }
        [TestCase(RoadSectionSide.Left,RoadRampKind.Exit,1)][TestCase(RoadSectionSide.Right,RoadRampKind.Exit,1)]
        [TestCase(RoadSectionSide.Left,RoadRampKind.Entrance,1)][TestCase(RoadSectionSide.Right,RoadRampKind.Entrance,1)]
        [TestCase(RoadSectionSide.Left,RoadRampKind.Exit,2)][TestCase(RoadSectionSide.Right,RoadRampKind.Exit,2)]
        [TestCase(RoadSectionSide.Left,RoadRampKind.Entrance,2)][TestCase(RoadSectionSide.Right,RoadRampKind.Entrance,2)]
        public void ReverseTrafficRampsKeepFlowAndLaneOrdering(RoadSectionSide side,RoadRampKind kind,int count)
        {
            var road=Mainline();for(int i=0;i<road.crossSection.directions.Count;i++)road.crossSection.directions[i]=RoadLaneDirection.DecreasingStation;
            var ramp=Ramp(road,side,kind);ramp.travelDirection=RoadTravelDirection.DecreasingStation;ramp.laneCount=count;
            Assert.That(ramp.TryRebuild(out string error),Is.True,error);
            Assert.That(RoadLaneGraph.TryBuild(scene,road.transform,out var graph,out error),Is.True,error);
            var lane=graph.GetLane(ramp.StableId+":lane:0");Assert.That(lane,Is.Not.Null);
            Assert.That(ramp.EvaluateLane(0.5f,0).Tangent.z,Is.LessThan(-0.9f));
            if(count==2)
            {
                float terminal=kind==RoadRampKind.Exit?1f:0f;var a=ramp.EvaluateLane(terminal,0);var b=ramp.EvaluateLane(terminal,1);
                Assert.That(Vector3.Dot(b.Position-a.Position,a.Lateral),Is.GreaterThan(0f));
            }
        }
        [TestCase(RoadConnectorEnd.Start)][TestCase(RoadConnectorEnd.End)]
        public void ContinuationInheritsEndpointProfileAndIndependentDirections(RoadConnectorEnd end)
        {
            var road=Mainline();road.crossSection.keys.Add(new RoadCrossSectionKey{station=0f,laneWidth=3f});
            road.crossSection.keys.Add(new RoadCrossSectionKey{station=road.PathLength,laneWidth=4f,leftShoulder=1f,bankDegrees=3f});
            Assert.That(road.TryRebuild(out string error),Is.True,error);var expected=road.GetConnector(end);
            Assert.That(RoadConnectionCreationUtility.TryCreate(road,end,RoadConnectionCreationType.Straight,out var created,out error),Is.True,error);
            var continued=created.GetComponent<RoadSection>();var actual=continued.GetConnector(end==RoadConnectorEnd.Start?RoadConnectorEnd.End:RoadConnectorEnd.Start);
            Assert.That(actual.LaneWidth,Is.EqualTo(expected.LaneWidth));Assert.That(actual.LeftShoulder,Is.EqualTo(expected.LeftShoulder));
            Assert.That(Vector3.Distance(actual.Position,expected.Position),Is.LessThan(0.001f));Assert.That(Vector3.Angle(actual.Normal,expected.Normal),Is.LessThan(0.1f));
            Assert.That(continued.crossSection.directions,Is.EqualTo(road.crossSection.directions));Assert.That(continued.crossSection.directions,Is.Not.SameAs(road.crossSection.directions));
        }
        [Test]public void VariableWidthDamageRetainsWidenedAsphalt()
        {
            var road=Mainline(100f);road.crossSection.keys.Add(new RoadCrossSectionKey{station=0,laneWidth=3f});
            road.crossSection.keys.Add(new RoadCrossSectionKey{station=100,laneWidth=4f,rightShoulder=2f});
            road.damagePatches.Add(new RoadDamagePatchFeature{station=30,length=4,width=2,depth=0.1f,rubbleAmount=0f});
            Assert.That(road.TryRebuild(out string error),Is.True,error);
            var visible=road.transform.Find("__TramaGenerated/Asphalt with damage").GetComponent<MeshFilter>().sharedMesh;
            Assert.That(visible.vertices.Any(v=>Mathf.Abs(v.z-100f)<0.01f&&Mathf.Abs(v.x-8f)<0.001f),Is.True);
        }
        [Test]public void NetworkIdentityIsSerializedBeforeAnyBake()
        {
            var network=Go("Persistent world").AddComponent<RoadNetwork>();network.SynchronizeFromLegacyConnections();
            string data=EditorJsonUtility.ToJson(network);string id=network.StableId;
            var restored=Go("Restored world").AddComponent<RoadNetwork>();EditorJsonUtility.FromJsonOverwrite(data,restored);
            Assert.That(restored.StableId,Is.EqualTo(id));Assert.That(id,Is.Not.Empty);
        }
        [Test]public void OneWayCarriagewayHasCenterDividerAndInterruptedExitEdge()
        {
            var road=Mainline();road.laneCount=2;road.crossSection.directions.RemoveAt(2);road.laneDividerLines=true;road.edgeLines=true;
            var ramp=Ramp(road);Assert.That(road.TryRebuild(out string error),Is.True,error);
            var filters=road.GetComponentsInChildren<MeshFilter>(true);
            Assert.That(filters.Any(f=>f.name=="Lane divider 1"),Is.True);
            foreach(var filter in filters.Where(f=>f.name=="Right road edge line"))
                foreach(var p in filter.sharedMesh.vertices)Assert.That(p.z<=ramp.station+0.0001f||p.z>=ramp.EndStation-0.0001f,Is.True);
        }
        [Test]public void WarmLaneQueriesAllocateNoManagedMemoryAndReturnGrade()
        {
            var road=Mainline(100f);road.verticalProfile.keys.Add(new RoadVerticalKey{station=0,elevation=0,tangentMode=RoadVerticalTangentMode.Manual,gradePercent=5});
            road.verticalProfile.keys.Add(new RoadVerticalKey{station=100,elevation=5,tangentMode=RoadVerticalTangentMode.Manual,gradePercent=5});
            Assert.That(RoadLaneGraph.TryBuild(scene,road.transform,out var graph,out string error),Is.True,error);
            string id=graph.Lanes[0].id;for(int i=0;i<100;i++)graph.EvaluateLane(id,40f);
            long before=GC.GetAllocatedBytesForCurrentThread();float grade=0f;
            for(int i=0;i<1000;i++){grade=graph.EvaluateLane(id,40f).GradePercent;graph.GetOutgoing(id);graph.IsAvailable(id);}
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.That(allocated,Is.EqualTo(0L));Assert.That(grade,Is.EqualTo(5f).Within(0.01f));
        }
        [TestCase(RoadSectionSide.Left)][TestCase(RoadSectionSide.Right)]
        public void RampUvUsesSourceStationAndLateralMetresOnTransformedCurve(RoadSectionSide side)
        {
            var road=Mainline();road.shape=RoadSectionShape.CircularCurve;road.curveRadius=200f;road.curveAngleDegrees=120f;
            road.transform.SetPositionAndRotation(new Vector3(50,2,80),Quaternion.Euler(0,40,0));var ramp=Ramp(road,side);
            Assert.That(ramp.TryRebuild(out string error),Is.True,error);
            var filter=ramp.transform.Find(RoadNetworkPiece.GeneratedName+"/Ramp asphalt").GetComponent<MeshFilter>();var mesh=filter.sharedMesh;
            var vertices=mesh.vertices;var uv=mesh.uv;int across=ramp.laneCount*2+1,steps=vertices.Length/across-1;
            for(int row=0;row<=steps;row++)
            {
                float s=Mathf.Lerp(ramp.station,ramp.EndStation,row/(float)steps);var sample=road.EvaluatePath(s);
                for(int col=0;col<across;col++)
                {int index=row*across+col;Vector3 world=filter.transform.TransformPoint(vertices[index]);float lateral=Vector3.Dot(world-sample.Position,sample.Lateral);
                    Assert.That(uv[index].x,Is.EqualTo(lateral/3f).Within(0.0001f));Assert.That(uv[index].y,Is.EqualTo(s/3f).Within(0.0001f));}
            }
        }
        [TestCase(false)][TestCase(true)]
        public void CreatedLoopIsDrivableAndLaneConnected(bool left)
        {
            var road=Mainline();var ramp=Ramp(road);
            Assert.That(RoadAdvancedEditingUtility.TryAddLoop(ramp,left,out var loop,out string error),Is.True,error);
            var collider=loop.transform.Find("__TramaGenerated/Asphalt").GetComponent<MeshCollider>();Assert.That(collider,Is.Not.Null);
            var sample=loop.EvaluatePath(loop.PathLength*0.5f);Physics.SyncTransforms();
            Assert.That(collider.Raycast(new Ray(sample.Position+sample.Normal*2f,-sample.Normal),out var hit,3f),Is.True);
            Assert.That(Vector3.Distance(hit.point,sample.Position),Is.LessThan(0.02f));
            Assert.That(RoadLaneGraph.TryBuild(scene,road.transform,out _,out error),Is.True,error);
        }
        [TestCase(RoadRampKind.Exit)][TestCase(RoadRampKind.Entrance)]
        public void LoopMeasurementsPreserveRampAnchorAndUndoRedo(RoadRampKind kind)
        {
            var road=Mainline();var ramp=Ramp(road,kind:kind);Assert.That(RoadAdvancedEditingUtility.TryAddLoop(ramp,false,out var loop,out string error),Is.True,error);
            string id=loop.StableId;var anchor=ramp.GetPortConnector(ramp.BranchPortId);
            Assert.That(RoadLoopEditingUtility.TryApply(loop,60f,210f,15f,out error),Is.True,error);
            Assert.That(RoadLoopEditingUtility.TryRead(loop,out var changed),Is.True);Assert.That(changed.Radius,Is.EqualTo(60f).Within(0.001f));
            Assert.That(changed.Degrees,Is.EqualTo(210f).Within(0.01f));
            Assert.That(Vector3.Distance(loop.GetConnector(ramp.branchEnd).Position,anchor.Position),Is.LessThan(0.001f));Assert.That(ramp.TryValidate(out error),Is.True,error);
            Undo.PerformUndo();Assert.That(RoadLoopEditingUtility.TryRead(loop,out var original),Is.True);Assert.That(original.Radius,Is.EqualTo(45f).Within(0.001f));
            Assert.That(loop.transform.Find("__TramaGenerated/Asphalt").GetComponent<MeshCollider>().sharedMesh,Is.Not.Null);
            Undo.PerformRedo();Assert.That(RoadLoopEditingUtility.TryRead(loop,out changed),Is.True);Assert.That(changed.Radius,Is.EqualTo(60f).Within(0.001f));Assert.That(loop.StableId,Is.EqualTo(id));
        }
        [Test]public void InvalidLoopMeasurementsRestoreParametersAndGeometry()
        {
            var road=Mainline();var ramp=Ramp(road);Assert.That(RoadAdvancedEditingUtility.TryAddLoop(ramp,false,out var loop,out string error),Is.True,error);
            var root=loop.transform.Find("__TramaGenerated");
            Assert.That(RoadLoopEditingUtility.TryApply(loop,1f,270f,0f,out error),Is.False);
            Assert.That(RoadLoopEditingUtility.TryRead(loop,out var original),Is.True);Assert.That(original.Radius,Is.EqualTo(45f).Within(0.001f));
            Assert.That(loop.transform.Find("__TramaGenerated"),Is.SameAs(root));Assert.That(error,Does.Contain("fold"));
        }
        [Test]public void CreatedRampAndLoopInheritMaterialsAndCollisionSettings()
        {
            var road=Mainline();var settings=road.gameObject.AddComponent<RoadColliderSettings>();
            var physics=new PhysicsMaterial("Highway test physics");
            var material=new Material(Shader.Find("Hidden/InternalErrorShader"));
            try
            {
                settings.physicsMaterial=physics;settings.cookingOptions=MeshColliderCookingOptions.EnableMeshCleaning;
                road.asphaltMaterial=material;road.whiteMarkingMaterial=material;road.curbMaterial=material;
                road.wetness=.4f;road.puddleCoverage=.3f;
                Assert.That(RoadAdvancedEditingUtility.TryCreateRamp(road,40,RoadRampKind.Exit,RoadSectionSide.Right,
                    RoadTravelDirection.IncreasingStation,1,out var ramp,out string error),Is.True,error);
                Assert.That(ramp.physicsMaterial,Is.SameAs(physics));
                Assert.That(ramp.wetness,Is.EqualTo(.4f));Assert.That(ramp.puddleCoverage,Is.EqualTo(.3f));
                ramp.asphaltMaterial=null;ramp.markingMaterial=null;ramp.curbMaterial=null;
                Assert.That(RoadAdvancedEditingUtility.TryAddLoop(ramp,false,out var loop,out error),Is.True,error);
                Assert.That(loop.asphaltMaterial,Is.SameAs(material));Assert.That(loop.whiteMarkingMaterial,Is.SameAs(material));
                Assert.That(loop.wetness,Is.EqualTo(.4f));Assert.That(loop.puddleCoverage,Is.EqualTo(.3f));
                var inherited=loop.GetComponent<RoadColliderSettings>();
                Assert.That(inherited.physicsMaterial,Is.SameAs(physics));Assert.That(inherited.cookingOptions,Is.EqualTo(settings.cookingOptions));
            }
            finally {UnityEngine.Object.DestroyImmediate(physics);UnityEngine.Object.DestroyImmediate(material);}
        }
        private static void AssertMeshes(IEnumerable<Mesh> meshes)
        {
            foreach(var mesh in meshes)
            {
                var vertices=mesh.vertices;var triangles=mesh.triangles;
                foreach(var p in vertices)Assert.That(float.IsNaN(p.x)||float.IsInfinity(p.y)||float.IsNaN(p.z),Is.False);
                for(int i=0;i<triangles.Length;i+=3)Assert.That(Vector3.Cross(vertices[triangles[i+1]]-vertices[triangles[i]],vertices[triangles[i+2]]-vertices[triangles[i]]).sqrMagnitude,Is.GreaterThan(0.00000000001f),mesh.name+" degenerate triangle "+i);
            }
        }
    }
}

