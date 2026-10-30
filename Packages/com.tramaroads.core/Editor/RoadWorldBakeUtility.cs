using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>Triangle clipping and material batching produce standalone additive sectors without authoring objects.</summary>
    public static class RoadWorldBakeUtility
    {
        private readonly struct Vertex
        {
            public readonly Vector3 P,N;public readonly Vector2 UV;
            public Vertex(Vector3 p,Vector3 n,Vector2 uv){P=p;N=n;UV=uv;}
            public static Vertex Lerp(Vertex a,Vertex b,float t)=>new Vertex(Vector3.Lerp(a.P,b.P,t),Vector3.Lerp(a.N,b.N,t).normalized,Vector2.Lerp(a.UV,b.UV,t));
        }
        private sealed class Batch
        {
            public Material Material;public PhysicsMaterial Physics;public bool Render,Collision,Detail;
            public int Layer;public MeshRenderer SourceRenderer;public MeshCollider SourceCollider;
            public readonly List<Vector3> P=new List<Vector3>(),N=new List<Vector3>();public readonly List<Vector2> UV=new List<Vector2>();public readonly List<int>T=new List<int>();
            public void Add(List<Vertex> polygon,Vector3 origin)
            {
                if(polygon.Count<3)return;
                for(int i=1;i<polygon.Count-1;i++)AddTriangle(polygon[0],polygon[i],polygon[i+1],origin);
            }
            private void AddTriangle(Vertex a,Vertex b,Vertex c,Vector3 origin)
            {
                if(Vector3.Cross(b.P-a.P,c.P-a.P).sqrMagnitude<0.0000000001f)return;
                // PhysX warns about enormous triangles. Split only collision geometry, preserving the surface exactly.
                if(Collision)
                {
                    float ab=(a.P-b.P).sqrMagnitude,bc=(b.P-c.P).sqrMagnitude,ca=(c.P-a.P).sqrMagnitude;
                    const float maxEdgeSquared=200f*200f;
                    if(Mathf.Max(ab,Mathf.Max(bc,ca))>maxEdgeSquared)
                    {
                        if(ab>=bc&&ab>=ca){var m=Vertex.Lerp(a,b,0.5f);AddTriangle(a,m,c,origin);AddTriangle(m,b,c,origin);}
                        else if(bc>=ca){var m=Vertex.Lerp(b,c,0.5f);AddTriangle(a,b,m,origin);AddTriangle(a,m,c,origin);}
                        else {var m=Vertex.Lerp(c,a,0.5f);AddTriangle(a,b,m,origin);AddTriangle(m,b,c,origin);}
                        return;
                    }
                }
                int v=P.Count;
                foreach(var vertex in new[]{a,b,c}){P.Add(vertex.P-origin);N.Add(vertex.N);UV.Add(vertex.UV);}
                T.Add(v);T.Add(v+1);T.Add(v+2);
            }
        }
        private sealed class Sector
        {
            public RoadChunkDefinition Definition;public readonly Dictionary<string,Batch>Batches=new Dictionary<string,Batch>(StringComparer.Ordinal);
        }

        public static bool TryBake(RoadNetwork network,string parentFolder,RoadBakeSettings settings,out RoadBakeManifest manifest,out string error)
        {
            manifest=null;error=null;string folder=null;Scene original=SceneManager.GetActiveScene();Scene baking=default;
            try
            {
                if(network==null)throw new ArgumentException("Select a network.");
                if((network.transform.lossyScale-Vector3.one).sqrMagnitude>0.000001f)
                    throw new ArgumentException("Bake requires unit world scale on the network root.");
                if(settings==null||!Finite(settings.sectorSize)||settings.sectorSize<32f||!Finite(settings.detailTransition)||
                    settings.detailTransition<=0f||settings.detailTransition>=1f)throw new ArgumentException("Invalid bake settings.");
                if(!AssetDatabase.IsValidFolder(parentFolder)||!parentFolder.StartsWith("Assets/",StringComparison.Ordinal))
                    throw new ArgumentException("Choose an existing writable folder inside Assets.");
                // Additive editor scene creation requires all open scenes to have paths.
                // Never save or close a user's scene implicitly.
                for(int i=0;i<SceneManager.sceneCount;i++)
                    if(string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path))
                        throw new InvalidOperationException("Save or close all untitled scenes before baking; no scenes were changed.");
                if(!network.TryValidateTopology(out error))return false;
                if(!RoadLaneGraph.TryBuild(network.gameObject.scene,network.transform,out var graph,out error))return false;
                string networkId=GetNetworkId(network);
                folder=AssetDatabase.GenerateUniqueAssetPath(parentFolder+"/RoadWorld_"+networkId.Substring(0,8));
                string parent=Path.GetDirectoryName(folder).Replace('\\','/');AssetDatabase.CreateFolder(parent,Path.GetFileName(folder));
                var sectors=new Dictionary<string,Sector>(StringComparer.Ordinal);var materials=new Dictionary<string,Material>(StringComparer.Ordinal);var materialObjects=new Dictionary<Object,int>();
                var owners=new List<(string Id,Transform Root,bool Atomic)>();
                foreach(var section in Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
                    if(section.gameObject.scene==network.gameObject.scene)
                    { if(!section.TryValidateForRebuild(out error,out _))throw new InvalidOperationException(error);var root=section.transform.Find("__TramaGenerated");if(root==null)throw new InvalidOperationException("Rebuild "+section.name+" before baking.");owners.Add((section.StableId,root,false)); }
                foreach(var piece in Object.FindObjectsByType<RoadNetworkPiece>(FindObjectsInactive.Include))
                    if(piece.gameObject.scene==network.gameObject.scene)
                    { var root=piece.transform.Find(RoadNetworkPiece.GeneratedName);if(root==null)throw new InvalidOperationException("Rebuild "+piece.name+" before baking.");owners.Add((piece.StableId,root,true)); }
                foreach(var junction in Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include))
                    if(junction.gameObject.scene==network.gameObject.scene)
                    { var root=junction.transform.Find("__TramaJunctionGenerated");if(root!=null)owners.Add((junction.StableId,root,true)); }
                foreach(var span in network.Structures)if(span!=null&&span.GeneratedRoot!=null)owners.Add((span.StableId,span.GeneratedRoot.transform,true));
                owners.Sort((a,b)=>string.CompareOrdinal(a.Id,b.Id));
                var ownerChunks=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
                foreach(var owner in owners)
                {
                    var ownerSet=new HashSet<string>(StringComparer.Ordinal);ownerChunks[owner.Id]=ownerSet;
                    Vector3 atomicCenter=network.transform.InverseTransformPoint(owner.Root.position);
                    var objects=new List<GameObject>();var seenObjects=new HashSet<GameObject>();
                    foreach(var filter in owner.Root.GetComponentsInChildren<MeshFilter>(true))
                        if(seenObjects.Add(filter.gameObject))objects.Add(filter.gameObject);
                    foreach(var collider in owner.Root.GetComponentsInChildren<MeshCollider>(true))
                        if(seenObjects.Add(collider.gameObject))objects.Add(collider.gameObject);
                    Bounds ownerBounds=default;bool hasBounds=false;
                    foreach(var item in objects)
                    {
                        var filter=item.GetComponent<MeshFilter>();var collider=item.GetComponent<MeshCollider>();
                        var meshes=new[]{filter!=null?filter.sharedMesh:null,settings.includeColliders&&collider!=null?collider.sharedMesh:null};
                        foreach(var mesh in meshes)if(mesh!=null)
                        {
                            Bounds b=mesh.bounds;Matrix4x4 matrix=network.transform.worldToLocalMatrix*item.transform.localToWorldMatrix;
                            for(int corner=0;corner<8;corner++)
                            {Vector3 p=matrix.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1)));
                                if(!hasBounds){ownerBounds=new Bounds(p,Vector3.zero);hasBounds=true;}else ownerBounds.Encapsulate(p);}
                        }
                    }
                    if(hasBounds)atomicCenter=ownerBounds.center;
                    foreach(var item in objects)
                    {
                        var filter=item.GetComponent<MeshFilter>();var renderer=item.GetComponent<MeshRenderer>();var collider=item.GetComponent<MeshCollider>();
                        bool render=filter!=null&&filter.sharedMesh!=null&&renderer!=null&&renderer.enabled&&!renderer.forceRenderingOff&&renderer.gameObject.activeInHierarchy;
                        bool collision=settings.includeColliders&&collider!=null&&collider.enabled&&collider.gameObject.activeInHierarchy&&collider.sharedMesh!=null;
                        if(collision&&collider.convex)throw new InvalidOperationException("Convex collider cannot be sector-batched safely: "+item.name+". Use non-convex static road collision before baking.");
                        if(render&&renderer.sharedMaterials.Length!=1)throw new InvalidOperationException("Bake requires single-material generated meshes: "+item.name);
                        if(render&&(renderer.lightmapIndex>=0||renderer.realtimeLightmapIndex>=0))throw new InvalidOperationException("Lightmapped renderer cannot be baked: "+item.name+". Remove its lightmap assignment or rebake lighting after sector generation.");
                        if(render&&(renderer.probeAnchor!=null||renderer.lightProbeProxyVolumeOverride!=null||renderer.lightProbeUsage==LightProbeUsage.CustomProvided))throw new InvalidOperationException("Renderer uses a custom probe reference or custom-provided probes: "+item.name+". Remove that setting before baking.");
                        var sources=new List<(Mesh Mesh,bool Render,bool Collision)>();
                        if(render)sources.Add((filter.sharedMesh,true,false));
                        if(collision)sources.Add((collider.sharedMesh,false,true));
                        foreach(var source in sources)
                        {
                        Mesh mesh=source.Mesh;bool sourceRender=source.Render,sourceCollision=source.Collision;
                        Material material=sourceRender?BakeMaterial(renderer,folder,materials,materialObjects):null;
                        bool detail=item.name.IndexOf("line",StringComparison.OrdinalIgnoreCase)>=0||item.name.IndexOf("dash",StringComparison.OrdinalIgnoreCase)>=0||
                            item.name.IndexOf("mark",StringComparison.OrdinalIgnoreCase)>=0||item.name.IndexOf("sign",StringComparison.OrdinalIgnoreCase)>=0||item.name.IndexOf("hatch",StringComparison.OrdinalIgnoreCase)>=0;
                        string key=(material!=null?AssetDatabase.GetAssetPath(material):"collision")+":"+sourceRender+":"+sourceCollision+":"+detail+":"+item.layer;
                        if(sourceRender)key+=RenderKey(renderer);
                        if(sourceCollision)key+=CollisionKey(collider,materialObjects);
                        Matrix4x4 matrix=network.transform.worldToLocalMatrix*item.transform.localToWorldMatrix;
                        var normalMatrix=matrix.inverse.transpose;
                        var pp=mesh.vertices;var nn=mesh.normals;var uv=mesh.uv;var tt=mesh.triangles;
                        for(int t=0;t<tt.Length;t+=3)
                        {
                            var polygon=new List<Vertex>(3);
                            for(int v=0;v<3;v++){int index=tt[t+v];polygon.Add(new Vertex(matrix.MultiplyPoint3x4(pp[index]),normalMatrix.MultiplyVector(nn.Length==pp.Length?nn[index]:Vector3.up).normalized,uv.Length==pp.Length?uv[index]:Vector2.zero));}
                            Vector3 min=Vector3.Min(polygon[0].P,Vector3.Min(polygon[1].P,polygon[2].P)),max=Vector3.Max(polygon[0].P,Vector3.Max(polygon[1].P,polygon[2].P));
                            int x0=Mathf.FloorToInt((owner.Atomic?atomicCenter.x:min.x)/settings.sectorSize),x1=Mathf.FloorToInt((owner.Atomic?atomicCenter.x:max.x)/settings.sectorSize);
                            int z0=Mathf.FloorToInt((owner.Atomic?atomicCenter.z:min.z)/settings.sectorSize),z1=Mathf.FloorToInt((owner.Atomic?atomicCenter.z:max.z)/settings.sectorSize);
                            if((long)(x1-x0+1)*(z1-z0+1)>100000)throw new InvalidOperationException("Geometry spans too many sectors; split the source first.");
                            for(int x=x0;x<=x1;x++)for(int z=z0;z<=z1;z++)
                            {
                                var clipped=owner.Atomic?polygon:ClipCell(polygon,x,z,settings.sectorSize);if(clipped.Count<3)continue;
                                string id=networkId+":"+x+":"+z;
                                if(!sectors.TryGetValue(id,out var sector))
                                {sector=new Sector{Definition=new RoadChunkDefinition{id=id,x=x,z=z,origin=new Vector3(x*settings.sectorSize,0,z*settings.sectorSize)}};sectors.Add(id,sector);}
                                if(!sector.Batches.TryGetValue(key,out var batch))
                                {batch=new Batch{Material=material,Physics=sourceCollision?collider.sharedMaterial:null,Render=sourceRender,Collision=sourceCollision,Detail=detail,Layer=item.layer,SourceRenderer=sourceRender?renderer:null,SourceCollider=sourceCollision?collider:null};sector.Batches.Add(key,batch);}
                                int before=batch.P.Count;batch.Add(clipped,sector.Definition.origin);if(batch.P.Count>before)ownerSet.Add(id);
                            }
                        }
                        }
                    }
                }
                if(sectors.Count==0)throw new InvalidOperationException("No generated geometry found.");
                manifest=ScriptableObject.CreateInstance<RoadBakeManifest>();manifest.networkId=networkId;manifest.sectorSize=settings.sectorSize;
                manifest.authoringPosition=network.transform.position;manifest.authoringRotation=network.transform.rotation;
                foreach(var lane in graph.Lanes)
                {
                    lane.requiredChunks.Clear();lane.available=false;
                    bool atomic=owners.Exists(o=>o.Id==lane.ownerId&&o.Atomic);
                    if(atomic&&ownerChunks.TryGetValue(lane.ownerId,out var set))lane.requiredChunks.AddRange(set);
                    else
                    {
                        Bounds bounds=new Bounds(lane.points[0],Vector3.zero);foreach(var point in lane.points)bounds.Encapsulate(point);bounds.Expand(0.02f);
                        for(int x=Mathf.FloorToInt(bounds.min.x/settings.sectorSize);x<=Mathf.FloorToInt(bounds.max.x/settings.sectorSize);x++)
                            for(int z=Mathf.FloorToInt(bounds.min.z/settings.sectorSize);z<=Mathf.FloorToInt(bounds.max.z/settings.sectorSize);z++)
                            { string id=networkId+":"+x+":"+z;if(sectors.ContainsKey(id))lane.requiredChunks.Add(id); }
                    }
                    if(lane.requiredChunks.Count==0)throw new InvalidOperationException("Lane has no baked geometry: "+lane.id);
                    lane.requiredChunks.Sort(StringComparer.Ordinal);
                }
                manifest.laneGraphJson=JsonUtility.ToJson(graph);
                foreach(var pair in sectors.OrderBy(s=>s.Value.Definition.x).ThenBy(s=>s.Value.Definition.z))
                {
                    var sector=pair.Value;var definition=sector.Definition;
                    baking=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
                    var host=new GameObject("Road sector "+definition.x+", "+definition.z);SceneManager.MoveGameObjectToScene(host,baking);
                    host.transform.position=definition.origin;var chunk=host.AddComponent<RoadBakedChunk>();chunk.chunkId=definition.id;chunk.networkId=networkId;chunk.sectorOrigin=definition.origin;
                    var detailed=new List<Renderer>();var proxies=new List<Renderer>();bool first=true;int batchIndex=0;
                    foreach(var batch in sector.Batches.OrderBy(b=>b.Key,StringComparer.Ordinal).Select(b=>b.Value))
                    {
                        if(batch.T.Count==0)continue;
                        var mesh=new Mesh{name="Road sector batch",indexFormat=batch.P.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                        mesh.SetVertices(batch.P);mesh.SetNormals(batch.N);mesh.SetUVs(0,batch.UV);mesh.SetTriangles(batch.T,0);mesh.RecalculateBounds();mesh.RecalculateTangents();
                        string meshPath=folder+"/Sector_"+definition.x+"_"+definition.z+"_"+batchIndex+++".asset";AssetDatabase.CreateAsset(mesh,meshPath);
                        var child=new GameObject(batch.Render?"Baked road batch":"Baked road collision");child.layer=batch.Layer;child.transform.SetParent(host.transform,false);child.AddComponent<MeshFilter>().sharedMesh=mesh;
                        if(batch.Render){var renderer=child.AddComponent<MeshRenderer>();CopyRenderState(batch.SourceRenderer,renderer);renderer.sharedMaterial=batch.Material;detailed.Add(renderer);if(!batch.Detail)proxies.Add(renderer);}
                        if(batch.Collision){var collider=child.AddComponent<MeshCollider>();CopyCollisionState(batch.SourceCollider,collider);collider.sharedMesh=mesh;collider.sharedMaterial=batch.Physics;child.AddComponent<RoadBakedColliderSettings>().Configure(batch.SourceCollider.contactOffset);}
                        Bounds worldBounds=mesh.bounds;worldBounds.center+=definition.origin;if(first){definition.bounds=worldBounds;first=false;}else definition.bounds.Encapsulate(worldBounds);
                        definition.vertices+=mesh.vertexCount;definition.triangles+=batch.T.Count/3;
                    }
                    if(detailed.Count>0){var lod=host.AddComponent<LODGroup>();if(proxies.Count==0)proxies.AddRange(detailed);lod.SetLODs(new[]{new LOD(settings.detailTransition,detailed.ToArray()),new LOD(0f,proxies.ToArray())});lod.RecalculateBounds();}
                    definition.scenePath=folder+"/Sector_"+definition.x+"_"+definition.z+".unity";if(!EditorSceneManager.SaveScene(baking,definition.scenePath))throw new IOException("Unable to save baked scene: "+definition.scenePath);EditorSceneManager.CloseScene(baking,true);baking=default;
                    manifest.chunks.Add(definition);
                }
                AssetDatabase.CreateAsset(manifest,folder+"/RoadWorldManifest.asset");AssetDatabase.SaveAssets();return true;
            }
            catch(Exception ex)
            {
                error=ex.Message;if(baking.IsValid()&&baking.isLoaded)EditorSceneManager.CloseScene(baking,true);
                if(manifest!=null&&!AssetDatabase.Contains(manifest))Object.DestroyImmediate(manifest);manifest=null;
                if(folder!=null&&AssetDatabase.IsValidFolder(folder))AssetDatabase.DeleteAsset(folder);return false;
            }
            finally{if(original.IsValid()&&original.isLoaded)SceneManager.SetActiveScene(original);}
        }

        private static string RenderKey(MeshRenderer r)=>":"+(int)r.shadowCastingMode+":"+r.receiveShadows+":"+(int)r.lightProbeUsage+":"+(int)r.reflectionProbeUsage+":"+(int)r.motionVectorGenerationMode+":"+r.sortingLayerID+":"+r.sortingOrder+":"+r.allowOcclusionWhenDynamic+":"+r.renderingLayerMask;
        private static void CopyRenderState(MeshRenderer a,MeshRenderer b)
        {
            b.shadowCastingMode=a.shadowCastingMode;b.receiveShadows=a.receiveShadows;b.lightProbeUsage=a.lightProbeUsage;
            b.reflectionProbeUsage=a.reflectionProbeUsage;b.motionVectorGenerationMode=a.motionVectorGenerationMode;
            b.sortingLayerID=a.sortingLayerID;b.sortingOrder=a.sortingOrder;b.allowOcclusionWhenDynamic=a.allowOcclusionWhenDynamic;b.renderingLayerMask=a.renderingLayerMask;
        }
        private static string CollisionKey(MeshCollider c,Dictionary<Object,int> identities)=>":"+Identity(c.sharedMaterial,identities)+":"+c.isTrigger+":"+c.convex+":"+(int)c.cookingOptions+":"+c.contactOffset.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+":"+c.includeLayers.value+":"+c.excludeLayers.value+":"+c.layerOverridePriority;
        private static void CopyCollisionState(MeshCollider a,MeshCollider b)
        {
            b.convex=a.convex;b.isTrigger=a.isTrigger;b.cookingOptions=a.cookingOptions;b.contactOffset=a.contactOffset;
            b.includeLayers=a.includeLayers;b.excludeLayers=a.excludeLayers;b.layerOverridePriority=a.layerOverridePriority;
        }
        private static string GetNetworkId(RoadNetwork network)
        {
            // Serialized GUID owned by the network; independent of scene names and instance IDs.
            return network.StableId;
        }
        private static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
        private static Material BakeMaterial(MeshRenderer renderer,string folder,Dictionary<string,Material> cache,Dictionary<Object,int> identities)
        {
            var source=renderer.sharedMaterial;if(source==null)return null;
            var block=new MaterialPropertyBlock();renderer.GetPropertyBlock(block);
            string key=Identity(source,identities).ToString();
            var changes=new List<(int Id,ShaderPropertyType Type)>();
            for(int i=0;i<source.shader.GetPropertyCount();i++)
            {
                int id=source.shader.GetPropertyNameId(i);if(!block.HasProperty(id))continue;
                var type=source.shader.GetPropertyType(i);changes.Add((id,type));
                if(type==ShaderPropertyType.Float||type==ShaderPropertyType.Range)key+=":"+id+"="+block.GetFloat(id).ToString("R",System.Globalization.CultureInfo.InvariantCulture);
                else if(type==ShaderPropertyType.Color){var c=block.GetColor(id);key+=":"+id+"="+Components(new Vector4(c.r,c.g,c.b,c.a));}
                else if(type==ShaderPropertyType.Vector)key+=":"+id+"="+Components(block.GetVector(id));
                else if(type==ShaderPropertyType.Texture)key+=":"+id+"="+Identity(block.GetTexture(id),identities);
            }
            if(cache.TryGetValue(key,out var material))return material;
            material=new Material(source){name=source.name+" baked"};
            foreach(var change in changes)
            {
                if(change.Type==ShaderPropertyType.Float||change.Type==ShaderPropertyType.Range)material.SetFloat(change.Id,block.GetFloat(change.Id));
                else if(change.Type==ShaderPropertyType.Color)material.SetColor(change.Id,block.GetColor(change.Id));
                else if(change.Type==ShaderPropertyType.Vector)material.SetVector(change.Id,block.GetVector(change.Id));
                else if(change.Type==ShaderPropertyType.Texture)material.SetTexture(change.Id,block.GetTexture(change.Id));
            }
            AssetDatabase.CreateAsset(material,folder+"/Material_"+cache.Count+".mat");cache.Add(key,material);return material;
        }
        private static int Identity(Object value,Dictionary<Object,int> identities)
        {
            if(value==null)return 0;
            if(!identities.TryGetValue(value,out int id)){id=identities.Count+1;identities.Add(value,id);}
            return id;
        }
        private static string Components(Vector4 value)
        {
            var culture=System.Globalization.CultureInfo.InvariantCulture;
            return value.x.ToString("R",culture)+","+value.y.ToString("R",culture)+","+value.z.ToString("R",culture)+","+value.w.ToString("R",culture);
        }
        private static List<Vertex> ClipCell(List<Vertex> triangle,int x,int z,float size)
        {return Clip(Clip(Clip(Clip(triangle,0,x*size,true),0,(x+1)*size,false),2,z*size,true),2,(z+1)*size,false);}
        private static List<Vertex> Clip(List<Vertex> input,int axis,float edge,bool minimum)
        {
            var output=new List<Vertex>(6);if(input.Count==0)return output;Vertex previous=input[input.Count-1];bool previousInside=minimum?previous.P[axis]>=edge:previous.P[axis]<=edge;
            foreach(var current in input)
            {
                bool inside=minimum?current.P[axis]>=edge:current.P[axis]<=edge;
                if(inside!=previousInside){float t=(edge-previous.P[axis])/(current.P[axis]-previous.P[axis]);output.Add(Vertex.Lerp(previous,current,t));}
                if(inside)output.Add(current);previous=current;previousInside=inside;
            }
            return output;
        }
        public static void IncludeInBuild(RoadBakeManifest manifest)
        {
            var scenes=new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach(var chunk in manifest.chunks)if(!scenes.Exists(s=>s.path==chunk.scenePath))scenes.Add(new EditorBuildSettingsScene(chunk.scenePath,true));
            EditorBuildSettings.scenes=scenes.ToArray();
        }
        private const string BakeMenu="Tools/Trama Roads/Open World/Bake Selected Network";
        private const string IncludeMenu="Tools/Trama Roads/Open World/Add Manifest Sectors to Build Settings";
        [MenuItem(BakeMenu,true)]
        private static bool CanBakeSelected()=>Selection.activeGameObject!=null&&Selection.activeGameObject.GetComponent<RoadNetwork>()!=null;
        [MenuItem(BakeMenu,false,40)]
        public static void BakeSelected()
        {
            var network=Selection.activeGameObject!=null?Selection.activeGameObject.GetComponent<RoadNetwork>():null;
            if(network==null){RoadEditorFeedback.Warning(RoadText.T("builder.selectNetwork"));return;}
            if(!AssetDatabase.IsValidFolder("Assets/TramaRoadsUser"))AssetDatabase.CreateFolder("Assets","TramaRoadsUser");
            if(!TryBake(network,"Assets/TramaRoadsUser",new RoadBakeSettings(),out var manifest,out string error)){RoadEditorFeedback.Warning(error,network);return;}
            Selection.activeObject=manifest;EditorGUIUtility.PingObject(manifest);
        }
        [MenuItem(IncludeMenu,true)]
        private static bool CanIncludeSelected()=>Selection.activeObject is RoadBakeManifest;
        [MenuItem(IncludeMenu,false,41)]
        public static void IncludeSelected()
        {
            bool ok=RoadBuilderActions.TryIncludeInBuild(Selection.activeObject as RoadBakeManifest,true,out string message);
            if(string.IsNullOrEmpty(message))return;
            if(ok)RoadEditorFeedback.Info(message);else RoadEditorFeedback.Warning(message);
        }
    }
}
