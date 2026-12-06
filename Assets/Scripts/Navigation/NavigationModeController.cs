using System;
using System.Collections.Generic;
using UnityEngine;
using CampusNav.Data;
using CampusNav.Search;
using CampusNav.Pathfinding;
using CampusNav.Utils;

namespace CampusNav.Navigation
{
    /// <summary>
    /// The top-level orchestrator: loads campus data once, builds the search
    /// index and footpath graph, computes a route from the user's GPS
    /// position, and advances along it as the user walks, pushing the next
    /// waypoint to the guidance arrow.
    ///
    /// When there is no footpath route (the places file has no edges, or the
    /// destination is not connected), it falls back to direct guidance: the
    /// target is the destination itself, in a straight line.
    ///
    /// (Kept under its v1 name so existing scene references stay valid; in
    /// v2 there is only one mode — outdoor GPS/compass navigation.)
    /// </summary>
    public class NavigationModeController : MonoBehaviour
    {
        [Header("Data")]
        [SerializeField] private string _campusJsonFileName = "sample_campus.json";

        [Header("Outdoor")]
        [SerializeField] private GpsCompassNavigator _gpsNavigator;
        [SerializeField] private OutdoorArrowUI _outdoorArrow;

        [Header("Tuning")]
        [SerializeField] private float _waypointArrivalRadiusMeters = 2.5f;
        [Tooltip("Distance at which the final destination counts as reached. Phone GPS is only good to ~5-10 m, so this is larger than the waypoint radius.")]
        [SerializeField] private float _destinationArrivalRadiusMeters = 8f;

        public CampusData Campus { get; private set; }
        public PlaceSearchIndex SearchIndex { get; private set; }
        public MapGraph Graph { get; private set; }

        /// <summary>The active route's waypoint ids, or null when not navigating.</summary>
        public IReadOnlyList<string> CurrentPath => _currentPath;

        /// <summary>
        /// Index into CurrentPath of the last waypoint reached. In direct mode
        /// CurrentPath is just the destination and this is -1 until arrival.
        /// </summary>
        public int CurrentPathIndex => _currentPathIndex;

        public bool IsNavigating => _currentPath != null;

        /// <summary>True when guiding in a straight line (no footpath route).</summary>
        public bool IsDirect { get; private set; }

        /// <summary>True once the user is within the destination arrival radius.</summary>
        public bool HasArrived => _currentPath != null && _currentPathIndex >= _currentPath.Count - 1;

        public string DestinationId => _currentPath != null ? _currentPath[_currentPath.Count - 1] : null;

        /// <summary>What to call the destination on screen ("Block 9", "Main Gate").</summary>
        public string DestinationName { get; private set; }

        /// <summary>The point the arrow should aim at now (next waypoint or destination).</summary>
        public bool TryGetCurrentTarget(out Vector2 target)
        {
            target = default;
            if (_currentPath == null || HasArrived) return false;
            return TryGetLocal(_currentPath[_currentPathIndex + 1], out target);
        }

        public bool TryGetDestination(out Vector2 destination)
        {
            destination = default;
            return _currentPath != null && TryGetLocal(DestinationId, out destination);
        }

        /// <summary>Straight-line distance from the user to the destination, in metres.</summary>
        public float DistanceToDestinationMeters =>
            TryGetDestination(out Vector2 d) ? Vector2.Distance(CurrentLocalPosition(), d) : 0f;

        /// <summary>Raised when a route starts, is cancelled, or its next waypoint changes.</summary>
        public event Action OnRouteChanged;

        /// <summary>Raised once when the user reaches the destination.</summary>
        public event Action OnArrived;

        private WaypointIndex _waypointIndex;
        private AStarPathfinder _pathfinder;

        private List<string> _currentPath;
        private int _currentPathIndex;

        private void Awake()
        {
            var provider = new LocalJsonMapDataProvider(_campusJsonFileName);
            Campus = provider.GetCampusData();
            if (Campus != null) ApplyGpsPositions(Campus);

            RebuildIndexes();

            if (_gpsNavigator != null && Campus != null) _gpsNavigator.Initialize(Campus.originLat, Campus.originLon);
        }

        private void RebuildIndexes()
        {
            _waypointIndex = new WaypointIndex(Campus);
            SearchIndex = new PlaceSearchIndex(Campus, _waypointIndex);
            Graph = new MapGraph(Campus, _waypointIndex);
            _pathfinder = new AStarPathfinder(Graph);
        }

        /// <summary>
        /// Adds a searchable place at a GPS position (e.g. a spot the user
        /// saved on the phone). Not written back to the bundled file.
        /// </summary>
        public WaypointData AddPlace(string id, string name, double lat, double lon)
        {
            if (Campus == null || string.IsNullOrEmpty(id) || _waypointIndex.TryGetById(id, out _)) return null;
            var wp = new WaypointData
            {
                id = id,
                name = name,
                hasGps = true,
                lat = lat,
                lon = lon,
                type = WaypointType.Landmark,
            };
            Vector2 local = GeoConverter.LatLonToLocal(lat, lon, Campus.originLat, Campus.originLon);
            wp.x = local.x;
            wp.z = local.y;
            Campus.waypoints.Add(wp);
            RebuildIndexes();
            return wp;
        }

        public bool RemovePlace(string id)
        {
            if (Campus == null || Campus.waypoints.RemoveAll(w => w.id == id) == 0) return false;
            if (DestinationId == id) CancelNavigation();
            RebuildIndexes();
            return true;
        }

        private void OnEnable()
        {
            if (_gpsNavigator != null) _gpsNavigator.OnLocationUpdated += HandlePositionUpdated;
        }

        private void OnDisable()
        {
            if (_gpsNavigator != null) _gpsNavigator.OnLocationUpdated -= HandlePositionUpdated;
        }

        /// <summary>
        /// Call this when the user picks a search result. Routes from the
        /// footpath node nearest the user's GPS position to the destination
        /// waypoint and starts guiding them; with no route, guides in a
        /// straight line instead.
        /// </summary>
        public bool NavigateTo(string destinationWaypointId, string displayName = null)
        {
            if (_waypointIndex == null || !_waypointIndex.TryGetById(destinationWaypointId, out _))
            {
                Debug.LogWarning($"CampusNav: unknown destination '{destinationWaypointId}'.");
                return false;
            }

            Vector2 here = CurrentLocalPosition();
            string startId = FindNearestNodeId(here);
            var path = startId != null ? _pathfinder.FindPath(startId, destinationWaypointId) : null;

            DestinationName = !string.IsNullOrEmpty(displayName) ? displayName : NameFor(destinationWaypointId);

            if (path != null && path.Count >= 2)
            {
                _currentPath = path;
                _currentPathIndex = 0;
                IsDirect = false;
            }
            else
            {
                _currentPath = new List<string> { destinationWaypointId };
                _currentPathIndex = -1;
                IsDirect = true;
            }

            // Skip any waypoints the user is already standing at, so the
            // arrow points at the first one still ahead.
            AdvanceWhileArrived(here);
            PushCurrentTargetToArrow();
            OnRouteChanged?.Invoke();
            if (HasArrived) OnArrived?.Invoke();
            return true;
        }

        public void CancelNavigation()
        {
            _currentPath = null;
            _currentPathIndex = 0;
            IsDirect = false;
            DestinationName = null;
            _outdoorArrow?.ClearTarget();
            OnRouteChanged?.Invoke();
        }

        private void HandlePositionUpdated()
        {
            if (_currentPath == null) return;

            if (HasArrived) return;

            int before = _currentPathIndex;
            AdvanceWhileArrived(CurrentLocalPosition());
            PushCurrentTargetToArrow();
            if (_currentPathIndex != before) OnRouteChanged?.Invoke();
            if (HasArrived) OnArrived?.Invoke();
        }

        private Vector2 CurrentLocalPosition()
        {
            return _gpsNavigator != null ? _gpsNavigator.CurrentLocalPosition : Vector2.zero;
        }

        private void AdvanceWhileArrived(Vector2 here)
        {
            while (_currentPath != null && _currentPathIndex < _currentPath.Count - 1)
            {
                int nextIndex = _currentPathIndex + 1;
                if (!TryGetLocal(_currentPath[nextIndex], out Vector2 next)) return;
                float radius = nextIndex == _currentPath.Count - 1 ? _destinationArrivalRadiusMeters : _waypointArrivalRadiusMeters;
                if (Vector2.Distance(here, next) > radius) return;
                _currentPathIndex = nextIndex;
            }
        }

        private void PushCurrentTargetToArrow()
        {
            if (_outdoorArrow == null) return;
            if (TryGetCurrentTarget(out Vector2 target)) _outdoorArrow.SetTarget(target);
            else _outdoorArrow.ClearTarget();
        }

        /// <summary>A building's name for its entrance, else the waypoint's own name, else its id.</summary>
        public string NameFor(string waypointId)
        {
            if (Campus != null)
            {
                var b = Campus.buildings.Find(x => x.entranceWaypointId == waypointId);
                if (b != null && !string.IsNullOrEmpty(b.name)) return b.name;
            }
            if (_waypointIndex != null && _waypointIndex.TryGetById(waypointId, out WaypointData wp) && !string.IsNullOrEmpty(wp.name)) return wp.name;
            return waypointId;
        }

        /// <summary>Route points still ahead: the next target onward to the destination.</summary>
        public List<Vector2> RemainingRoute()
        {
            var points = new List<Vector2>();
            if (_currentPath == null || HasArrived) return points;
            for (int i = _currentPathIndex + 1; i < _currentPath.Count; i++)
            {
                if (TryGetLocal(_currentPath[i], out Vector2 p)) points.Add(p);
            }
            return points;
        }

        private bool TryGetLocal(string waypointId, out Vector2 local)
        {
            local = default;
            if (waypointId == null || !_waypointIndex.TryGetById(waypointId, out WaypointData wp)) return false;
            local = new Vector2(wp.x, wp.z);
            return true;
        }

        /// <summary>
        /// Waypoints that carry real GPS coordinates are placed from those,
        /// so a places file can list lat/lon only and stay consistent with
        /// the live GPS dot (both go through GeoConverter).
        /// </summary>
        public static void ApplyGpsPositions(CampusData campus)
        {
            if (campus.waypoints == null) return;
            foreach (var wp in campus.waypoints)
            {
                if (wp == null || !wp.hasGps) continue;
                Vector2 local = GeoConverter.LatLonToLocal(wp.lat, wp.lon, campus.originLat, campus.originLon);
                wp.x = local.x;
                wp.z = local.y;
            }
        }

        private string FindNearestNodeId(Vector2 localXZ)
        {
            string best = null;
            float bestDist = float.MaxValue;

            foreach (var wp in _waypointIndex.All.Values)
            {
                float d = Vector2.Distance(localXZ, new Vector2(wp.x, wp.z));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = wp.id;
                }
            }
            return best;
        }
    }
}
