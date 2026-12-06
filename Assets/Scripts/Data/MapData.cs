using System;
using System.Collections.Generic;

namespace CampusNav.Data
{
    /// <summary>
    /// Root data model for the campus (outdoor-only, v2). This is the shape
    /// the bundled campus JSON must match.
    ///
    /// Coordinate convention: "local" coordinates (x, z) are meters on a
    /// flat plane relative to originLat/originLon (see Utils/GeoConverter.cs).
    /// +z is north, +x is east. Every position in the file uses this one
    /// shared space so buildings, footpaths and the user's GPS fix line up.
    /// </summary>
    [Serializable]
    public class CampusData
    {
        public string campusName;

        // GPS origin used to convert every lat/lon into local XZ meters.
        public double originLat;
        public double originLon;

        public List<BuildingData> buildings = new List<BuildingData>();

        // The walkable footpath graph: path junctions, building entrances
        // and named landmarks, plus the footpath segments between them.
        public List<WaypointData> waypoints = new List<WaypointData>();
        public List<EdgeData> edges = new List<EdgeData>();

        // Campus outline (local metres), for drawing the map. May be empty.
        public List<Vec2> boundary = new List<Vec2>();
    }

    [Serializable]
    public class BuildingData
    {
        public string id;
        public string name;

        // Extra names people search by, e.g. "Library", "CSE".
        public List<string> aliases = new List<string>();

        // The waypoint a route to this building ends at.
        public string entranceWaypointId;

        // Ground footprint polygon in local XZ meters, wound consistently,
        // extruded into a 3D block on the map.
        public List<Vec2> footprint = new List<Vec2>();

        public int floors = 3;
        public float height = 9.6f; // meters; normally floors x 3.2
    }

    public enum WaypointType
    {
        PathNode = 0, // a junction or bend on a footpath
        Entrance = 1, // a building entrance (see BuildingData.entranceWaypointId)
        Landmark = 2  // a named outdoor place: gate, canteen, parking, ...
    }

    [Serializable]
    public class WaypointData
    {
        public string id; // globally unique across the campus

        // Local XZ position in meters (shared campus coordinate space).
        public float x;
        public float z;

        // Optional real-world GPS for the same point (used to re-derive
        // x/z or sanity-check authored data).
        public bool hasGps;
        public double lat;
        public double lon;

        public WaypointType type;

        // Searchable name and aliases; used for Landmark waypoints. Path
        // nodes and entrances normally leave these empty (entrances are
        // found through their building's name).
        public string name;
        public List<string> aliases = new List<string>();
    }

    [Serializable]
    public class EdgeData
    {
        public string fromId;
        public string toId;

        // If <= 0, the cost is the straight-line distance in meters.
        public float costOverride;

        // Footpaths are walkable both ways unless marked otherwise.
        public bool bidirectional = true;
    }

    [Serializable]
    public struct Vec2
    {
        public float x;
        public float z;

        public Vec2(float x, float z)
        {
            this.x = x;
            this.z = z;
        }
    }
}
