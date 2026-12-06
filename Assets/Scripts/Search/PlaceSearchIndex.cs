using System.Collections.Generic;
using System.Linq;
using CampusNav.Data;

namespace CampusNav.Search
{
    public class SearchResult
    {
        public string WaypointId;   // where a route to this place ends
        public string DisplayName;  // what to show the user, e.g. "Central Library"
        public string BuildingId;   // null for landmarks
    }

    /// <summary>
    /// In-memory search over every named place on campus: buildings (by
    /// name or alias, resolving to their entrance waypoint) and landmark
    /// waypoints (gates, canteen, parking, ...).
    ///
    /// Matching is a case-insensitive substring test against the name and
    /// every alias, so "lib" finds "Central Library". Results whose name or
    /// alias starts with the query come first, then alphabetical.
    /// </summary>
    public class PlaceSearchIndex
    {
        private class Entry
        {
            public SearchResult Result;
            public List<string> Terms; // lower-cased name + aliases
        }

        private readonly List<Entry> _entries = new List<Entry>();

        public PlaceSearchIndex(CampusData campus, WaypointIndex waypointIndex)
        {
            if (campus == null) return;

            foreach (var building in campus.buildings)
            {
                if (string.IsNullOrEmpty(building.entranceWaypointId) || !waypointIndex.TryGetById(building.entranceWaypointId, out _))
                {
                    UnityEngine.Debug.LogWarning($"CampusNav: building '{building.id}' has no valid entrance waypoint; it won't be searchable.");
                    continue;
                }

                Add(building.name, building.aliases, building.entranceWaypointId, building.id);
            }

            foreach (var wp in waypointIndex.All.Values)
            {
                if (wp.type != WaypointType.Landmark || string.IsNullOrWhiteSpace(wp.name)) continue;
                Add(wp.name, wp.aliases, wp.id, null);
            }
        }

        private void Add(string name, List<string> aliases, string waypointId, string buildingId)
        {
            if (string.IsNullOrWhiteSpace(name)) return;

            var terms = new List<string> { name.Trim().ToLowerInvariant() };
            if (aliases != null)
            {
                terms.AddRange(aliases.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim().ToLowerInvariant()));
            }

            _entries.Add(new Entry
            {
                Result = new SearchResult { WaypointId = waypointId, DisplayName = name.Trim(), BuildingId = buildingId },
                Terms = terms
            });
        }

        /// <summary>
        /// Returns matching places. An empty query returns every place,
        /// alphabetically (useful for a full destination list).
        /// </summary>
        public List<SearchResult> Search(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return _entries.Select(e => e.Result).OrderBy(r => r.DisplayName).ToList();
            }

            string q = query.Trim().ToLowerInvariant();
            return _entries
                .Where(e => e.Terms.Any(t => t.Contains(q)))
                .OrderBy(e => e.Terms.Any(t => t.StartsWith(q)) ? 0 : 1)
                .ThenBy(e => e.Result.DisplayName)
                .Select(e => e.Result)
                .ToList();
        }

        public int Count => _entries.Count;
    }
}
