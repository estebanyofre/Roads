using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    public enum RoadRampKind { Exit, Entrance }

    /// <summary>A non-destructive side connection on a source interval. The source keeps its identity and external ports.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Trama Roads/Highway Ramp")]
    public sealed class RoadRamp : RoadNetworkPiece
    {
        [Tooltip("Main road the ramp leaves or joins. It keeps its identity and end connectors.")]
        public RoadSection source;
        [Tooltip("Exit leaves the main road; Entrance merges into it.")]
        public RoadRampKind kind;
        [Tooltip("Side of the main road, viewed toward increasing station.")]
        public RoadSectionSide side = RoadSectionSide.Right;
        [Tooltip("Traffic direction on the main road served by this ramp.")]
        public RoadTravelDirection travelDirection;
        [Tooltip("Station on the main road where the taper begins, in metres.")]
        [Min(0f)] public float station = 40f;
        [Tooltip("Length of the deceleration/acceleration taper beside the main road, in metres.")]
        [Min(5f)] public float taperLength = 80f;
        [Tooltip("Length over which the ramp separates from the main road, in metres.")]
        [Min(5f)] public float separationLength = 60f;
        [Tooltip("Number of ramp lanes (1 or 2).")]
        [Range(1, 2)] public int laneCount = 1;
        [Tooltip("Width of each ramp lane, in metres.")]
        [Min(2f)] public float laneWidth = 3.5f;
        [Tooltip("Lateral distance between the main carriageway edge and the separated ramp, in metres.")]
        [Min(1f)] public float separation = 8f;
        [Tooltip("Optional road connected to the ramp's free end (for example a 270° loop).")]
        public RoadSection branchSection;
        [Tooltip("End of the branch section attached to the ramp.")]
        public RoadConnectorEnd branchEnd = RoadConnectorEnd.Start;
        public float EndStation => station + taperLength + separationLength;
        public string BranchPortId => StableId + ":branch";
        public override IEnumerable<string> PortIds { get { yield return StableId + ":through-in"; yield return StableId + ":through-out"; yield return BranchPortId; } }
        private float Sign => side == RoadSectionSide.Left ? -1f : 1f;
        private bool Reversed => travelDirection == RoadTravelDirection.DecreasingStation;

        public override bool TryValidate(out string error)
        {
            if (!ValidateTransform(out error)) return false;
            if (source == null || source.gameObject.scene != gameObject.scene) { error = "Choose a source road in this scene."; return false; }
            if (!source.TryValidateForRebuild(out error, out _)) return false;
            if (!Enum.IsDefined(typeof(RoadRampKind), kind) || !Enum.IsDefined(typeof(RoadSectionSide), side) ||
                !Enum.IsDefined(typeof(RoadTravelDirection), travelDirection) || !RoadAlignment.Finite(station) || station < 0f ||
                !RoadAlignment.Finite(taperLength) || taperLength < 5f || !RoadAlignment.Finite(separationLength) || separationLength < 5f ||
                laneCount < 1 || laneCount > 2 || !RoadAlignment.Finite(laneWidth) || laneWidth < 2f ||
                !RoadAlignment.Finite(separation) || separation < 1f || EndStation > source.PathLength)
            { error = "Ramp interval must fit inside the source; use 1-2 lanes, positive widths and transitions >= 5 m."; return false; }
            int outerLane = side == RoadSectionSide.Right ? source.EffectiveLaneCount - 1 : 0;
            var directions = source.crossSection?.directions;
            RoadLaneDirection expected = Reversed ? RoadLaneDirection.DecreasingStation : RoadLaneDirection.IncreasingStation;
            if (directions == null || directions.Count != source.EffectiveLaneCount || directions[outerLane] != expected)
            { error = "Configure the outer source lane's direction to match this ramp before connecting it."; return false; }
            foreach (var other in FindObjectsByType<RoadRamp>(FindObjectsInactive.Include))
                if (other != this && other.source == source && other.side == side && station < other.EndStation && EndStation > other.station)
                { error = "Ramp overlaps " + other.name + " on this road side."; return false; }
            if (source.driveways != null) foreach (var driveway in source.driveways)
                if (driveway != null && driveway.enabled && driveway.side == side &&
                    driveway.station + driveway.width * 0.5f + driveway.transitionLength > station &&
                    driveway.station - driveway.width * 0.5f - driveway.transitionLength < EndStation)
                { error = "Ramp overlaps a driveway. Move the ramp or driveway."; return false; }
            foreach (var structure in FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include))
                if (structure.EffectiveSection == source && station < structure.EndStation && EndStation > structure.StartStation)
                { error = "Ramp interval overlaps a structure. Place the split before/after its span and extend the branch with a bridge kit."; return false; }
            // Prevent offsets folding on a curved mainline. No silent radius correction.
            float previous = station;
            Vector3 previousOuter = SurfacePoint(0f, 1f);
            int checks = Mathf.CeilToInt((EndStation - station) / 2f);
            for (int i = 1; i <= checks; i++)
            {
                float t = i / (float)checks;
                Vector3 outer = SurfacePoint(t, 1f);
                float s = Mathf.Lerp(station, EndStation, t);
                Vector3 tangent = source.EvaluatePath((previous + s) * 0.5f).Tangent;
                if (Vector3.Dot(outer - previousOuter, tangent) <= 0.00001f)
                { error = "Ramp offsets fold on the mainline curve. Increase its radius or reduce separation."; return false; }
                previous = s; previousOuter = outer;
            }
            if (branchSection != null)
            {
                if (branchSection == source || branchSection.gameObject.scene != gameObject.scene)
                { error = "The branch must be a different road in this scene."; return false; }
                var actual = branchSection.GetConnector(branchEnd); var desired = GetPortConnector(BranchPortId);
                if (Vector3.Distance(actual.Position, desired.Position) > 0.01f ||
                    Vector3.Dot(actual.OutwardDirection, desired.OutwardDirection) > -0.999f ||
                    Vector3.Angle(actual.Normal, desired.Normal) > 0.5f || actual.LaneCount != laneCount ||
                    Mathf.Abs(actual.LaneWidth - laneWidth) > 0.001f)
                { error = "Branch connector is incompatible. Align its position, tangent, bank and lane profile to the preview."; return false; }
            }
            error = null; return true;
        }

        private void Offsets(float sourceProgress, out float inner, out float outer)
        {
            float flow = Reversed ? 1f - sourceProgress : sourceProgress;
            float phase = kind == RoadRampKind.Entrance ? 1f - flow : flow;
            float length = taperLength + separationLength;
            float width = laneCount * laneWidth * Smooth(Mathf.Clamp01(phase * length / taperLength));
            float gap = separation * Smooth(Mathf.Clamp01((phase * length - taperLength) / separationLength));
            var profile = source.EvaluateCrossSection(Mathf.Lerp(station, EndStation, sourceProgress));
            float edge = side == RoadSectionSide.Right ? profile.RightEdge : -profile.LeftEdge;
            inner = Sign * (edge + gap); outer = Sign * (edge + gap + width);
        }
        public Vector3 SurfacePoint(float sourceProgress, float across)
        {
            float s = Mathf.Lerp(station, EndStation, sourceProgress);
            var sample = source.EvaluatePath(s); Offsets(sourceProgress, out float inner, out float outer);
            return sample.Position + sample.Lateral * Mathf.Lerp(inner, outer, across);
        }
        public RoadPathSample EvaluateLane(float flowProgress, int lane)
        {
            float progress = Reversed ? 1f - flowProgress : flowProgress;
            float s = Mathf.Lerp(station, EndStation, progress);
            var sample = source.EvaluatePath(s); Offsets(progress, out float inner, out float outer);
            float branchFraction = kind == RoadRampKind.Exit ? Smooth(flowProgress) : Smooth(1f - flowProgress);
            var profile = source.EvaluateCrossSection(s);
            float trunkCenter = Sign * (profile.CarriagewayWidth * 0.5f - profile.LaneWidth * 0.5f);
            float across=(lane+0.5f)/laneCount;
            if((side==RoadSectionSide.Left)!=Reversed)across=1f-across;
            float lateral = Mathf.Lerp(trunkCenter, Mathf.Lerp(inner, outer, across), branchFraction);
            return new RoadPathSample(flowProgress * (taperLength + separationLength), sample.Position + sample.Lateral * lateral,
                Reversed ? -sample.Tangent : sample.Tangent, Reversed ? -sample.Lateral : sample.Lateral, sample.Normal,
                Reversed ? -sample.GradePercent : sample.GradePercent);
        }
        private static float Smooth(float t) => t*t*t*(t*(t*6f-15f)+10f);
        public override RoadConnector GetPortConnector(string portId)
        {
            if (portId == BranchPortId)
            {
                float flow = kind == RoadRampKind.Exit ? 1f : 0f;
                var sample = EvaluateLane(flow, 0);
                Vector3 center = (EvaluateLane(flow, 0).Position + EvaluateLane(flow, laneCount - 1).Position) * 0.5f;
                var end = kind == RoadRampKind.Exit ? RoadConnectorEnd.End : RoadConnectorEnd.Start;
                return new RoadConnector(end, BranchPortId, center, sample.Tangent, sample.Normal, sample.GradePercent, laneCount, laneWidth, 0, 0);
            }
            if(portId!=StableId+":through-in"&&portId!=StableId+":through-out")throw new ArgumentException("Unknown ramp port.",nameof(portId));
            bool start = portId == StableId + ":through-in";
            float s = start != Reversed ? station : EndStation;
            var p = source.EvaluatePath(s); var cross = source.EvaluateCrossSection(s);
            return new RoadConnector(start ? RoadConnectorEnd.Start : RoadConnectorEnd.End, portId, p.Position,
                Reversed ? -p.Tangent : p.Tangent, p.Normal, p.GradePercent, cross.LaneCount, cross.LaneWidth, 0, 0);
        }
        public override RoadSection GetAttachedSection(string portId, out RoadConnectorEnd end)
        { end = branchEnd; return portId == BranchPortId ? branchSection : null; }

        public override bool TryBuildGeometry(out RoadPieceBuildData data, out string error)
        {
            data = null; if (!TryValidate(out error)) return false;
            data = new RoadPieceBuildData();
            try
            {
                int steps = Mathf.CeilToInt((taperLength + separationLength) / 1f);
                Mesh asphalt = RoadPieceMeshBuilder.Grid("Ramp asphalt", steps, laneCount * 2, (a, b) =>
                    transform.InverseTransformPoint(SurfacePoint(a / (float)steps, b / (float)(laneCount * 2))),
                    (a,b)=>SurfaceUv(a/(float)steps,b/(float)(laneCount*2)));
                Add(data, "Ramp asphalt", asphalt, asphaltMaterial != null ? asphaltMaterial : source.asphaltMaterial, true);
                Add(data,"Paved gore",RoadPieceMeshBuilder.Grid("Paved gore",steps,2,(a,b)=>
                {
                    float t=a/(float)steps;float s=Mathf.Lerp(station,EndStation,t);var p=source.EvaluatePath(s);var c=source.EvaluateCrossSection(s);
                    float edge=side==RoadSectionSide.Right?c.RightEdge:c.LeftEdge;Offsets(t,out float inside,out _);
                    return transform.InverseTransformPoint(p.Position+p.Lateral*Mathf.Lerp(edge,inside,b/2f));
                },(a,b)=>
                {
                    float t=a/(float)steps,s=Mathf.Lerp(station,EndStation,t);var c=source.EvaluateCrossSection(s);
                    float edge=side==RoadSectionSide.Right?c.RightEdge:c.LeftEdge;Offsets(t,out float inside,out _);
                    return new Vector2(Mathf.Lerp(edge,inside,b/2f)/3f,s/3f);
                }),asphaltMaterial!=null?asphaltMaterial:source.asphaltMaterial,true);
                for (int edge = 0; edge <= laneCount; edge++)
                {
                    var points = new Vector3[steps + 1]; var normals = new Vector3[steps + 1];
                    for (int i = 0; i <= steps; i++)
                    {
                        float t = i / (float)steps;
                        points[i] = transform.InverseTransformPoint(SurfacePoint(t, edge / (float)laneCount));
                        normals[i] = transform.InverseTransformDirection(source.EvaluatePath(Mathf.Lerp(station, EndStation, t)).Normal);
                    }
                    Add(data, "Ramp edge " + edge, RoadPieceMeshBuilder.Ribbon("Ramp line", points, normals, 0.12f),
                        markingMaterial != null ? markingMaterial : source.whiteMarkingMaterial);
                }
                // Hatching occupies only the triangular separated area; the mainline surface stays intact.
                var hatchVertices = new List<Vector3>(); var hatchTriangles = new List<int>();
                for (float d = taperLength + 4f; d < taperLength + separationLength; d += 5f)
                {
                    float phase = d / (taperLength + separationLength);
                    float flow = kind == RoadRampKind.Entrance ? 1f - phase : phase;
                    float t = Reversed ? 1f - flow : flow;
                    var p = source.EvaluatePath(Mathf.Lerp(station, EndStation, t));
                    var profile = source.EvaluateCrossSection(Mathf.Lerp(station, EndStation, t));
                    float edge = side == RoadSectionSide.Right ? profile.RightEdge : profile.LeftEdge;
                    Offsets(t, out float inside, out _);
                    if (Mathf.Abs(inside - edge) < 0.4f) continue;
                    int v = hatchVertices.Count;
                    Vector3 a = p.Position + p.Lateral * edge + p.Normal * 0.02f;
                    Vector3 b = p.Position + p.Lateral * inside + p.Normal * 0.02f;
                    hatchVertices.Add(transform.InverseTransformPoint(a - p.Tangent * 0.12f));
                    hatchVertices.Add(transform.InverseTransformPoint(a + p.Tangent * 0.12f));
                    hatchVertices.Add(transform.InverseTransformPoint(b - p.Tangent * 0.12f));
                    hatchVertices.Add(transform.InverseTransformPoint(b + p.Tangent * 0.12f));
                    hatchTriangles.AddRange(new[] { v, v+1, v+2, v+2, v+1, v+3 });
                }
                if (hatchVertices.Count > 0) Add(data, "Gore hatching", RoadPieceMeshBuilder.Create("Gore hatching",
                    hatchVertices.ToArray(), new Vector2[hatchVertices.Count], hatchTriangles.ToArray()), markingMaterial != null ? markingMaterial : source.whiteMarkingMaterial);
                return true;
            }
            catch (Exception ex) { DisposeData(data); data = null; error = ex.Message; return false; }
        }

        private Vector2 SurfaceUv(float progress,float across)
        { float s=Mathf.Lerp(station,EndStation,progress);Offsets(progress,out float inner,out float outer);return new Vector2(Mathf.Lerp(inner,outer,across)/3f,s/3f); }

        public override void AppendLanes(RoadLaneGraph.Builder builder)
        {
            int outerLane = side == RoadSectionSide.Right ? source.EffectiveLaneCount - 1 : 0;
            float flowStart = Reversed ? EndStation : station, flowEnd = Reversed ? station : EndStation;
            for (int lane = 0; lane < laneCount; lane++)
            {
                string id = StableId + ":lane:" + lane;
                int count = Mathf.CeilToInt(taperLength + separationLength);
                var points = new Vector3[count + 1]; var normals = new Vector3[count + 1];
                for (int i = 0; i <= count; i++) { var p = EvaluateLane(i / (float)count, lane); points[i] = p.Position; normals[i] = p.Normal; }
                builder.Add(id, StableId, points, normals);
                if (kind == RoadRampKind.Exit) builder.ConnectSectionSplit(source,outerLane,flowStart,id,true);
                else builder.ConnectSectionSplit(source,outerLane,flowEnd,id,false);
                if (branchSection != null)
                {
                    if (kind == RoadRampKind.Exit) builder.Connect(id, builder.SectionLaneAtPort(branchSection, lane, branchEnd, true));
                    else builder.Connect(builder.SectionLaneAtPort(branchSection, lane, branchEnd, false), id);
                }
            }
        }
    }
}
