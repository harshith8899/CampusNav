using System.Collections.Generic;
using NUnit.Framework;
using CampusNav.Data;
using CampusNav.Pathfinding;

namespace CampusNav.EditorTools.Tests
{
    public class AStarPathfinderTests
    {
        private static AStarPathfinder BuildPathfinder()
        {
            CampusData campus = new LocalJsonMapDataProvider("sample_campus.json").GetCampusData();
            var index = new WaypointIndex(campus);
            return new AStarPathfinder(new MapGraph(campus, index));
        }

        [Test]
        public void FindPath_MainGateToLibrary_FollowsFootpaths()
        {
            List<string> path = BuildPathfinder().FindPath("GATE_MAIN", "LIB_ENTRANCE");

            CollectionAssert.AreEqual(new[] { "GATE_MAIN", "PATH_J1", "PATH_J2", "LIB_ENTRANCE" }, path);
        }

        [Test]
        public void FindPath_MainGateToCse_TakesShorterRouteNotDetour()
        {
            // Via PATH_J2: 40 + 40 + 40 = 120 m. Via PATH_J3: 40 + 50 + 41.2 = 131.2 m.
            List<string> path = BuildPathfinder().FindPath("GATE_MAIN", "CSE_ENTRANCE");

            CollectionAssert.AreEqual(new[] { "GATE_MAIN", "PATH_J1", "PATH_J2", "CSE_ENTRANCE" }, path);
        }

        [Test]
        public void FindPath_UnknownDestination_ReturnsNull()
        {
            Assert.IsNull(BuildPathfinder().FindPath("GATE_MAIN", "NO_SUCH_PLACE"));
        }
    }
}
