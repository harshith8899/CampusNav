using System.Collections.Generic;

namespace CampusNav.Data
{
    /// <summary>
    /// Global id -> waypoint lookup over the campus footpath graph. Search
    /// and pathfinding both build on this instead of scanning the raw list.
    /// Ids must be unique; a duplicate is reported and the first one kept.
    /// </summary>
    public class WaypointIndex
    {
        private readonly Dictionary<string, WaypointData> _byId = new Dictionary<string, WaypointData>();

        public IReadOnlyDictionary<string, WaypointData> All => _byId;

        public WaypointIndex(CampusData campus)
        {
            if (campus?.waypoints == null) return;

            foreach (var wp in campus.waypoints)
            {
                if (wp == null || string.IsNullOrEmpty(wp.id))
                {
                    UnityEngine.Debug.LogWarning("CampusNav: skipping waypoint with missing id.");
                    continue;
                }

                if (_byId.ContainsKey(wp.id))
                {
                    UnityEngine.Debug.LogWarning($"CampusNav: duplicate waypoint id '{wp.id}' — check your campus JSON. Keeping the first one.");
                    continue;
                }

                _byId[wp.id] = wp;
            }
        }

        public WaypointData GetById(string id)
        {
            return id != null && _byId.TryGetValue(id, out var wp) ? wp : null;
        }

        public bool TryGetById(string id, out WaypointData waypoint)
        {
            waypoint = null;
            return id != null && _byId.TryGetValue(id, out waypoint);
        }
    }
}
