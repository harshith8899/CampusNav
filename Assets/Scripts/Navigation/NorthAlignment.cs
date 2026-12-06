using UnityEngine;

namespace CampusNav.Navigation
{
    /// <summary>
    /// Works out which compass direction the AR world's +Z axis points at.
    ///
    /// ARCore tracks the phone in its own world, whose +Z is wherever the
    /// camera faced when the session started, not north. To aim an arrow at
    /// a GPS place we need the offset between the two:
    ///   compass bearing = AR world yaw + OffsetDegrees.
    ///
    /// Two kinds of samples feed it:
    /// - Compass: the magnetometer vector, rotated into the AR world with the
    ///   tracked camera pose. Works in any phone orientation but is biased
    ///   near steel and cars, so it is blended in slowly.
    /// - Motion: after walking ~10 m, the GPS track's bearing compared with
    ///   the AR camera's own displacement. Immune to magnetic interference,
    ///   so it counts for much more, and once it has arrived compass samples
    ///   barely move the estimate.
    /// </summary>
    public class NorthAlignment
    {
        public bool HasEstimate { get; private set; }

        /// <summary>Compass bearing of the AR world's +Z axis, 0..360.</summary>
        public float OffsetDegrees { get; private set; }

        public int MotionSampleCount { get; private set; }

        /// <summary>Time constant (s) for compass blending before/after any motion sample.</summary>
        public float CompassTimeConstant = 1.5f;
        public float CompassTimeConstantAfterMotion = 30f;

        public void Reset()
        {
            HasEstimate = false;
            OffsetDegrees = 0f;
            MotionSampleCount = 0;
        }

        public void AddCompassSample(float offsetDegrees, float deltaTime)
        {
            float tau = MotionSampleCount > 0 ? CompassTimeConstantAfterMotion : CompassTimeConstant;
            Blend(offsetDegrees, 1f - Mathf.Exp(-Mathf.Max(0f, deltaTime) / Mathf.Max(0.01f, tau)));
        }

        /// <param name="weight">0..1; how far to move toward this sample.</param>
        public void AddMotionSample(float offsetDegrees, float weight)
        {
            // The first motion sample replaces a compass-only guess outright.
            if (MotionSampleCount == 0) weight = 1f;
            Blend(offsetDegrees, weight);
            MotionSampleCount++;
        }

        /// <summary>AR world yaw (degrees about +Y) that points at a compass bearing.</summary>
        public float WorldYawForBearing(float bearingDegrees) =>
            GuidanceMath.Normalize360(bearingDegrees - OffsetDegrees);

        /// <summary>Compass bearing of a direction given as an AR world yaw.</summary>
        public float BearingForWorldYaw(float worldYawDegrees) =>
            GuidanceMath.Normalize360(worldYawDegrees + OffsetDegrees);

        private void Blend(float sample, float weight)
        {
            sample = GuidanceMath.Normalize360(sample);
            if (!HasEstimate)
            {
                OffsetDegrees = sample;
                HasEstimate = true;
                return;
            }
            OffsetDegrees = GuidanceMath.Normalize360(
                OffsetDegrees + Mathf.DeltaAngle(OffsetDegrees, sample) * Mathf.Clamp01(weight));
        }

        /// <summary>Yaw of a world-space direction, degrees, 0 = +Z, clockwise seen from above.</summary>
        public static float YawOf(Vector3 worldDirection) =>
            GuidanceMath.Normalize360(Mathf.Atan2(worldDirection.x, worldDirection.z) * Mathf.Rad2Deg);

        /// <summary>
        /// Offset from a magnetometer reading already rotated into AR world
        /// space. The field's horizontal part points to magnetic north;
        /// declination (east positive) turns that into true north.
        /// Returns false when the horizontal part is too weak to trust.
        /// </summary>
        public static bool TryOffsetFromMagneticField(Vector3 worldField, float declinationDegrees, out float offset)
        {
            offset = 0f;
            var horizontal = new Vector3(worldField.x, 0f, worldField.z);
            if (horizontal.magnitude < 5f) return false; // µT; Earth's horizontal field is ~40 µT here
            // Magnetic north sits at this world yaw and has true bearing = declination.
            offset = GuidanceMath.Normalize360(declinationDegrees - YawOf(horizontal));
            return true;
        }

        /// <summary>
        /// Offset from walking: GPS displacement (local x/z metres) against
        /// the AR camera's horizontal displacement over the same time.
        /// Rejects pairs that are too short or disagree on length, which
        /// happens when GPS jumps or AR tracking reset.
        /// </summary>
        public static bool TryOffsetFromMotion(Vector2 gpsDelta, Vector2 arDeltaXZ, float minDistanceMeters, out float offset)
        {
            offset = 0f;
            float g = gpsDelta.magnitude, a = arDeltaXZ.magnitude;
            if (g < minDistanceMeters || a < minDistanceMeters) return false;
            float ratio = g / a;
            if (ratio < 0.5f || ratio > 2f) return false;
            float gpsBearing = GuidanceMath.BearingDegrees(Vector2.zero, gpsDelta);
            float arYaw = GuidanceMath.BearingDegrees(Vector2.zero, arDeltaXZ);
            offset = GuidanceMath.Normalize360(gpsBearing - arYaw);
            return true;
        }
    }
}
