using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using CampusNav.Data;
using CampusNav.Navigation;

namespace CampusNav.Minimap
{
    /// <summary>
    /// The live 2D campus map in the bottom part of the screen, under the AR
    /// view. Built at startup from the loaded CampusData:
    /// - campus outline, footpaths and numbered blocks, north up;
    /// - the route still ahead, and the destination block highlighted;
    /// - a "you are here" dot with a heading cone, followed by the camera.
    ///
    /// Everything lives on the "CampusMap" layer, which the AR camera is told
    /// not to draw. Drag to look around (stops following), pinch or +/- to
    /// zoom, the target button to follow again, tap a block to go there.
    /// </summary>
    public class CampusMap2D : MonoBehaviour
    {
        [SerializeField] private NavigationModeController _controller;
        [SerializeField] private GpsCompassNavigator _navigator;
        [SerializeField] private ArNorthAligner _aligner;

        [Tooltip("Part of the screen height the map takes, from the bottom.")]
        [SerializeField, Range(0.15f, 0.6f)] private float _viewportHeight = 0.32f;
        [Tooltip("Metres shown from the top to the bottom of the map.")]
        [SerializeField] private float _metersVisible = 140f;

        [Header("Colours")]
        [SerializeField] private Color _ground = new Color(0.86f, 0.84f, 0.79f);
        [SerializeField] private Color _campus = new Color(0.94f, 0.92f, 0.86f);
        [SerializeField] private Color _path = new Color(1f, 1f, 1f);
        [SerializeField] private Color _building = new Color(0.55f, 0.66f, 0.80f);
        [SerializeField] private Color _destination = new Color(0.10f, 0.45f, 0.85f);
        [SerializeField] private Color _route = new Color(0.10f, 0.45f, 0.85f, 0.9f);
        [SerializeField] private Color _player = new Color(0.88f, 0.20f, 0.17f);

        public float ViewportHeight => _viewportHeight;
        public Camera MapCamera { get; private set; }

        private const string LayerName = "CampusMap";
        private int _layer;
        private Material _material;
        private Transform _root;
        private Transform _playerDot;
        private Transform _playerCone;
        private Mesh _routeMesh;
        private readonly List<(BuildingData data, List<Vector2> outline, Mesh mesh, Text label)> _blocks = new List<(BuildingData, List<Vector2>, Mesh, Text)>();
        private readonly List<(Vector2 pos, Text label)> _marks = new List<(Vector2, Text)>();
        private RectTransform _labelRoot;
        private Font _font;
        private Vector2 _view;      // camera centre, local metres
        private bool _follow = true;
        private string _shownDestination;
        private Vector2 _lastPointer;
        private bool _dragging;
        private float _dragDistance;

        private void Start()
        {
            if (_controller == null || _controller.Campus == null) return;
            _layer = LayerMask.NameToLayer(LayerName);
            if (_layer < 0) _layer = 8;
            _material = new Material(Shader.Find("Sprites/Default"));
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _root = new GameObject("Campus Map (2D)").transform;
            _root.SetParent(transform, false);
            BuildCamera();
            BuildWorld(_controller.Campus);
            BuildOverlay();

            _view = CampusCentre(_controller.Campus);
            _controller.OnRouteChanged += MarkRouteDirty;
            _controller.OnArrived += MarkRouteDirty;
        }

        private void OnDestroy()
        {
            if (_controller == null) return;
            _controller.OnRouteChanged -= MarkRouteDirty;
            _controller.OnArrived -= MarkRouteDirty;
        }

        private void MarkRouteDirty() => _shownDestination = ""; // force a recolour

        // ------------------------------------------------------------ building

        private void BuildCamera()
        {
            var go = new GameObject("Map Camera");
            go.transform.SetParent(_root, false);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // look down, north up
            MapCamera = go.AddComponent<Camera>();
            MapCamera.orthographic = true;
            MapCamera.cullingMask = 1 << _layer;
            MapCamera.clearFlags = CameraClearFlags.SolidColor;
            MapCamera.backgroundColor = _ground;
            MapCamera.nearClipPlane = 1f;
            MapCamera.farClipPlane = 200f;
            MapCamera.rect = new Rect(0f, 0f, 1f, _viewportHeight);

            Camera ar = _aligner != null ? _aligner.ArCamera : Camera.main;
            MapCamera.depth = ar != null ? ar.depth + 1f : 10f;
            if (ar != null) ar.cullingMask &= ~(1 << _layer);
        }

        private void BuildWorld(CampusData campus)
        {
            if (campus.boundary != null && campus.boundary.Count >= 3)
            {
                Add("Campus", MapMeshes.Polygon(ToV2(campus.boundary), 0f, _campus), 0);
            }

            // Footpaths: every edge as a ribbon.
            var positions = new Dictionary<string, Vector2>();
            foreach (var w in campus.waypoints) positions[w.id] = new Vector2(w.x, w.z);
            var pathRoot = new GameObject("Paths").transform;
            pathRoot.SetParent(_root, false);
            foreach (var e in campus.edges)
            {
                if (!positions.TryGetValue(e.fromId, out var a) || !positions.TryGetValue(e.toId, out var b)) continue;
                Add("Path", MapMeshes.Strip(new[] { a, b }, 3f, 0f, _path), 1, pathRoot);
            }

            foreach (var b in campus.buildings)
            {
                var outline = ToV2(b.footprint);
                if (outline.Count < 3) continue;
                var mesh = MapMeshes.Polygon(outline, 0f, _building);
                Add(b.name, mesh, 2);
                _blocks.Add((b, outline, mesh, null));
            }

            Add("Route", _routeMesh = new Mesh { name = "MapRoute" }, 3);

            _playerCone = Add("Heading", MapMeshes.Wedge(35f, 16, 0f, new Color(_player.r, _player.g, _player.b, 0.45f)), 4).transform;
            _playerCone.localScale = Vector3.one * 18f;
            _playerDot = Add("You", MapMeshes.Disc(24, 0f, _player), 5).transform;
            _playerDot.localScale = Vector3.one * 3f;
            var ring = Add("You ring", MapMeshes.Disc(24, 0f, Color.white), 4).transform;
            ring.SetParent(_playerDot, false);
            ring.localScale = Vector3.one * 1.35f;
            _playerDot.gameObject.SetActive(false);
            _playerCone.gameObject.SetActive(false);
        }

        private GameObject Add(string name, Mesh mesh, int order, Transform parent = null)
        {
            var go = new GameObject(name) { layer = _layer };
            go.transform.SetParent(parent != null ? parent : _root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _material;
            r.sortingOrder = order;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        private void BuildOverlay()
        {
            var canvasGo = new GameObject("Map Labels", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 15; // under the HUD (20)
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;

            _labelRoot = new GameObject("Labels", typeof(RectTransform)).GetComponent<RectTransform>();
            _labelRoot.SetParent(canvasGo.transform, false);

            for (int i = 0; i < _blocks.Count; i++)
            {
                var b = _blocks[i];
                _blocks[i] = (b.data, b.outline, b.mesh, MakeLabel(ShortName(b.data.name), 26, FontStyle.Bold, new Color(0.10f, 0.16f, 0.24f)));
            }
            foreach (var w in _controller.Campus.waypoints)
            {
                if (w.type != WaypointType.Landmark || string.IsNullOrEmpty(w.name)) continue;
                _marks.Add((new Vector2(w.x, w.z), MakeLabel(w.name, 24, FontStyle.Bold, new Color(0.15f, 0.45f, 0.25f))));
            }

            // Zoom and follow buttons on the map's right edge.
            var root = (RectTransform)canvasGo.transform;
            float top = _viewportHeight;
            MakeButton(root, "+", new Vector2(-24f, 0f), top, 0, () => Zoom(1f / 1.5f));
            MakeButton(root, "-", new Vector2(-24f, 0f), top, 1, () => Zoom(1.5f));
            MakeButton(root, "Me", new Vector2(-24f, 0f), top, 2, () => _follow = true);
        }

        private Text MakeLabel(string text, int size, FontStyle style, Color color)
        {
            var go = new GameObject(text, typeof(RectTransform), typeof(Text), typeof(Outline));
            go.transform.SetParent(_labelRoot, false);
            var t = go.GetComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            var o = go.GetComponent<Outline>();
            o.effectColor = new Color(1f, 1f, 1f, 0.85f);
            o.effectDistance = new Vector2(2f, -2f);
            t.rectTransform.sizeDelta = new Vector2(300f, 40f);
            return t;
        }

        private void MakeButton(RectTransform parent, string label, Vector2 offset, float topFraction, int index, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Map " + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, topFraction);
            rt.pivot = new Vector2(1f, 1f);
            rt.sizeDelta = new Vector2(96f, 96f);
            rt.anchoredPosition = offset + new Vector2(0f, -24f - index * 112f);
            go.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.92f);
            go.GetComponent<Button>().onClick.AddListener(onClick);
            var t = MakeLabel(label, 48, FontStyle.Bold, new Color(0.1f, 0.16f, 0.24f));
            t.transform.SetParent(go.transform, false);
            t.rectTransform.anchorMin = Vector2.zero;
            t.rectTransform.anchorMax = Vector2.one;
            t.rectTransform.sizeDelta = Vector2.zero;
            t.rectTransform.anchoredPosition = Vector2.zero;
        }

        // -------------------------------------------------------------- update

        private void LateUpdate()
        {
            if (MapCamera == null) return;
            HandleInput();

            bool hasFix = _navigator != null && _navigator.IsReady;
            Vector2 me = hasFix ? _navigator.CurrentLocalPosition : _view;
            if (hasFix && _follow) _view = Vector2.Lerp(_view, me, 1f - Mathf.Exp(-Time.deltaTime * 4f));

            MapCamera.orthographicSize = _metersVisible * 0.5f;
            MapCamera.transform.position = new Vector3(_view.x, 100f, _view.y);

            float scale = _metersVisible / 140f; // keep the dot a constant size on screen
            _playerDot.gameObject.SetActive(hasFix);
            _playerCone.gameObject.SetActive(hasFix);
            if (hasFix)
            {
                _playerDot.position = new Vector3(me.x, 0f, me.y);
                _playerDot.localScale = Vector3.one * 3f * scale;
                float heading = _aligner != null && _aligner.Alignment.HasEstimate ? _aligner.CameraBearingDegrees : _navigator.CurrentHeadingDegrees;
                _playerCone.position = _playerDot.position;
                _playerCone.rotation = Quaternion.Euler(0f, heading, 0f);
                _playerCone.localScale = Vector3.one * 18f * scale;
            }

            UpdateRoute(me, hasFix, scale);
            UpdateDestination();
            UpdateLabels();
        }

        private void UpdateRoute(Vector2 me, bool hasFix, float scale)
        {
            var pts = new List<Vector2>();
            if (_controller.IsNavigating && !_controller.HasArrived)
            {
                if (hasFix) pts.Add(me);
                pts.AddRange(_controller.RemainingRoute());
            }
            var strip = MapMeshes.Strip(pts, 4f * scale, 0f, _route);
            _routeMesh.Clear();
            _routeMesh.SetVertices(new List<Vector3>(strip.vertices));
            _routeMesh.SetColors(new List<Color>(strip.colors));
            _routeMesh.SetTriangles(strip.triangles, 0);
            _routeMesh.RecalculateBounds();
            Destroy(strip);
        }

        private void UpdateDestination()
        {
            string dest = _controller.IsNavigating ? _controller.DestinationId : null;
            if (dest == _shownDestination) return;
            _shownDestination = dest;
            foreach (var b in _blocks)
            {
                MapMeshes.Recolor(b.mesh, dest != null && b.data.entranceWaypointId == dest ? _destination : _building);
            }
        }

        private void UpdateLabels()
        {
            float mapTop = Screen.height * _viewportHeight;
            bool show = _metersVisible <= 260f;
            foreach (var b in _blocks) Place(b.label, MapMeshes.Centroid(b.outline), show, mapTop);
            foreach (var m in _marks) Place(m.label, m.pos, show, mapTop);
        }

        private void Place(Text label, Vector2 world, bool show, float mapTop)
        {
            Vector3 s = MapCamera.WorldToScreenPoint(new Vector3(world.x, 0f, world.y));
            bool visible = show && s.y > 12f && s.y < mapTop - 12f && s.x > 0f && s.x < Screen.width;
            if (label.enabled != visible) label.enabled = visible;
            if (visible) label.transform.position = new Vector3(s.x, s.y, 0f);
        }

        // --------------------------------------------------------------- input

        private void HandleInput()
        {
            float mapTop = Screen.height * _viewportHeight;
            float metersPerPixel = _metersVisible / Mathf.Max(1f, mapTop);

            if (Input.touchCount == 2)
            {
                Touch a = Input.GetTouch(0), b = Input.GetTouch(1);
                if (a.position.y > mapTop && b.position.y > mapTop) return;
                float now = Vector2.Distance(a.position, b.position);
                float before = Vector2.Distance(a.position - a.deltaPosition, b.position - b.deltaPosition);
                if (now > 1f && before > 1f) Zoom(before / now);
                _dragging = false;
                _dragDistance = 999f;
                return;
            }

            bool down = Input.GetMouseButtonDown(0), held = Input.GetMouseButton(0), up = Input.GetMouseButtonUp(0);
            Vector2 p = Input.mousePosition;
            if (down && p.y < mapTop && !OverUi())
            {
                _dragging = true;
                _dragDistance = 0f;
                _lastPointer = p;
            }
            else if (held && _dragging)
            {
                Vector2 d = p - _lastPointer;
                _dragDistance += d.magnitude;
                if (_dragDistance > 15f)
                {
                    _follow = false;
                    _view -= d * metersPerPixel;
                }
                _lastPointer = p;
            }
            else if (up && _dragging)
            {
                _dragging = false;
                if (_dragDistance <= 15f) Tap(p);
            }

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f && p.y < mapTop) Zoom(wheel > 0 ? 1f / 1.2f : 1.2f);
        }

        private static bool OverUi()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) return false;
            if (Input.touchCount > 0) return es.IsPointerOverGameObject(Input.GetTouch(0).fingerId);
            return es.IsPointerOverGameObject();
        }

        private void Tap(Vector2 screen)
        {
            Vector3 w = MapCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, 100f));
            var p = new Vector2(w.x, w.z);
            foreach (var b in _blocks)
            {
                if (!MapMeshes.Contains(b.outline, p) || string.IsNullOrEmpty(b.data.entranceWaypointId)) continue;
                _controller.NavigateTo(b.data.entranceWaypointId, b.data.name);
                return;
            }
        }

        private void Zoom(float factor) => _metersVisible = Mathf.Clamp(_metersVisible * factor, 40f, 700f);

        // ------------------------------------------------------------- helpers

        /// <summary>"Block 9" → "9", "Building B17" → "B17"; other names unchanged.</summary>
        public static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            if (name.StartsWith("Block ")) return name.Substring(6);
            if (name.StartsWith("Building ")) return name.Substring(9);
            return name;
        }

        private static List<Vector2> ToV2(List<Vec2> pts)
        {
            var list = new List<Vector2>();
            if (pts != null) foreach (var p in pts) list.Add(new Vector2(p.x, p.z));
            return list;
        }

        private static Vector2 CampusCentre(CampusData campus)
        {
            if (campus.boundary != null && campus.boundary.Count > 0) return MapMeshes.Centroid(ToV2(campus.boundary));
            return Vector2.zero;
        }
    }
}
