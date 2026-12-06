"""Convert the DSCE map editor's GeoJSON export into CampusNav's campus JSON.

Usage:
    python tools/converter/geojson_to_campus.py export.geojson \
        -o Assets/StreamingAssets/dsce_campus.json

Input (from tools/map-editor): building Polygons (name, aliases, levels,
height_m, entrance [lon, lat]), footpath LineStrings, and landmark Points
(kind = "landmark", name, aliases, category).

Output matches Assets/Scripts/Data/MapData.cs: buildings plus one flat
footpath graph (waypoints + edges) in local meters around the campus origin,
using exactly the same projection as Assets/Scripts/Utils/GeoConverter.cs.

Graph building:
  * footpath vertices closer than MERGE_M are merged into one node;
  * crossing segments are split at the crossing, and a path end that stops
    on another path (T-junction, within SNAP_M) splits that path;
  * every entrance and landmark is joined to the nearest point on a path.
Problems that need a human (no entrance, unreachable places, long
connectors) are reported as warnings; --strict turns them into a failure.
"""
import argparse
import json
import math
import re
import sys

EARTH_RADIUS_M = 6371000.0
DEFAULT_ORIGIN = (12.909477, 77.566833)  # DSCE (lat, lon)
MERGE_M = 1.0          # vertices this close become one node
SNAP_M = 1.5           # a path end this close to another path joins it
LONG_CONNECTOR_M = 40  # warn when an entrance/landmark is this far from any path
FLOOR_HEIGHT_M = 3.2

PATH_NODE, ENTRANCE, LANDMARK = 0, 1, 2


def to_local(lat, lon, origin_lat, origin_lon):
    """GPS -> local (x east, z north) meters. Mirrors GeoConverter.LatLonToLocal."""
    x = math.radians(lon - origin_lon) * EARTH_RADIUS_M * math.cos(math.radians(origin_lat))
    z = math.radians(lat - origin_lat) * EARTH_RADIUS_M
    return x, z


def to_latlon(x, z, origin_lat, origin_lon):
    """Local meters -> GPS. Mirrors GeoConverter.LocalToLatLon."""
    lat = origin_lat + math.degrees(z / EARTH_RADIUS_M)
    lon = origin_lon + math.degrees(x / (EARTH_RADIUS_M * math.cos(math.radians(origin_lat))))
    return lat, lon


def slug(text):
    s = re.sub(r"[^A-Za-z0-9]+", "_", text or "").strip("_").upper()
    return s or "X"


class Graph:
    """Nodes with positions, undirected edges, and a coarse spatial hash."""

    def __init__(self):
        self.pos = []          # node index -> (x, z)
        self.edges = set()     # frozenset({a, b})
        self._grid = {}

    def _cell(self, x, z):
        return (math.floor(x / MERGE_M), math.floor(z / MERGE_M))

    def node_at(self, x, z):
        """Index of an existing node within MERGE_M, or a new node."""
        cx, cz = self._cell(x, z)
        best, best_d = None, MERGE_M
        for dx in (-1, 0, 1):
            for dz in (-1, 0, 1):
                for i in self._grid.get((cx + dx, cz + dz), ()):
                    d = math.dist(self.pos[i], (x, z))
                    if d <= best_d:
                        best, best_d = i, d
        if best is not None:
            return best
        self.pos.append((x, z))
        self._grid.setdefault((cx, cz), []).append(len(self.pos) - 1)
        return len(self.pos) - 1

    def add_edge(self, a, b):
        if a != b:
            self.edges.add(frozenset((a, b)))

    def neighbours(self):
        adj = {i: set() for i in range(len(self.pos))}
        for e in self.edges:
            a, b = tuple(e)
            adj[a].add(b)
            adj[b].add(a)
        return adj


def _segment_intersection(p, p2, q, q2):
    """Parameters (t, u) where segment p-p2 meets q-q2, or None."""
    rx, rz = p2[0] - p[0], p2[1] - p[1]
    sx, sz = q2[0] - q[0], q2[1] - q[1]
    den = rx * sz - rz * sx
    if abs(den) < 1e-12:
        return None
    qpx, qpz = q[0] - p[0], q[1] - p[1]
    t = (qpx * sz - qpz * sx) / den
    u = (qpx * rz - qpz * rx) / den
    if 0 <= t <= 1 and 0 <= u <= 1:
        return t, u
    return None


def _project(pt, a, b):
    """Closest point on segment a-b to pt: (distance, t, (x, z))."""
    dx, dz = b[0] - a[0], b[1] - a[1]
    length2 = dx * dx + dz * dz
    t = 0.0 if length2 == 0 else max(0.0, min(1.0, ((pt[0] - a[0]) * dx + (pt[1] - a[1]) * dz) / length2))
    c = (a[0] + t * dx, a[1] + t * dz)
    return math.dist(pt, c), t, c


def split_crossings(g):
    """Split edges where they cross or where a node sits on an edge's interior."""
    edges = [tuple(e) for e in g.edges]
    splits = {i: [] for i in range(len(edges))}  # edge index -> [(t, node)]

    def bbox(e, pad=0.0):
        (ax, az), (bx, bz) = g.pos[e[0]], g.pos[e[1]]
        return min(ax, bx) - pad, min(az, bz) - pad, max(ax, bx) + pad, max(az, bz) + pad

    boxes = [bbox(e, SNAP_M) for e in edges]
    for i, ei in enumerate(edges):
        for j in range(i + 1, len(edges)):
            ej = edges[j]
            bi, bj = boxes[i], boxes[j]
            if bi[2] < bj[0] or bj[2] < bi[0] or bi[3] < bj[1] or bj[3] < bi[1]:
                continue
            if set(ei) & set(ej):
                continue
            hit = _segment_intersection(g.pos[ei[0]], g.pos[ei[1]], g.pos[ej[0]], g.pos[ej[1]])
            if hit:
                t, u = hit
                a, b = g.pos[ei[0]], g.pos[ei[1]]
                n = g.node_at(a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]))
                splits[i].append((t, n))
                splits[j].append((u, n))

    # T-junctions: a node lying on another edge's interior.
    for i, e in enumerate(edges):
        a, b = g.pos[e[0]], g.pos[e[1]]
        for n, p in enumerate(g.pos):
            if n in e:
                continue
            box = boxes[i]
            if not (box[0] <= p[0] <= box[2] and box[1] <= p[1] <= box[3]):
                continue
            d, t, _ = _project(p, a, b)
            if d <= SNAP_M and 0 < t < 1:
                splits[i].append((t, n))

    g.edges = set()
    for i, (a, b) in enumerate(edges):
        chain = [a] + [n for _, n in sorted(splits[i])] + [b]
        for u, v in zip(chain, chain[1:]):
            g.add_edge(u, v)


def attach(g, pt, warnings, label):
    """Join an off-path point to the nearest point on the graph; return its node."""
    if not g.edges:
        warnings.append(f"{label}: there are no footpaths to connect it to.")
        return g.node_at(*pt)
    best = None
    for e in g.edges:
        a, b = tuple(e)
        d, t, c = _project(pt, g.pos[a], g.pos[b])
        if best is None or d < best[0]:
            best = (d, t, c, a, b)
    d, t, c, a, b = best
    if d > LONG_CONNECTOR_M:
        warnings.append(f"{label}: nearest footpath is {d:.0f} m away; draw a path to it.")
    near = g.node_at(*pt)
    if near in (a, b):
        return near
    if math.dist(c, g.pos[a]) <= MERGE_M:
        joint = a
    elif math.dist(c, g.pos[b]) <= MERGE_M:
        joint = b
    else:
        joint = g.node_at(*c)
        g.edges.discard(frozenset((a, b)))
        g.add_edge(a, joint)
        g.add_edge(joint, b)
    g.add_edge(near, joint)
    return near


def components(g):
    adj, seen, comps = g.neighbours(), set(), []
    for start in adj:
        if start in seen:
            continue
        comp, stack = set(), [start]
        while stack:
            n = stack.pop()
            if n in comp:
                continue
            comp.add(n)
            stack.extend(adj[n] - comp)
        seen |= comp
        comps.append(comp)
    return comps


def join_gaps(g, max_gap_m):
    """Link footpath pieces that end within max_gap_m of the main network."""
    joined = 0
    while True:
        comps = components(g)
        if len(comps) < 2:
            return joined
        main = max(comps, key=len)
        best = None
        for c in comps:
            if c is main:
                continue
            for a in c:
                for b in main:
                    d = math.dist(g.pos[a], g.pos[b])
                    if d <= max_gap_m and (best is None or d < best[0]):
                        best = (d, a, b)
        if best is None:
            return joined
        g.add_edge(best[1], best[2])
        joined += 1


def convert(feature_collection, origin=None, campus_name="DSCE Campus", join_gap_m=0.0):
    """Return (campus_dict, warnings). join_gap_m > 0 links stray path pieces that close."""
    origin_lat, origin_lon = origin or DEFAULT_ORIGIN
    if origin is None and isinstance(feature_collection.get("origin"), dict):
        origin_lat = feature_collection["origin"].get("lat", origin_lat)
        origin_lon = feature_collection["origin"].get("lon", origin_lon)
    local = lambda lonlat: to_local(lonlat[1], lonlat[0], origin_lat, origin_lon)

    buildings, paths, landmarks, boundary = [], [], [], []
    for f in feature_collection.get("features", []):
        geom, props = f.get("geometry") or {}, f.get("properties") or {}
        kind = geom.get("type")
        if kind == "Polygon" and geom.get("coordinates") and props.get("kind") == "boundary":
            boundary = [local(p) for p in geom["coordinates"][0]]
            if len(boundary) > 1 and math.dist(boundary[0], boundary[-1]) < 1e-6:
                boundary = boundary[:-1]
        elif kind == "Polygon" and geom.get("coordinates"):
            buildings.append((geom["coordinates"][0], props))
        elif kind == "LineString" and len(geom.get("coordinates", [])) >= 2:
            paths.append(geom["coordinates"])
        elif kind == "Point" and props.get("kind") == "landmark":
            landmarks.append((geom["coordinates"], props))

    warnings = []
    g = Graph()
    for line in paths:
        nodes = [g.node_at(*local(p)) for p in line]
        for a, b in zip(nodes, nodes[1:]):
            g.add_edge(a, b)
    split_crossings(g)
    if join_gap_m > 0:
        n = join_gaps(g, join_gap_m)
        if n:
            warnings.append(f"Joined {n} footpath gap(s) of up to {join_gap_m:g} m; check them on the map.")

    node_type, node_name, node_aliases, node_id = {}, {}, {}, {}
    used_ids = set()

    def unique(base):
        key, k = base, 2
        while key in used_ids:
            key, k = f"{base}_{k}", k + 1
        used_ids.add(key)
        return key

    out_buildings = []
    for ring, props in buildings:
        name = (props.get("name") or "").strip()
        bid = unique("B_" + slug(name)) if name else unique("B_UNNAMED")
        pts = [local(p) for p in ring]
        if len(pts) > 1 and math.dist(pts[0], pts[-1]) < 1e-6:
            pts = pts[:-1]
        levels = int(props.get("levels") or 3)
        entrance_id = ""
        if props.get("entrance"):
            n = attach(g, local(props["entrance"]), warnings, f"Entrance of '{name or bid}'")
            if node_type.get(n) == ENTRANCE:
                entrance_id = node_id[n]
            else:
                node_type[n] = ENTRANCE
                node_id[n] = entrance_id = unique("ENT_" + bid[2:])
        elif name:
            warnings.append(f"Building '{name}' has no entrance; it won't be searchable.")
        out_buildings.append({
            "id": bid,
            "name": name,
            "aliases": [a for a in props.get("aliases") or [] if a],
            "entranceWaypointId": entrance_id,
            "footprint": [{"x": round(x, 2), "z": round(z, 2)} for x, z in pts],
            "floors": levels,
            "height": round(float(props.get("height_m") or levels * FLOOR_HEIGHT_M), 2),
        })

    for point, props in landmarks:
        name = (props.get("name") or "").strip()
        if not name:
            warnings.append("A landmark has no name; skipped.")
            continue
        n = attach(g, local(point), warnings, f"Landmark '{name}'")
        node_type[n] = LANDMARK
        node_name[n] = name
        node_aliases[n] = [a for a in props.get("aliases") or [] if a]
        node_id[n] = unique("LM_" + slug(name))

    # Reachability: everything that matters should sit in one connected piece.
    comps = components(g)
    if comps:
        main = max(comps, key=len)
        for n, t in node_type.items():
            if n not in main:
                what = "Landmark" if t == LANDMARK else "Entrance"
                warnings.append(f"{what} {node_id[n]} is not connected to the main footpath network.")
        stray = [c for c in comps if c is not main and len(c) > 1]
        if stray:
            warnings.append(f"{len(stray)} footpath piece(s) are not connected to the main network.")

    counter = 0
    waypoints = []
    for n, (x, z) in enumerate(g.pos):
        if n not in node_id:
            counter += 1
            node_id[n] = unique(f"P{counter:04d}")
        lat, lon = to_latlon(x, z, origin_lat, origin_lon)
        waypoints.append({
            "id": node_id[n], "x": round(x, 2), "z": round(z, 2),
            "hasGps": True, "lat": round(lat, 7), "lon": round(lon, 7),
            "type": node_type.get(n, PATH_NODE),
            "name": node_name.get(n, ""), "aliases": node_aliases.get(n, []),
        })

    edges = sorted((tuple(sorted((node_id[a], node_id[b]))) for a, b in map(tuple, g.edges)))
    campus = {
        "campusName": campus_name,
        "originLat": origin_lat,
        "originLon": origin_lon,
        "buildings": out_buildings,
        "waypoints": waypoints,
        "edges": [{"fromId": a, "toId": b, "costOverride": 0, "bidirectional": True} for a, b in edges],
        "boundary": [{"x": round(x, 2), "z": round(z, 2)} for x, z in boundary],
    }
    return campus, warnings


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("input", help="GeoJSON exported from the DSCE map editor")
    ap.add_argument("-o", "--output", default="Assets/StreamingAssets/dsce_campus.json")
    ap.add_argument("--name", default="DSCE Campus")
    ap.add_argument("--origin", nargs=2, type=float, metavar=("LAT", "LON"))
    ap.add_argument("--strict", action="store_true", help="exit with an error if there are warnings")
    ap.add_argument("--join-gaps", type=float, default=0.0, metavar="M",
                    help="link stray footpath pieces that end within M metres of the main network")
    args = ap.parse_args(argv)

    with open(args.input, encoding="utf-8") as fh:
        fc = json.load(fh)
    campus, warnings = convert(fc, tuple(args.origin) if args.origin else None, args.name, args.join_gaps)
    with open(args.output, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(campus, fh, indent=1, ensure_ascii=False)
        fh.write("\n")

    named = [b for b in campus["buildings"] if b["name"]]
    print(f"Wrote {args.output}: {len(campus['buildings'])} buildings ({len(named)} named, "
          f"{sum(1 for b in named if b['entranceWaypointId'])} with entrance), "
          f"{len(campus['waypoints'])} waypoints, {len(campus['edges'])} edges.")
    for w in warnings:
        print("warning:", w)
    return 1 if args.strict and warnings else 0


if __name__ == "__main__":
    sys.exit(main())
