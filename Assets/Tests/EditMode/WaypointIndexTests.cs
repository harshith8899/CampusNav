using NUnit.Framework;
using CampusNav.Data;

namespace CampusNav.EditorTools.Tests
{
    public class WaypointIndexTests
    {
        [Test]
        public void Index_ContainsEveryWaypointId_ExactlyOnce()
        {
            CampusData campus = new LocalJsonMapDataProvider("sample_campus.json").GetCampusData();

            var index = new WaypointIndex(campus);

            // A duplicate id in the source would be dropped, so equal counts
            // prove every id is both present and unique.
            Assert.AreEqual(campus.waypoints.Count, index.All.Count, "Index size does not match the raw waypoint count — duplicate or missing id.");
            foreach (var wp in campus.waypoints)
            {
                Assert.IsTrue(index.TryGetById(wp.id, out var found), $"Waypoint id '{wp.id}' is missing from the index.");
                Assert.AreSame(wp, found);
            }
        }

        [Test]
        public void Index_DropsDuplicateIds_KeepingTheFirst()
        {
            var first = new WaypointData { id = "A", x = 1f };
            var duplicate = new WaypointData { id = "A", x = 2f };
            var campus = new CampusData();
            campus.waypoints.Add(first);
            campus.waypoints.Add(duplicate);

            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("duplicate waypoint id 'A'"));
            var index = new WaypointIndex(campus);

            Assert.AreEqual(1, index.All.Count);
            Assert.AreSame(first, index.GetById("A"));
        }
    }
}
