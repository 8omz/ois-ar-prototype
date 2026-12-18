# OIS AR Interior Prototype

Mobile-first Unity AR & 3D/2D interior design prototype built for OIS Designs. Lets you scan or preview a room, drag furniture straight into the space, repaint walls and floors, load cached GLB models, and export/reopen room layouts as JSON.

## How to open & run

1. Open `ar-poc/` in **Unity `6000.3.31f1`** (Unity 6.3 LTS).
2. Open `Assets/_OIS/Scenes/AR_Sandbox.unity`.
3. Set the Game view to a mobile portrait ratio (e.g. `9:19.5` or `544x1168`) and press **Play**.

On Windows it runs in Unity **AR Foundation XR Simulation** (custom Scandinavian room prefab included under `Assets/_OIS/Prefabs/`). Platform code is isolated in `ARCapabilityProbe.cs` so the same project can target ARKit (iOS via Mac/Xcode) or ARCore (Android).

## Getting around the app

- **Projects:** Launch on the home screen (`Living Room AR` for live AR scan, plus 3D templates and any saved JSON exports below). Tap **`+ New`** to name a project and pick a starting mode (`Scan Room`, `Create a room`, `Open saved room JSON`, or `AI Furniture Studio`).
- **Adding & moving furniture:** Tap **`+ Furniture`** at the bottom to open the catalog, then **hold and drag** any piece straight into the room onto the floor (or tap it to drop it in front of you). Grab any placed item on the floor to move it around, and use the popup bar to rotate, resize, or delete it (with live `W x D x H` cm readouts).
- **Walls, floors & AI GLBs:** Open **`Surfaces`** to toggle Wall Paint Mode or swap floor finishes, or **`AI 3D`** to load local CC0 `.glb` fallbacks at runtime with `glTFast` (`StreamingAssets/Generated/`). Optional live Meshy API keys go in a local gitignored `Assets/_OIS/Secrets/ApiKeys.asset` (see `ApiKeys.example.asset`).
- **Switching views & exporting:** Use the top bar to switch between **`AR`**, **`3D`** (auto-cutaway orbit — swipe to spin, `+`/`-` to zoom), **`Walk`** (swipe to look, `Step` to move forward), and **`2D`** (top-down floor plan). Tap **`Export`** to save the room as `ois.roomlayout/0.1` JSON (`samples/last_exported_room_layout.json` in Editor, plus `Application.persistentDataPath/Exports/`).

## Repo layout

- `ar-poc/` — Unity 6.3 project (`Assets/_OIS/Scripts/` separated into `Core`, `Catalog`, `Placement`, `Generation`, `Scan`, `Platform`, `UI`, plus EditMode unit tests in `Tests/EditMode/`)
- `samples/` — `ois.roomlayout/0.1` sample and last exported JSON layouts
- `LICENSES.md` — Asset licenses (Kenney CC0-1.0 stock models and cached GLBs)
