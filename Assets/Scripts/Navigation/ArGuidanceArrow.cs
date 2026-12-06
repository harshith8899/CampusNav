using UnityEngine;

namespace CampusNav.Navigation
{
    /// <summary>
    /// A 3D arrow floating in the AR view, about 1.8 m ahead of the phone at a
    /// fixed spot on screen above the 2D map, turned toward the current navigation target
    /// in the real world. Built from code (no prefab or texture needed).
    /// </summary>
    public class ArGuidanceArrow : MonoBehaviour
    {
        [SerializeField] private NavigationModeController _controller;
        [SerializeField] private GpsCompassNavigator _navigator;
        [SerializeField] private ArNorthAligner _aligner;

        [Header("Placement")]
        [SerializeField] private float _distanceAhead = 1.8f;
        [Tooltip("Where on screen the arrow sits (0 = bottom, 1 = top). Above the 2D map.")]
        [SerializeField, Range(0.3f, 0.9f)] private float _screenHeight = 0.6f;
        [SerializeField] private float _turnSmoothTime = 0.25f;

        [Header("Look")]
        [SerializeField] private Color _topColor = new Color(0.10f, 0.78f, 1.00f, 0.95f);
        [SerializeField] private Color _sideColor = new Color(0.03f, 0.42f, 0.62f, 0.95f);

        public bool IsShowing { get; private set; }

        /// <summary>Compass bearing from the user to the current target.</summary>
        public float TargetBearingDegrees { get; private set; }

        private Transform _arrow;
        private MeshRenderer _renderer;
        private float _yaw;
        private float _yawVelocity;
        private bool _hasYaw;

        private void Awake()
        {
            var go = new GameObject("AR Arrow Mesh");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = BuildArrowMesh(_topColor, _sideColor);
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
            _arrow = go.transform;
        }

        private void LateUpdate()
        {
            IsShowing = ShouldShow(out Vector2 target);
            _renderer.enabled = IsShowing;
            if (!IsShowing)
            {
                _hasYaw = false;
                return;
            }

            TargetBearingDegrees = GuidanceMath.BearingDegrees(_navigator.CurrentLocalPosition, target);
            float wantedYaw = _aligner.Alignment.WorldYawForBearing(TargetBearingDegrees);
            if (!_hasYaw)
            {
                _yaw = wantedYaw;
                _yawVelocity = 0f;
                _hasYaw = true;
            }
            _yaw = Mathf.SmoothDampAngle(_yaw, wantedYaw, ref _yawVelocity, _turnSmoothTime);

            // Keep the arrow at a fixed spot on screen (above the map), lying flat.
            Ray ray = _aligner.ArCamera.ViewportPointToRay(new Vector3(0.5f, _screenHeight, 0f));
            float bob = Mathf.Sin(Time.time * 2.5f) * 0.03f;
            _arrow.position = ray.GetPoint(_distanceAhead) + Vector3.up * bob;
            _arrow.rotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        private bool ShouldShow(out Vector2 target)
        {
            target = default;
            if (_controller == null || _navigator == null || _aligner == null || _aligner.ArCamera == null) return false;
            if (!_navigator.IsReady || !_aligner.IsTracking || !_aligner.Alignment.HasEstimate) return false;
            return _controller.TryGetCurrentTarget(out target);
        }

        /// <summary>
        /// A flat, chunky arrow pointing along +Z: 0.6 m long, 0.36 m wide,
        /// 6 cm thick. Vertex colours give it light/dark faces without
        /// lighting, so it works with the always-included Sprites/Default
        /// shader. Triangles are ordered bottom, sides, top so the top face
        /// draws last (that shader does not write depth).
        /// </summary>
        public static Mesh BuildArrowMesh(Color top, Color side)
        {
            var outline = new[]
            {
                new Vector2(0f, 0.30f),     // 0 tip
                new Vector2(0.18f, 0.02f),  // 1 right head corner
                new Vector2(0.07f, 0.02f),  // 2 right notch
                new Vector2(0.07f, -0.30f), // 3 right tail
                new Vector2(-0.07f, -0.30f),// 4 left tail
                new Vector2(-0.07f, 0.02f), // 5 left notch
                new Vector2(-0.18f, 0.02f), // 6 left head corner
            };
            // Clockwise seen from above, so faces point up in Unity.
            int[] capTris = { 0, 1, 6, 2, 3, 4, 2, 4, 5 };
            const float half = 0.03f;
            Color bottom = side * 0.6f;
            bottom.a = side.a;

            var verts = new System.Collections.Generic.List<Vector3>();
            var cols = new System.Collections.Generic.List<Color>();
            var tris = new System.Collections.Generic.List<int>();

            // Bottom (reverse winding).
            int b = verts.Count;
            foreach (var p in outline) { verts.Add(new Vector3(p.x, -half, p.y)); cols.Add(bottom); }
            for (int i = 0; i < capTris.Length; i += 3)
            {
                tris.Add(b + capTris[i]); tris.Add(b + capTris[i + 2]); tris.Add(b + capTris[i + 1]);
            }

            // Sides.
            for (int i = 0; i < outline.Length; i++)
            {
                Vector2 p0 = outline[i], p1 = outline[(i + 1) % outline.Length];
                int s = verts.Count;
                verts.Add(new Vector3(p0.x, -half, p0.y));
                verts.Add(new Vector3(p1.x, -half, p1.y));
                verts.Add(new Vector3(p1.x, half, p1.y));
                verts.Add(new Vector3(p0.x, half, p0.y));
                for (int k = 0; k < 4; k++) cols.Add(side);
                tris.Add(s); tris.Add(s + 2); tris.Add(s + 1);
                tris.Add(s); tris.Add(s + 3); tris.Add(s + 2);
            }

            // Top.
            int t = verts.Count;
            foreach (var p in outline) { verts.Add(new Vector3(p.x, half, p.y)); cols.Add(top); }
            foreach (int i in capTris) tris.Add(t + i);

            var mesh = new Mesh { name = "CampusNav AR Arrow" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
