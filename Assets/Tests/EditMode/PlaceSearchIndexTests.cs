using System.Linq;
using NUnit.Framework;
using CampusNav.Data;
using CampusNav.Search;

namespace CampusNav.EditorTools.Tests
{
    public class PlaceSearchIndexTests
    {
        private static PlaceSearchIndex BuildIndex()
        {
            CampusData campus = new LocalJsonMapDataProvider("sample_campus.json").GetCampusData();
            return new PlaceSearchIndex(campus, new WaypointIndex(campus));
        }

        [Test]
        public void Search_PartialName_FindsBuildingEntrance()
        {
            var results = BuildIndex().Search("lib");

            Assert.AreEqual(1, results.Count);
            Assert.AreEqual("Central Library", results[0].DisplayName);
            Assert.AreEqual("LIB_ENTRANCE", results[0].WaypointId);
            Assert.AreEqual("BLDG_LIB", results[0].BuildingId);
        }

        [Test]
        public void Search_Alias_FindsBuilding()
        {
            var results = BuildIndex().Search("computer science");

            CollectionAssert.AreEqual(new[] { "CSE_ENTRANCE" }, results.Select(r => r.WaypointId));
        }

        [Test]
        public void Search_Landmark_FindsWaypointByNameAndAlias()
        {
            var index = BuildIndex();

            CollectionAssert.AreEqual(new[] { "GATE_MAIN" }, index.Search("main gate").Select(r => r.WaypointId));
            CollectionAssert.AreEqual(new[] { "CANTEEN" }, index.Search("cafeteria").Select(r => r.WaypointId));
            Assert.IsNull(index.Search("gate").Single().BuildingId, "Landmarks have no building.");
        }

        [Test]
        public void Search_EmptyQuery_ReturnsEveryPlaceAlphabetically()
        {
            var names = BuildIndex().Search("").Select(r => r.DisplayName);

            CollectionAssert.AreEqual(new[] { "Canteen", "Central Library", "CSE Block", "Main Gate" }, names);
        }

        [Test]
        public void Search_PrefixMatchesComeFirst()
        {
            // "m" starts "Main Gate" but only appears inside CSE Block's alias
            // "computer science". Alphabetical order alone would put CSE Block first.
            var names = BuildIndex().Search("m").Select(r => r.DisplayName);

            CollectionAssert.AreEqual(new[] { "Main Gate", "CSE Block" }, names);
        }
    }
}
