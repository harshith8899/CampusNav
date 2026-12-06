using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CampusNav.Data;
using CampusNav.Search;
using CampusNav.Utils;

namespace CampusNav.Navigation
{
    /// <summary>
    /// The AR navigation screen's UI, built from code at startup:
    /// - a top banner: destination, distance and a turn instruction;
    /// - a bottom bar: Places, Save spot, Stop;
    /// - a Places list of every searchable place plus spots saved on this phone.
    ///
    /// "Save spot" stores the current GPS position as a place, so guidance can
    /// be tried anywhere: save a spot, walk away, then navigate back to it.
    /// </summary>
    public class NavigationHud : MonoBehaviour
    {
        [SerializeField] private NavigationModeController _controller;
        [SerializeField] private GpsCompassNavigator _navigator;
        [SerializeField] private ArNorthAligner _aligner;
        [Tooltip("Part of the screen the 2D map covers at the bottom; the button bar sits just above it.")]
        [SerializeField, Range(0f, 0.6f)] private float _mapHeightFraction = 0.32f;

        private const string SavedSpotsKey = "campusnav.savedSpots";
        private const string SavedSpotPrefix = "SPOT_";

        private Font _font;
        private Text _title;
        private Text _line;
        private Text _status;
        private Button _stopButton;
        private GameObject _placesPanel;
        private RectTransform _placesContent;
        private float _nextRefresh;
        private SavedSpotList _saved = new SavedSpotList();

        [Serializable]
        private class SavedSpot
        {
            public string id;
            public string name;
            public double lat;
            public double lon;
        }

        [Serializable]
        private class SavedSpotList
        {
            public List<SavedSpot> spots = new List<SavedSpot>();
        }

        private void Start()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            EnsureEventSystem();
            BuildUi();
            LoadSavedSpots();
            if (_controller != null)
            {
                _controller.OnRouteChanged += Refresh;
                _controller.OnArrived += Refresh;
            }
            Refresh();
        }

        private void OnDestroy()
        {
            if (_controller != null)
            {
                _controller.OnRouteChanged -= Refresh;
                _controller.OnArrived -= Refresh;
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.25f;
            Refresh();
        }

        // ---------------------------------------------------------------- text

        private void Refresh()
        {
            if (_title == null || _controller == null) return;

            _stopButton.gameObject.SetActive(_controller.IsNavigating);
            bool gps = _navigator != null && _navigator.IsReady;
            string accuracy = gps ? $"GPS ±{Mathf.RoundToInt(_navigator.CurrentAccuracyMeters)} m" : "No GPS fix yet";

            if (!_controller.IsNavigating)
            {
                _title.text = "CampusNav";
                _line.text = "Tap Places to choose where to go";
                _status.text = accuracy;
                return;
            }

            _title.text = _controller.DestinationName ?? "Destination";

            if (_controller.HasArrived)
            {
                _line.text = "You have arrived";
                _status.text = accuracy;
                return;
            }

            if (!gps)
            {
                _line.text = "Waiting for GPS…";
                _status.text = _navigator != null && _navigator.ServiceFailedToStart
                    ? "Turn on Location in phone settings"
                    : "Go outdoors, away from tall buildings";
                return;
            }

            string distance = GuidanceMath.FormatDistance(_controller.DistanceToDestinationMeters);
            string instruction;
            if (_aligner == null || !_aligner.IsTracking)
            {
                instruction = "Point the camera around slowly";
            }
            else if (!_aligner.Alignment.HasEstimate)
            {
                instruction = "Finding north…";
            }
            else if (_controller.TryGetCurrentTarget(out Vector2 target))
            {
                float bearing = GuidanceMath.BearingDegrees(_navigator.CurrentLocalPosition, target);
                instruction = GuidanceMath.TurnInstruction(Mathf.DeltaAngle(_aligner.CameraBearingDegrees, bearing));
            }
            else
            {
                instruction = "";
            }

            _line.text = string.IsNullOrEmpty(instruction) ? distance : $"{distance}  ·  {instruction}";
            string direction = _aligner != null && _aligner.Alignment.MotionSampleCount > 0
                ? "direction checked by walking"
                : "direction from compass, walk a few steps to refine";
            _status.text = $"{accuracy}  ·  {direction}";
        }

        // ------------------------------------------------------------- actions

        private void Navigate(SearchResult place)
        {
            ShowPlaces(false);
            _controller.NavigateTo(place.WaypointId, place.DisplayName);
            Refresh();
        }

        private void Stop()
        {
            _controller.CancelNavigation();
            Refresh();
        }

        private void SaveSpot()
        {
            if (_navigator == null || !_navigator.IsReady || _controller.Campus == null)
            {
                _status.text = "Can't save a spot until GPS has a fix";
                return;
            }

            Vector2 here = _navigator.CurrentLocalPosition;
            var (lat, lon) = GeoConverter.LocalToLatLon(here.x, here.y, _controller.Campus.originLat, _controller.Campus.originLon);
            int n = 1;
            while (_saved.spots.Exists(s => s.id == SavedSpotPrefix + n)) n++;
            var spot = new SavedSpot { id = SavedSpotPrefix + n, name = $"Saved spot {n}", lat = lat, lon = lon };
            if (_controller.AddPlace(spot.id, spot.name, lat, lon) == null) return;

            _saved.spots.Add(spot);
            PlayerPrefs.SetString(SavedSpotsKey, JsonUtility.ToJson(_saved));
            PlayerPrefs.Save();
            _status.text = $"Saved \"{spot.name}\" (±{Mathf.RoundToInt(_navigator.CurrentAccuracyMeters)} m). Walk away, then pick it in Places.";
            _nextRefresh = Time.unscaledTime + 3f;
        }

        private void ClearSavedSpots()
        {
            foreach (var s in _saved.spots) _controller.RemovePlace(s.id);
            _saved.spots.Clear();
            PlayerPrefs.DeleteKey(SavedSpotsKey);
            PopulatePlaces();
        }

        private void LoadSavedSpots()
        {
            string json = PlayerPrefs.GetString(SavedSpotsKey, "");
            if (string.IsNullOrEmpty(json) || _controller == null || _controller.Campus == null) return;
            _saved = JsonUtility.FromJson<SavedSpotList>(json) ?? new SavedSpotList();
            foreach (var s in _saved.spots) _controller.AddPlace(s.id, s.name, s.lat, s.lon);
        }

        private void ShowPlaces(bool show)
        {
            if (show) PopulatePlaces();
            _placesPanel.SetActive(show);
        }

        private void PopulatePlaces()
        {
            foreach (Transform child in _placesContent) Destroy(child.gameObject);
            if (_controller == null || _controller.SearchIndex == null) return;

            Vector2 here = _navigator != null && _navigator.IsReady ? _navigator.CurrentLocalPosition : Vector2.zero;
            bool showDistance = _navigator != null && _navigator.IsReady;

            foreach (var place in _controller.SearchIndex.Search(""))
            {
                string label = place.DisplayName;
                if (showDistance && _controller.Campus != null)
                {
                    var wp = _controller.Campus.waypoints.Find(w => w.id == place.WaypointId);
                    if (wp != null) label += "   " + GuidanceMath.FormatDistance(Vector2.Distance(here, new Vector2(wp.x, wp.z)));
                }
                SearchResult captured = place;
                var b = MakeButton(_placesContent, label, new Color(1f, 1f, 1f, 0.12f), () => Navigate(captured));
                b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                b.gameObject.AddComponent<LayoutElement>().preferredHeight = 130f;
            }

            if (_saved.spots.Count > 0)
            {
                var clear = MakeButton(_placesContent, "Delete saved spots", new Color(0.8f, 0.2f, 0.2f, 0.5f), ClearSavedSpots);
                clear.gameObject.AddComponent<LayoutElement>().preferredHeight = 110f;
            }
        }

        // ------------------------------------------------------------------ UI

        private static void EnsureEventSystem()
        {
            if (FindObjectOfType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("Navigation HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)canvasGo.transform;

            // Top banner, below the status bar / notch.
            var banner = MakePanel(root, "Banner", new Color(0f, 0f, 0f, 0.6f));
            Anchor(banner, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -330f), new Vector2(-24f, -90f));
            _title = MakeText(banner, "Title", 56, FontStyle.Bold, new Vector2(0f, 0.62f), new Vector2(1f, 1f));
            _line = MakeText(banner, "Instruction", 46, FontStyle.Normal, new Vector2(0f, 0.30f), new Vector2(1f, 0.62f));
            _status = MakeText(banner, "Status", 30, FontStyle.Normal, new Vector2(0f, 0f), new Vector2(1f, 0.30f));
            _status.color = new Color(1f, 1f, 1f, 0.75f);

            // Bottom bar.
            var bar = new GameObject("Bottom Bar", typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
            bar.SetParent(root, false);
            Anchor(bar, new Vector2(0f, _mapHeightFraction), new Vector2(1f, _mapHeightFraction), new Vector2(24f, 20f), new Vector2(-24f, 150f));
            var h = bar.GetComponent<HorizontalLayoutGroup>();
            h.spacing = 20f;
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = true;
            Color blue = new Color(0.05f, 0.45f, 0.85f, 0.92f);
            MakeButton(bar, "Places", blue, () => ShowPlaces(true));
            MakeButton(bar, "Save spot", new Color(0.15f, 0.15f, 0.15f, 0.85f), SaveSpot);
            _stopButton = MakeButton(bar, "Stop", new Color(0.75f, 0.15f, 0.15f, 0.92f), Stop);

            // Places list (hidden until opened).
            var panel = MakePanel(root, "Places", new Color(0.05f, 0.07f, 0.1f, 0.95f));
            Anchor(panel, Vector2.zero, Vector2.one, new Vector2(0f, 0f), new Vector2(0f, 0f));
            _placesPanel = panel.gameObject;
            var header = MakeText(panel, "Header", 54, FontStyle.Bold, new Vector2(0f, 1f), new Vector2(1f, 1f));
            header.text = "Where to?";
            Anchor(header.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(40f, -230f), new Vector2(-40f, -90f));
            var close = MakeButton(panel, "Close", new Color(1f, 1f, 1f, 0.15f), () => ShowPlaces(false));
            Anchor((RectTransform)close.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(40f, 60f), new Vector2(-40f, 190f));

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image)).GetComponent<RectTransform>();
            viewport.SetParent(panel, false);
            viewport.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f); // receives drags
            Anchor(viewport, Vector2.zero, Vector2.one, new Vector2(40f, 220f), new Vector2(-40f, -250f));
            _placesContent = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter)).GetComponent<RectTransform>();
            _placesContent.SetParent(viewport, false);
            _placesContent.anchorMin = new Vector2(0f, 1f);
            _placesContent.anchorMax = new Vector2(1f, 1f);
            _placesContent.pivot = new Vector2(0.5f, 1f);
            _placesContent.offsetMin = Vector2.zero;
            _placesContent.offsetMax = Vector2.zero;
            var v = _placesContent.GetComponent<VerticalLayoutGroup>();
            v.spacing = 16f;
            v.childForceExpandHeight = false;
            v.childControlHeight = true;
            v.childControlWidth = true;
            _placesContent.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = panel.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = _placesContent;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            _placesPanel.SetActive(false);
        }

        private static void Anchor(RectTransform rt, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        private static RectTransform MakePanel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            return (RectTransform)go.transform;
        }

        private Text MakeText(Transform parent, string name, int size, FontStyle style, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = Color.white;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            Anchor(t.rectTransform, anchorMin, anchorMax, new Vector2(28f, 0f), new Vector2(-28f, 0f));
            return t;
        }

        private Button MakeButton(Transform parent, string label, Color color, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            var button = go.GetComponent<Button>();
            button.onClick.AddListener(onClick);
            var text = MakeText(go.transform, "Label", 42, FontStyle.Bold, Vector2.zero, Vector2.one);
            text.text = label;
            return button;
        }
    }
}
