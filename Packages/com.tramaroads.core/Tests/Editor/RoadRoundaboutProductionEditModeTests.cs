using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TramaRoads.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TramaRoads.Tests
{
    public sealed class RoadRoundaboutProductionEditModeTests
    {
        private Scene scene;
        private HashSet<GameObject> baseline;
        private bool auto;
        [SetUp] public void SetUp()
        {
            auto=RoadAutoRefresh.Enabled; RoadAutoRefresh.Enabled=false; Undo.ClearAll();
            scene=SceneManager.GetActiveScene(); baseline=new HashSet<GameObject>(scene.GetRootGameObjects());
        }
        [TearDown] public void TearDown()
        {
            Undo.ClearAll(); RoadAutoRefresh.Enabled=auto; RoadAutoRefresh.ResetSession();
            foreach(var go in scene.GetRootGameObjects()) if(!baseline.Contains(go)) Object.DestroyImmediate(go);
        }
        [TestCase(1,3)] [TestCase(2,1)] [TestCase(3,2)]
        public void AsymmetricAccessPathsHitDrivableSurfaceFirst(int entries,int exits)
        {
            var go=new GameObject("Asymmetric roundabout"); SceneManager.MoveGameObjectToScene(go,scene);
            var circle=go.AddComponent<RoadRoundabout>(); circle.islandRadius=35f; circle.laneCount=2;
            circle.accesses[0].entryLanes=entries; circle.accesses[0].exitLanes=exits;
            circle.accesses[1].angleDegrees=84f; circle.accesses[2].angleDegrees=191f; circle.accesses[3].angleDegrees=278f;
            Assert.That(circle.TryRebuild(out string error),Is.True,error);
            Assert.That(RoadLaneGraph.TryBuild(scene,circle.transform,out var graph,out error),Is.True,error);
            Physics.SyncTransforms(); var colliders=circle.GetComponentsInChildren<MeshCollider>();
            foreach(var lane in graph.Lanes.Where(l=>l.id.Contains(":"+circle.accesses[0].StableId+":")))
                for(float station=0.1f;station<lane.Length;station+=0.25f)
                {
                    var point=graph.EvaluateLane(lane.id,station).Position;
                    float nearest=float.PositiveInfinity; float height=0f;
                    foreach(var collider in colliders)
                        if(collider.Raycast(new Ray(point+Vector3.up*2f,Vector3.down),out var hit,3f) && hit.distance<nearest)
                        { nearest=hit.distance; height=hit.point.y; }
                    Assert.That(nearest<float.PositiveInfinity && Mathf.Abs(height-point.y)<0.03f,Is.True,
                        lane.id+" hits an obstacle or leaves the asphalt at "+station+" ("+point+")");
                }
        }

        [Test] public void RoundaboutSurfacesUseThreeMetreTextureCoordinates()
        {
            var go=new GameObject("Textured roundabout"); SceneManager.MoveGameObjectToScene(go,scene);
            var circle=go.AddComponent<RoadRoundabout>();
            Assert.That(circle.TryRebuild(out string error),Is.True,error);
            foreach(var name in new[]{"Roundabout ring", "Roundabout mouth", "Central island", "Splitter island"})
            {
                var mesh=circle.GetGeneratedMeshesSnapshot().First(m=>m.name==name);
                var vertices=mesh.vertices; var uv=mesh.uv;
                Assert.That(uv.Length,Is.EqualTo(vertices.Length));
                for(int i=0;i<vertices.Length;i++)
                {
                    Assert.That(uv[i].x,Is.EqualTo(vertices[i].x/3f).Within(0.0001f),name);
                    Assert.That(uv[i].y,Is.EqualTo(vertices[i].z/3f).Within(0.0001f),name);
                }
            }
        }

        [Test] public void SplitterWallsBlockHorizontalRaysFromBothSides()
        {
            var go=new GameObject("Splitter collider"); SceneManager.MoveGameObjectToScene(go,scene);
            var circle=go.AddComponent<RoadRoundabout>();
            Assert.That(circle.TryRebuild(out string error),Is.True,error); Physics.SyncTransforms();
            var access=circle.accesses[0];
            var wall=circle.transform.Find(RoadNetworkPiece.GeneratedName+"/Splitter curb "+access.StableId).GetComponent<MeshCollider>();
            Vector3 radial=circle.LocalRadial(access.angleDegrees), lateral=Vector3.Cross(Vector3.up,radial);
            float middle=0.5f*((circle.OuterRadius+4f)+(circle.OuterRadius+access.length*0.8f));
            Vector3 center=radial*middle+Vector3.up*(circle.curbHeight*0.5f);
            Assert.That(wall.Raycast(new Ray(center-lateral*2f,lateral),out _,4f),Is.True);
            Assert.That(wall.Raycast(new Ray(center+lateral*2f,-lateral),out _,4f),Is.True);
        }

        [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)]
        public void ExplicitMovementsToEveryRingLaneStayOnDrivingSurface(int lanes)
        {
            var go=new GameObject("Explicit roundabout movements"); SceneManager.MoveGameObjectToScene(go,scene);
            var circle=go.AddComponent<RoadRoundabout>(); circle.laneCount=lanes; circle.islandRadius=35f;
            var access=circle.accesses[0]; access.entryLanes=3; access.exitLanes=2;
            for(int ring=0;ring<lanes;ring++)
                for(int lane=0;lane<3;lane++) circle.movements.Add(new RoadRoundaboutMovement{accessId=access.StableId,accessLane=lane,ringLane=ring});
            for(int ring=0;ring<lanes;ring++)
                for(int lane=0;lane<2;lane++) circle.movements.Add(new RoadRoundaboutMovement{accessId=access.StableId,accessLane=lane,ringLane=ring,exit=true});
            Assert.That(circle.TryRebuild(out string error),Is.True,error);
            Assert.That(RoadLaneGraph.TryBuild(scene,circle.transform,out var graph,out error),Is.True,error);
            Physics.SyncTransforms(); var colliders=circle.GetComponentsInChildren<MeshCollider>();
            foreach(var lane in graph.Lanes.Where(l=>l.id.Contains(":"+access.StableId+":")))
                for(float station=0.1f;station<lane.Length;station+=0.25f)
                {
                    var point=graph.EvaluateLane(lane.id,station).Position;
                    float nearest=float.PositiveInfinity; float height=0f;
                    foreach(var collider in colliders)
                        if(collider.Raycast(new Ray(point+Vector3.up*2f,Vector3.down),out var hit,3f) && hit.distance<nearest)
                        { nearest=hit.distance; height=hit.point.y; }
                    Assert.That(nearest<float.PositiveInfinity && Mathf.Abs(height-point.y)<0.03f,Is.True,
                        lane.id+" hits an obstacle or leaves the asphalt at "+station+" ("+point+")");
                }
        }

        [Test] public void DeleteUndoRedoRestoresGeneratedMeshOwnership()
        {
            var go=new GameObject("Delete roundabout"); SceneManager.MoveGameObjectToScene(go,scene);
            var circle=go.AddComponent<RoadRoundabout>();
            Assert.That(RoadAdvancedEditingUtility.TryRebuild(circle,out string error),Is.True,error);
            Assert.That(circle.GetGeneratedMeshesSnapshot().Length,Is.GreaterThan(0));
            Assert.That(RoadAdvancedEditingUtility.TryDelete(circle,out error),Is.True,error);
            Undo.PerformUndo();
            circle=Object.FindObjectsByType<RoadRoundabout>(FindObjectsInactive.Include).Single(c=>c.gameObject.scene==scene);
            Assert.That(circle.transform.Find(RoadNetworkPiece.GeneratedName),Is.Not.Null);
            var meshes=circle.GetGeneratedMeshesSnapshot(); Assert.That(meshes.Length,Is.GreaterThan(0));
            Assert.That(meshes.All(m=>m!=null),Is.True);
            foreach(var filter in circle.GetComponentsInChildren<MeshFilter>()) Assert.That(meshes.Contains(filter.sharedMesh),Is.True);
            Undo.PerformRedo();
            Assert.That(Object.FindObjectsByType<RoadRoundabout>(FindObjectsInactive.Include).Any(c=>c.gameObject.scene==scene),Is.False);
        }
    }
}
