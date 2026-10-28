using System;
using System.Collections.Generic;
using UnityEngine;

namespace TramaRoads
{
    public enum RoadNodeKind
    {
        Section,
        Junction,
        Ramp,
        Roundabout
    }

    /// <summary>A stable section or junction port stored as part of a graph node.</summary>
    [Serializable]
    public sealed class RoadNodePort
    {
        [SerializeField] private string id;
        [SerializeField] private RoadSection section;
        [SerializeField] private RoadConnectorEnd sectionEnd;
        [SerializeField] private RoadJunction junction;
        [SerializeField] private string junctionAccessId;
        [SerializeField] private string connectedPortId;
        [SerializeField] private RoadNetworkPiece piece;
        [SerializeField] internal float station = -1f;

        public string Id => id;
        public string ConnectedPortId => connectedPortId;
        public bool IsJunctionPort => !string.IsNullOrEmpty(junctionAccessId);
        public RoadNetworkPiece Piece => piece;
        public RoadSection Section => section != null ? section : Access != null ? Access.section : null;
        public RoadConnectorEnd SectionEnd => sectionEnd;
        public RoadJunction Junction => junction;
        public RoadJunctionAccess Access => FindAccess();
        public RoadJunctionDirection? Direction => Access != null
            ? Access.direction
            : (RoadJunctionDirection?)null;
        public RoadConnector? SectionConnector => piece != null ? piece.GetPortConnector(id) : station >= 0f && section != null
            ? StationConnector() : section != null
            ? section.GetConnector(sectionEnd).WithConnectedPortId(connectedPortId)
            : (RoadConnector?)null;
        public RoadConnector? ConnectedSectionConnector => piece != null ? piece.GetPortConnector(id) : station >= 0f && section != null
            ? StationConnector() : section != null
            ? section.GetConnector(sectionEnd).WithConnectedPortId(connectedPortId)
            : Access != null && Access.section != null
                ? Access.section.GetConnector(Access.end).WithConnectedPortId(connectedPortId)
                : (RoadConnector?)null;
        /// <summary>The section connector represented by this port, or its attached connector for junction ports.</summary>
        public RoadConnector? Connector => ConnectedSectionConnector;

        private RoadNodePort() { }
        private RoadConnector StationConnector()
        {
            var sample=section.EvaluatePath(station);var profile=section.EvaluateCrossSection(station);
            return new RoadConnector(sectionEnd,id,sample.Position,sample.Tangent,sample.Normal,sample.GradePercent,
                profile.LaneCount,profile.LaneWidth,section.EffectiveLeftSidewalkWidth,section.EffectiveRightSidewalkWidth,connectedPortId);
        }
        internal RoadNodePort(RoadSection owner,float atStation,string portId)
        { SetStation(owner,atStation,portId); }
        internal void SetStation(RoadSection owner,float atStation,string portId)
        { section=owner;station=atStation;id=portId;piece=null;junction=null;junctionAccessId=null; }
        internal RoadNodePort(RoadNetworkPiece owner,string portId) { SetPiece(owner,portId); }
        internal void SetPiece(RoadNetworkPiece owner,string portId)
        { piece=owner;id=portId;section=null;junction=null;junctionAccessId=null;station=-1f; }

        internal RoadNodePort(RoadSection owner, RoadConnectorEnd end)
        {
            SetSection(owner, end);
        }

        internal RoadNodePort(RoadJunction owner, RoadJunctionAccess access)
        {
            SetJunction(owner, access);
        }

        internal void SetSection(RoadSection owner, RoadConnectorEnd end)
        {
            piece = null; station = -1f;
            section = owner;
            sectionEnd = end;
            junction = null;
            junctionAccessId = null;
            id = owner != null ? owner.GetConnector(end).Id : id;
        }

        internal void SetJunction(RoadJunction owner, RoadJunctionAccess access)
        {
            piece = null; station = -1f;
            section = null;
            junction = owner;
            junctionAccessId = access != null ? access.StableId : null;
            if (owner != null && !string.IsNullOrEmpty(junctionAccessId))
                id = owner.StableId + ":" + junctionAccessId;
        }

        internal void SetConnectedPortId(string value)
        {
            connectedPortId = value;
        }

        private RoadJunctionAccess FindAccess()
        {
            if (junction == null || junction.accesses == null || string.IsNullOrEmpty(junctionAccessId))
                return null;
            foreach (RoadJunctionAccess access in junction.accesses)
            {
                if (access != null && access.StableId == junctionAccessId)
                    return access;
            }
            return null;
        }
    }

    /// <summary>
    /// Stable graph identity for a road section or a T/X junction. Section nodes have start/end
    /// ports; junction nodes have one port for each configured access.
    /// </summary>
    [Serializable]
    public sealed class RoadNode
    {
        [SerializeField] private string id;
        [SerializeField] private RoadNodeKind kind;
        [SerializeField] private RoadSection section;
        [SerializeField] private RoadJunction junction;
        [SerializeField] private RoadNetworkPiece piece;
        [SerializeField] private List<RoadNodePort> ports = new List<RoadNodePort>();

        public string Id => id;
        public RoadNodeKind Kind => kind;
        public RoadSection Section => section;
        public RoadJunction Junction => junction;
        public RoadNetworkPiece Piece => piece;
        public IReadOnlyList<RoadNodePort> Ports => ports;
        public string StartPortId => GetSectionPortId(RoadConnectorEnd.Start);
        public string EndPortId => GetSectionPortId(RoadConnectorEnd.End);
        public RoadConnector StartPort => section != null ? section.StartConnector : default;
        public RoadConnector EndPort => section != null ? section.EndConnector : default;

        private RoadNode() { }
        internal RoadNode(RoadNetworkPiece value) { SetPiece(value); }
        internal void SetPiece(RoadNetworkPiece value)
        {
            piece=value;section=null;junction=null;id=value.StableId;
            kind=value is RoadRamp?RoadNodeKind.Ramp:RoadNodeKind.Roundabout;
            var desired=new List<RoadNodePort>();foreach(string port in value.PortIds)desired.Add(new RoadNodePort(value,port));ReplacePorts(desired);
        }

        internal RoadNode(RoadSection section)
        {
            SetSection(section);
        }

        internal RoadNode(RoadJunction junction)
        {
            SetJunction(junction);
        }

        internal void SetSection(RoadSection value)
        {
            piece = null;
            kind = RoadNodeKind.Section;
            section = value;
            junction = null;
            id = value != null ? value.StableId : id;
            var desiredPorts = new List<RoadNodePort>(2);
            if (value != null)
            {
                desiredPorts.Add(new RoadNodePort(value, RoadConnectorEnd.Start));
                desiredPorts.Add(new RoadNodePort(value, RoadConnectorEnd.End));
                foreach(var ramp in UnityEngine.Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include))
                    if(ramp.source==value)
                    {
                        desiredPorts.Add(new RoadNodePort(value,ramp.station,value.StableId+":"+ramp.StableId+":start"));
                        desiredPorts.Add(new RoadNodePort(value,ramp.EndStation,value.StableId+":"+ramp.StableId+":end"));
                    }
            }
            ReplacePorts(desiredPorts);
        }

        internal void SetJunction(RoadJunction value)
        {
            piece = null;
            kind = RoadNodeKind.Junction;
            section = null;
            junction = value;
            id = value != null ? value.StableId : id;
            var desiredPorts = new List<RoadNodePort>(value != null && value.accesses != null ? value.accesses.Count : 0);
            if (value != null && value.accesses != null)
            {
                foreach (RoadJunctionAccess access in value.accesses)
                {
                    if (access != null)
                        desiredPorts.Add(new RoadNodePort(value, access));
                }
            }
            ReplacePorts(desiredPorts);
        }

        private string GetSectionPortId(RoadConnectorEnd end)
        {
            if (ports != null)
            {
                foreach (RoadNodePort port in ports)
                {
                    if (port != null && !port.IsJunctionPort && port.SectionEnd == end)
                        return port.Id;
                }
            }
            return section != null ? section.GetConnector(end).Id : null;
        }

        private void ReplacePorts(List<RoadNodePort> desiredPorts)
        {
            if (ports == null)
                ports = new List<RoadNodePort>();
            var existing = new Dictionary<string, RoadNodePort>(StringComparer.Ordinal);
            foreach (RoadNodePort port in ports)
            {
                if (port != null && !string.IsNullOrEmpty(port.Id) && !existing.ContainsKey(port.Id))
                    existing.Add(port.Id, port);
            }

            var refreshed = new List<RoadNodePort>(desiredPorts.Count);
            foreach (RoadNodePort desired in desiredPorts)
            {
                if (existing.TryGetValue(desired.Id, out RoadNodePort port))
                {
                    if(desired.Piece!=null) port.SetPiece(desired.Piece,desired.Id);
                    else if(desired.station>=0f) port.SetStation(desired.Section,desired.station,desired.Id);
                    else if (desired.IsJunctionPort)
                        port.SetJunction(desired.Junction, desired.Access);
                    else
                        port.SetSection(desired.Section, desired.SectionEnd);
                    refreshed.Add(port);
                }
                else
                {
                    refreshed.Add(desired);
                }
            }
            ports = refreshed;
        }
    }
}
