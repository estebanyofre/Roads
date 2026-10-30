using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    [Serializable]
    public sealed class RoadRoundaboutAccess
    {
        [SerializeField, HideInInspector] private string stableId;
        [Tooltip("Clockwise degrees from local forward. Traffic circulates counter-clockwise.")]
        public float angleDegrees;
        [Tooltip("Lanes entering the ring from this access.")]
        [Range(1, 4)] public int entryLanes = 1;
        [Tooltip("Lanes leaving the ring through this access.")]
        [Range(1, 4)] public int exitLanes = 1;
        [Tooltip("Length of the flared mouth and splitter island, in metres.")]
        [Min(5f)] public float length = 20f;
        [Tooltip("Approach road attached to this access. Use Align connected approaches after moving it.")]
        public RoadSection section;
        [Tooltip("End of the approach road that meets the roundabout.")]
        public RoadConnectorEnd end = RoadConnectorEnd.Start;
        public string StableId { get { if (string.IsNullOrEmpty(stableId)) stableId = Guid.NewGuid().ToString("N"); return stableId; } }
        internal void RenewId() => stableId = Guid.NewGuid().ToString("N");
    }
    [Serializable]
    public sealed class RoadRoundaboutMovement
    {
        public string accessId;
        public bool exit;
        [Min(0)] public int accessLane;
        [Min(0)] public int ringLane;
    }

    [DisallowMultipleComponent]
    [AddComponentMenu("Trama Roads/Roundabout")]
    public sealed class RoadRoundabout : RoadNetworkPiece
    {
        [Tooltip("Number of circulating lanes (1–4).")]
        [Range(1, 4)] public int laneCount = 2;
        [Tooltip("Width of each circulating and approach lane, in metres. Approach roads must use the same lane width.")]
        [Min(2f)] public float laneWidth = 3.5f;
        [Tooltip("Radius of the central island, in metres.")]
        [Min(3f)] public float islandRadius = 15f;
        [Tooltip("Height of the central island curb, in metres.")]
        [Min(0.05f)] public float curbHeight = 0.18f;
        public List<RoadRoundaboutAccess> accesses = new List<RoadRoundaboutAccess>
        {
            new RoadRoundaboutAccess { angleDegrees = 0 }, new RoadRoundaboutAccess { angleDegrees = 90 },
            new RoadRoundaboutAccess { angleDegrees = 180 }, new RoadRoundaboutAccess { angleDegrees = 270 }
        };
        [Tooltip("Empty uses a conservative outer-ring entry/exit. Otherwise configure all permitted movements explicitly. Ring lane 0 is innermost.")]
        public List<RoadRoundaboutMovement> movements = new List<RoadRoundaboutMovement>();
        public float OuterRadius => islandRadius + laneCount * laneWidth;
        public string AccessPortId(RoadRoundaboutAccess access) => StableId + ":" + access.StableId;
        public override IEnumerable<string> PortIds { get { foreach (var access in accesses) if (access != null) yield return AccessPortId(access); } }

        public override bool TryValidate(out string error)
        {
            if (!ValidateTransform(out error)) return false;
            if (Vector3.Angle(transform.up, Vector3.up) > 0.01f) { error = "Roundabout requires a horizontal reference plane; transition its approach grades before the mouths."; return false; }
            if (laneCount < 1 || laneCount > 4 || !RoadAlignment.Finite(laneWidth) || laneWidth < 2f ||
                !RoadAlignment.Finite(islandRadius) || islandRadius < 3f || !RoadAlignment.Finite(curbHeight) || curbHeight <= 0f ||
                accesses == null || accesses.Count < 3 || accesses.Count > 8 || movements == null)
            { error = "Roundabout needs 1-4 lanes, 3-8 accesses, lane width >= 2 m and island radius >= 3 m."; return false; }
            var ids = new HashSet<string>(); var ports = new HashSet<string>();
            for (int i = 0; i < accesses.Count; i++)
            {
                var access = accesses[i];
                if (access == null || !RoadAlignment.Finite(access.angleDegrees) || !RoadAlignment.Finite(access.length) || access.length < 5f ||
                    access.entryLanes < 1 || access.entryLanes > 4 || access.exitLanes < 1 || access.exitLanes > 4 || !ids.Add(access.StableId))
                { error = "Invalid/duplicate roundabout access " + i + "."; return false; }
                for (int j = 0; j < i; j++)
                {
                    float clearance = MouthHalfAngle(access) + MouthHalfAngle(accesses[j]) + 3f;
                    if (Mathf.Abs(Mathf.DeltaAngle(access.angleDegrees, accesses[j].angleDegrees)) <= clearance)
                    { error = "Roundabout accesses " + j + " and " + i + " overlap. Increase radius or angular separation."; return false; }
                }
                if (access.section == null) continue;
                if (access.section.gameObject.scene != gameObject.scene || !ports.Add(access.section.GetConnector(access.end).Id))
                { error = "Roundabout accesses must use distinct connectors in this scene."; return false; }
                var actual = access.section.GetConnector(access.end); var desired = GetPortConnector(AccessPortId(access));
                if (Vector3.Distance(actual.Position, desired.Position) > 0.01f || Vector3.Angle(actual.Normal, desired.Normal) > 0.5f ||
                    Vector3.Dot(actual.OutwardDirection, desired.OutwardDirection) > -0.999f || actual.LaneCount != desired.LaneCount ||
                    Mathf.Abs(actual.LaneWidth - laneWidth) > 0.001f)
                { error = "Access " + i + " mouth does not match its road. Use Align approaches before rebuilding."; return false; }
            }
            var movementIds = new HashSet<string>();
            foreach (var movement in movements)
            {
                RoadRoundaboutAccess access = accesses.Find(a => a.StableId == movement?.accessId);
                if (movement == null || access == null || movement.ringLane < 0 || movement.ringLane >= laneCount ||
                    movement.accessLane < 0 || movement.accessLane >= (movement.exit ? access.exitLanes : access.entryLanes) ||
                    !movementIds.Add(movement.accessId + ":" + movement.exit + ":" + movement.accessLane + ":" + movement.ringLane))
                { error = "Invalid or duplicate roundabout lane movement."; return false; }
            }
            error = null; return true;
        }

        internal float MouthHalfAngle(RoadRoundaboutAccess access) =>
            Mathf.Atan((access.entryLanes + access.exitLanes) * laneWidth * 0.5f / OuterRadius) * Mathf.Rad2Deg;
        public Vector3 LocalRadial(float angle) => new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad), 0f, Mathf.Cos(angle * Mathf.Deg2Rad));
        public override RoadConnector GetPortConnector(string portId)
        {
            var access = accesses.Find(a => a != null && AccessPortId(a) == portId);
            if (access == null) throw new ArgumentException("Unknown roundabout port.", nameof(portId));
            Vector3 radial = transform.TransformDirection(LocalRadial(access.angleDegrees));
            return new RoadConnector(RoadConnectorEnd.End, portId, transform.position + radial * (OuterRadius + access.length),
                radial, transform.up, 0f, access.entryLanes + access.exitLanes, laneWidth, 0, 0);
        }
        public override RoadSection GetAttachedSection(string portId, out RoadConnectorEnd end)
        {
            var access = accesses.Find(a => a != null && AccessPortId(a) == portId);
            end = access != null ? access.end : RoadConnectorEnd.Start; return access?.section;
        }
        public void EnsureUniqueAccessIds()
        { var used = new HashSet<string>(); foreach (var a in accesses) if (a != null && !used.Add(a.StableId)) { a.RenewId(); used.Add(a.StableId); } }

        public override bool TryBuildGeometry(out RoadPieceBuildData data, out string error)
        {
            data = null; if (!TryValidate(out error)) return false; data = new RoadPieceBuildData();
            try
            {
                var angles = new SortedSet<float> { 0f, 360f };
                for (int i = 1; i < 720; i++) angles.Add(i * 0.5f);
                foreach (var access in accesses) for (int j = 0; j <= 16; j++)
                    angles.Add(Mathf.Repeat(access.angleDegrees + Mathf.Lerp(-MouthHalfAngle(access), MouthHalfAngle(access), j / 16f), 360f));
                var ringAngles = new List<float>(angles);
                Add(data, "Roundabout asphalt", RoadPieceMeshBuilder.Grid("Roundabout ring", ringAngles.Count - 1, laneCount * 2,
                    (a, b) => LocalRadial(ringAngles[a]) * Mathf.Lerp(islandRadius, OuterRadius, b / (float)(laneCount * 2))), asphaltMaterial, true);
                for (int lane = 1; lane < laneCount; lane++)
                {
                    float r = islandRadius + lane * laneWidth;
                    var points = new Vector3[ringAngles.Count]; var normals = new Vector3[points.Length];
                    for (int i = 0; i < points.Length; i++) { points[i] = LocalRadial(ringAngles[i]) * r; normals[i] = Vector3.up; }
                    Add(data, "Ring lane divider " + lane, RoadPieceMeshBuilder.Ribbon("Ring lane divider", points, normals, 0.12f), markingMaterial);
                }
                // Central island top and vertical curb share the same circular boundary.
                Add(data, "Central island", RoadPieceMeshBuilder.Grid("Central island", 180, 1,
                    (a, b) => LocalRadial(a * 2f) * (b * islandRadius) + Vector3.up * curbHeight), islandMaterial != null ? islandMaterial : curbMaterial, true);
                Add(data, "Central curb", VerticalRing(islandRadius, curbHeight), curbMaterial, true);
                foreach (var access in accesses)
                {
                    float half = (access.entryLanes + access.exitLanes) * laneWidth * 0.5f;
                    Vector3 radial = LocalRadial(access.angleDegrees), lateral = Vector3.Cross(Vector3.up, radial);
                    Add(data, "Access asphalt " + access.StableId, RoadPieceMeshBuilder.Grid("Roundabout mouth", 16, 16, (a, b) =>
                    {
                        float t = a / 16f, u = b / 16f;
                        Vector3 inner = LocalRadial(access.angleDegrees + Mathf.Lerp(-MouthHalfAngle(access), MouthHalfAngle(access), u)) * OuterRadius;
                        Vector3 outer = radial * (OuterRadius + access.length) + lateral * Mathf.Lerp(-half, half, u);
                        return Vector3.Lerp(inner, outer, t);
                    }), asphaltMaterial, true);
                    // A narrow splitter stays between the opposed lane groups.
                    float divider = -half + access.entryLanes * laneWidth;
                    float start = OuterRadius + 4f, end = OuterRadius + access.length * 0.8f;
                    if (end > start + 1f)
                    {
                        Add(data, "Splitter island " + access.StableId, RoadPieceMeshBuilder.Grid("Splitter island", 8, 2, (a, b) =>
                        {
                            float t = a / 8f; float w = Mathf.Sin(t * Mathf.PI) * Mathf.Min(0.45f, laneWidth * 0.15f);
                            return radial * Mathf.Lerp(start, end, t) + lateral * (divider + (b - 1) * w) + Vector3.up * curbHeight;
                        }), curbMaterial, true);
                        Add(data, "Splitter curb " + access.StableId,
                            SplitterSides(radial, lateral, divider, start, end), curbMaterial, true);
                    }
                    var stop = new Vector3[2]; var up = new[] { Vector3.up, Vector3.up };
                    stop[0] = radial * (OuterRadius + 3f) + lateral * (-half + 0.2f);
                    stop[1] = radial * (OuterRadius + 3f) + lateral * (divider - 0.2f);
                    Add(data, "Yield line " + access.StableId, RoadPieceMeshBuilder.Ribbon("Yield line", stop, up, 0.25f), markingMaterial);
                }
                return true;
            }
            catch (Exception ex) { DisposeData(data); data = null; error = ex.Message; return false; }
        }
        private Mesh VerticalRing(float radius, float height)
        {
            int n = 180; var vertices = new Vector3[(n+1)*2]; var uv = new Vector2[vertices.Length]; var tris = new int[n*6];
            for (int i=0;i<=n;i++) { Vector3 p=LocalRadial(i*360f/n)*radius; vertices[i*2]=p; vertices[i*2+1]=p+Vector3.up*height;
                uv[i*2]=new Vector2(i*2f*Mathf.PI*radius/n/3f,0); uv[i*2+1]=new Vector2(i*2f*Mathf.PI*radius/n/3f,height/3f);
                if(i<n) { int t=i*6,v=i*2; tris[t]=v;tris[t+1]=v+1;tris[t+2]=v+2;tris[t+3]=v+1;tris[t+4]=v+3;tris[t+5]=v+2; } }
            return RoadPieceMeshBuilder.Create("Island curb",vertices,uv,tris);
        }

        private Mesh SplitterSides(Vector3 radial, Vector3 lateral, float divider, float start, float end)
        {
            const int steps = 8;
            var vertices = new Vector3[(steps+1)*4]; var uv = new Vector2[vertices.Length];
            var triangles = new List<int>(steps*12);
            for (int side=0;side<2;side++) for (int i=0;i<=steps;i++)
            {
                float t=i/(float)steps;
                float width=Mathf.Sin(t*Mathf.PI)*Mathf.Min(0.45f,laneWidth*0.15f);
                Vector3 p=radial*Mathf.Lerp(start,end,t)+lateral*(divider+(side==0?-width:width));
                int v=(side*(steps+1)+i)*2;
                vertices[v]=p; vertices[v+1]=p+Vector3.up*curbHeight;
                uv[v]=new Vector2((end-start)*t/3f,0f); uv[v+1]=new Vector2((end-start)*t/3f,curbHeight/3f);
                if(i==steps)continue;
                // Orient both walls outwards so one-sided physics queries hit them.
                if(side==0) triangles.AddRange(new[]{v,v+2,v+1,v+1,v+2,v+3});
                else triangles.AddRange(new[]{v,v+1,v+2,v+1,v+3,v+2});
            }
            return RoadPieceMeshBuilder.Create("Splitter curb",vertices,uv,triangles.ToArray());
        }

        public override void AppendLanes(RoadLaneGraph.Builder builder)
        {
            var sorted = new List<RoadRoundaboutAccess>(accesses);
            sorted.Sort((a,b) => Mathf.Repeat(-a.angleDegrees,360f).CompareTo(Mathf.Repeat(-b.angleDegrees,360f)));
            for (int accessIndex = 0; accessIndex < sorted.Count; accessIndex++)
            {
                var access = sorted[accessIndex]; var next = sorted[(accessIndex+1)%sorted.Count];
                float startAngle = MovementAngle(access, false);
                float nextExitAngle = MovementAngle(next, true);
                float sweep = Mathf.Repeat(startAngle - nextExitAngle,360f);
                for (int lane = 0; lane < laneCount; lane++)
                {
                    float radius = islandRadius + (lane+0.5f)*laneWidth;
                    int n = Mathf.Max(2,Mathf.CeilToInt(sweep*Mathf.Deg2Rad*radius));
                    var points = new Vector3[n+1]; var normals = new Vector3[n+1];
                    for(int i=0;i<=n;i++) { points[i]=transform.TransformPoint(LocalRadial(startAngle-sweep*i/n)*radius);normals[i]=transform.up; }
                    string id = RingId(access,lane); builder.Add(id,StableId,points,normals);
                    string bridge = RingBridgeId(next,lane);
                    builder.Connect(id,bridge);
                    float bridgeSweep = Mathf.Repeat(nextExitAngle - MovementAngle(next, false),360f);
                    int bridgeSteps = Mathf.Max(2, Mathf.CeilToInt(bridgeSweep*Mathf.Deg2Rad*radius));
                    var bridgePoints = new Vector3[bridgeSteps+1]; var bridgeNormals = new Vector3[bridgeSteps+1];
                    for (int i=0;i<=bridgeSteps;i++) { bridgePoints[i]=transform.TransformPoint(LocalRadial(nextExitAngle-bridgeSweep*i/bridgeSteps)*radius); bridgeNormals[i]=transform.up; }
                    builder.Add(bridge,StableId,bridgePoints,bridgeNormals);
                    builder.Connect(bridge,RingId(next,lane));
                    if(lane>0) builder.AllowLaneChange(id,RingId(access,lane-1));
                    if(lane+1<laneCount) builder.AllowLaneChange(id,RingId(access,lane+1));
                }
                if(movements.Count==0)
                {
                    // Additional access lanes can converge/diverge through explicit geometric movements.
                    for(int lane=0;lane<access.entryLanes;lane++) AppendMovement(builder,access,lane,laneCount-1,false);
                    for(int lane=0;lane<access.exitLanes;lane++) AppendMovement(builder,access,lane,laneCount-1,true);
                }
                else foreach(var m in movements) if(m.accessId==access.StableId) AppendMovement(builder,access,m.accessLane,m.ringLane,m.exit);
            }
        }
        private string RingId(RoadRoundaboutAccess access,int lane) => StableId+":ring:"+lane+":"+access.StableId;
        private string RingBridgeId(RoadRoundaboutAccess access,int lane) => StableId+":ring-mouth:"+lane+":"+access.StableId;
        // Each approach joins the circulating lane after its exit, following the direction of travel.
        private float MovementAngle(RoadRoundaboutAccess access, bool exit)
        {
            float divider = (access.entryLanes-access.exitLanes)*laneWidth*0.5f;
            float offset = divider + (exit ? 0.5f : -0.5f)*laneWidth;
            return access.angleDegrees + Mathf.Atan2(offset,OuterRadius)*Mathf.Rad2Deg;
        }
        private void AppendMovement(RoadLaneGraph.Builder builder,RoadRoundaboutAccess access,int lane,int ringLane,bool exit)
        {
            float half=(access.entryLanes+access.exitLanes)*laneWidth*0.5f;
            float offset=-half+(exit?access.entryLanes+lane+0.5f:lane+0.5f)*laneWidth;
            Vector3 radial=LocalRadial(access.angleDegrees), lateral=Vector3.Cross(Vector3.up,radial);
            Vector3 mouth=radial*(OuterRadius+access.length)+lateral*offset;
            Vector3 ringRadial=LocalRadial(MovementAngle(access,exit));
            Vector3 ring=ringRadial*(islandRadius+(ringLane+0.5f)*laneWidth);
            Vector3 tangent=-Vector3.Cross(Vector3.up,ringRadial);
            Vector3 a=exit?ring:mouth,b=exit?mouth:ring;
            float distance=Vector3.Distance(a,b);
            // A full-distance circulating tangent pushes the curve across the splitter.
            // Keep the port tangent long and the ring tangent local to the lane width.
            Vector3 ta=exit?tangent*laneWidth:-radial*distance;
            Vector3 tb=exit?radial*distance:tangent*laneWidth;
            const int count=32; var points=new Vector3[count+1];var normals=new Vector3[count+1];
            for(int i=0;i<=count;i++) { points[i]=transform.TransformPoint(RoadPieceMeshBuilder.Hermite(a,b,ta,tb,i/(float)count));normals[i]=transform.up; }
            string id=StableId+":"+access.StableId+":"+(exit?"exit":"entry")+":"+lane+":"+ringLane;
            builder.Add(id,StableId,points,normals);
            if(exit)
            {
                var previous=accesses[0];float smallest=361f;
                foreach(var candidate in accesses) if(candidate!=access)
                { float d=Mathf.Repeat(candidate.angleDegrees-access.angleDegrees,360f);if(d<smallest){smallest=d;previous=candidate;} }
                builder.Connect(RingId(previous,ringLane),id);
                if(access.section!=null) builder.Connect(id,builder.SectionLaneAtPort(access.section,
                    access.end==RoadConnectorEnd.Start?access.entryLanes+lane:access.exitLanes-1-lane,access.end,true));
            }
            else
            {
                builder.Connect(id,RingId(access,ringLane));
                if(access.section!=null) builder.Connect(builder.SectionLaneAtPort(access.section,
                    access.end==RoadConnectorEnd.Start?lane:access.entryLanes+access.exitLanes-1-lane,access.end,false),id);
            }
        }
    }
}
