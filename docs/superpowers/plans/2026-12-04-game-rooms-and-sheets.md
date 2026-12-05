# Game goal 1, rooms and exhibit sheets: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Walk through the hall and the six themed rooms in Unity, with the Blender look, and open each exhibit's sheet, on PC (keyboard and mouse) and with an XR rig tested in the Meta XR Simulator.

**Architecture:** The Blender generator gets a game export: it bakes its procedural materials to images, adds named anchors (`item:<id>`, `node:<id>`, `slot`) and writes one GLB per room, the item pictures as PNG and the museum JSON into `game/Assets/Museum/`. In Unity, a data layer loads that JSON (only reader of the content), an editor command builds the museum scene from the GLBs and the anchors, and runtime components show the sheets and move the player.

**Tech Stack:** Blender 5.3 (Cycles bake, glTF exporter), Unity 6000.5.4f1 (installed in `D:\Unity\Hub\Editor`), URP, glTFast (`com.unity.cloud.gltfast`), Newtonsoft JSON (`com.unity.nuget.newtonsoft-json`), Input System, OpenXR + XR Interaction Toolkit 3, Unity Test Framework (EditMode), Meta XR Simulator.

**Spec:** `docs/superpowers/specs/2026-12-04-vr-game-design.md`

## Global Constraints

- Rooms, positions and exhibits come only from `src/data/museum.json` and `src/data/rooms/<id>.json`; nothing hardcoded, nothing placed by hand in a scene.
- Code, comments, docs, commits in English; user-facing text in French.
- `source` (real/imagined) is never displayed.
- Sheet fields, as on the site (`src/ui/sheet.ts`): room name (in the room's `color`), year, title, authors, summary, "Le saviez-vous ?" + anecdote, picture; with no picture, the year shown large in its place.
- Exported rooms and baked textures are committed under `game/` with Git LFS; the game builds without Blender.
- Work happens in the Windows-side clone `D:\Workspace\Unity\NDI-2026-VR` (WSL path `/mnt/d/Workspace/Unity/NDI-2026-VR`); Blender is `D:\Blender\blender.exe`, Unity is `D:\Unity\Hub\Editor\6000.5.4f1\Editor\Unity.exe`, called from WSL with `wslpath -w` paths.
- A goal is done on PC + simulator; VR is reported as "tested in the simulator only" until tried on a real Quest. The Android build module is not installed yet: no Quest build in this plan.
- Commits follow Conventional Commits, on a `feature/` branch of the fork, merged into the fork's `dev` by PR.
- Item pictures shown in the game are capped at 1024 px on Android through Unity import overrides; room textures likewise.

## Review Focus

1. An item in the data whose plinth was skipped by the generator (`marker_plinths` skips a marker when `dist < 1.2`): it must be reported by the export and by the anchor check, never silently missing. Test in Task 2 and Task 5.
2. An item with `image: null`: its sheet shows the year in place of the picture and its plinth shows no frame, no error. Test in Task 7.
3. Texts at their maximum lengths (title 100, authors 150, summary 500, anecdote 300 characters) with French accents and typographic apostrophes: the sheet shows them whole, no clipped or missing glyphs. Test in Task 7.
4. Two exhibits close to each other (same room, plinths about 1.5 m apart): the sheet opened is the one the player points at or is closest to, and it switches cleanly. Test in Task 7.
5. Re-running the export after a change in the data (an item removed): the stale anchor and picture disappear from `game/` and Unity reports nothing missing. Test in Task 4 and Task 5.

---

### Task 1: Workspace, branches and Git LFS

**Files:**
- Create: `game/.gitignore`, `.gitattributes`

- [ ] **Step 1:** Push `docs/vr-game-design` to the fork and open a PR into a new `dev` branch of the fork, created from `main` (`git push origin main:dev`). Expected: `dev` exists on `rapidoclash/NDI-2026-VR`.
- [ ] **Step 2:** Clone the fork to `D:\Workspace\Unity\NDI-2026-VR`, add `upstream`, check out `dev`, create `feature/game-rooms`. Set `core.autocrlf false` in that clone.
- [ ] **Step 3:** Ask the user to run `! sudo apt install git-lfs` in WSL (needs their password), then `git lfs install` in the clone. Expected: `git lfs version` prints a version.
- [ ] **Step 4:** Write `.gitattributes` tracking with LFS: `game/**/*.glb`, `game/**/*.png`, `game/**/*.exr`, `game/**/*.fbx`. Write `game/.gitignore` with Unity's standard ignores (`Library/`, `Temp/`, `Obj/`, `Build/`, `Builds/`, `Logs/`, `UserSettings/`, `MemoryCaptures/`, `*.csproj`, `*.sln`, `Captures/`).
- [ ] **Step 5:** Commit: `chore(game): track game assets with Git LFS`.

### Task 2: Anchors in the Blender build

**Files:**
- Create: `blender/museum/anchors.py`, `blender/tests/test_anchors.py`
- Modify: `blender/museum/rooms.py` (`marker_plinths`, `cameras`), `blender/museum/themes.py` (`slot_machine`)

**Interfaces:**
- Produces: `anchors.add(collection, kind: str, ident: str | None, location: Vector, yaw_deg: float) -> bpy.types.Object` creating an empty named `f'{kind}:{ident}'` (or `kind` alone when `ident` is None), with custom property `museum_anchor = kind`. `RoomBuilder.anchors: list[dict]` entries `{kind, id, room, position: [x, y, z], yaw}` in world coordinates (metres, Blender axes), and `RoomBuilder.skipped: list[str]` of item ids whose plinth was not placed.
- Kinds: `item` at the top centre of the plinth (z = plinth top), yaw facing the visitor (direction `facing`); `node` on the floor (z = 0) at the camera position, yaw 0 = top of the plan; `slot` at the slot machine's front, facing the room.

- [ ] **Step 1: Write the failing test** `blender/tests/test_anchors.py`, run by Blender, exiting 1 on failure. It builds the scene with `build_museum.build` and asserts:
  - every node id of the data has exactly one `node:<id>` empty;
  - every item placed by a marker has exactly one `item:<id>` empty, or is listed in its room's `skipped`;
  - exactly one `slot` empty exists, in the hall;
  - every anchor's world position matches its `RoomBuilder.anchors` entry within 1 mm.
- [ ] **Step 2: Run it and check it fails.** Run: `"/mnt/d/Blender/blender.exe" -b --factory-startup --python "$(wslpath -w blender/tests/test_anchors.py)"`. Expected: exit 1, `no node:` anchor found.
- [ ] **Step 3: Implement** `anchors.add` and call it from `marker_plinths` (item), `cameras` (node) and `themes.slot_machine` (slot). Anchors are parented like the room's other objects so they follow the room's pivot; positions in `RoomBuilder.anchors` are read back from `matrix_world` after parenting. A skipped marker appends its item id to `skipped` and prints `[museum] item <id>: no room for a plinth`.
- [ ] **Step 4: Run the test.** Expected: exit 0, `anchors ok: 14 nodes, N items, 1 slot`.
- [ ] **Step 5:** Render one preview (`--render preview --only hall --res 480 --samples 8`) and check the image is unchanged by eye (empties do not render).
- [ ] **Step 6: Commit** `feat(blender): name anchors for exhibits, nodes and the slot machine`.

### Task 3: Bake procedural materials

**Files:**
- Create: `blender/museum/bake.py`, `blender/tests/test_bake.py`

**Interfaces:**
- Consumes: the built scene (`build_museum.build`).
- Produces: `bake.bake_room(collection, out_dir: str, texel_per_m: int = 256, max_px: int = 2048) -> list[str]` (written image paths). After it runs, every mesh object of the collection has one UV map `UVMap`, and a single Principled material named `baked_<object>` whose Base Color, Roughness, Normal and (when the source emits) Emission inputs come from image textures `<object>_color.png`, `<object>_rough.png`, `<object>_normal.png`, `<object>_emit.png` in `out_dir`.

Rules:
- Text objects (`FONT`) are converted to meshes first; boolean modifiers are applied.
- UVs: Smart UV Project (angle 66°, island margin 0.02), then pack. Image size = next power of two of `sqrt(surface area) * texel_per_m`, clamped to `[64, max_px]`.
- Passes: DIFFUSE colour only (no direct/indirect), ROUGHNESS, NORMAL (tangent space), EMIT when the material has an emission strength > 0. Cycles, 16 samples, margin 8 px.
- Materials with transmission (glass cases) are not baked: they get a material named `glass` (Principled, transmission 1) that Unity maps to its own transparent material.

- [ ] **Step 1: Write the failing test** `blender/tests/test_bake.py`: builds only the `energie` room, bakes it to a temporary folder under `blender/out/test-bake/`, and asserts every mesh has `UVMap`, a `baked_` or `glass` material, each referenced image exists, is between 64 and 2048 px, and the colour image of `energie_sol` is not uniform (standard deviation of its pixels > 0.01).
- [ ] **Step 2: Run it and check it fails.** Expected: `ModuleNotFoundError: museum.bake`.
- [ ] **Step 3: Implement** `bake_room`.
- [ ] **Step 4: Run the test.** Expected: exit 0 on the RTX 3070 (OptiX) in a few minutes.
- [ ] **Step 5: Commit** `feat(blender): bake procedural materials to textures`.

### Task 4: Game export (rooms, pictures, data)

**Files:**
- Create: `blender/export_game.py`, `blender/tests/test_export.py`
- Modify: `blender/README.md` (a "Game export" section)

**Interfaces:**
- Consumes: `anchors` (Task 2), `bake.bake_room` (Task 3).
- Produces, under `game/Assets/Museum/` (the folder is emptied of these files before writing, so removed items disappear):
  - `Rooms/<room-id>.glb`: one per room, world coordinates (all rooms placed at the Unity origin assemble the museum), anchors included as glTF nodes, no cameras, lights included (`KHR_lights_punctual`), Y up;
  - `Rooms/anchors.json`: `{ "rooms": { "<room-id>": { "anchors": [{kind, id, position, yaw}], "skipped": [ids] } } }`, positions converted to Unity axes (x, y up, z) in metres;
  - `Resources/Data/museum.json` and `Resources/Data/rooms/<id>.json`: byte-identical copies of `src/data`;
  - `Resources/Images/<room-id>/<item-id>.png`: each item `image` converted from WebP with Blender's image API.
- Run: `blender -b --factory-startup --python blender/export_game.py -- [--only room1,room2] [--texel 256]`.

- [ ] **Step 1: Write the failing test** `blender/tests/test_export.py`: runs the export for `hall,energie` into the real folder, then asserts the two GLBs exist and are > 100 kB, `anchors.json` lists `node:hall` and every item of `energie`, the JSON copies equal their sources byte for byte, and each `energie` item with an image has its PNG. Then it writes a fake `Resources/Images/energie/stale.png`, reruns, and asserts the file is gone.
- [ ] **Step 2: Run it and check it fails.** Expected: export script missing.
- [ ] **Step 3: Implement** `export_game.py`: build, bake each room into `blender/out/bake/<room>/`, select the room's collection, export with `bpy.ops.export_scene.gltf(export_format='GLB', use_selection=True, export_apply=True, export_cameras=False, export_lights=True, export_extras=True, export_yup=True)`, write `anchors.json`, copy data, convert pictures.
- [ ] **Step 4: Run the test.** Expected: exit 0.
- [ ] **Step 5: Run the full export** (all rooms). Expected: 7 GLBs, a summary `[museum] export: 7 rooms, N items, 0 skipped` (or the skipped ids listed).
- [ ] **Step 6: Commit** the scripts and README, then the exported assets in a separate commit: `feat(blender): export rooms for the game` and `chore(game): export rooms and content`.

### Task 5: Unity project and data layer

**Files:**
- Create: `game/` (Unity project: URP, packages), `game/Assets/Museum/Scripts/Data/MuseumData.cs`, `MuseumLoader.cs`, `AnchorCheck.cs`, `Museum.Data.asmdef`; `game/Assets/Museum/Tests/Editor/MuseumLoaderTests.cs`, `AnchorCheckTests.cs`, `Museum.Tests.Editor.asmdef`; `game/README.md`

**Interfaces:**
- Produces (namespace `Museum.Data`):
  - `class MuseumIndex { Meta Meta; List<string> Rooms; }`, `class Meta { string Title, Subtitle, StartNode; }`
  - `class Room { string Id, Kind, Name, Tagline, Color, EntryNode; List<Node> Nodes; List<Item> Items; }`
  - `class Node { string Id, Name, Panorama; PlanPoint Plan; List<Link> Links; List<Marker> Markers, Visible; Angle SlotMachine; string RoomId; }`
  - `class Item { string Id, Title, Authors, Summary, Anecdote, Image, Source; int Year; string RoomId; }` (`Image` null when absent)
  - `class MuseumContent { Meta Meta; IReadOnlyList<Room> Rooms; Room GetRoom(string id); Node GetNode(string id); Item GetItem(string id); }`
  - `static MuseumContent MuseumLoader.Load(Func<string, string> readText)`; `readText("museum")` / `readText("rooms/<id>")` returns JSON; `MuseumLoader.LoadFromResources()` uses `Resources.Load<TextAsset>("Data/" + name)`.
  - `static IReadOnlyList<string> AnchorCheck.Problems(MuseumContent content, AnchorsFile anchors)`: French-free English messages, e.g. `item "x" has no anchor (skipped by the export)`, `anchor item:"y" has no item in the data`, `node "z" has no anchor`.
- Project creation: `Unity.exe -batchmode -createProject <game> -quit`, then packages added to `Packages/manifest.json` and URP assets created by an editor script `Museum/Setup/Create URP assets` run with `-executeMethod`. Tests run with `Unity.exe -batchmode -projectPath <game> -runTests -testPlatform EditMode -testResults <game>/Logs/tests.xml`.

- [ ] **Step 1:** Create the project, add packages, URP assets, assembly definitions; commit `chore(game): create the Unity project`. Expected: an empty EditMode run reports 0 tests, exit 0.
- [ ] **Step 2: Write failing tests** `MuseumLoaderTests`: loading the real `Resources/Data` gives 7 rooms in `museum.json` order, `GetNode("hall")` exists, every item has `RoomId` of the file it came from, `image: null` loads as `Image == null`, `$schema` keys are ignored; a room missing from the files throws `MuseumDataException` naming it. `AnchorCheckTests` (fixtures built in code): a skipped item gives the "skipped" message; an extra anchor gives the "no item" message; the real export gives zero problems.
- [ ] **Step 3: Run them and check they fail** (types missing).
- [ ] **Step 4: Implement** the types (Newtonsoft, camelCase), the loader and the check.
- [ ] **Step 5: Run the tests.** Expected: all pass.
- [ ] **Step 6:** Add an editor menu `Museum/Check content` running `AnchorCheck` and logging each problem as an error. Commit `feat(game): load the museum content and check room anchors`.

### Task 6: Museum scene built from the data

**Files:**
- Create: `game/Assets/Museum/Scripts/Editor/SceneBuilder.cs`, `game/Assets/Museum/Scripts/World/ExhibitAnchor.cs`, `NodeAnchor.cs`, `game/Assets/Museum/Materials/Glass.mat`; `game/Assets/Museum/Tests/Editor/SceneBuilderTests.cs`
- Generated: `game/Assets/Museum/Scenes/Museum.unity` (committed, rebuilt by the command)

**Interfaces:**
- Consumes: `MuseumLoader`, `AnchorCheck`, the GLBs and `anchors.json`.
- Produces: `ExhibitAnchor : MonoBehaviour { string ItemId; }` on every `item:` node, `NodeAnchor : MonoBehaviour { string NodeId; }` on every `node:` node, `GameObject SlotAnchor` tagged `MuseumSlot`. Menu `Museum/Build scene` = `SceneBuilder.Build()`: refuses to run when `AnchorCheck.Problems` is not empty; instantiates the room prefabs in `museum.json` order at the origin; adds `MeshCollider` to every room mesh; puts floor meshes (`<room>_sol`) on layer `Floor`; replaces `glass` materials by `Glass.mat`; places on each `ExhibitAnchor` the item picture as a framed quad 0.6 m wide above the plinth (no frame when `Image` is null); marks room geometry static; saves the scene.

- [ ] **Step 1: Write failing tests** `SceneBuilderTests` (run on the built scene): one `ExhibitAnchor` per placed item and no other; one `NodeAnchor` per node; every room mesh has a collider; every `*_sol` mesh is on layer `Floor`; items with `Image == null` have no picture quad.
- [ ] **Step 2: Run, check they fail.**
- [ ] **Step 3: Implement** `SceneBuilder`.
- [ ] **Step 4: Run** `Museum/Build scene` in batch mode (`-executeMethod Museum.Editor.SceneBuilder.Build`), then the tests. Expected: pass.
- [ ] **Step 5:** Add `Museum/Capture views` (`ViewCapture.CaptureAll()`): renders 1280×720 PNGs from 1.6 m above every `NodeAnchor`, looking at yaw 0 and at its first exhibit, into `game/Captures/`. Run it, look at three captures (hall, energie, ville) and check the rooms are textured, not flat. Commit `feat(game): build the museum scene from the data`.

### Task 7: Exhibit sheets

**Files:**
- Create: `game/Assets/Museum/Scripts/Sheets/SheetModel.cs`, `ExhibitPicker.cs`, `SheetPanel.cs`, `ExhibitInteractor.cs`, `game/Assets/Museum/UI/SheetPanel.prefab`, `game/Assets/Museum/Fonts/` (a font covering French, e.g. Source Serif 4 and Inter, OFL, as TextMeshPro assets with Latin-1 + `’ « » – — …`); `game/Assets/Museum/Tests/Editor/SheetModelTests.cs`, `ExhibitPickerTests.cs`

**Interfaces:**
- Produces:
  - `record SheetModel(string RoomName, Color RoomColor, string Year, string Title, string Authors, string Summary, string AnecdoteTitle, string Anecdote, string ImagePath)`; `static SheetModel SheetModel.From(Item item, Room room)`: `AnecdoteTitle = "Le saviez-vous ?"`, `ImagePath = "Images/<room>/<item>"` or null; never reads `Source`.
  - `static string ExhibitPicker.Pick(Vector3 eye, Vector3 forward, IEnumerable<(string id, Vector3 position)> exhibits, float maxDistance = 2.5f, float maxAngle = 25f)`: the exhibit within `maxDistance` with the smallest angle to `forward` under `maxAngle`; ties broken by distance; null if none.
  - `SheetPanel : MonoBehaviour { void Show(SheetModel model); void Hide(); string ShownItemId { get; } }`: world-space canvas 0.9 × 1.2 m, placed beside the exhibit, facing the player; shows the year large when `ImagePath` is null.
  - `ExhibitInteractor : MonoBehaviour`: each frame, `Pick` from the active camera; on PC, opens the picked sheet on click or `E`, closes on `Escape` or when the pick is null for 1 s; in XR, the ray interactor's hover target opens it on trigger.

- [ ] **Step 1: Write failing tests.** `SheetModelTests`: fields copied from a real item; `AnecdoteTitle == "Le saviez-vous ?"`; `ImagePath` null when `Image` null; a model built from an item with `Source = "fiction"` contains no "fiction"/"réel" text anywhere. `ExhibitPickerTests`: two exhibits 1.5 m apart, looking at the second picks the second; behind the player picks null; beyond 2.5 m picks null; equal angles pick the nearer.
- [ ] **Step 2: Run, check they fail.**
- [ ] **Step 3: Implement** `SheetModel`, `ExhibitPicker`, `SheetPanel`, `ExhibitInteractor`.
- [ ] **Step 4: Run the tests.** Expected: pass.
- [ ] **Step 5:** In a capture (extend `Capture views` with one view per exhibit with its sheet open), check the longest texts of the data (find them with a small editor log: max length of each field) are whole and accents render. Commit `feat(game): show exhibit sheets`.

### Task 8: PC player

**Files:**
- Create: `game/Assets/Museum/Scripts/Player/PcPlayer.cs`, `game/Assets/Museum/Input/Museum.inputactions`, `game/Assets/Museum/Prefabs/PcPlayer.prefab`; `game/Assets/Museum/Tests/Editor/SpawnTests.cs`
- Modify: `SceneBuilder` (adds the PC player at the start node)

**Interfaces:**
- Consumes: `NodeAnchor`, `MuseumContent.Meta.StartNode`, `ExhibitInteractor`.
- Produces: `PcPlayer` (CharacterController, height 1.75 m, eye 1.6 m, walk 1.6 m/s, run 3 m/s with Shift, mouse look, cursor locked, `Escape` frees the cursor); `static Pose Spawn.At(NodeAnchor node)`: position of the anchor, rotation yaw 0 of the plan converted to Unity.

- [ ] **Step 1: Write the failing test** `SpawnTests`: the built scene's player starts on `NodeAnchor` `meta.startNode` within 1 cm.
- [ ] **Step 2: Run, check it fails. Step 3: Implement. Step 4: Run, pass.**
- [ ] **Step 5:** Ask the user to press Play in the Unity editor and walk hall → historique → … → ville → hall, opening one sheet per room, and to report anything wrong (walls passed through, stuck doors, unreadable sheets). Commit `feat(game): PC player`.

### Task 9: XR rig, quality levels, lighting

**Files:**
- Create: `game/Assets/Museum/Prefabs/XrPlayer.prefab`, `game/Assets/Museum/Scripts/Player/PlayerMode.cs`, `game/Assets/Museum/Scripts/Player/LocomotionSettings.cs`
- Modify: `SceneBuilder` (floors get `TeleportationArea`, both players added, `PlayerMode` picks one), project settings (OpenXR with Meta Quest feature group, quality levels `PC` and `Quest`, texture import overrides 1024 px on Android for `Rooms/` and `Images/`)

**Interfaces:**
- Produces: `PlayerMode.Current`: XR when an OpenXR display is running at start, PC otherwise. XR rig: XR Origin, teleport on layer `Floor` (default), snap turn 45°, smooth locomotion off by default and switchable in `LocomotionSettings` (persisted in `PlayerPrefs` key `museum.smoothLocomotion`), ray interactors opening sheets through `ExhibitInteractor`.
- Lighting: Blender lights imported by glTFast converted to Unity spot/point lights at bake time, mixed mode; lightmaps baked by `SceneBuilder.Build` (`Lightmapping.Bake`).

- [ ] **Step 1:** Implement, rebuild the scene, bake lighting. Expected: `Lightmapping` completes without errors; captures show soft lighting in all rooms.
- [ ] **Step 2:** Install the Meta XR Simulator, run Play with it as the OpenXR runtime, teleport through every room and open one sheet per room. Record the result as "tested in the simulator only".
- [ ] **Step 3:** Commit `feat(game): XR rig and quality levels`, push `feature/game-rooms`, open a PR into the fork's `dev`.
