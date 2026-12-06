# Campus data tools

How DSCE map data gets from OpenStreetMap into the app:

```
OpenStreetMap (.osm) ─► map-editor (name, floors, aliases, entrances, missing paths, landmarks)
                     ─► export.geojson ─► converter ─► Assets/StreamingAssets/dsce_campus.json
```

## 1. Map editor (`map-editor/index.html`)

A single-page tool, also published as the **DSCE Isometric Campus Map** artifact on claude.ai. Open either one in a browser.

1. Use the **Download the campus area** link to get the `.osm` file, then load it. You can also reload a `.geojson` you exported earlier.
2. **Select** mode: tap a building to set its name, aliases (comma-separated, e.g. `CSE, Computer Science`), floors, and **Set entrance**. Then tap the door; the tap snaps to a nearby path point. Tap a path to delete a wrong one.
3. **Draw path**: tap along a footpath OpenStreetMap is missing, then **Finish path**. Taps near an existing path point or entrance snap to it, which keeps the network connected.
4. **Add landmark**: tap the spot, then give it a name, aliases and a type (gate, canteen, parking, hostel, ground, office, other).
5. The checklist lists named buildings that still have no entrance. Those won't be searchable in the app.
6. **Export GeoJSON**, then **Copy**, and save the text as a file, e.g. `tools/data/dsce_export.geojson`.

Edits are kept in that browser between visits; **Clear saved session** forgets them. Entrance nodes tagged in OpenStreetMap are picked up automatically.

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
- To rename, edit `TEMP_NAMES`, `ALIASES` and `LANDMARKS` at the top of `build_draft_geojson.py`, then rerun both commands.
- `--join-gaps 10` links footpath pieces that stop within 10 m of the network. The OSM path to the Main Gate needed this.

## 2D campus map page (`campus-map-2d/`)

`index.html` shows the OSM campus north-up with numbered blocks. It can overlay the illustrated campus map (`campus-map-illustrated.webp`), which is rotated and fitted to OSM by least squares (about 3–15 m error). Names typed there can be copied out as JSON. `template.html` plus `campus_geometry.json` produce `index.html`. The page is also published as the "DSCE 2D Campus Map" artifact.
