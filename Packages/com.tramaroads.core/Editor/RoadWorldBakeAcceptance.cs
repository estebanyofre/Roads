using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace TramaRoads.Editor
{
    // Headless acceptance entry point. It only replaces clean, already-saved scenes.
    public static class RoadWorldBakeAcceptance
    {
        private static void Check(bool condition,string message)
        { if(!condition)throw new InvalidOperationException("World bake acceptance: "+message); }

        public static void PrepareAndValidateWorldBake()
        {
            Check(Application.isBatchMode,"bootstrap is restricted to a dedicated batch-mode consumer");
            Check(SceneManager.sceneCount==1,"bootstrap requires exactly one initial scene");
            var scene=SceneManager.GetSceneAt(0);
            if(!string.IsNullOrEmpty(scene.path)){ValidateWorldBake();return;}
            Check(!scene.isDirty,"bootstrap refuses a modified untitled scene");
            foreach(var root in scene.GetRootGameObjects())
            {
                bool camera=root.name=="Main Camera"&&root.GetComponent<Camera>()!=null;
                bool light=root.name=="Directional Light"&&root.GetComponent<Light>()!=null;
                Check((camera||light)&&root.transform.childCount==0,"bootstrap refuses non-default objects");
                foreach(var component in root.GetComponents<Component>())
                    Check(component is Transform||component is Camera||component is AudioListener||component is Light,"bootstrap refuses custom components");
            }
            string folder="Assets/TramaRoadsQA_Bootstrap_"+Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets",System.IO.Path.GetFileName(folder));
            try
            {
                Check(EditorSceneManager.SaveScene(scene,folder+"/Initial.unity"),"could not save disposable bootstrap scene");
                ValidateWorldBake();
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                AssetDatabase.DeleteAsset(folder);
            }
        }

        public static void ValidateWorldBake()
        {
            for(int i=0;i<SceneManager.sceneCount;i++)
            {
                var scene=SceneManager.GetSceneAt(i);
                Check(!string.IsNullOrEmpty(scene.path)&&!scene.isDirty,"save all open scenes before running acceptance");
            }
            var setup=EditorSceneManager.GetSceneManagerSetup();
            bool autoRefresh=RoadAutoRefresh.Enabled;RoadAutoRefresh.Enabled=false;RoadAutoRefresh.ResetSession();
            string name="TramaRoadsQA_"+Guid.NewGuid().ToString("N");
            string folder="Assets/"+name;
            AssetDatabase.CreateFolder("Assets",name);
            try
            {
                var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                Check(EditorSceneManager.SaveScene(scene,folder+"/Source.unity"),"could not save isolated source scene");
                var network=new GameObject("QA network").AddComponent<RoadNetwork>();
                var road=new GameObject("QA long road").AddComponent<RoadSection>();
                road.length=1200f;road.laneCount=2;road.leftSidewalkWidth=road.rightSidewalkWidth=0;
                road.centerLine=CenterLineStyle.None;road.laneDividerLines=false;
                road.crossSection.directions.AddRange(new[]{RoadLaneDirection.IncreasingStation,RoadLaneDirection.IncreasingStation});
                var physics=new PhysicsMaterial("QA physics");AssetDatabase.CreateAsset(physics,folder+"/QA physics.physicMaterial");
                road.gameObject.AddComponent<RoadColliderSettings>().physicsMaterial=physics;
                Check(road.TryRebuild(out string error),"road rebuild: "+error);
                var sourceFilter=road.transform.Find("__TramaGenerated").GetComponentsInChildren<MeshFilter>(true).First(f=>f.GetComponent<MeshRenderer>()!=null);
                var shader=Shader.Find("Standard");Check(shader!=null,"Standard shader unavailable for material override test");
                var sourceMaterial=new Material(shader);AssetDatabase.CreateAsset(sourceMaterial,folder+"/QA material.mat");
                var textures=new[]{new Texture2D(2,2),new Texture2D(2,2)};
                for(int i=0;i<textures.Length;i++)AssetDatabase.CreateAsset(textures[i],folder+"/QA texture "+i+".asset");
                MeshRenderer metadataRenderer=null;
                for(int i=0;i<3;i++)
                {
                    var duplicate=new GameObject("QA override "+i);duplicate.transform.SetParent(sourceFilter.transform.parent,false);
                    duplicate.transform.localPosition=sourceFilter.transform.localPosition;duplicate.transform.localRotation=sourceFilter.transform.localRotation;duplicate.transform.localScale=sourceFilter.transform.localScale;
                    duplicate.AddComponent<MeshFilter>().sharedMesh=sourceFilter.sharedMesh;
                    var renderer=duplicate.AddComponent<MeshRenderer>();renderer.sharedMaterial=sourceMaterial;
                    int variant=i%2;
                    var block=new MaterialPropertyBlock();block.SetTexture("_MainTex",textures[variant]);block.SetColor("_Color",new Color(0.2f+variant*0.000001f,0.3f,0.4f,1f));renderer.SetPropertyBlock(block);
                    if(i==2)
                    {
                        metadataRenderer=renderer;duplicate.layer=9;renderer.renderingLayerMask=8;
                        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
                        renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;renderer.allowOcclusionWhenDynamic=false;renderer.sortingOrder=7;
                        var collisionMesh=new Mesh{name="QA distinct long collision"};collisionMesh.vertices=new[]{Vector3.zero,new Vector3(0,0,800),new Vector3(20,0,0)};collisionMesh.triangles=new[]{0,1,2};collisionMesh.RecalculateBounds();
                        AssetDatabase.CreateAsset(collisionMesh,folder+"/QA collision.asset");
                        var collider=duplicate.AddComponent<MeshCollider>();collider.sharedMesh=collisionMesh;collider.sharedMaterial=physics;collider.contactOffset=0.04f;
                        collider.includeLayers=1<<10;collider.excludeLayers=1<<11;collider.layerOverridePriority=3;
                    }
                }
                var collisionOnly=new GameObject("QA collider only");collisionOnly.layer=10;collisionOnly.transform.SetParent(sourceFilter.transform.parent,false);
                var standaloneCollider=collisionOnly.AddComponent<MeshCollider>();standaloneCollider.sharedMesh=AssetDatabase.LoadAssetAtPath<Mesh>(folder+"/QA collision.asset");standaloneCollider.sharedMaterial=physics;
                var circle=new GameObject("QA roundabout").AddComponent<RoadRoundabout>();
                circle.transform.position=new Vector3(512f,0,200f);
                Check(circle.TryRebuild(out error),"roundabout rebuild: "+error);
                network.SynchronizeFromLegacyConnections();
                var sourceCollider=metadataRenderer.GetComponent<MeshCollider>();
                Check(sourceCollider!=null&&sourceCollider.sharedMesh!=null&&sourceCollider.sharedMaterial==physics&&sourceCollider.gameObject.layer==9&&
                    Mathf.Abs(sourceCollider.contactOffset-0.04f)<0.0001f&&sourceCollider.includeLayers.value==(1<<10)&&sourceCollider.excludeLayers.value==(1<<11)&&sourceCollider.layerOverridePriority==3,
                    "source collider fixture changed or rejected its expected settings");
                string roadId=road.StableId,circleId=circle.StableId;
                Check(RoadWorldBakeUtility.TryBake(network,folder,new RoadBakeSettings(),out var manifest,out error),"bake: "+error);
                string manifestPath=AssetDatabase.GetAssetPath(manifest);
                Check(manifest.chunks.Count>=3,"long road did not span multiple sectors");
                var graph=manifest.CreateLaneGraph(network.transform);
                var lane=graph.Lanes.First(l=>l.ownerId==roadId&&l.requiredChunks.Count>1);
                string laneId=lane.id;var required=lane.requiredChunks.ToArray();
                Check(!lane.available,"lane initially available");
                foreach(string id in required.Take(required.Length-1))graph.SetChunkLoaded(id,true);
                Check(!lane.available,"lane available before all chunks load");
                graph.SetChunkLoaded(required.Last(),true);Check(lane.available,"lane unavailable after all chunks load");
                Vector3 before=graph.EvaluateLane(laneId,10).Position;
                network.transform.position+=new Vector3(-10000,0,20000);
                Check(Vector3.Distance(graph.EvaluateLane(laneId,10).Position,before+new Vector3(-10000,0,20000))<0.01f,"origin shift or lane identity");
                graph.SetChunkLoaded(required[0],false);Check(!lane.available,"lane remained available after unload");
                var circleLanes=graph.Lanes.Where(l=>l.ownerId==circleId).ToArray();
                Check(circleLanes.Length>0&&circleLanes.All(l=>l.requiredChunks.Count==1&&l.requiredChunks[0]==circleLanes[0].requiredChunks[0]),"roundabout was split across sectors");
                var seams=new Dictionary<string,HashSet<string>>();bool collision=false,metadata=false,customCollision=false,colliderOnly=false;var collisionDiagnostics=new List<string>();var seenTextures=new HashSet<Texture>();var seenColors=new HashSet<float>();
                foreach(var definition in manifest.chunks)
                {
                    var baked=EditorSceneManager.OpenScene(definition.scenePath,OpenSceneMode.Additive);
                    try
                    {
                        var roots=baked.GetRootGameObjects();Check(roots.Length==1,"chunk root count");
                        var host=roots[0];var identity=host.GetComponent<RoadBakedChunk>();
                        Check(identity!=null&&identity.chunkId==definition.id&&identity.networkId==manifest.networkId,"chunk identity");
                        Check(host.GetComponentsInChildren<RoadSection>(true).Length==0&&host.GetComponentsInChildren<RoadNetworkPiece>(true).Length==0&&host.GetComponentsInChildren<RoadNetwork>(true).Length==0,"authoring hierarchy retained");
                        foreach(var c in host.GetComponentsInChildren<MeshCollider>(true))
                        {
                            if(c.gameObject.layer==9||c.gameObject.layer==10)
                                collisionDiagnostics.Add("layer="+c.gameObject.layer+", material="+(c.sharedMaterial!=null?c.sharedMaterial.name:"null")+", sourceMaterial="+(c.sharedMaterial==physics)+", contact="+c.contactOffset+", include="+c.includeLayers.value+", exclude="+c.excludeLayers.value+", priority="+c.layerOverridePriority);
                            collision|=c.sharedMesh!=null&&c.sharedMaterial==physics;
                            if(c.gameObject.layer==10&&c.sharedMesh!=null&&c.sharedMaterial==physics)colliderOnly=true;
                            if(c.gameObject.layer==9&&c.sharedMaterial==physics&&Mathf.Abs(c.contactOffset-0.04f)<0.0001f&&c.includeLayers.value==(1<<10)&&c.excludeLayers.value==(1<<11)&&c.layerOverridePriority==3)customCollision=true;
                            var cv=c.sharedMesh.vertices;var ct=c.sharedMesh.triangles;
                            for(int i=0;i<ct.Length;i+=3)
                                Check(Vector3.Distance(cv[ct[i]],cv[ct[i+1]])<=200.01f&&Vector3.Distance(cv[ct[i+1]],cv[ct[i+2]])<=200.01f&&Vector3.Distance(cv[ct[i+2]],cv[ct[i]])<=200.01f,"collision triangle exceeds 200 m");
                        }
                        var lod=host.GetComponent<LODGroup>();if(lod!=null)Check(lod.GetLODs().Last().renderers.Length>0,"last LOD has no surface");
                        foreach(var filter in host.GetComponentsInChildren<MeshFilter>(true))
                        {
                            var renderer=filter.GetComponent<MeshRenderer>();if(renderer==null)continue;
                            var material=renderer.sharedMaterial;
                            if(renderer.gameObject.layer==9&&renderer.renderingLayerMask==8&&renderer.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.Off&&!renderer.receiveShadows&&renderer.motionVectorGenerationMode==MotionVectorGenerationMode.ForceNoMotion&&!renderer.allowOcclusionWhenDynamic&&renderer.sortingOrder==7)metadata=true;
                            if(material!=null&&material.shader==shader)
                            {seenTextures.Add(material.GetTexture("_MainTex"));seenColors.Add(material.GetColor("_Color").r);}
                            var mesh=filter.sharedMesh;var vertices=mesh.vertices;var normals=mesh.normals;var uvs=mesh.uv;
                            for(int i=0;i<vertices.Length;i++)
                            {
                                var p=vertices[i]+definition.origin;if(Mathf.Abs(p.z-512f)>0.0001f||Mathf.Abs(p.x)>20f)continue;
                                string key=string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0:F4},{1:F4},{2:F4}|{3:F4},{4:F4},{5:F4}|{6:F4},{7:F4}",p.x,p.y,p.z,normals[i].x,normals[i].y,normals[i].z,uvs[i].x,uvs[i].y);
                                if(!seams.TryGetValue(key,out var sectors)){sectors=new HashSet<string>();seams.Add(key,sectors);}sectors.Add(definition.id);
                            }
                        }
                    }
                    finally { EditorSceneManager.CloseScene(baked,true); }
                }
                Check(collision,"no baked collision");Check(customCollision,"distinct collision mesh or its layer and physics settings were not preserved; observed: "+string.Join("; ",collisionDiagnostics));Check(colliderOnly,"collider-only generated object was not baked");Check(metadata,"renderer layer or render settings were not preserved");Check(textures.All(t=>seenTextures.Contains(t))&&seenColors.Count>=2,"material texture or exact color overrides merged");Check(seams.Values.Any(s=>s.Count>=2),"seam positions, UVs and normals did not match");
                AssetDatabase.SaveAssets();AssetDatabase.Refresh();Resources.UnloadAsset(manifest);
                var reloaded=AssetDatabase.LoadAssetAtPath<RoadBakeManifest>(manifestPath);
                Check(reloaded!=null&&reloaded.CreateLaneGraph(network.transform).GetLane(laneId)!=null,"manifest or lane IDs did not persist");
                string[] beforeFailure=AssetDatabase.GetSubFolders(folder);
                metadataRenderer.probeAnchor=sourceFilter.transform;
                Check(!RoadWorldBakeUtility.TryBake(network,folder,new RoadBakeSettings(),out _,out error)&&error.Contains("probe"),"custom probe anchor was not rejected");
                metadataRenderer.probeAnchor=null;
                metadataRenderer.lightmapIndex=0;
                Check(!RoadWorldBakeUtility.TryBake(network,folder,new RoadBakeSettings(),out _,out error)&&error.Contains("Lightmapped"),"lightmapped renderer was not rejected");
                metadataRenderer.lightmapIndex=-1;
                Check(AssetDatabase.GetSubFolders(folder).OrderBy(x=>x).SequenceEqual(beforeFailure.OrderBy(x=>x)),"lighting rejection left output behind");
                Object.DestroyImmediate(road.transform.Find("__TramaGenerated").gameObject);
                Check(!RoadWorldBakeUtility.TryBake(network,folder,new RoadBakeSettings(),out _,out _),"invalid bake unexpectedly succeeded");
                Check(AssetDatabase.GetSubFolders(folder).OrderBy(x=>x).SequenceEqual(beforeFailure.OrderBy(x=>x)),"failed bake left output behind");
                Debug.Log("TRAMA_WORLD_BAKE_ACCEPTANCE_PASSED");
            }
            finally
            {
                EditorSceneManager.RestoreSceneManagerSetup(setup);
                AssetDatabase.DeleteAsset(folder);
                RoadAutoRefresh.ResetSession();RoadAutoRefresh.Enabled=autoRefresh;
            }
        }
    }
}
