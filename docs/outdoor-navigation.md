# Outdoor GPS/Compass Navigation

Status as of 2026-09-21. Covers `NavigationScene.unity`'s outdoor path: GPS
position → compass-relative HUD arrow → weak-signal banner, plus an
Editor-only way to test it without real GPS hardware.

## What's wired up

**Scene (`Assets/Scenes/NavigationScene.unity`)**
- `NavigationController` → `NavigationModeController`, with `_gpsNavigator`
  and `_outdoorArrow` wired to the objects below. (`_localizer`/`_arArrow`,
  the indoor fields, are still unassigned — see "Next up".)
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
    fakes a fix at `OUT_MAIN_GATE`, calls `NavigateTo("BLDG_A_ENTRANCE")`,
    asserts the arrow's target matches the next waypoint's local position.
  - `DebugApplyOverride_WhenRealLocationServiceUnavailable_StillMakesIsReadyTrue`
    — regression test for the `IsReady` bypass above.
- `Assets/Tests/EditMode/NavigationSceneStructureTests.cs` — unchanged,
  still guards that the scene's root hierarchy exists.

Last verified via Unity 2022.3.62f3 batch mode (`-runTests`): **PlayMode
2/2 passed, EditMode 9/9 passed**, clean compile across all four
assemblies.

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
- **Indoor nav isn't wired.** `NavigationModeController._localizer` and
  `_arArrow` are still unassigned in the scene — `WaypointLocalizer` and
  `ArAnchoredArrow` exist in the codebase but nothing in the scene
  instantiates/wires them yet. That's the natural next section.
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
