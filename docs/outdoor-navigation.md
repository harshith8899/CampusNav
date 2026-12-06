# Outdoor GPS/Compass Navigation

Status as of 2026-09-21, updated 2026-12-05 for milestone 1 (indoor/QR
code removed; see "Milestone 1 changes" at the end). Covers `NavigationScene.unity`'s outdoor path: GPS
position → compass-relative HUD arrow → weak-signal banner, plus an
Editor-only way to test it without real GPS hardware.

## What's wired up

**Scene (`Assets/Scenes/NavigationScene.unity`)**
- `NavigationController` → `NavigationModeController`, with `_gpsNavigator`
  and `_outdoorArrow` wired to the objects below.
- `NavigationController/GpsCompassNavigator` — `GpsCompassNavigator` +
  `GpsDebugOverride` (Editor-only) on the same GameObject.
- `Canvas/OutdoorArrow` — placeholder `Image` (no sprite assigned yet, see
  "Known gaps").
- `Canvas/HUD` — `OutdoorArrowUI` + `GpsSignalStatusUI`, wired to the arrow
  RectTransform, the navigator, and the banner below.
- `Canvas/GpsWeakSignalBanner` (+ child `BannerText`) — starts inactive,
  toggled on by `GpsSignalStatusUI` when the service fails to start or
  accuracy is worse than 20m.

**Code (`Assets/Scripts/Navigation/`)**
- `GpsCompassNavigator.cs` — added `CurrentAccuracyMeters`,
  `ServiceFailedToStart`, and an Editor-only debug bypass (see below).
- `OutdoorArrowUI.cs` — added public `HasTarget` / `TargetLocalPosition`
  getters (used by the PlayMode test, generally useful for other HUD bits).
- `GpsDebugOverride.cs` (new) — whole file is `#if UNITY_EDITOR`. Drag
  `_localPositionMeters`/`_headingDegrees` in the Inspector, or enable
  keyboard control (WASD move, Q/E turn) while in Play Mode.
- `GpsSignalStatusUI.cs` (new) — normal runtime script, drives the banner.

## The debug GPS override

Real `Input.location`/`Input.compass` don't produce usable readings in the
Editor, so outdoor nav can't be eyeballed by just pressing Play on a
desktop. `GpsDebugOverride` fakes a fix through
`GpsCompassNavigator.DebugApplyOverride(...)`, which is itself wrapped in
`#if UNITY_EDITOR` — none of this exists in a compiled non-Editor build,
regardless of any runtime flag or leftover Inspector state.

**Important nuance:** `GpsCompassNavigator.IsReady` is a computed property,
not a plain flag —

```csharp
#if UNITY_EDITOR
    return _isReady || _debugOverrideActive;
#else
    return _isReady;
#endif
```

so activating the debug override makes `IsReady` true immediately, even
though the real location service still (correctly) fails on a desktop with
no GPS hardware. Everything gated on `IsReady` (the arrow, distance labels,
etc.) responds to the faked reading regardless of real-service state.

## Tests

- `Assets/Tests/PlayMode/OutdoorNavigationDebugGpsTests.cs` (whole file
  `#if UNITY_EDITOR`, so the assembly can stay a normal PlayMode assembly
  without pulling Editor-only APIs into a device Player Test build):
  - `NavigateTo_FromFakeGpsFix_PointsArrowAtNextWaypointLocalPosition` —
    fakes a fix at `GATE_MAIN`, calls `NavigateTo("LIB_ENTRANCE")`,
    asserts the arrow points at the next waypoint still ahead (`PATH_J1`).
  - `WalkingIntoArrivalRadius_AdvancesArrowToFollowingWaypoint` — moving
    the fake fix within 2.5 m of `PATH_J1` advances the arrow to `PATH_J2`.
  - `DebugApplyOverride_WhenRealLocationServiceUnavailable_StillMakesIsReadyTrue`
    — regression test for the `IsReady` bypass above.
- `Assets/Tests/EditMode/NavigationSceneStructureTests.cs` — unchanged,
  still guards that the scene's root hierarchy exists.

Last verified 2026-12-05 via Unity 2022.3.62f3 batch mode (`-runTests`):
**EditMode 15/15 passed, PlayMode 3/3 passed**, clean compile, no warnings.

### Gotcha when adding more PlayMode tests

A PlayMode test assembly must **not** reference `UnityEditor.TestRunner` or
restrict itself to `includePlatforms: ["Editor"]` — that combination is
literally what Unity's Test Framework uses to categorize an assembly as
**EditMode**, so `-testPlatform PlayMode` silently discovers zero tests in
it. If a test needs an Editor-only API (like `DebugApplyOverride`), wrap
the test *file*, not the *assembly*, in `#if UNITY_EDITOR`.

### Gotcha when running batch-mode tests locally

Unity refuses to open a project that's already open in another instance.
Check `Get-Process -Name "Unity"` first and close any open Editor before
`-batchmode -runTests` — otherwise it aborts immediately with "another
Unity instance is running." Also: the background process's own
"completed" signal can fire *before* Unity has actually finished writing
the results file (there's a long asset-import/domain-reload tail after
compilation) — confirm via `Get-Process -Name Unity` actually exiting and
the results XML actually existing before trusting a pass/fail read.

## Known gaps / next up

- **No real arrow sprite.** `OutdoorArrow`'s `Image` has no `m_Sprite`
  assigned — it renders as a plain tinted square. Needs actual art.
- **Untested on a real device.** Everything here has only been verified in
  the Editor (real service intentionally unavailable) — the actual
  `Input.location`/`Input.compass` path (permission prompts, accuracy
  behavior, the `_startTimeoutSeconds` timeout) has not been exercised on
  Android/iOS hardware.
- **`GpsDebugOverride` ships an inert component reference in the scene.**
  Since the class doesn't exist in a device build, Unity nulls the
  component into a harmless "missing script" stub rather than crashing —
  accepted tradeoff for Editor dev convenience, called out here so it
  isn't mistaken for an oversight later.

## Commits

- `9109cd7` — feat: wire outdoor GPS/compass navigation with debug override
  for testing
- `3a4e937` — fix: categorize PlayMode test assembly correctly so it's
  actually discovered
- `2a5567c` — fix: debug GPS override also bypasses IsReady gate in Editor

## Milestone 1 changes (2026-12-05)

CampusNav v2 is outdoor-only, so the v1 indoor pieces were removed:

- **Removed:** `ZxingQrScanner`, `IQrScanner`, `WaypointLocalizer`,
  `ArAnchoredArrow`, `AssemblyInfo.cs`, the ZXing plugin and its test, and
  the QR scanner component on the scene's AR Camera. The v1 commit
  "feat: integrate QR scanning via ZXing.Net" is now history only.
- **Data format (`MapData.cs`):** no floors, QR anchors or elevator edges.
  `CampusData` holds `buildings` plus one flat footpath graph
  (`waypoints`, `edges`). Buildings gain `aliases` and `floors`; waypoints
  gain a `type` (PathNode / Entrance / Landmark), `name` and `aliases`.
- **Search:** `RoomSearchIndex` → `PlaceSearchIndex`, matching building
  names, aliases and landmarks; names starting with the query rank first.
- **Controller:** `NavigationModeController` keeps its name (scene
  reference) but has one outdoor mode. It exposes `Campus`, `Graph`,
  `CurrentPath`, `CurrentPathIndex` and an `OnRouteChanged` event for the
  map work in later milestones.
- **Bug fix:** `NavigateTo` used to force-skip the first waypoint after the
  start node, so the arrow pointed past the next junction. It now advances
  only when the user is within the arrival radius.
- **Sample data:** `sample_campus.json` is now an outdoor sample (2
  buildings, a gate, a canteen, a detour path). Real DSCE data is
  milestone 2.

## AR guidance (milestone 3)

The 2D HUD arrow above is hidden in the scene now (its `OutdoorArrow` image is inactive). It turned with the raw compass, which is unreliable while the phone is held upright for the camera. The **AR Guidance** object replaces it with three components:

| Component | Job |
| --- | --- |
| `ArNorthAligner` | Adds a `TrackedPoseDriver` to the AR Camera, so it follows the phone. It keeps a `NorthAlignment`, the compass bearing of the AR world's +Z axis. Magnetometer samples are blended in slowly, and walking samples (GPS track vs AR camera track over 10 m or more) count for much more. |
| `ArGuidanceArrow` | Builds a vertex-coloured 3D arrow mesh (shader `Sprites/Default`, always included). It places the arrow 1.5 m ahead and 0.5 m below the camera, at world yaw = bearing to target − alignment offset. |
| `NavigationHud` | A UI built in code: banner (place, distance, turn), Places list, Save spot, Stop. It creates an EventSystem if the scene has none. Saved spots are kept in `PlayerPrefs`. |

`NavigationModeController` now:
- loads `dsce_places.json`;
- places any waypoint with `hasGps` from its lat/lon;
- falls back to straight-line guidance (`IsDirect`) when there is no footpath route;
- raises `OnArrived` within 8 m of the destination.

The app is locked to portrait, because the magnetometer maths assumes screen axes = camera axes.

**Editor testing:** the aligner uses `GpsDebugOverride`'s heading as the direction the static camera faces. Press Q/E and the arrow and the "Turn left/right" text should follow.

**On a phone:**
1. Go outdoors and wait for a GPS fix (the banner shows ±m).
2. Tap **Save spot**, walk 50–100 m away, then tap **Places → Saved spot 1**.
3. Point the camera around until the arrow appears. Walk 10 m or more in a straight line; the status line changes to "direction checked by walking".
