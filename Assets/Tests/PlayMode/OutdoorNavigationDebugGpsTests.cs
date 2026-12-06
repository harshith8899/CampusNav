#if UNITY_EDITOR
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using CampusNav.Navigation;

namespace CampusNav.PlayModeTests
{
    /// <summary>
    /// Exercises outdoor GPS navigation end-to-end using
    /// GpsCompassNavigator's Editor-only debug override
    /// (GpsCompassNavigator.DebugApplyOverride), since real Input.location
    /// readings aren't available in the Editor. Wrapped in UNITY_EDITOR, like
    /// the API it exercises, so this assembly can stay a normal
    /// (non-Editor-restricted) PlayMode test assembly — required for Unity's
    /// Test Runner to categorize it as PlayMode at all — while still
    /// compiling safely if it were ever pulled into an on-device Play Mode
    /// player test build, where DebugApplyOverride doesn't exist.
    /// </summary>
    public class OutdoorNavigationDebugGpsTests
    {
        private GameObject _root;
        private NavigationModeController _controller;
        private GpsCompassNavigator _gpsNavigator;
        private OutdoorArrowUI _outdoorArrow;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("TestNavigationRoot");
            _root.SetActive(false); // defer Awake/OnEnable until fully wired

            _gpsNavigator = _root.AddComponent<GpsCompassNavigator>();

            var arrowGo = new GameObject("TestArrow", typeof(RectTransform));
            arrowGo.transform.SetParent(_root.transform);
            _outdoorArrow = arrowGo.AddComponent<OutdoorArrowUI>();
            SetPrivateField(_outdoorArrow, "_arrowRectTransform", arrowGo.GetComponent<RectTransform>());
            SetPrivateField(_outdoorArrow, "_navigator", _gpsNavigator);

            _controller = _root.AddComponent<NavigationModeController>();
            SetPrivateField(_controller, "_gpsNavigator", _gpsNavigator);
            SetPrivateField(_controller, "_outdoorArrow", _outdoorArrow);

            _root.SetActive(true);

            // Fake a GPS fix right at GATE_MAIN (sample_campus.json),
            // deterministically, instead of relying on real Input.location.
            _gpsNavigator.DebugApplyOverride(new Vector2(0f, -80f), headingDegrees: 0f, accuracyMeters: 5f);
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.Destroy(_root);
        }

        [Test]
        public void NavigateTo_FromFakeGpsFix_PointsArrowAtNextWaypointLocalPosition()
        {
            bool started = _controller.NavigateTo("LIB_ENTRANCE");

            Assert.IsTrue(started, "NavigateTo should find a path from the faked GPS fix to LIB_ENTRANCE.");
            Assert.IsTrue(_outdoorArrow.HasTarget, "OutdoorArrowUI should have a target after NavigateTo.");

            // Path is GATE_MAIN -> PATH_J1 -> PATH_J2 -> LIB_ENTRANCE. The user
            // stands at GATE_MAIN, so the arrow must point at the next
            // waypoint still ahead, PATH_J1 (x=0, z=-40) — not skip past it.
            Assert.AreEqual(new Vector2(0f, -40f), _outdoorArrow.TargetLocalPosition);
            CollectionAssert.AreEqual(new[] { "GATE_MAIN", "PATH_J1", "PATH_J2", "LIB_ENTRANCE" }, _controller.CurrentPath);
        }

        [Test]
        public void WalkingIntoArrivalRadius_AdvancesArrowToFollowingWaypoint()
        {
            _controller.NavigateTo("LIB_ENTRANCE");

            // Walk to within the 2.5 m arrival radius of PATH_J1.
            _gpsNavigator.DebugApplyOverride(new Vector2(0f, -41f), headingDegrees: 0f, accuracyMeters: 5f);

            Assert.AreEqual(1, _controller.CurrentPathIndex, "Reaching PATH_J1 should advance the route.");
            Assert.AreEqual(new Vector2(0f, 0f), _outdoorArrow.TargetLocalPosition, "Arrow should now point at PATH_J2.");
        }

        [Test]
        public void PlaceWithNoFootpath_IsGuidedDirectly_AndArrivalIsRaised()
        {
            // A saved spot 30 m east of the gate, not on any footpath.
            var (lat, lon) = CampusNav.Utils.GeoConverter.LocalToLatLon(30f, -80f,
                _controller.Campus.originLat, _controller.Campus.originLon);
            Assert.IsNotNull(_controller.AddPlace("SPOT_1", "Saved spot 1", lat, lon));
            Assert.IsTrue(_controller.SearchIndex.Search("saved").Exists(r => r.WaypointId == "SPOT_1"));

            int arrivals = 0;
            _controller.OnArrived += () => arrivals++;

            Assert.IsTrue(_controller.NavigateTo("SPOT_1"));
            Assert.IsTrue(_controller.IsDirect);
            Assert.IsTrue(_controller.TryGetCurrentTarget(out Vector2 target));
            Assert.AreEqual(30f, target.x, 0.01f);
            Assert.AreEqual(-80f, target.y, 0.01f);
            Assert.AreEqual(30f, _controller.DistanceToDestinationMeters, 0.05f);

            // 6 m short is inside the 8 m destination radius (GPS is only ~5 m good).
            _gpsNavigator.DebugApplyOverride(new Vector2(24f, -80f), headingDegrees: 0f, accuracyMeters: 5f);

            Assert.IsTrue(_controller.HasArrived);
            Assert.AreEqual(1, arrivals);
            Assert.IsFalse(_controller.TryGetCurrentTarget(out _));
            Assert.IsFalse(_outdoorArrow.HasTarget);
        }

        [Test]
        public void NavigateTo_UnknownPlace_ReturnsFalse()
        {
            Assert.IsFalse(_controller.NavigateTo("NOPE"));
            Assert.IsFalse(_controller.IsNavigating);
        }

        [Test]
        public void DebugApplyOverride_WhenRealLocationServiceUnavailable_StillMakesIsReadyTrue()
        {
            // SetUp already let the real location service attempt run first
            // (it fails on this desktop, with no GPS hardware — exactly the
            // "location services are disabled by the user/OS" case) and only
            // then applied the debug override. IsReady must still end up
            // true, driven purely by the faked reading, or nothing gated on
            // it (OutdoorArrowUI included) would ever respond in the Editor.
            Assert.IsTrue(_gpsNavigator.ServiceFailedToStart, "Expected the real location service to have failed to start in this Editor environment.");
            Assert.IsTrue(_gpsNavigator.IsReady, "IsReady should be true from the debug override even though the real GPS service failed to start.");
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Expected private field '{fieldName}' on {target.GetType().Name}.");
            field.SetValue(target, value);
        }
    }
}
#endif
