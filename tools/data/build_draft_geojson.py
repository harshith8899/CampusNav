"""Builds a draft campus GeoJSON (temporary block names) for the converter.

Input:  tools/campus-map-2d/campus_geometry.json (OSM buildings, paths and
        outline in local metres, exported for the 2D map page).
Output: tools/data/dsce_draft.geojson

Names are temporary: blocks matched to the illustrated campus map get its
number ("Block 9"), the rest get "Building B<n>" from the 2D map's own
numbering. Each building's entrance is put where it comes closest to a
footpath. Corrections made in the map editor (tools/map-editor) are saved
to tools/data/dsce_corrections.json and applied on top: real names,
aliases, floors, moved entrances, landmarks, removed and added paths.
After changing either, run:

    python tools/data/build_draft_geojson.py
    python tools/converter/geojson_to_campus.py tools/data/dsce_draft.geojson -o Assets/StreamingAssets/dsce_campus.json --name "DSCE (draft)" --join-gaps 10
"""
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "converter"))
import geojson_to_campus as conv  # noqa: E402

GEOMETRY = os.path.join(HERE, "..", "campus-map-2d", "campus_geometry.json")
OUT = os.path.join(HERE, "dsce_draft.geojson")
CORRECTIONS = os.path.join(HERE, "dsce_corrections.json")

# 2D map block number -> temporary name (from the illustrated campus map).
TEMP_NAMES = {
    6: "Block 1", 3: "Block 3", 12: "Block 5", 21: "Block 7", 26: "Block 9", 32: "Block 10",
    35: "Block 11", 36: "Block 13", 37: "Block 14", 33: "Block 15", 34: "Block 16", 31: "Block 17",
    30: "Block 18", 27: "Block 19", 29: "Block 20", 28: "Block 21", 24: "Block 22", 13: "Block 23",
    9: "Block 24", 10: "Block 25",
    7: "Dr. PC Sagar Auditorium", 5: "Heritage Block", 14: "Mess", 15: "Mess 2", 25: "Sagar Hospital",
}
ALIASES = {
    7: ["Auditorium", "PC Sagar"],
    14: ["Canteen", "Food"],
    15: ["Canteen 2"],
    25: ["Hospital"],
}

# Non-building places (local metres, x east, z north), fitted from the illustrated map.
LANDMARKS = [
    ("Main Gate", -9, 9, ["Gate", "Entrance"], "gate"),
    ("Football Ground", -8, -284, ["Ground", "Football"], "ground"),
    ("Tennis Court", 29, -259, ["Tennis"], "ground"),
    ("Sports Courts", 140, -138, ["Basketball", "Courts"], "ground"),
    ("P1 Parking", -103, -46, ["Parking", "P1"], "parking"),
]


def lonlat(x, z):
    lat, lon = conv.to_latlon(x, z, *conv.DEFAULT_ORIGIN)
    return [round(lon, 7), round(lat, 7)]


def closest_on_segment(p, a, b):
    ax, az = a
    dx, dz = b[0] - ax, b[1] - az
    L = dx * dx + dz * dz
    t = 0.0 if L == 0 else max(0.0, min(1.0, ((p[0] - ax) * dx + (p[1] - az) * dz) / L))
    return (ax + t * dx, az + t * dz)


def entrance_for(ring, paths):
    """Point on the building outline closest to any footpath."""
    best = (math.inf, None)
    edges = list(zip(ring, ring[1:] + ring[:1]))
    for path in paths:
        for q in path:
            for a, b in edges:
                c = closest_on_segment(q, a, b)
                d = math.dist(c, q)
                if d < best[0]:
                    best = (d, c)
    return best[1]


def load_corrections():
    """The map editor's corrections, or an empty set when there are none yet."""
    if not os.path.exists(CORRECTIONS):
        return {}
    with open(CORRECTIONS, encoding="utf-8") as fh:
        return json.load(fh)


def default_landmarks():
    return [{"id": f"L{i + 1}", "name": n, "x": x, "z": z, "aliases": a, "category": c}
            for i, (n, x, z, a, c) in enumerate(LANDMARKS)]


def building_defaults(no):
    """Name, aliases and floors for an OSM building number before corrections."""
    return {"name": TEMP_NAMES.get(no, f"Building B{no}"), "aliases": list(ALIASES.get(no, [])), "floors": 3}


def apply_corrections(g, fix):
    """Returns (paths, buildings, landmarks) with the editor's corrections applied."""
    removed = set(fix.get("removedPaths", []))
    paths = [[tuple(p) for p in path] for i, path in enumerate(g["paths"]) if i not in removed]
    paths += [[tuple(p) for p in path] for path in fix.get("addedPaths", []) if len(path) >= 2]
    edits = fix.get("buildings", {})
    buildings = []
    for b in g["buildings"]:
        info = building_defaults(b["no"])
        e = edits.get(str(b["no"]), {})
        for k in ("name", "aliases", "floors", "entrance"):
            if e.get(k) not in (None, ""):
                info[k] = e[k]
        if e.get("removed"):
            continue
        buildings.append((b, info))
    landmarks = fix.get("landmarks")
    if landmarks is None:
        landmarks = default_landmarks()
    return paths, buildings, landmarks


def main():
    g = json.load(open(GEOMETRY, encoding="utf-8"))
    paths, buildings, landmarks = apply_corrections(g, load_corrections())
    feats = [{"type": "Feature", "properties": {"kind": "boundary"},
              "geometry": {"type": "Polygon", "coordinates": [[lonlat(*p) for p in g["outline"]]]}}]
    for path in paths:
        feats.append({"type": "Feature", "properties": {"highway": "footway", "source": "osm"},
                      "geometry": {"type": "LineString", "coordinates": [lonlat(*p) for p in path]}})
    for b, info in buildings:
        ring = [tuple(p) for p in b["pts"]]
        if len(ring) > 1 and ring[0] == ring[-1]:
            ring = ring[:-1]
        ent = tuple(info["entrance"]) if info.get("entrance") else entrance_for(ring, paths)
        floors = int(info.get("floors") or 3)
        feats.append({"type": "Feature",
                      "properties": {"name": info["name"], "aliases": info["aliases"] + [f"B{b['no']}"],
                                     "levels": floors, "entrance": lonlat(*ent) if ent else None},
                      "geometry": {"type": "Polygon", "coordinates": [[lonlat(*p) for p in ring + ring[:1]]]}})
    for lm in landmarks:
        feats.append({"type": "Feature", "properties": {"kind": "landmark", "name": lm["name"], "aliases": lm.get("aliases", []),
                                                        "category": lm.get("category", "other")},
                      "geometry": {"type": "Point", "coordinates": lonlat(lm["x"], lm["z"])}})
    fc = {"type": "FeatureCollection", "origin": {"lat": conv.DEFAULT_ORIGIN[0], "lon": conv.DEFAULT_ORIGIN[1]},
          "attribution": "Map data (c) OpenStreetMap contributors, ODbL", "features": feats}
    with open(OUT, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(fc, fh, indent=1)
    print(f"Wrote {OUT}: {len(buildings)} buildings, {len(paths)} paths, {len(landmarks)} landmarks")


if __name__ == "__main__":
    main()
