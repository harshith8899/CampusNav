# CampusNav

An Android AR app for walking around the **DSCE campus** (Bengaluru). You search for a building, and the app guides you there with an arrow in the AR camera view. A live isometric 3D map of the campus shows your position at the same time.

Built with Unity 2022.3 LTS (URP) and AR Foundation / ARCore. Works fully offline: all campus data ships inside the app.

> **Status:** early development (see [Roadmap](#roadmap)). Outdoor GPS/compass guidance works on sample data, and the data, search and pathfinding layers are covered by tests. The isometric map, AR arrow, search UI and real DSCE data are not built yet. The code still contains indoor QR-scanning pieces from v1; milestone 1 removes them.

## Features (planned for the MVP)

- **Isometric campus map.** Every DSCE building appears as a 3D block, with footpaths and labels. You can pan, zoom and rotate the map.
- **Live position.** A "you are here" dot with a heading cone follows your GPS position and compass heading.
- **Search.** Results filter as you type, covering academic blocks, the library, canteen, gates, parking and hostels.
- **Walking routes.** The app finds the shortest path along campus footpaths to the building entrance.
- **AR guidance.** While navigating, the screen shows the AR camera view (about 70%) and the live map (about 30%) together. The AR view has an arrow, a turn-by-turn banner and an "arrived" state.
- **Offline and private.** Nothing is sent over the network, and location and camera frames never leave the device.

Out of scope for now: indoor navigation, iOS, and any backend.

## Roadmap

| # | Milestone | Status |
| --- | --- | --- |
| 0 | Unity project, AR/GPS settings, data layer tests, outdoor GPS/compass arrow with Editor GPS override | Done (Sep 2026) |
| 1 | Remove indoor code (QR scanning, indoor localizer) and simplify the data format for outdoor-only; keep tests green | Next |
| 2 | DSCE campus data: draw missing footpaths, mark entrances and aliases in the web map tool; GeoJSON → `dsce_campus.json` converter with tests | Planned |
| 3 | Isometric map: orthographic camera, building blocks, footpaths, labels, pan/zoom/rotate | Planned |
| 4 | Live position: "you are here" dot, heading cone, accuracy ring, recenter button | Planned |
| 5 | Search and routing: live search, route line, destination highlight | Planned |
| 6 | AR guidance: 70/30 AR + map split screen, 3D AR arrow, instruction banner, arrival state | Planned |
| 7 | Onboarding, permissions, accessibility; debug APK tested on campus | Planned |

## History

- **Feb 2026 — indoor home prototype.** A separate Unity app (`com.DefaultCompany.Indoornavigation`) navigated between rooms of a house using AR image markers and spawned AR arrows along the path. Its source was not kept; the build was recovered from the phone and is kept outside this repo as reference.
- **Sep 2026 — CampusNav v1.** Indoor + outdoor plan with QR-code anchoring. Built through the outdoor GPS/compass stage.
- **Dec 2026 — CampusNav v2.** Re-scoped to outdoor-only navigation on the DSCE campus with a live isometric map and AR guidance.

## How it works

```
OpenStreetMap data ─► web map tool (name buildings, draw missing paths, mark entrances)
                   ─► GeoJSON ─► converter ─► dsce_campus.json (bundled in the app)

dsce_campus.json ─► WaypointIndex ─► MapGraph ─► A* pathfinder ─► route
GPS + compass    ─► GpsCompassNavigator ─► live dot on the map + arrow in the AR view
```

Every position is converted into one local x/z coordinate space in meters, centred on a single GPS origin for the campus. This is what lets the map, the route and the user's dot line up.

## Project layout

| Path | Contents |
| --- | --- |
| `Assets/Scripts/Data` | Campus data schema (`MapData`), JSON loader, waypoint index |
| `Assets/Scripts/Search` | Name and alias search |
| `Assets/Scripts/Pathfinding` | Footpath graph and A* pathfinder |
| `Assets/Scripts/Navigation` | GPS/compass, guidance arrow, status banners, navigation controller |
| `Assets/Scripts/Minimap` | Builds building meshes from footprints; player marker and map camera |
| `Assets/Scripts/Utils` | GPS ↔ local meters conversion |
| `Assets/StreamingAssets` | Bundled campus data (currently `sample_campus.json`) |
| `Assets/Tests` | EditMode and PlayMode tests |
| `docs/` | Developer notes |

## Getting started

**Requirements**
- Unity **2022.3.62f3** with Android Build Support
- An ARCore-supported Android phone (Android 7.0 / API 24 or later)

**Open and run**
1. Clone the repo and open the folder in Unity Hub.
2. Open `Assets/Scenes/NavigationScene.unity`.
3. Press Play. In the Editor, `GpsDebugOverride` fakes a GPS position and heading: use WASD to move and Q/E to turn.

**Run the tests**
```powershell
& "<path to Unity 2022.3.62f3>\Editor\Unity.exe" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults editmode.xml
```
Use `-testPlatform PlayMode` to run the PlayMode tests.

**Build for Android**
In Unity, open File → Build Settings, choose Android, then Build and Run with a phone connected.

## Permissions

The app asks only for **Camera** (for the AR view) and **Location** (for GPS position). Both are used on the device only.

## Credits

Campus map data © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors, available under the ODbL.
