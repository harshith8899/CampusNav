# Campus data tools

How DSCE map data gets from OpenStreetMap into the app:

```
OpenStreetMap ─► campus-map-2d/campus_geometry.json ─► data/build_draft_geojson.py ─► converter ─► Assets/StreamingAssets/dsce_campus.json
                                                            ▲
                          map editor ─► data/dsce_corrections.json (names, entrances, places, paths)
```

## 1. Map editor (`map-editor/`)

A page for correcting the campus map, published as the **DSCE map editor** artifact on claude.ai. It works on a phone, so it can be used walking around campus.

- **Select**: tap a building to type its real name, other names people search for, and floors, then **Save and confirm**. Amber edges mark names not confirmed yet. **Move entrance** puts the door where you tap on the building's edge. **Not a building** drops it from the app.
- **Add place**: tap a spot to add a gate, ground, parking, garden and so on. Tap a place to rename, **Move** or delete it.
- **Draw path**: tap along a footpath the map is missing. Taps near a path, entrance or place snap onto it so routes connect. Tap an existing path to remove it.
- **Illustrated map** overlays the campus poster for comparison. **Undo** steps back.

**Live for the team at https://harshith8899.github.io/CampusNav/map-editor/** (GitHub Pages, deployed by `.github/workflows/map-editor-pages.yml` on every push to `main` that touches the editor or `tools/data/dsce_corrections.json`). There, edits save on the teammate's device. **Download file** gives `dsce_corrections.json` to send in or commit, and **Add a file** merges someone else's file into yours (the newer edit of each building or place wins; removed and drawn paths are pooled). Everyone starts from the committed corrections, so commit merged files to share progress. On Pages, **Show me** puts your GPS position on the map, and a building or place can be moved to where you're standing.

On the claude.ai artifact, edits save to the artifact's database (and to the browser). To bring them into the app, ask Claude to apply the map editor's corrections. Claude reads them, writes `tools/data/dsce_corrections.json` and reruns the two draft commands below. **Copy as text** gives the same JSON, for when the page can't save online.

`make_editor_data.py` writes `editor-data.json`, the page's starting data. Rerun it after changing the OSM geometry or the defaults in `build_draft_geojson.py`, then republish the page.

## 2. Converter (`converter/geojson_to_campus.py`)

Python 3.9+, standard library only.

```powershell
python tools/converter/geojson_to_campus.py tools/data/dsce_export.geojson -o Assets/StreamingAssets/dsce_campus.json
```

- It joins paths that cross, touch, or end within 1.5 m of another path, and merges points closer than 1 m.
- It connects each entrance and landmark to the nearest point on a path.
- It uses the same GPS-to-metre maths as `Assets/Scripts/Utils/GeoConverter.cs`, around the DSCE origin (12.909477, 77.566833).
- Warnings list what needs fixing in the editor: buildings without an entrance, entrances more than 40 m from any path, and places not connected to the main network. Add `--strict` to fail when there are any.

## Tests

```powershell
python -m unittest discover -s tools/converter -v
```

The Unity EditMode test `ConverterOutputCompatibilityTests` loads `converter/testdata/sample_export_campus.json` through `MapData`, search and A*. If you change the converter's output, regenerate that fixture:

```powershell
python tools/converter/geojson_to_campus.py tools/converter/testdata/sample_export.geojson -o tools/converter/testdata/sample_export_campus.json --name "Converter Fixture"
```

## Draft DSCE data (temporary names)

Until the real block names are known, the app uses a draft built straight from OpenStreetMap:

```powershell
python tools/data/build_draft_geojson.py
python tools/converter/geojson_to_campus.py tools/data/dsce_draft.geojson -o Assets/StreamingAssets/dsce_campus.json --name "DSCE (draft)" --join-gaps 10
```

- The blocks matched to the illustrated campus map are called "Block <its number>". The rest are "Building B<n>", using the numbers on the 2D map page. Each entrance goes where the building comes closest to a footpath.
- Corrections from the map editor in `tools/data/dsce_corrections.json` are applied on top (real names, aliases, floors, entrances, places, removed and added paths). `TEMP_NAMES`, `ALIASES` and `LANDMARKS` are only the starting defaults.
- `--join-gaps 10` links footpath pieces that stop within 10 m of the network. The OSM path to the Main Gate needed this.

## 2D campus map page (`campus-map-2d/`)

`index.html` shows the OSM campus north-up with numbered blocks. It can overlay the illustrated campus map (`campus-map-illustrated.webp`), which is rotated and fitted to OSM by least squares (about 3–15 m error). Names typed there can be copied out as JSON. `template.html` plus `campus_geometry.json` produce `index.html`. The page is also published as the "DSCE 2D Campus Map" artifact.
