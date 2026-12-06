using System.Collections.Generic;
using UnityEngine;
using CampusNav.Data;

namespace CampusNav.Pathfinding
{
    public class GraphEdge
    {
        public string ToId;
        public float Cost;
    }

    /// <summary>
    /// The campus footpath graph, built once from CampusData: one node per
    /// waypoint, one edge per footpath segment. This is what A* searches.
    /// </summary>
    public class MapGraph
    {
        // Node position (x, 0, z) in the shared local meter space.
        public readonly Dictionary<string, Vector3> NodePositions = new Dictionary<string, Vector3>();
        public readonly Dictionary<string, List<GraphEdge>> Adjacency = new Dictionary<string, List<GraphEdge>>();

        public MapGraph(CampusData campus, WaypointIndex waypointIndex)
        {
            foreach (var wp in waypointIndex.All.Values)
            {
                NodePositions[wp.id] = new Vector3(wp.x, 0f, wp.z);
                Adjacency[wp.id] = new List<GraphEdge>();
            }

            AddEdges(campus?.edges);
        }

        private void AddEdges(List<EdgeData> edges)
        {
            if (edges == null) return;

            foreach (var edge in edges)
            {
                if (edge.fromId == null || edge.toId == null
                    || !NodePositions.ContainsKey(edge.fromId) || !NodePositions.ContainsKey(edge.toId))
                {
                    Debug.LogWarning($"CampusNav: edge references unknown waypoint(s): '{edge.fromId}' -> '{edge.toId}'. Skipping.");
                    continue;
                }

                float cost = edge.costOverride > 0f
                    ? edge.costOverride
                    : Vector3.Distance(NodePositions[edge.fromId], NodePositions[edge.toId]);

                Adjacency[edge.fromId].Add(new GraphEdge { ToId = edge.toId, Cost = cost });

                if (edge.bidirectional)
                {
                    Adjacency[edge.toId].Add(new GraphEdge { ToId = edge.fromId, Cost = cost });
                }
            }
        }

        public bool TryGetPosition(string nodeId, out Vector3 position)
        {
            position = default;
            return nodeId != null && NodePositions.TryGetValue(nodeId, out position);
        }
    }
}
