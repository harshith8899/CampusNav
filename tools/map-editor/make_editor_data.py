"""Writes editor-data.json for the map editor page (index.html).

The page starts from this data (OSM outlines and paths plus the default
names) and records corrections on top of it. Run after changing the OSM
geometry or the defaults in tools/data/build_draft_geojson.py:

    python tools/map-editor/make_editor_data.py
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "data"))
import build_draft_geojson as draft  # noqa: E402

OUT = os.path.join(HERE, "editor-data.json")


def r(v):
    return round(v, 1)


def main():
    g = json.load(open(draft.GEOMETRY, encoding="utf-8"))
    paths = [[tuple(p) for p in path] for path in g["paths"]]
    buildings = []
    for b in g["buildings"]:
        ring = [tuple(p) for p in b["pts"]]
        if len(ring) > 1 and ring[0] == ring[-1]:
            ring = ring[:-1]
        info = draft.building_defaults(b["no"])
        ent = draft.entrance_for(ring, paths)
        buildings.append({"no": b["no"], "pts": [[r(x), r(z)] for x, z in ring], "name": info["name"],
                          "aliases": info["aliases"], "floors": info["floors"],
                          "entrance": [r(ent[0]), r(ent[1])] if ent else None})
    data = {
        "origin": {"lat": draft.conv.DEFAULT_ORIGIN[0], "lon": draft.conv.DEFAULT_ORIGIN[1]},
        "outline": [[r(x), r(z)] for x, z in g["outline"]],
        "roads": [{"w": rd.get("w", 6), "pts": [[r(x), r(z)] for x, z in rd["pts"]]} for rd in g["roads"]],
        "paths": [[[r(x), r(z)] for x, z in p] for p in g["paths"]],
        "buildings": buildings,
        "landmarks": draft.default_landmarks(),
        # Illustrated campus map, fitted to OSM: pixel (u,v) -> (x, -z) = matrix(a b c d e f).
        "illustrated": {"w": 1156, "h": 912, "m": [-0.0326, 0.4747, -0.4634, -0.021, 226.68, -81.90]},
    }
    with open(OUT, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(data, fh, separators=(",", ":"))
    print(f"Wrote {OUT}: {len(buildings)} buildings, {len(data['paths'])} paths, {len(data['landmarks'])} landmarks")


if __name__ == "__main__":
    main()
