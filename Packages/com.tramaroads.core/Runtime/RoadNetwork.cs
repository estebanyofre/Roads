using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TramaRoads
{
    /// <summary>Versioned road graph imported from legacy section links, junctions and structures.</summary>
    [ExecuteAlways]
    [AddComponentMenu("Trama Roads/Road Network")]
    public sealed class RoadNetwork : MonoBehaviour
    {
        public const int CurrentSchemaVersion = 3;

#if UNITY_EDITOR
        /// <summary>Editor hook for an undoable rebuild transaction that also includes structures.</summary>
        public static Action<RoadNetwork> EditorRebuildHandler;
#endif

        [Serializable]
        public sealed class Connection
        {
            [SerializeField] private string id;
            [SerializeField] private string fromNodeId;
            [SerializeField] private string fromPortId;
            [SerializeField] private string toNodeId;
            [SerializeField] private string toPortId;

            public string Id => id;
            public string FromNodeId => fromNodeId;
            public string FromPortId => fromPortId;
            public string ToNodeId => toNodeId;
            public string ToPortId => toPortId;

            private Connection() { }
            internal Connection(string fromNode,string fromPort,string toNode,string toPort)
            { fromNodeId=fromNode;fromPortId=fromPort;toNodeId=toNode;toPortId=toPort;id=fromPort+"<->"+toPort; }

            internal Connection(RoadSection previous, RoadSection next)
            {
                fromNodeId = previous.StableId;
                fromPortId = previous.EndConnector.Id;
                toNodeId = next.StableId;
                toPortId = next.StartConnector.Id;
                id = fromPortId + "->" + toPortId;
            }

            internal Connection(RoadSection section, RoadConnectorEnd end,
                RoadJunction junction, RoadJunctionAccess access)
            {
                fromNodeId = section.StableId;
                fromPortId = section.GetConnector(end).Id;
                toNodeId = junction.StableId;
                toPortId = junction.StableId + ":" + access.StableId;
                id = fromPortId + "<->" + toPortId;
            }
        }

        [SerializeField] private int schemaVersion;
        [SerializeField] private List<RoadNode> nodes = new List<RoadNode>();
        [SerializeField] private List<Connection> connections = new List<Connection>();
        [SerializeField] private List<RoadStructureSpan> structures = new List<RoadStructureSpan>();
        [NonSerialized] private bool migrationInProgress;
        [SerializeField,HideInInspector] private string stableId;
        public string StableId
        {
            get
            {
                if(string.IsNullOrEmpty(stableId))
                {
                    stableId=Guid.NewGuid().ToString("N");
#if UNITY_EDITOR
                    if(!Application.isPlaying&&gameObject.scene.IsValid()&&gameObject.scene.isLoaded&&
                        !UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(gameObject.scene))
                    { UnityEditor.EditorUtility.SetDirty(this);UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene); }
#endif
                }
                return stableId;
            }
        }
        [Tooltip("Shared surface and weather. Road Builder > Surface & Weather applies it to every piece.")]
        public RoadSurfaceSettings defaultSurface = new RoadSurfaceSettings();
        [SerializeField] private RoadLaneGraph laneGraph = new RoadLaneGraph();
        public RoadLaneGraph LaneGraph { get { laneGraph.Bind(transform);return laneGraph; } }
        public bool TryRebuildLaneGraph(out string error)
        { if(!RoadLaneGraph.TryBuild(gameObject.scene,transform,out var graph,out error))return false;laneGraph=graph;return true; }

        public int SchemaVersion => schemaVersion;
        public IReadOnlyList<RoadNode> Nodes => nodes;
        public IReadOnlyList<Connection> Connections => connections;
        public IReadOnlyList<RoadStructureSpan> Structures => structures;

        private void OnEnable()
        {
            _ = StableId;
            MigrateLegacyConnectionsIfNeeded();
        }

        /// <summary>
        /// Migrates an old serialized graph once. This updates graph IDs and lists only; it never
        /// rebuilds road or junction geometry and never reads or writes Terrain.
        /// </summary>
        public bool MigrateLegacyConnectionsIfNeeded()
        {
            if (schemaVersion >= CurrentSchemaVersion || migrationInProgress ||
                !gameObject.scene.IsValid() || !gameObject.scene.isLoaded)
                return false;
#if UNITY_EDITOR
            if (!Application.isPlaying &&
                UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(gameObject.scene))
                return false;
#endif

            migrationInProgress = true;
            try
            {
                SynchronizeFromLegacyConnections();
#if UNITY_EDITOR
                if (!Application.isPlaying)
                {
                    UnityEditor.EditorUtility.SetDirty(this);
                    foreach (RoadSection section in FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
                    {
                        if (section != null && section.gameObject.scene == gameObject.scene)
                            UnityEditor.EditorUtility.SetDirty(section);
                    }
                    foreach (RoadJunction junction in FindObjectsByType<RoadJunction>(FindObjectsInactive.Include))
                    {
                        if (junction != null && junction.gameObject.scene == gameObject.scene)
                            UnityEditor.EditorUtility.SetDirty(junction);
                    }
                    foreach (RoadStructureSpan structure in FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include))
                    {
                        if (structure != null && structure.gameObject.scene == gameObject.scene)
                        {
                            UnityEditor.EditorUtility.SetDirty(structure);
                            if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(structure))
                                UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(structure);
                        }
                    }
                    if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(this))
                        UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
                    foreach (RoadSection section in FindObjectsByType<RoadSection>(FindObjectsInactive.Include))
                    {
                        if (section != null && section.gameObject.scene == gameObject.scene &&
                            UnityEditor.PrefabUtility.IsPartOfPrefabInstance(section))
                            UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(section);
                    }
                    foreach (RoadJunction junction in FindObjectsByType<RoadJunction>(FindObjectsInactive.Include))
                    {
                        if (junction != null && junction.gameObject.scene == gameObject.scene &&
                            UnityEditor.PrefabUtility.IsPartOfPrefabInstance(junction))
                            UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(junction);
                    }
                    UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
                }
#endif
                return true;
            }
            finally
            {
                migrationInProgress = false;
            }
        }

        /// <summary>
        /// Imports every road section, junction and structure span in this scene. Existing
        /// ConnectedFrom links become section-to-section edges, and each junction access becomes
        /// a section-port edge.
        /// Running it repeatedly produces the same nodes and edges without duplicates.
        /// </summary>
        public void SynchronizeFromLegacyConnections()
        {
            RoadSection[] sceneSections = FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Where(section => section != null && section.gameObject.scene == gameObject.scene)
                .ToArray();
            RoadJunction[] sceneJunctions = FindObjectsByType<RoadJunction>(FindObjectsInactive.Include)
                .Where(junction => junction != null && junction.gameObject.scene == gameObject.scene)
                .ToArray();
            RoadStructureSpan[] sceneStructures = FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include)
                .Where(structure => structure != null && structure.gameObject.scene == gameObject.scene)
                .ToArray();
            var uniqueIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (RoadSection section in sceneSections)
                section.EnsureUniqueStableId(uniqueIds);
            foreach (RoadJunction junction in sceneJunctions)
            {
                string junctionId = junction.StableId;
                if (!uniqueIds.Add(junctionId))
                {
                    do
                    {
                        junctionId = Guid.NewGuid().ToString("N");
                    }
                    while (!uniqueIds.Add(junctionId));
                    junction.StableId = junctionId;
                }

                var uniqueAccessIds = new HashSet<string>(StringComparer.Ordinal);
                if (junction.accesses == null)
                    continue;
                foreach (RoadJunctionAccess access in junction.accesses)
                {
                    if (access == null)
                        continue;
                    access.EnsureStableId();
                    if (uniqueAccessIds.Add(access.StableId))
                        continue;
                    do
                    {
                        access.StableId = Guid.NewGuid().ToString("N");
                    }
                    while (!uniqueAccessIds.Add(access.StableId));
                }
            }
            foreach (RoadStructureSpan structure in sceneStructures)
                structure.EnsureUniqueStableId(uniqueIds);
            var scenePieces=FindObjectsByType<RoadNetworkPiece>(FindObjectsInactive.Include)
                .Where(p=>p.gameObject.scene==gameObject.scene).ToArray();
            foreach(var piece in scenePieces) { piece.EnsureUniqueStableId(uniqueIds);if(piece is RoadRoundabout roundabout)roundabout.EnsureUniqueAccessIds(); }
            Array.Sort(sceneSections, (a, b) => string.CompareOrdinal(a.StableId, b.StableId));
            Array.Sort(sceneJunctions, (a, b) => string.CompareOrdinal(a.StableId, b.StableId));
            Array.Sort(sceneStructures, (a, b) => string.CompareOrdinal(a.StableId, b.StableId));

            if (nodes == null)
                nodes = new List<RoadNode>();
            if (connections == null)
                connections = new List<Connection>();

            var existingNodes = new Dictionary<string, RoadNode>(StringComparer.Ordinal);
            foreach (RoadNode node in nodes)
            {
                if (node != null && !string.IsNullOrEmpty(node.Id) && !existingNodes.ContainsKey(node.Id))
                    existingNodes.Add(node.Id, node);
            }

            var refreshedNodes = new List<RoadNode>(sceneSections.Length + sceneJunctions.Length);
            var nodesBySection = new Dictionary<RoadSection, RoadNode>();
            foreach (RoadSection section in sceneSections)
            {
                string id = section.StableId;
                if (!existingNodes.TryGetValue(id, out RoadNode node))
                    node = new RoadNode(section);
                else
                    node.SetSection(section);
                refreshedNodes.Add(node);
                nodesBySection[section] = node;
            }
            foreach (RoadJunction junction in sceneJunctions)
            {
                string id = junction.StableId;
                if (!existingNodes.TryGetValue(id, out RoadNode node))
                    node = new RoadNode(junction);
                else
                    node.SetJunction(junction);
                refreshedNodes.Add(node);
            }

            var refreshedConnections = new List<Connection>();
            foreach(var piece in scenePieces)
            {
                if(!existingNodes.TryGetValue(piece.StableId,out var node))node=new RoadNode(piece);else node.SetPiece(piece);
                refreshedNodes.Add(node);
            }
            var existingConnections = new Dictionary<string, Connection>(StringComparer.Ordinal);
            foreach (Connection connection in connections)
            {
                if (connection != null && !string.IsNullOrEmpty(connection.Id) &&
                    !existingConnections.ContainsKey(connection.Id))
                    existingConnections.Add(connection.Id, connection);
            }
            var seenConnections = new HashSet<string>(StringComparer.Ordinal);
            foreach (RoadSection next in sceneSections)
            {
                RoadSection previous = next.ConnectedFrom;
                if (previous == null || previous == next || !nodesBySection.ContainsKey(previous))
                    continue;

                string id = previous.EndConnector.Id + "->" + next.StartConnector.Id;
                if (!seenConnections.Add(id))
                    continue;
                if (existingConnections.TryGetValue(id, out Connection connection))
                    refreshedConnections.Add(connection);
                else
                    refreshedConnections.Add(new Connection(previous, next));
            }

            foreach (RoadJunction junction in sceneJunctions)
            {
                if (junction.accesses == null)
                    continue;
                foreach (RoadJunctionAccess access in junction.accesses)
                {
                    if (access == null || access.section == null || !nodesBySection.ContainsKey(access.section))
                        continue;
                    string id = access.section.GetConnector(access.end).Id + "<->" +
                                junction.StableId + ":" + access.StableId;
                    if (!seenConnections.Add(id))
                        continue;
                    if (existingConnections.TryGetValue(id, out Connection connection))
                        refreshedConnections.Add(connection);
                    else
                        refreshedConnections.Add(new Connection(access.section, access.end, junction, access));
                }
            }

            foreach(var piece in scenePieces)
            {
                foreach(string port in piece.PortIds)
                {
                    var attached=piece.GetAttachedSection(port,out var end);if(attached==null)continue;
                    var edge=new Connection(attached.StableId,attached.GetConnector(end).Id,piece.StableId,port);
                    if(existingConnections.TryGetValue(edge.Id,out var existing))edge=existing;
                    refreshedConnections.Add(edge);
                }
                if(piece is RoadRamp ramp && ramp.source!=null)
                {
                    refreshedConnections.Add(new Connection(ramp.source.StableId,ramp.source.StableId+":"+ramp.StableId+":start",piece.StableId,piece.StableId+":through-in"));
                    refreshedConnections.Add(new Connection(ramp.source.StableId,ramp.source.StableId+":"+ramp.StableId+":end",piece.StableId,piece.StableId+":through-out"));
                }
            }
            refreshedNodes.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            refreshedConnections.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            var portsById = new Dictionary<string, RoadNodePort>(StringComparer.Ordinal);
            foreach (RoadNode node in refreshedNodes)
            {
                foreach (RoadNodePort port in node.Ports)
                {
                    port.SetConnectedPortId(null);
                    if (!string.IsNullOrEmpty(port.Id) && !portsById.ContainsKey(port.Id))
                        portsById.Add(port.Id, port);
                }
            }
            foreach (Connection connection in refreshedConnections)
            {
                if (portsById.TryGetValue(connection.FromPortId, out RoadNodePort fromPort) &&
                    string.IsNullOrEmpty(fromPort.ConnectedPortId))
                    fromPort.SetConnectedPortId(connection.ToPortId);
                if (portsById.TryGetValue(connection.ToPortId, out RoadNodePort toPort) &&
                    string.IsNullOrEmpty(toPort.ConnectedPortId))
                    toPort.SetConnectedPortId(connection.FromPortId);
            }
            nodes = refreshedNodes;
            connections = refreshedConnections;
            structures = new List<RoadStructureSpan>(sceneStructures);
            schemaVersion = CurrentSchemaVersion;
        }

        /// <summary>
        /// Validates the legacy section links and junction accesses before any geometry is
        /// rebuilt. A section end can participate in only one connection, and ConnectedFrom
        /// must form acyclic chains within this scene.
        /// </summary>
        public bool TryValidateTopology(out string error)
        {
            error = null;
            RoadSection[] sceneSections = FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Where(section => section != null && section.gameObject.scene == gameObject.scene)
                .ToArray();
            RoadJunction[] sceneJunctions = FindObjectsByType<RoadJunction>(FindObjectsInactive.Include)
                .Where(junction => junction != null && junction.gameObject.scene == gameObject.scene)
                .ToArray();
            RoadStructureSpan[] sceneStructures = FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include)
                .Where(structure => structure != null && structure.gameObject.scene == gameObject.scene)
                .ToArray();
            var sectionSet = new HashSet<RoadSection>(sceneSections);
            var occupiedPorts = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (RoadSection next in sceneSections)
            {
                RoadSection previous = next.ConnectedFrom;
                if (previous == null)
                    continue;
                if (!sectionSet.Contains(previous))
                {
                    error = "Road section " + next.name +
                            " is connected to a section outside this network scene.";
                    return false;
                }
                if (previous == next)
                {
                    error = "Road section " + next.name + " connects to itself, creating a cycle.";
                    return false;
                }
                if (!TryRegisterOccupiedPort(previous.EndConnector.Id,
                        "section chain ending at " + previous.name, occupiedPorts, out error) ||
                    !TryRegisterOccupiedPort(next.StartConnector.Id,
                        "section chain starting at " + next.name, occupiedPorts, out error))
                    return false;
            }

            foreach (RoadJunction junction in sceneJunctions)
            {
                if (junction.accesses == null)
                    continue;
                for (int i = 0; i < junction.accesses.Count; i++)
                {
                    RoadJunctionAccess access = junction.accesses[i];
                    if (access == null || access.section == null)
                    {
                        error = "Junction " + junction.name + " access " + i +
                                " must reference a road section before rebuilding.";
                        return false;
                    }
                    if (!sectionSet.Contains(access.section))
                    {
                        error = "Junction " + junction.name + " access " + i +
                                " references a road section outside this network scene.";
                        return false;
                    }
                    string label = "junction " + junction.name + " access " + i;
                    if (!TryRegisterOccupiedPort(access.section.GetConnector(access.end).Id,
                            label, occupiedPorts, out error))
                        return false;
                }
            }

            foreach(var piece in FindObjectsByType<RoadNetworkPiece>(FindObjectsInactive.Include))
            {
                if(piece.gameObject.scene!=gameObject.scene)continue;
                if(!piece.TryValidate(out error))return false;
                foreach(string port in piece.PortIds)
                {
                    var attached=piece.GetAttachedSection(port,out var end);
                    if(attached!=null&&!TryRegisterOccupiedPort(attached.GetConnector(end).Id,"piece "+piece.name,occupiedPorts,out error))return false;
                }
            }
            foreach (RoadStructureSpan structure in sceneStructures)
            {
                RoadSection owner = structure.EffectiveSection;
                if (owner == null || !sectionSet.Contains(owner))
                {
                    error = "Structure span " + structure.name +
                            " must reference a road section in this network scene.";
                    return false;
                }
            }

            foreach (RoadSection section in sceneSections)
            {
                var chain = new HashSet<RoadSection>();
                RoadSection cursor = section;
                while (cursor != null && sectionSet.Contains(cursor))
                {
                    if (!chain.Add(cursor))
                    {
                        error = "Legacy ConnectedFrom links contain a cycle through road section " +
                                cursor.name + ".";
                        return false;
                    }
                    cursor = cursor.ConnectedFrom;
                }
            }
            return true;
        }

        private static bool TryRegisterOccupiedPort(string portId, string relationship,
            Dictionary<string, string> occupiedPorts, out string error)
        {
            if (occupiedPorts.TryGetValue(portId, out string existingRelationship))
            {
                error = "Road port " + portId + " has multiple connections (" +
                        existingRelationship + " and " + relationship + ").";
                return false;
            }
            occupiedPorts.Add(portId, relationship);
            error = null;
            return true;
        }

        public RoadNode FindNode(string nodeId)
        {
            return nodes != null ? nodes.FirstOrDefault(node => node != null && node.Id == nodeId) : null;
        }

        public Connection FindConnection(string connectionId)
        {
            return connections != null
                ? connections.FirstOrDefault(connection => connection != null && connection.Id == connectionId)
                : null;
        }

        public RoadNodePort FindPort(string portId)
        {
            if (nodes == null)
                return null;
            foreach (RoadNode node in nodes)
            {
                if (node == null || node.Ports == null)
                    continue;
                foreach (RoadNodePort port in node.Ports)
                {
                    if (port != null && port.Id == portId)
                        return port;
                }
            }
            return null;
        }

        /// <summary>Rebuilds section chains first, then each junction once after its approaches settle.</summary>
        public void Rebuild()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying && EditorRebuildHandler != null)
            {
                EditorRebuildHandler(this);
                return;
            }
#endif
            if (!TryValidateTopology(out string topologyError))
            {
                Debug.LogWarning("Trama Roads did not rebuild this network because topology validation failed: " +
                                 topologyError, this);
                return;
            }
            RoadSection[] sceneSections = FindObjectsByType<RoadSection>(FindObjectsInactive.Include)
                .Where(section => section != null && section.gameObject.scene == gameObject.scene)
                .ToArray();
            RoadJunction[] sceneJunctions = FindObjectsByType<RoadJunction>(FindObjectsInactive.Include)
                .Where(junction => junction != null && junction.gameObject.scene == gameObject.scene)
                .ToArray();

            foreach (RoadSection section in sceneSections)
            {
                if (section.TryValidateForRebuild(out string validationError, out _))
                    continue;
                Debug.LogWarning("Trama Roads did not rebuild this network because " + section.name +
                                 " is invalid: " + validationError, section);
                return;
            }

            foreach (RoadSection root in sceneSections.Where(section => section.ConnectedFrom == null))
                root.Rebuild();
            foreach (RoadSection section in sceneSections.Where(section => section.ConnectedFrom != null))
            {
                if (!sceneSections.Contains(section.ConnectedFrom))
                    section.Rebuild();
            }
            foreach (RoadJunction junction in sceneJunctions)
                junction.Rebuild();

            foreach(var piece in FindObjectsByType<RoadNetworkPiece>(FindObjectsInactive.Include))
                if(piece.gameObject.scene==gameObject.scene&&!piece.TryRebuild(out string pieceError))
                { Debug.LogWarning(pieceError,piece);return; }

            SynchronizeFromLegacyConnections();
            if(!TryRebuildLaneGraph(out string laneError))Debug.LogWarning(laneError,this);
        }
    }
}
