"""Tests for geojson_to_campus. Run: python -m unittest discover -s tools/converter"""
import heapq
import json
import math
import os
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(__file__))
import geojson_to_campus as conv  # noqa: E402

O_LAT, O_LON = conv.DEFAULT_ORIGIN
M_PER_DEG_LAT = math.radians(1) * conv.EARTH_RADIUS_M
M_PER_DEG_LON = M_PER_DEG_LAT * math.cos(math.radians(O_LAT))


def ll(x, z):
    """Local meters -> [lon, lat], so tests can be written in meters."""
    return [O_LON + x / M_PER_DEG_LON, O_LAT + z / M_PER_DEG_LAT]


def line(*pts):
    return {"type": "Feature", "properties": {"highway": "footway"},
            "geometry": {"type": "LineString", "coordinates": [ll(x, z) for x, z in pts]}}


def building(name, ring, entrance=None, aliases=(), levels=3):
    coords = [ll(x, z) for x, z in ring] + [ll(*ring[0])]
    return {"type": "Feature",
            "properties": {"name": name, "aliases": list(aliases), "levels": levels,
                           "entrance": ll(*entrance) if entrance else None},
            "geometry": {"type": "Polygon", "coordinates": [coords]}}


def landmark(name, x, z, aliases=()):
    return {"type": "Feature", "properties": {"kind": "landmark", "name": name, "aliases": list(aliases)},
            "geometry": {"type": "Point", "coordinates": ll(x, z)}}


def fc(*features):
    return {"type": "FeatureCollection", "features": list(features)}


def route(campus, start, goal):
    """Dijkstra over the output graph; returns the id path or None."""
    pos = {w["id"]: (w["x"], w["z"]) for w in campus["waypoints"]}
    adj = {k: [] for k in pos}
    for e in campus["edges"]:
        adj[e["fromId"]].append(e["toId"])
        adj[e["toId"]].append(e["fromId"])
    dist, prev, heap = {start: 0.0}, {}, [(0.0, start)]
    while heap:
        d, n = heapq.heappop(heap)
        if n == goal:
            out = [n]
            while n in prev:
                n = prev[n]
                out.append(n)
            return out[::-1]
        for m in adj[n]:
            nd = d + math.dist(pos[n], pos[m])
            if nd < dist.get(m, math.inf):
                dist[m], prev[m] = nd, n
                heapq.heappush(heap, (nd, m))
    return None


def wp(campus, x, z, tol=0.05):
    found = [w for w in campus["waypoints"] if abs(w["x"] - x) < tol and abs(w["z"] - z) < tol]
    return found[0] if found else None


class ProjectionTests(unittest.TestCase):
    def test_matches_unity_geoconverter(self):
        # 0.001 deg of latitude = 0.001 * pi/180 * 6371000 m = 111.19 m north.
        x, z = conv.to_local(O_LAT + 0.001, O_LON, O_LAT, O_LON)
        self.assertAlmostEqual(z, 111.195, places=2)
        self.assertAlmostEqual(x, 0.0, places=6)

    def test_round_trip(self):
        lat, lon = conv.to_latlon(123.4, -56.7, O_LAT, O_LON)
        x, z = conv.to_local(lat, lon, O_LAT, O_LON)
        self.assertAlmostEqual(x, 123.4, places=4)
        self.assertAlmostEqual(z, -56.7, places=4)


class GraphTests(unittest.TestCase):
    def test_crossing_paths_get_a_junction(self):
        campus, _ = conv.convert(fc(line((-10, 0), (10, 0)), line((0, -10), (0, 10))))
        mid = wp(campus, 0, 0)
        self.assertIsNotNone(mid, "expected a node where the paths cross")
        self.assertEqual(4, sum(mid["id"] in (e["fromId"], e["toId"]) for e in campus["edges"]))
        self.assertIsNotNone(route(campus, wp(campus, -10, 0)["id"], wp(campus, 0, 10)["id"]))

    def test_path_ending_on_another_path_is_joined(self):
        # T-junction: the second path stops 0.8 m short of the first.
        campus, _ = conv.convert(fc(line((-10, 0), (10, 0)), line((0, 20), (0, 0.8))))
        self.assertIsNotNone(route(campus, wp(campus, -10, 0)["id"], wp(campus, 0, 20)["id"]))

    def test_nearby_vertices_merge(self):
        campus, _ = conv.convert(fc(line((0, 0), (10, 0)), line((10.4, 0.3), (20, 0))))
        self.assertEqual(3, len(campus["waypoints"]))
        self.assertIsNotNone(route(campus, wp(campus, 0, 0)["id"], wp(campus, 20, 0)["id"]))

    def test_join_gaps_links_a_near_piece_only(self):
        f = fc(line((0, 0), (10, 0)), line((15, 0), (25, 0)), line((0, 100), (5, 100)))
        campus, warnings = conv.convert(f, join_gap_m=8)
        self.assertIsNotNone(route(campus, wp(campus, 0, 0)["id"], wp(campus, 25, 0)["id"]))
        self.assertIsNone(route(campus, wp(campus, 0, 0)["id"], wp(campus, 5, 100)["id"]))
        self.assertTrue(any("Joined 1" in w for w in warnings), warnings)

    def test_disconnected_piece_is_reported(self):
        _, warnings = conv.convert(fc(line((0, 0), (10, 0)), line((0, 50), (10, 50)), line((0, 100), (5, 100))))
        self.assertTrue(any("not connected to the main" in w for w in warnings), warnings)


class BuildingTests(unittest.TestCase):
    def setUp(self):
        self.campus, self.warnings = conv.convert(fc(
            line((-50, 0), (50, 0)),
            building("CSE Block", [(10, 10), (30, 10), (30, 30), (10, 30)], entrance=(20, 10),
                     aliases=["CSE", "Computer Science"], levels=4),
            building("Old Shed", [(-30, 10), (-20, 10), (-20, 20), (-30, 20)]),
            landmark("Main Gate", -40, -6, aliases=["Gate 1"]),
        ))
        self.by_name = {b["name"]: b for b in self.campus["buildings"]}

    def test_building_fields(self):
        b = self.by_name["CSE Block"]
        self.assertEqual("B_CSE_BLOCK", b["id"])
        self.assertEqual(["CSE", "Computer Science"], b["aliases"])
        self.assertEqual(4, b["floors"])
        self.assertAlmostEqual(12.8, b["height"])
        self.assertEqual(4, len(b["footprint"]), "closing vertex should be dropped")

    def test_entrance_is_connected_to_the_path(self):
        ent_id = self.by_name["CSE Block"]["entranceWaypointId"]
        self.assertEqual("ENT_CSE_BLOCK", ent_id)
        ent = next(w for w in self.campus["waypoints"] if w["id"] == ent_id)
        self.assertEqual(conv.ENTRANCE, ent["type"])
        # The entrance sits 10 m off the path; a split node is added at (20, 0).
        self.assertIsNotNone(wp(self.campus, 20, 0))
        self.assertIsNotNone(route(self.campus, wp(self.campus, -50, 0)["id"], ent_id))

    def test_building_without_entrance_is_flagged(self):
        self.assertEqual("", self.by_name["Old Shed"]["entranceWaypointId"])
        self.assertTrue(any("Old Shed" in w and "no entrance" in w for w in self.warnings))

    def test_landmark_fields_and_route(self):
        gate = next(w for w in self.campus["waypoints"] if w["type"] == conv.LANDMARK)
        self.assertEqual(("LM_MAIN_GATE", "Main Gate", ["Gate 1"]), (gate["id"], gate["name"], gate["aliases"]))
        self.assertIsNotNone(route(self.campus, gate["id"], "ENT_CSE_BLOCK"))

    def test_far_entrance_is_flagged(self):
        _, warnings = conv.convert(fc(line((0, 0), (10, 0)),
                                      building("Far Hall", [(0, 90), (10, 90), (10, 100), (0, 100)], entrance=(5, 90))))
        self.assertTrue(any("Far Hall" in w and "m away" in w for w in warnings), warnings)


class BoundaryTests(unittest.TestCase):
    def test_boundary_polygon_is_kept_and_not_a_building(self):
        ring = [ll(x, z) for x, z in [(-50, -50), (50, -50), (50, 50), (-50, 50), (-50, -50)]]
        b = {"type": "Feature", "properties": {"kind": "boundary"}, "geometry": {"type": "Polygon", "coordinates": [ring]}}
        campus, _ = conv.convert(fc(line((0, 0), (10, 0)), b))
        self.assertEqual([], campus["buildings"])
        self.assertEqual(4, len(campus["boundary"]))
        self.assertAlmostEqual(-50, campus["boundary"][0]["x"], places=1)


class OutputShapeTests(unittest.TestCase):
    def test_keys_match_unity_mapdata(self):
        campus, _ = conv.convert(fc(line((0, 0), (10, 0)),
                                    building("Library", [(0, 5), (5, 5), (5, 10), (0, 10)], entrance=(2, 5)),
                                    landmark("Canteen", 10, 2)))
        self.assertEqual({"campusName", "originLat", "originLon", "buildings", "waypoints", "edges", "boundary"}, set(campus))
        self.assertEqual({"id", "name", "aliases", "entranceWaypointId", "footprint", "floors", "height"},
                         set(campus["buildings"][0]))
        self.assertEqual({"x", "z"}, set(campus["buildings"][0]["footprint"][0]))
        self.assertEqual({"id", "x", "z", "hasGps", "lat", "lon", "type", "name", "aliases"},
                         set(campus["waypoints"][0]))
        self.assertEqual({"fromId", "toId", "costOverride", "bidirectional"}, set(campus["edges"][0]))
        ids = [w["id"] for w in campus["waypoints"]]
        self.assertEqual(len(ids), len(set(ids)), "waypoint ids must be unique")
        known = set(ids)
        self.assertTrue(all(e["fromId"] in known and e["toId"] in known for e in campus["edges"]))

    def test_cli_writes_file_and_strict_fails_on_warnings(self):
        with tempfile.TemporaryDirectory() as tmp:
            src, out = os.path.join(tmp, "in.geojson"), os.path.join(tmp, "out.json")
            with open(src, "w", encoding="utf-8") as fh:
                json.dump(fc(line((0, 0), (10, 0)), building("Shed", [(0, 5), (5, 5), (5, 9), (0, 9)])), fh)
            script = os.path.join(os.path.dirname(__file__), "geojson_to_campus.py")
            ok = subprocess.run([sys.executable, "-I", script, src, "-o", out], capture_output=True, text=True)
            self.assertEqual(0, ok.returncode, ok.stderr)
            with open(out, encoding="utf-8") as fh:
                self.assertEqual("Shed", json.load(fh)["buildings"][0]["name"])
            strict = subprocess.run([sys.executable, "-I", script, src, "-o", out, "--strict"], capture_output=True, text=True)
            self.assertEqual(1, strict.returncode)


if __name__ == "__main__":
    unittest.main()
