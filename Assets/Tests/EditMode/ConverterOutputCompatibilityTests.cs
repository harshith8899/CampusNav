using System.IO;
using NUnit.Framework;
using UnityEngine;
using CampusNav.Data;
using CampusNav.Pathfinding;
using CampusNav.Search;

namespace CampusNav.EditorTools.Tests
{
    /// <summary>
    /// Guards the contract between tools/converter/geojson_to_campus.py and
    /// MapData.cs: a file the converter wrote must load through JsonUtility
    /// and work with the real index, search and pathfinder. If either side's
    /// field names change, this fails. Regenerate the fixture with:
    ///   python tools/converter/geojson_to_campus.py tools/converter/testdata/sample_export.geojson
    ///     -o tools/converter/testdata/sample_export_campus.json --name "Converter Fixture"
    /// </summary>
    public class ConverterOutputCompatibilityTests
    {
        private const string FixturePath = "tools/converter/testdata/sample_export_campus.json";

        private static CampusData Load()
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), FixturePath);
            Assert.IsTrue(File.Exists(path), $"Missing converter fixture at {path}.");
            return JsonUtility.FromJson<CampusData>(File.ReadAllText(path));
        }

        [Test]
        public void ConverterOutput_ParsesIntoMapData()
        {
            CampusData campus = Load();

            Assert.AreEqual("Converter Fixture", campus.campusName);
            Assert.AreEqual(2, campus.buildings.Count);
            Assert.AreEqual(9, campus.waypoints.Count);
            Assert.AreEqual(8, campus.edges.Count);

            BuildingData cse = campus.buildings.Find(b => b.id == "B_CSE_BLOCK");
            Assert.AreEqual("ENT_CSE_BLOCK", cse.entranceWaypointId);
            CollectionAssert.AreEqual(new[] { "CSE", "Computer Science" }, cse.aliases);
            Assert.AreEqual(4, cse.floors);
            Assert.AreEqual(12.8f, cse.height, 0.001f);

            WaypointData gate = campus.waypoints.Find(w => w.id == "LM_MAIN_GATE");
            Assert.AreEqual(WaypointType.Landmark, gate.type);
            Assert.IsTrue(gate.hasGps);
        }

        [Test]
        public void ConverterOutput_SearchAndRouteWork()
        {
            CampusData campus = Load();
            var index = new WaypointIndex(campus);
            var search = new PlaceSearchIndex(campus, index);
            var pathfinder = new AStarPathfinder(new MapGraph(campus, index));

            var library = search.Search("lib");
            Assert.AreEqual(1, library.Count);
            Assert.AreEqual("ENT_CENTRAL_LIBRARY", library[0].WaypointId);

            string gateId = search.Search("gate 1")[0].WaypointId;
            var path = pathfinder.FindPath(gateId, library[0].WaypointId);

            CollectionAssert.AreEqual(
                new[] { "LM_MAIN_GATE", "P0001", "P0002", "P0004", "P0005", "ENT_CENTRAL_LIBRARY" }, path);
        }
    }
}
