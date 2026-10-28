using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TramaRoads
{
    /// <summary>Opt-in standalone player acceptance for real asynchronous sector streaming.</summary>
    public sealed class RoadStreamingAcceptanceDriver:MonoBehaviour
    {
        [Serializable] private sealed class Report
        {
            public bool passed;
            public string detail;
            public float elapsedSeconds;
            public int initialChunks,destinationChunks;
            public string laneId;
        }
        private const float Timeout=45f;
        private readonly Report report=new Report();
        private RoadWorldStreamer streamer;
        private RoadBakeManifest manifest;
        private string reportPath;
        private float started;

        private void Start()
        {
            string[] args=Environment.GetCommandLineArgs();bool requested=false;
            for(int i=0;i<args.Length;i++)
            {
                if(args[i]=="-roadStreamingAcceptance")requested=true;
                if(args[i]=="-roadStreamingReport"&&i+1<args.Length)reportPath=args[++i];
            }
            if(!requested)return;
            if(string.IsNullOrEmpty(reportPath))reportPath=Path.Combine(Application.persistentDataPath,"road-streaming-acceptance.json");
            started=Time.realtimeSinceStartup;
            StartCoroutine(RunSafely());
        }
        private IEnumerator RunSafely()
        {
            IEnumerator test=Run();
            while(true)
            {
                bool next;
                try { next=test.MoveNext(); }
                catch(Exception ex){Finish(false,ex.ToString());yield break;}
                if(!next)break;
                yield return test.Current;
            }
            Finish(true,"All streaming lifecycle checks passed.");
        }
        private static void Require(bool condition,string message)
        { if(!condition)throw new InvalidOperationException(message); }
        private IEnumerator Run()
        {
            streamer=FindFirstObjectByType<RoadWorldStreamer>();
            Require(streamer!=null&&streamer.manifest!=null&&streamer.target!=null,"Streamed scene needs a configured streamer and target.");
            manifest=streamer.manifest;
            yield return null; // Allow the streamer's Start and first Update to run.
            Require(streamer.enabled&&streamer.LaneGraph!=null,"Streamer failed to start: "+streamer.LastError);
            var initial=LoadRegion();report.initialChunks=initial.Count;
            Require(initial.Count>0,"Initial load region contains no baked chunks.");
            float deadline=Time.realtimeSinceStartup+Timeout;
            while(!Available(initial))
            {
                Require(string.IsNullOrEmpty(streamer.LastError),"Initial load failed: "+streamer.LastError);
                Require(Time.realtimeSinceStartup<deadline,"Timed out loading initial chunks.");yield return null;
            }
            Require(streamer.LaneGraph.Lanes.Count>0,"Baked lane graph is empty.");
            var lane=streamer.LaneGraph.Lanes[0];report.laneId=lane.id;
            Vector3 sample=streamer.LaneGraph.EvaluateLane(lane.id,0f).Position;
            Vector3 targetBefore=streamer.target.position,delta=new Vector3(-10000,0,20000);
            streamer.ShiftOrigin(delta);streamer.target.position=targetBefore+delta;
            Require(streamer.LaneGraph.GetLane(report.laneId)!=null&&
                Vector3.Distance(streamer.LaneGraph.EvaluateLane(report.laneId,0f).Position,sample+delta)<0.02f,"Origin shift changed lane identity or sample position.");

            var oldRegion=UnloadRegion();RoadChunkDefinition destination=null;float farthest=0f;
            foreach(var chunk in manifest.chunks)
            {
                if(chunk.bounds.Intersects(oldRegion))continue;
                float distance=(chunk.bounds.center-streamer.transform.InverseTransformPoint(streamer.target.position)).sqrMagnitude;
                if(distance>farthest){farthest=distance;destination=chunk;}
            }
            Require(destination!=null,"Manifest has no destination outside the initial unload radius.");
            streamer.target.position=streamer.transform.TransformPoint(destination.bounds.center);
            var destinationRegion=UnloadRegion();var expected=LoadRegion();report.destinationChunks=expected.Count;
            var oldOutside=new List<RoadChunkDefinition>();
            foreach(var chunk in initial)if(!chunk.bounds.Intersects(destinationRegion))oldOutside.Add(chunk);
            Require(expected.Count>0&&oldOutside.Count>0,"Destination does not require a new region and old-region unload.");
            deadline=Time.realtimeSinceStartup+Timeout;
            while(!Available(expected)||!Unloaded(oldOutside))
            {
                Require(string.IsNullOrEmpty(streamer.LastError),"Destination streaming failed: "+streamer.LastError);
                Require(Time.realtimeSinceStartup<deadline,"Timed out moving between regions.");yield return null;
            }
            streamer.enabled=false;deadline=Time.realtimeSinceStartup+Timeout;
            while(!Unloaded(manifest.chunks))
            { Require(Time.realtimeSinceStartup<deadline,"Timed out unloading after disable.");yield return null; }
            streamer.enabled=true;deadline=Time.realtimeSinceStartup+Timeout;
            while(!Available(expected))
            {
                Require(string.IsNullOrEmpty(streamer.LastError),"Reload after enable failed: "+streamer.LastError);
                Require(Time.realtimeSinceStartup<deadline,"Timed out reloading after enable.");yield return null;
            }
            streamer.enabled=false;deadline=Time.realtimeSinceStartup+Timeout;
            while(!Unloaded(manifest.chunks))
            { Require(Time.realtimeSinceStartup<deadline,"Timed out preparing pending-load test.");yield return null; }
            streamer.enabled=true;
            yield return null; // Update starts LoadSceneAsync; observe a genuinely pending operation.
            var pending=PendingOperations(streamer);
            Require(pending.Count>0,"Could not observe a pending load before destroy; test cannot establish cleanup.");
            Destroy(streamer);yield return null;
            deadline=Time.realtimeSinceStartup+Timeout;
            // Wait for both late loads and their cleanup, then allow callbacks to settle.
            int quiet=0;
            while(quiet<10)
            {
                bool operationsFinished=true;foreach(var operation in pending)if(!operation.isDone){operationsFinished=false;break;}
                if(operationsFinished&&Unloaded(manifest.chunks))quiet++;else quiet=0;
                Require(Time.realtimeSinceStartup<deadline,"Timed out cleaning scenes after destroy during load.");yield return null;
            }
        }
        private Bounds Region(int radius)
        {
            float size=manifest.sectorSize;Vector3 p=streamer.transform.InverseTransformPoint(streamer.target.position);
            int x=Mathf.FloorToInt(p.x/size),z=Mathf.FloorToInt(p.z/size);
            return new Bounds(new Vector3((x+0.5f)*size,0,(z+0.5f)*size),new Vector3((radius*2+1)*size,1000000f,(radius*2+1)*size));
        }
        private Bounds UnloadRegion()=>Region(Mathf.Max(streamer.loadRadius+1,streamer.unloadRadius));
        private List<RoadChunkDefinition> LoadRegion()
        {var result=new List<RoadChunkDefinition>();var bounds=Region(streamer.loadRadius);foreach(var c in manifest.chunks)if(c.bounds.Intersects(bounds))result.Add(c);return result;}
        private bool Available(List<RoadChunkDefinition> chunks)
        {foreach(var c in chunks)if(!streamer.IsChunkAvailable(c.id))return false;return true;}
        private static bool Unloaded(IEnumerable<RoadChunkDefinition> chunks)
        {foreach(var c in chunks){var scene=SceneManager.GetSceneByPath(c.scenePath);if(scene.IsValid()&&scene.isLoaded)return false;}return true;}
        private static List<AsyncOperation> PendingOperations(RoadWorldStreamer value)
        {
            // This acceptance-only inspection confirms the destroy test actually overlaps a load.
            var pending=new List<AsyncOperation>();
            var states=(IDictionary)typeof(RoadWorldStreamer).GetField("states",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(value);
            foreach(DictionaryEntry entry in states)
            {
                var operation=(AsyncOperation)entry.Value.GetType().GetField("Operation").GetValue(entry.Value);
                if(operation!=null&&!operation.isDone)pending.Add(operation);
            }
            return pending;
        }
        private void Finish(bool passed,string detail)
        {
            report.passed=passed;report.detail=detail;report.elapsedSeconds=Time.realtimeSinceStartup-started;
            try
            {
                string directory=Path.GetDirectoryName(Path.GetFullPath(reportPath));if(!string.IsNullOrEmpty(directory))Directory.CreateDirectory(directory);
                File.WriteAllText(reportPath,JsonUtility.ToJson(report,true));
            }
            catch(Exception ex){Debug.LogError("Could not write streaming acceptance report: "+ex);passed=false;}
            Debug.Log("Road streaming acceptance: "+(passed?"PASS":"FAIL")+" "+detail);
            Application.Quit(passed?0:1);
        }
    }
}
