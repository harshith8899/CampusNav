using NUnit.Framework;
using CampusNav.Data;

namespace CampusNav.EditorTools.Tests
{
    public class LocalJsonMapDataProviderTests
    {
        [Test]
        public void GetCampusData_ParsesSampleCampusJson_WithExpectedCounts()
        {
            var provider = new LocalJsonMapDataProvider("sample_campus.json");

            CampusData campus = provider.GetCampusData();

            Assert.IsNotNull(campus, "sample_campus.json failed to parse.");
            Assert.AreEqual("Sample Campus", campus.campusName);
            Assert.AreEqual(2, campus.buildings.Count, "Unexpected building count.");
            Assert.AreEqual(7, campus.waypoints.Count, "Unexpected waypoint count.");
            Assert.AreEqual(7, campus.edges.Count, "Unexpected edge count.");
        }

        [Test]
        public void GetCampusData_ParsesV2Fields()
        {
            CampusData campus = new LocalJsonMapDataProvider("sample_campus.json").GetCampusData();

            BuildingData library = campus.buildings.Find(b => b.id == "BLDG_LIB");
            Assert.IsNotNull(library);
            CollectionAssert.AreEqual(new[] { "Library", "Lib" }, library.aliases);
            Assert.AreEqual(3, library.floors);
            Assert.AreEqual(9.6f, library.height, 0.001f);
            Assert.AreEqual(4, library.footprint.Count);

            WaypointData gate = campus.waypoints.Find(w => w.id == "GATE_MAIN");
            Assert.AreEqual(WaypointType.Landmark, gate.type);
            Assert.AreEqual("Main Gate", gate.name);

            Assert.AreEqual(WaypointType.Entrance, campus.waypoints.Find(w => w.id == "LIB_ENTRANCE").type);
            Assert.AreEqual(WaypointType.PathNode, campus.waypoints.Find(w => w.id == "PATH_J1").type);
        }
    }
}
