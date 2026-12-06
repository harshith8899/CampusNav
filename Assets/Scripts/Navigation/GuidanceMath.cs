using UnityEngine;

namespace CampusNav.Navigation
{
    /// <summary>
    /// Small, pure helpers for turning positions into guidance: compass
    /// bearings, turn instructions and distance text. All bearings are in
    /// degrees, 0 = north, clockwise, in the shared local XZ space
    /// (x = east, z = north).
    /// </summary>
    public static class GuidanceMath
    {
        /// <summary>Bearing from one local point to another, 0..360.</summary>
        public static float BearingDegrees(Vector2 from, Vector2 to)
        {
            Vector2 d = to - from;
            return Normalize360(Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg);
        }

        public static float Normalize360(float degrees)
        {
            float a = degrees % 360f;
            return a < 0f ? a + 360f : a;
        }

        /// <summary>
        /// A short instruction for a target that is <paramref name="relativeDegrees"/>
        /// to the right (positive) or left (negative) of where the user faces.
        /// </summary>
        public static string TurnInstruction(float relativeDegrees)
        {
            float r = Mathf.DeltaAngle(0f, relativeDegrees);
            float a = Mathf.Abs(r);
            string side = r > 0f ? "right" : "left";
            if (a <= 20f) return "Go straight";
            if (a <= 60f) return "Bear " + side;
            if (a <= 140f) return "Turn " + side;
            return "Turn around";
        }

        /// <summary>"8 m", "45 m", "120 m", "1.2 km". Rounded to what GPS can honestly tell.</summary>
        public static string FormatDistance(float meters)
        {
            if (meters < 0f) meters = 0f;
            if (meters >= 1000f) return (meters / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km";
            if (meters >= 100f) return (Mathf.Round(meters / 10f) * 10f).ToString("0") + " m";
            if (meters >= 20f) return (Mathf.Round(meters / 5f) * 5f).ToString("0") + " m";
            return Mathf.Round(meters).ToString("0") + " m";
        }
    }
}
