using UnityEngine;
using CampusNav.Navigation;

namespace CampusNav.Minimap
{
    /// <summary>
    /// Drives the "you are here" marker on the map from the GPS/compass
    /// reading, smoothed every frame — raw GPS and compass updates are
    /// noisy, so applying them directly would make the marker jump instead
    /// of gliding like a walking person.
    /// </summary>
    public class PlayerMarkerController : MonoBehaviour
    {
        [SerializeField] private GpsCompassNavigator _gpsNavigator;

        [Header("Smoothing")]
        [SerializeField] private float _positionSmoothTime = 0.35f;
        [SerializeField] private float _rotationSmoothSpeed = 8f;

        private Vector3 _smoothedPosition;
        private Vector3 _positionVelocity;
        private float _lastHeadingDegrees;
        private bool _initialized;

        private void Update()
        {
            if (_gpsNavigator == null || !_gpsNavigator.IsReady) return;

            Vector2 local = _gpsNavigator.CurrentLocalPosition;
            var targetPos = new Vector3(local.x, 0f, local.y);
            float targetHeading = _gpsNavigator.CurrentHeadingDegrees;

            if (!_initialized)
            {
                _smoothedPosition = targetPos;
                _lastHeadingDegrees = targetHeading;
                _initialized = true;
            }

            _smoothedPosition = Vector3.SmoothDamp(_smoothedPosition, targetPos, ref _positionVelocity, _positionSmoothTime);
            _lastHeadingDegrees = Mathf.LerpAngle(_lastHeadingDegrees, targetHeading, Time.deltaTime * _rotationSmoothSpeed);

            transform.position = _smoothedPosition;
            transform.rotation = Quaternion.Euler(0f, _lastHeadingDegrees, 0f);
        }
    }
}
