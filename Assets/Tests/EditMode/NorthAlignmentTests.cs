using NUnit.Framework;
using UnityEngine;
using CampusNav.Navigation;

namespace CampusNav.EditorTools.Tests
{
    public class NorthAlignmentTests
    {
        [Test]
        public void MagneticField_AlongWorldX_MeansWorldZFacesWest()
        {
            // North (the field's horizontal part) lies along AR +X, i.e. 90 deg
            // clockwise of +Z, so +Z itself has a compass bearing of 270.
            Assert.IsTrue(NorthAlignment.TryOffsetFromMagneticField(new Vector3(40f, -10f, 0f), 0f, out float offset));
            Assert.AreEqual(270f, offset, 0.01f);

            var a = new NorthAlignment();
            a.AddCompassSample(offset, 1f);
            // A place due north should be drawn along +X (world yaw 90).
            Assert.AreEqual(90f, a.WorldYawForBearing(0f), 0.01f);
        }

        [Test]
        public void MagneticField_AppliesDeclination()
        {
            Assert.IsTrue(NorthAlignment.TryOffsetFromMagneticField(new Vector3(0f, -30f, 40f), -1.5f, out float offset));
            Assert.AreEqual(358.5f, offset, 0.01f);
        }

        [Test]
        public void MagneticField_TooWeakHorizontally_IsRejected()
        {
            Assert.IsFalse(NorthAlignment.TryOffsetFromMagneticField(new Vector3(1f, -45f, 1f), 0f, out _));
        }

        [Test]
        public void Motion_GpsNorthWhileArMovesAlongX_GivesOffset270()
        {
            Assert.IsTrue(NorthAlignment.TryOffsetFromMotion(new Vector2(0f, 12f), new Vector2(11f, 0f), 10f, out float offset));
            Assert.AreEqual(270f, offset, 0.01f);
        }

        [Test]
        public void Motion_TooShortOrInconsistent_IsRejected()
        {
            Assert.IsFalse(NorthAlignment.TryOffsetFromMotion(new Vector2(0f, 5f), new Vector2(5f, 0f), 10f, out _));
            Assert.IsFalse(NorthAlignment.TryOffsetFromMotion(new Vector2(0f, 40f), new Vector2(11f, 0f), 10f, out _));
        }

        [Test]
        public void FirstMotionSample_OverridesCompass_ThenCompassBarelyMovesIt()
        {
            var a = new NorthAlignment();
            a.AddCompassSample(10f, 1f);
            Assert.AreEqual(10f, a.OffsetDegrees, 0.01f);

            a.AddMotionSample(30f, 0.2f);
            Assert.AreEqual(30f, a.OffsetDegrees, 0.01f);

            a.AddCompassSample(10f, 0.1f); // a biased compass for one frame
            Assert.AreEqual(30f, a.OffsetDegrees, 0.1f);
        }

        [Test]
        public void Blending_WrapsAroundNorth()
        {
            var a = new NorthAlignment();
            a.AddCompassSample(350f, 1f);
            a.AddMotionSample(10f, 1f);
            a.AddMotionSample(350f, 0.5f);
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, a.OffsetDegrees), 0.01f);
        }

        [Test]
        public void ArrowMesh_IsBuilt()
        {
            Mesh m = ArGuidanceArrow.BuildArrowMesh(Color.cyan, Color.blue);
            Assert.AreEqual(7 * 2 + 7 * 4, m.vertexCount);
            Assert.AreEqual((3 + 3 + 7 * 2) * 3, m.triangles.Length);
            Assert.AreEqual(0.3f, m.bounds.max.z, 1e-4f, "arrow should point along +Z");
            Object.DestroyImmediate(m);
        }
    }
}
