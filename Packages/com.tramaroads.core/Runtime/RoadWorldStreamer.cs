using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TramaRoads
{
    /// <summary>Reference asynchronous additive loader. Scene paths must be included in the player's build profile.</summary>
    public sealed class RoadWorldStreamer:MonoBehaviour
    {
        public RoadBakeManifest manifest;
        public Transform target;
        [Range(1,8)] public int loadRadius=1;
        [Range(2,10)] public int unloadRadius=2;
        public RoadLaneGraph LaneGraph {get;private set;}
        public string LastError {get;private set;}
        public bool IsChunkAvailable(string id)=>id!=null&&states.TryGetValue(id,out var state)&&state.Available;
        public event Action<Vector3> OriginShifted;
        public event Action<string,bool> ChunkAvailabilityChanged;
        private sealed class State
        {
            public RoadChunkDefinition Definition;
            public Scene Scene;
            public RoadBakedChunk Root;
            public AsyncOperation Operation;
            public bool Failed,Unloading,Reserved,Available;
        }
        // Reserve paths before starting asynchronous loads, including across streamer instances.
        private static readonly HashSet<string> ownedPaths=new HashSet<string>(StringComparer.Ordinal);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOwnership()=>ownedPaths.Clear();
        private readonly Dictionary<string,State> states=new Dictionary<string,State>(StringComparer.Ordinal);
        private readonly List<string> remove=new List<string>();
        private readonly List<State> updateStates=new List<State>();
        private RoadBakeManifest boundManifest;
        private bool shuttingDown;
        private void Start()
        {
            if(manifest==null||target==null){LastError="Assign a baked manifest and target to RoadWorldStreamer.";enabled=false;return;}
            if(!manifest.TryValidate(out string error)){LastError=error;enabled=false;return;}
            Vector3 scale=transform.lossyScale;
            if(!RoadAlignment.Finite(scale.x)||!RoadAlignment.Finite(scale.y)||!RoadAlignment.Finite(scale.z)||
                Mathf.Abs(scale.x-1f)>0.0001f||Mathf.Abs(scale.y-1f)>0.0001f||Mathf.Abs(scale.z-1f)>0.0001f)
            {LastError="RoadWorldStreamer requires unit world scale, including its parents.";enabled=false;return;}
            boundManifest=manifest;LaneGraph=manifest.CreateLaneGraph(transform);
        }
        private void OnEnable()=>shuttingDown=false;
        private void Update()
        {
            if(boundManifest==null||target==null)return;
            if(manifest!=boundManifest){LastError="Changing manifests while streaming is unsupported; create a new streamer.";enabled=false;return;}
            Vector3 p=transform.InverseTransformPoint(target.position);float size=manifest.sectorSize;
            int x=Mathf.FloorToInt(p.x/size),z=Mathf.FloorToInt(p.z/size);
            Vector3 center=new Vector3((x+0.5f)*size,0f,(z+0.5f)*size);
            var loadBounds=new Bounds(center,new Vector3((loadRadius*2+1)*size,1000000f,(loadRadius*2+1)*size));
            int unload=Mathf.Max(loadRadius+1,unloadRadius);
            var unloadBounds=new Bounds(center,new Vector3((unload*2+1)*size,1000000f,(unload*2+1)*size));
            foreach(var chunk in manifest.chunks)
                if(chunk.bounds.Intersects(loadBounds)&&!states.ContainsKey(chunk.id))BeginLoad(chunk);
            updateStates.Clear();updateStates.AddRange(states.Values);
            foreach(var state in updateStates)
            {
                if(state.Operation!=null&&!state.Operation.isDone)continue;
                if(state.Unloading)continue;
                if(!state.Failed&&!state.Definition.bounds.Intersects(unloadBounds))BeginUnload(state);
            }
        }
        private void BeginLoad(RoadChunkDefinition chunk)
        {
            var state=new State{Definition=chunk};states.Add(chunk.id,state);
            try
            {
                Scene existing=SceneManager.GetSceneByPath(chunk.scenePath);
                if((existing.IsValid()&&existing.isLoaded)||!ownedPaths.Add(chunk.scenePath))throw new InvalidOperationException("Chunk scene is already loaded or loading by another owner: "+chunk.scenePath);
                state.Reserved=true;
                state.Operation=SceneManager.LoadSceneAsync(chunk.scenePath,LoadSceneMode.Additive);
                if(state.Operation==null)throw new InvalidOperationException("Unable to start chunk load: "+chunk.scenePath);
                state.Operation.completed+=_=>CompleteLoad(state);
            }
            catch(Exception ex){Release(state);Fail(state,ex.Message);}
        }
        private void CompleteLoad(State state)
        {
            state.Scene=SceneManager.GetSceneByPath(state.Definition.scenePath);
            if(this==null||shuttingDown||!isActiveAndEnabled)
            { BeginUnload(state);return; }
            if(!state.Scene.IsValid()||!state.Scene.isLoaded)
            { Release(state);Fail(state,"Chunk scene failed to load: "+state.Definition.scenePath);return; }
            foreach(var root in state.Scene.GetRootGameObjects())
            {
                var chunk=root.GetComponent<RoadBakedChunk>();
                if(chunk!=null&&chunk.chunkId==state.Definition.id&&chunk.networkId==boundManifest.networkId){state.Root=chunk;break;}
            }
            if(state.Root==null)
            { Fail(state,"Loaded scene has no matching baked chunk: "+state.Definition.id);BeginUnload(state);return; }
            Place(state);state.Available=true;LaneGraph.SetChunkLoaded(state.Definition.id,true);ChunkAvailabilityChanged?.Invoke(state.Definition.id,true);
        }
        private void Fail(State state,string message)
        { state.Failed=true;LastError=message;Debug.LogError("Trama Roads streaming: "+message,this); }
        private static void Release(State state)
        { if(state.Reserved){ownedPaths.Remove(state.Definition.scenePath);state.Reserved=false;} }
        private void Place(State state)
        { if(state.Root!=null){state.Root.transform.SetPositionAndRotation(transform.TransformPoint(state.Definition.origin),transform.rotation);} }
        private void BeginUnload(State state)
        {
            if(state.Unloading)return;
            if(state.Available)
            { state.Available=false;LaneGraph?.SetChunkLoaded(state.Definition.id,false);ChunkAvailabilityChanged?.Invoke(state.Definition.id,false); }
            state.Unloading=true;
            if(state.Scene.IsValid()&&state.Scene.isLoaded)
            {
                state.Operation=SceneManager.UnloadSceneAsync(state.Scene);
                if(state.Operation!=null){state.Operation.completed+=_=>CompleteUnload(state);return;}
                Fail(state,"Unable to unload chunk scene: "+state.Definition.scenePath);
                state.Unloading=false;return;
            }
            CompleteUnload(state);
        }
        private void CompleteUnload(State state)
        {
            Release(state);state.Unloading=false;
            if(this!=null&&(!state.Failed||shuttingDown))states.Remove(state.Definition.id);
        }
        public void ShiftOrigin(Vector3 delta)
        {
            if(!RoadAlignment.Finite(delta.x)||!RoadAlignment.Finite(delta.y)||!RoadAlignment.Finite(delta.z))throw new ArgumentException("Origin shift must be finite.");
            transform.position+=delta;foreach(var state in states.Values)Place(state);OriginShifted?.Invoke(delta);
        }
        public void RetryFailedChunks()
        { remove.Clear();foreach(var pair in states)if(pair.Value.Failed&&!pair.Value.Unloading&&!pair.Value.Reserved)remove.Add(pair.Key);foreach(string id in remove)states.Remove(id);bool remaining=false;foreach(var state in states.Values)if(state.Failed){remaining=true;break;}if(!remaining)LastError=null; }
        private void OnDisable()
        {
            shuttingDown=true;
            foreach(var state in new List<State>(states.Values))
                if(state.Operation==null||state.Operation.isDone)BeginUnload(state);
        }
        private void OnDestroy()=>OnDisable();
    }
}
