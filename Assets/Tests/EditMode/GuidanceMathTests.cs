using NUnit.Framework;
using UnityEngine;
using CampusNav.Navigation;

namespace CampusNav.EditorTools.Tests
{
    public class GuidanceMathTests
    {
        [TestCase(0f, 10f, 0f)]    // north
        [TestCase(10f, 0f, 90f)]   // east
        [TestCase(0f, -10f, 180f)] // south
        [TestCase(-10f, 0f, 270f)] // west
        [TestCase(10f, 10f, 45f)]
        public void Bearing_UsesCompassConvention(float dx, float dz, float expected)
        {
            Assert.AreEqual(expected, GuidanceMath.BearingDegrees(new Vector2(5f, 5f), new Vector2(5f + dx, 5f + dz)), 0.01f);
        }

        [TestCase(0f, "Go straight")]
        [TestCase(-15f, "Go straight")]
        [TestCase(45f, "Bear right")]
        [TestCase(-90f, "Turn left")]
        [TestCase(170f, "Turn around")]
        [TestCase(350f, "Go straight")] // wraps to -10
        public void TurnInstruction(float relative, string expected)
        {
            Assert.AreEqual(expected, GuidanceMath.TurnInstruction(relative));
        }

        [TestCase(7.4f, "7 m")]
        [TestCase(43f, "45 m")]
        [TestCase(123f, "120 m")]
        [TestCase(1234f, "1.2 km")]
        public void FormatDistance(float meters, string expected)
        {
            Assert.AreEqual(expected, GuidanceMath.FormatDistance(meters));
        }
    }
}
