using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.ARFoundation;

namespace CampusNav.Navigation
{
    /// <summary>
    /// Keeps a <see cref="NorthAlignment"/> up to date from the phone's
    /// magnetometer and from walking (GPS track vs AR camera motion), so
    /// other components can turn a compass bearing into an AR world
    /// direction. Also makes sure the AR camera actually follows the phone:
    /// the scene's AR Camera has no pose driver, so one is added at startup.
    /// </summary>
    public class ArNorthAligner : MonoBehaviour
    {
        [SerializeField] private Camera _arCamera;
        [SerializeField] private GpsCompassNavigator _navigator;

#pragma warning disable 0414 // only read in device builds
        [Tooltip("Magnetic declination, degrees, east positive. About -1.5 in Bengaluru.")]
        [SerializeField] private float _declinationDegrees = -1.5f;
#pragma warning restore 0414

        [Tooltip("Walk at least this far between motion samples.")]
        [SerializeField] private float _motionSampleDistanceMeters = 10f;

        [Tooltip("Ignore GPS fixes worse than this for motion samples.")]
        [SerializeField] private float _maxGpsAccuracyMeters = 15f;

        public NorthAlignment Alignment { get; } = new NorthAlignment();
        public Camera ArCamera => _arCamera;

        /// <summary>True when the AR camera pose can be trusted (always true in the Editor).</summary>
        public bool IsTracking
        {
            get
            {
#if UNITY_EDITOR
                return true;
#else
                return ARSession.state == ARSessionState.SessionTracking;
#endif
            }
        }

        /// <summary>Horizontal direction the camera looks along, in AR world space.</summary>
        public Vector3 FlatForward
        {
            get
            {
                Transform t = _arCamera.transform;
                Vector3 f = Vector3.ProjectOnPlane(t.forward, Vector3.up);
                // Phone held flat, camera pointing at the ground: use the top edge instead.
                if (f.sqrMagnitude < 0.04f) f = Vector3.ProjectOnPlane(t.up, Vector3.up);
                return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
            }
        }

        /// <summary>Compass bearing the camera faces, once an estimate exists.</summary>
        public float CameraBearingDegrees => Alignment.BearingForWorldYaw(NorthAlignment.YawOf(FlatForward));

        private bool _hasAnchor;
        private Vector2 _anchorGps;
        private Vector2 _anchorAr;

        private void Awake()
        {
            if (_arCamera == null) _arCamera = Camera.main;
            if (_arCamera != null) EnsurePoseDriver(_arCamera);
        }

        private void OnEnable()
        {
            if (_navigator != null) _navigator.OnLocationUpdated += HandleGpsUpdate;
            ARSession.stateChanged += HandleSessionStateChanged;
        }

        private void OnDisable()
        {
            if (_navigator != null) _navigator.OnLocationUpdated -= HandleGpsUpdate;
            ARSession.stateChanged -= HandleSessionStateChanged;
        }

        private void Update()
        {
            if (_arCamera == null) return;

#if UNITY_EDITOR
            // No magnetometer or AR in the Editor: treat GpsDebugOverride's
            // heading as where the (static) camera faces.
            if (_navigator != null && _navigator.IsReady)
            {
                float offset = _navigator.CurrentHeadingDegrees - NorthAlignment.YawOf(FlatForward);
                Alignment.AddCompassSample(offset, 1000f);
            }
#else
            if (!IsTracking || !Input.compass.enabled) return;

            // Android magnetometer axes: x right, y up the screen, z out of
            // the screen. Unity camera space has z into the screen. The app
            // is locked to portrait, so screen axes = camera axes.
            Vector3 raw = Input.compass.rawVector;
            if (raw.sqrMagnitude < 1f) return;
            Vector3 world = _arCamera.transform.rotation * new Vector3(raw.x, raw.y, -raw.z);
            if (NorthAlignment.TryOffsetFromMagneticField(world, _declinationDegrees, out float magOffset))
            {
                Alignment.AddCompassSample(magOffset, Time.deltaTime);
            }
#endif
        }

        private void HandleGpsUpdate()
        {
            if (_navigator == null || _arCamera == null || !IsTracking) return;
            if (_navigator.CurrentAccuracyMeters > _maxGpsAccuracyMeters) return;

            Vector2 gps = _navigator.CurrentLocalPosition;
            Vector3 p = _arCamera.transform.position;
            var ar = new Vector2(p.x, p.z);

            if (!_hasAnchor)
            {
                SetAnchor(gps, ar);
                return;
            }

            Vector2 gpsDelta = gps - _anchorGps;
            Vector2 arDelta = ar - _anchorAr;
            if (NorthAlignment.TryOffsetFromMotion(gpsDelta, arDelta, _motionSampleDistanceMeters, out float offset))
            {
                float g = gpsDelta.magnitude;
                float weight = g / (g + 4f * Mathf.Max(1f, _navigator.CurrentAccuracyMeters));
                Alignment.AddMotionSample(offset, weight);
                SetAnchor(gps, ar);
            }
            else if (gpsDelta.magnitude > 4f * _motionSampleDistanceMeters || arDelta.magnitude > 4f * _motionSampleDistanceMeters)
            {
                // The two tracks never agreed (GPS jump, AR reset): start over.
                SetAnchor(gps, ar);
            }
        }

        private void SetAnchor(Vector2 gps, Vector2 ar)
        {
            _hasAnchor = true;
            _anchorGps = gps;
            _anchorAr = ar;
        }

        private void HandleSessionStateChanged(ARSessionStateChangedEventArgs args)
        {
            // A new AR session means a new world origin; old samples no longer apply.
            if (args.state < ARSessionState.SessionInitializing)
            {
                Alignment.Reset();
                _hasAnchor = false;
            }
        }

        /// <summary>
        /// Adds an Input System TrackedPoseDriver bound to the AR device pose,
        /// so the camera moves and turns with the phone.
        /// </summary>
        public static void EnsurePoseDriver(Camera camera)
        {
            if (camera.GetComponent<TrackedPoseDriver>() != null) return;

            var driver = camera.gameObject.AddComponent<TrackedPoseDriver>();
            var position = new InputAction("AR Device Position", InputActionType.Value, "<HandheldARInputDevice>/devicePosition");
            var rotation = new InputAction("AR Device Rotation", InputActionType.Value, "<HandheldARInputDevice>/deviceRotation");
            driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            driver.ignoreTrackingState = true;
            driver.positionInput = new InputActionProperty(position);
            driver.rotationInput = new InputActionProperty(rotation);
            position.Enable();
            rotation.Enable();
        }
    }
}
