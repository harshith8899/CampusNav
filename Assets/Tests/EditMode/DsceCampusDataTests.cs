using System.IO;
using NUnit.Framework;
using UnityEngine;
using CampusNav.Data;
using CampusNav.Minimap;
using CampusNav.Pathfinding;
using CampusNav.Search;

namespace CampusNav.EditorTools.Tests
{
    /// <summary>
    /// Checks the bundled DSCE draft data (tools/data/build_draft_geojson.py →
    /// converter) is usable: blocks are searchable and reachable from the
    /// Main Gate along footpaths, and the map has an outline.
    /// </summary>
    public class DsceCampusDataTests
    {
        private static CampusData Load()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "dsce_campus.json");
            Assert.IsTrue(File.Exists(path), "Missing " + path);
            return JsonUtility.FromJson<CampusData>(File.ReadAllText(path));
        }

        [Test]
        public void EveryBlock_IsSearchable_AndReachableFromMainGate()
        {
            CampusData campus = Load();
            var index = new WaypointIndex(campus);
            var search = new PlaceSearchIndex(campus, index);
            var pathfinder = new AStarPathfinder(new MapGraph(campus, index));

            Assert.GreaterOrEqual(campus.buildings.Count, 30);
            Assert.GreaterOrEqual(campus.boundary.Count, 3, "campus outline missing");
            string gate = search.Search("main gate")[0].WaypointId;

            foreach (var b in campus.buildings)
            {
                Assert.IsNotEmpty(b.entranceWaypointId, b.name + " has no entrance");
                Assert.IsTrue(search.Search(b.name).Exists(r => r.WaypointId == b.entranceWaypointId), b.name + " not searchable");
                var path = pathfinder.FindPath(gate, b.entranceWaypointId);
                Assert.IsNotNull(path, "No footpath route from Main Gate to " + b.name);
            }
        }

        [Test]
        public void MapMeshes_PolygonAndHitTest()
        {
            var square = new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 10), new Vector2(0, 10) };
            Mesh m = MapMeshes.Polygon(square, 0f, Color.white);
            Assert.AreEqual(4, m.vertexCount);
            Assert.AreEqual(6, m.triangles.Length);
            Assert.IsTrue(MapMeshes.Contains(square, new Vector2(5, 5)));
            Assert.IsFalse(MapMeshes.Contains(square, new Vector2(15, 5)));
            Assert.AreEqual("9", CampusMap2D.ShortName("Block 9"));
            Assert.AreEqual("B17", CampusMap2D.ShortName("Building B17"));
            Object.DestroyImmediate(m);
        }
    }
}
