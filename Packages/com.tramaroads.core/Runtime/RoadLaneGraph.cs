using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TramaRoads
{
    [Serializable]
    public sealed class RoadLane
    {
        public string id, ownerId;
        public Vector3[] points, normals;
        public List<string> outgoing = new List<string>();
        public List<string> laneChanges = new List<string>();
        public List<string> requiredChunks = new List<string>();
        public bool available = true;
        [NonSerialized] private float[] distances;
        public float Length { get { Prepare(); return distances[distances.Length-1]; } }
        private void Prepare()
        {
            if (distances != null && distances.Length == points.Length) return;
            distances = new float[points.Length];
            for(int i=1;i<points.Length;i++) distances[i]=distances[i-1]+Vector3.Distance(points[i-1],points[i]);
        }
        internal RoadPathSample Evaluate(float station, Transform root)
        {
            Prepare(); float s=Mathf.Clamp(station,0f,Length);int index=Array.BinarySearch(distances,s);
            if(index<0) index=Mathf.Max(0,~index-1);index=Mathf.Min(index,points.Length-2);
            float t=Mathf.InverseLerp(distances[index],distances[index+1],s);
            Vector3 position=Vector3.Lerp(points[index],points[index+1],t);
            Vector3 tangent=(points[index+1]-points[index]).normalized;
            Vector3 normal=Vector3.Slerp(normals[index],normals[index+1],t).normalized;
            normal=(normal-tangent*Vector3.Dot(normal,tangent)).normalized;
            Vector3 lateral=Vector3.Cross(normal,tangent).normalized;
            if(root!=null) { position=root.TransformPoint(position); tangent=root.TransformDirection(tangent);normal=root.TransformDirection(normal);lateral=root.TransformDirection(lateral); }
            float horizontal=Mathf.Sqrt(tangent.x*tangent.x+tangent.z*tangent.z);
            return new RoadPathSample(s,position,tangent,lateral,normal,horizontal>0.00001f?tangent.y/horizontal*100f:0f);
        }
    }

    /// <summary>Directed circulation graph, independent of editor rebuild dependencies. Cycles are valid.</summary>
    [Serializable]
    public sealed class RoadLaneGraph
    {
        [SerializeField] private List<RoadLane> lanes = new List<RoadLane>();
        [NonSerialized] private Dictionary<string,RoadLane> byId;
        [NonSerialized] private Transform root;
        [NonSerialized] private readonly HashSet<string> loadedChunks=new HashSet<string>(StringComparer.Ordinal);
        private static readonly string[] Empty=Array.Empty<string>();
        public IReadOnlyList<RoadLane> Lanes=>lanes;
        public void Bind(Transform anchor) { if(root==anchor&&byId!=null)return;root=anchor;byId=null;EnsureLookup(); }
        private void EnsureLookup()
        { if(byId!=null)return;byId=new Dictionary<string,RoadLane>(StringComparer.Ordinal);foreach(var lane in lanes)byId.Add(lane.id,lane); }
        public RoadLane GetLane(string id) { EnsureLookup();return id!=null&&byId.TryGetValue(id,out var lane)?lane:null; }
        public IReadOnlyList<string> GetOutgoing(string id)=>GetLane(id)?.outgoing??(IReadOnlyList<string>)Empty;
        public bool IsAvailable(string id)=>GetLane(id)?.available??false;
        public RoadPathSample EvaluateLane(string id,float station)
        { var lane=GetLane(id);if(lane==null)throw new ArgumentException("Unknown lane: "+id);return lane.Evaluate(station,root); }
        public void SetChunkLoaded(string chunkId,bool loaded)
        {
            if(loaded)loadedChunks.Add(chunkId);else loadedChunks.Remove(chunkId);
            foreach(var lane in lanes)
            { bool available=true;foreach(string required in lane.requiredChunks)if(!loadedChunks.Contains(required)){available=false;break;}lane.available=available; }
        }
        public RoadLaneGraph Clone(Transform anchor)
        { var graph=JsonUtility.FromJson<RoadLaneGraph>(JsonUtility.ToJson(this));graph.Bind(anchor);return graph; }

        public static bool TryBuild(Scene scene,Transform anchor,out RoadLaneGraph graph,out string error)
        {
            graph=null;error=null;
            try
            {
                var builder=new Builder(anchor);
                var sections=new List<RoadSection>();var pieces=new List<RoadNetworkPiece>();var ramps=new List<RoadRamp>();
                foreach(var section in UnityEngine.Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
                    if(section.gameObject.scene==scene)sections.Add(section);
                foreach(var piece in UnityEngine.Object.FindObjectsByType<RoadNetworkPiece>(FindObjectsInactive.Include))
                    if(piece.gameObject.scene==scene){pieces.Add(piece);if(piece is RoadRamp ramp)ramps.Add(ramp);}
                foreach(var section in sections)
                { if(!section.TryValidateForRebuild(out error,out _))return false;builder.AddSection(section,ramps); }
                foreach(var section in sections)
                {
                    if(section.ConnectedFrom==null)continue;
                    var previous=section.ConnectedFrom;
                    for(int lane=0;lane<Mathf.Min(section.EffectiveLaneCount,previous.EffectiveLaneCount);lane++)
                    {
                        builder.ConnectIfPresent(builder.SectionLaneAtPort(previous,lane,RoadConnectorEnd.End,false),builder.SectionLaneAtPort(section,lane,RoadConnectorEnd.Start,true));
                        builder.ConnectIfPresent(builder.SectionLaneAtPort(section,lane,RoadConnectorEnd.Start,false),builder.SectionLaneAtPort(previous,lane,RoadConnectorEnd.End,true));
                    }
                }
                foreach(var junction in UnityEngine.Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include))
                {
                    if(junction.gameObject.scene!=scene||junction.laneMovements==null)continue;
                    foreach(var movement in junction.laneMovements)
                    {
                        var from=junction.accesses.Find(a=>a.StableId==movement.fromAccessId);
                        var to=junction.accesses.Find(a=>a.StableId==movement.toAccessId);
                        if(from?.section==null||to?.section==null)continue;
                        string before=builder.SectionLaneAtPort(from.section,movement.fromLaneIndex,from.end,false);
                        string after=builder.SectionLaneAtPort(to.section,movement.toLaneIndex,to.end,true);
                        if(before==null||after==null)continue;
                        var a=builder.Get(before);var b=builder.Get(after);
                        Vector3 p0=anchor!=null?anchor.TransformPoint(a.points[a.points.Length-1]):a.points[a.points.Length-1];
                        Vector3 p1=anchor!=null?anchor.TransformPoint(b.points[0]):b.points[0];
                        Vector3 t0=(a.points[a.points.Length-1]-a.points[a.points.Length-2]).normalized;
                        Vector3 t1=(b.points[1]-b.points[0]).normalized;float d=Vector3.Distance(p0,p1);
                        var pp=new Vector3[17];var nn=new Vector3[17];
                        for(int i=0;i<=16;i++){pp[i]=RoadPieceMeshBuilder.Hermite(p0,p1,(anchor!=null?anchor.TransformDirection(t0):t0)*d,(anchor!=null?anchor.TransformDirection(t1):t1)*d,i/16f);nn[i]=junction.transform.up;}
                        string id=junction.StableId+":"+movement.StableId;builder.Add(id,junction.StableId,pp,nn);builder.Connect(before,id);builder.Connect(id,after);
                    }
                }
                foreach(var piece in pieces)
                { if(!piece.TryValidate(out error))return false;piece.AppendLanes(builder); }
                graph=builder.Build();return true;
            }
            catch(Exception ex){error=ex.Message;return false;}
        }

        public sealed class Builder
        {
            private readonly Transform root;
            private readonly RoadLaneGraph graph=new RoadLaneGraph();
            private readonly Dictionary<string,RoadLane> lanes=new Dictionary<string,RoadLane>(StringComparer.Ordinal);
            private readonly Dictionary<string,string> starts=new Dictionary<string,string>(StringComparer.Ordinal),ends=new Dictionary<string,string>(StringComparer.Ordinal);
            private readonly List<(string From,string To,bool Change)> pending=new List<(string,string,bool)>();
            public Builder(Transform root){this.root=root;}
            public RoadLane Get(string id)=>lanes[id];
            public void Add(string id,string ownerId,Vector3[] points,Vector3[] normals)
            {
                if(points==null||points.Length<2||normals==null||points.Length!=normals.Length)throw new ArgumentException("Lane needs matching point/normal samples.");
                var lane=new RoadLane{id=id,ownerId=ownerId,points=new Vector3[points.Length],normals=new Vector3[normals.Length]};
                for(int i=0;i<points.Length;i++){lane.points[i]=root!=null?root.InverseTransformPoint(points[i]):points[i];lane.normals[i]=root!=null?root.InverseTransformDirection(normals[i]):normals[i];}
                lanes.Add(id,lane);graph.lanes.Add(lane);
            }
            public void Connect(string from,string to)
            { if(from==null||to==null)throw new InvalidOperationException("Lane connection has missing or incompatible directions. Configure the attached road's lane directions.");pending.Add((from,to,false)); }
            public void ConnectIfPresent(string from,string to){if(from!=null&&to!=null)Connect(from,to);}
            public void ConnectSectionSplit(RoadSection section,int lane,float station,string branch,bool exit)
            {
                string direct=exit?SectionLaneEnding(section,lane,station):SectionLaneStarting(section,lane,station);
                if(direct!=null){if(exit)Connect(direct,branch);else Connect(branch,direct);return;}
                string counterpart=exit?SectionLaneStarting(section,lane,station):SectionLaneEnding(section,lane,station);
                int count=pending.Count;
                for(int i=0;i<count;i++)if(!pending[i].Change)
                {var edge=pending[i];if(exit&&edge.To==counterpart)Connect(edge.From,branch);else if(!exit&&edge.From==counterpart)Connect(branch,edge.To);}
            }
            public void AllowLaneChange(string from,string to)=>pending.Add((from,to,true));
            private static string Key(RoadSection s,int lane,float station)=>s.StableId+":"+lane+":"+station.ToString("0.###",CultureInfo.InvariantCulture);
            public string SectionLaneEnding(RoadSection section,int lane,float station)=>ends.TryGetValue(Key(section,lane,station),out var id)?id:null;
            public string SectionLaneStarting(RoadSection section,int lane,float station)=>starts.TryGetValue(Key(section,lane,station),out var id)?id:null;
            public string SectionLaneAtPort(RoadSection section,int lane,RoadConnectorEnd port,bool departing)=>departing
                ?SectionLaneStarting(section,lane,port==RoadConnectorEnd.Start?0f:section.PathLength)
                :SectionLaneEnding(section,lane,port==RoadConnectorEnd.Start?0f:section.PathLength);
            public void AddSection(RoadSection section,List<RoadRamp> ramps)
            {
                var directions=section.crossSection?.directions;
                if(directions==null||directions.Count!=section.EffectiveLaneCount)return;
                var cuts=new SortedSet<float>{0f,section.PathLength};
                for(float s=128f;s<section.PathLength;s+=128f)cuts.Add(s);
                foreach(var ramp in ramps)if(ramp.source==section){cuts.Add(ramp.station);cuts.Add(ramp.EndStation);}
                var boundaries=new List<float>(cuts);
                for(int lane=0;lane<section.EffectiveLaneCount;lane++)
                {
                    if(directions[lane]==RoadLaneDirection.Unspecified)continue;
                    bool reverse=directions[lane]==RoadLaneDirection.DecreasingStation;
                    string previous=null;
                    for(int segment=0;segment<boundaries.Count-1;segment++)
                    {
                        int index=reverse?boundaries.Count-2-segment:segment;
                        float start=boundaries[index],end=boundaries[index+1];
                        float flowStart=reverse?end:start,flowEnd=reverse?start:end;
                        int count=Mathf.Max(1,Mathf.CeilToInt((end-start)/2f));
                        var pp=new Vector3[count+1];var nn=new Vector3[count+1];
                        for(int i=0;i<=count;i++)
                        {
                            float station=Mathf.Lerp(flowStart,flowEnd,i/(float)count);var sample=section.EvaluatePath(station);var profile=section.EvaluateCrossSection(station);
                            pp[i]=sample.Position+sample.Lateral*(-profile.CarriagewayWidth*0.5f+(lane+0.5f)*profile.LaneWidth);nn[i]=sample.Normal;
                        }
                        string id=section.StableId+":lane:"+lane+":span:"+start.ToString("0.###",CultureInfo.InvariantCulture);
                        Add(id,section.StableId,pp,nn);starts.Add(Key(section,lane,flowStart),id);ends.Add(Key(section,lane,flowEnd),id);
                        if(previous!=null)Connect(previous,id);previous=id;
                    }
                }
            }
            public RoadLaneGraph Build()
            {
                foreach(var edge in pending)
                {
                    if(!lanes.ContainsKey(edge.From)||!lanes.ContainsKey(edge.To))throw new InvalidOperationException("Unknown lane in movement: "+edge.From+" -> "+edge.To);
                    if(!edge.Change)
                    {
                        var a=lanes[edge.From];var b=lanes[edge.To];
                        if(Vector3.Distance(a.points[a.points.Length-1],b.points[0])>0.02f)
                            throw new InvalidOperationException("Lane movement has a position discontinuity: "+edge.From+" -> "+edge.To);
                    }
                    var list=edge.Change?lanes[edge.From].laneChanges:lanes[edge.From].outgoing;
                    if(!list.Contains(edge.To))list.Add(edge.To);
                }
                graph.lanes.Sort((a,b)=>string.CompareOrdinal(a.id,b.id));graph.Bind(root);return graph;
            }
        }
    }
}
