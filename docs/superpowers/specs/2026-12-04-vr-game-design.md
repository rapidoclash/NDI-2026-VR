# Museum game (VR and PC): design

Date: 2026-12-04. Repository: fork `rapidoclash/NDI-2026-VR` of `LePetit45/NDI-2026`, from `main` (`4e37b52`).

## Intent

A game version of the virtual museum: the visitor walks through the same rooms and sees the same exhibits and texts as on
the site, on a PC screen or in a Meta Quest headset. It is a personal extension of the museum, not a Nuit de l'Info
deliverable. The site stays the reference: the game reuses its content, its Blender rooms and its server, and changes none
of them except where this document says so.

## Goals, in build order

1. **Rooms and exhibit sheets.** The hall and the six themed rooms in 3D, with the look of the Blender renders, each
   exhibit on its plinth. Coming close to an exhibit, or pointing at it, opens its sheet with the same fields as the
   site's (title, year, text, picture). `source` (real/imagined) is not shown, as on the site (spec: "non affiché").
2. **Museum plan.** A map of the rooms with the player's position; in VR on the wrist, on PC on a key.
3. **Hall slot machine as a real machine.** A 3D machine with a lever that moves and reels that spin; it plays like
   the site's: the reels stop on a room and the player is sent to it.
4. **AI guide, by voice and by text.** A **generic connector** (below); for tests it is plugged into a local model
   served by Ollama, no production provider yet.
5. **Live visit driven by an AI.** The game shows a visit code and carries out the orders the site's server already
   sends (move, open an exhibit, play the slot machine), so an AI assistant connected over MCP can drive the game as it
   drives the site.
   *Since goal 4 (2026-12-15):* the game already has a visit and carries out these orders, for the guide's sake; goal 5
   is left with showing the visit code to the player and checking an external MCP assistant drives the game.
   *Done on 2026-12-15* ([design](2026-12-15-game-visit-code-design.md)): the code is shown on a hall sign, on the
   left controller and on the PC screen.

Each goal is usable on its own before the next starts.

## Non-goals

- No change to museum content, and no content written in the game: it comes from the data files.
- No multiplayer, no avatar, no scoring.
- No production AI provider wired in this phase (OpenRouter is likely later); only local Ollama for tests.
- No live download of content from the server in this phase (possible later, to refresh the built-in copy).

## Anti-goals (failure even if it works)

- An exhibit, room or position hardcoded in the game, or placed by hand in a Unity scene.
- An AI key (OpenRouter or other) inside the game build: anyone can extract it from a Quest APK.
- A fictional invention shown as a real fact: the game shows the content exactly as written in the data, adds no claim
  of its own, and its guide gets the same instructions as the site's guide.
- Rooms that look like flat-coloured boxes: the Blender look is part of what the game is.
- Motion sickness in VR because smooth locomotion is the only way to move.

## Constraints

- **Platforms:** Meta Quest standalone (Android), Quest on PC (Link / Air Link), PC without headset (keyboard and mouse).
- **No headset available for now:** a goal is done when it works on PC (with and without the Meta XR Simulator). Trying
  it on a real Quest is a separate validation step, run when a headset is available; until then VR is reported as
  "tested in the simulator only", never as working. (Builder's call, to avoid blocking on hardware.)
- **Machines:** Blender 5.3 and Unity run on Windows. The Unity project is worked on from a Windows-side clone of the fork
  (e.g. `D:\NDI-2026-VR`), not through the WSL file system.
- **Quest budget:** mobile GPU, so the rooms need a lighter quality level there (fewer polygons, smaller textures,
  baked lighting), targeting 72 fps.
- **Repository rules (`AGENTS.md`) carry over:** code and docs in English, user-facing text and content in French,
  secrets in environment variables only, rooms/positions/exhibits only from the data files.
- **The museum server API is the contract for goals 4 and 5:** `POST /api/visits`, `PUT /api/visits/:code/view`,
  `GET /api/visits/:code/events` (SSE, `command` events of type `move` / `open` / `slot`), `/api/guide`.

## Approaches

### Where rooms and exhibit positions come from

The data gives an exhibit's place as an angle on a panorama (`yaw`, `pitch` from a node), not a 3D position, so the game
needs another source for it.

- **A. Blender exports the rooms with named anchors (chosen).** The Blender generator (`blender/`) already reads the
  data and puts a plinth in the direction of every exhibit marker, and a camera on every node. On export it also writes
  an empty object per plinth (`item:<item-id>`), per node (`node:<node-id>`) and for the slot machine (`slot`). Unity
  finds the anchors by name and puts each exhibit and its sheet there. One source for the rooms (Blender), one for the
  content (JSON), nothing hardcoded. Cost: the export step in the generator.
- B. Bare rooms exported, exhibits placed by hand in Unity. Faster to start, but every new exhibit means editing a Unity
  scene, against the repository rules.
- C. Rooms generated again in Unity (C#). Two generators to keep in step and the Blender look lost.

### How the game gets the content

- **Built-in copy (chosen).** A Unity editor step copies `src/data/museum.json`, `src/data/rooms/*.json` and
  `public/images/` into the project before a build. The visit works offline on Quest; only the guide and the live visit
  need the network.
- Download from `/api/museum` at start. Always fresh, but no visit at all without network.

### Project layout

- **Unity project in `game/` of the fork (chosen)**, next to the site, so the copy step reads `src/data` directly and
  `upstream` merges bring new content.
- **Unity 6 LTS, URP** (required for a good Quest result), **OpenXR + XR Interaction Toolkit**, Meta XR Simulator for
  headset-less tests. One project, two quality levels: Quest, and PC (with or without headset).

## Design

### Content

- `MuseumData`: C# types mirroring `src/data/schema.ts` (museum, room, node, link, marker, item), loaded from the
  built-in JSON. One loader, used by every other part: the rest of the game never reads the files.
- Validation at load: every `item:` anchor of the rooms has an item in the data and every item placed in the data has an
  anchor; a missing one is logged and shown as an empty plinth, never invented.
- Exhibit pictures: the site's WebP files are converted to a Unity-readable format by the copy step if needed.

### Rooms

- The generator gets an export mode (e.g. `--export glb`) writing one file per room into `blender/out/` (git-ignored),
  with the anchors, and without the render-only parts (cameras, panorama settings). Room order and doors stay those of
  the generator, which come from the data.
- **Procedural materials are baked to images at export.** Every material in `blender/museum/materials.py` is a Cycles
  node graph with no image texture, which glTF/FBX cannot carry. The export UV-unwraps the meshes and bakes base colour,
  roughness and normal per material (or per room atlas) to image files, with a consistent texel density. Two sizes are
  baked or derived: one for PC, a smaller one (e.g. 1024 px) for Quest. This is the largest job of goal 1.
- **The exported rooms and baked textures are committed under `game/`, with Git LFS**, so the game builds without
  Blender. Re-exporting is a manual step when the rooms or the data change; the copy step checks that the anchors still
  match the data and fails loudly when they don't.
- The slot machine of the hall (`themes.slot_machine`) is exported as separate objects for the body, the lever and the
  reels, so Unity can move them.
- Quest level: decimated meshes, textures capped (e.g. 1024 px), lighting baked in Unity. PC level: full meshes and
  real-time lights where they matter.

### Exhibits and sheets

- At each `item:` anchor: the exhibit's picture on the plinth (as on the site's frames) and a world-space panel showing
  the sheet when the player is close or points at it (VR ray, PC crosshair).
- The sheet shows the same fields as the site's (`src/ui/sheet.ts`), in French; `source` is not shown.

### Movement

- VR: teleport by default, smooth locomotion and snap turn as options. Smooth locomotion darkens the edges of the view (tunneling vignette).
- PC: WASD + mouse look, click to interact.
- `node:` anchors are the places the live visit and the plan refer to: "move to node X" teleports there; the player's
  current node is the nearest anchor in the current room.

### Plan

- Built from the data (rooms, `plan` coordinates of nodes, links), not from a picture; shows the player's position.
- VR: on the left wrist; PC: toggled with a key.

### Slot machine

- Pull the lever (VR grab, PC click): lever animation, reels spin and stop on a room drawn at random among the themed
  rooms, then the player is sent to that room's `entryNode`, with the same room labels as the site.
- When the order comes from a live visit (`slot` command), the reels stop on the room the server drew.

### AI guide connector

- An interface in the game, independent of any provider:
  - `IGuideConnector.Ask(conversation, question) -> answer` (text);
  - `ISpeechToText` and `ITextToSpeech` for the voice;
  - a `NullGuideConnector` returning a fixed French answer, used when nothing is configured;
  - an `OllamaGuideConnector` for tests and development, calling a local Ollama server (URL and model name are settings,
    e.g. `http://localhost:11434`); it receives the same guide instructions as the site (`server/guide-prompt.txt`).
    No key is involved, so a direct call from the game is acceptable here, for development builds only;
  - voice: stubs for now (speech-to-text and text-to-speech engines are chosen in a later step).
- A chat panel (typed text, keyboard on PC, system keyboard on Quest) and a push-to-talk button share the connector.
- When it is wired later, the real connector calls a server (e.g. the site's `/api/guide`), never a provider directly
  with a key in the build.

### Live visit

- The game creates a visit with `POST /api/visits`, shows the code, opens `GET /api/visits/:code/events` and carries out
  `move`, `open` and `slot` commands with the same meaning as the site (node ids, item ids, room ids).
- It reports what the player sees with `PUT /api/visits/:code/view` (current node, open item, view direction).
- The server URL is a setting of the build, not a constant in code. During development it points to a server run from
  the fork (`npm run dev:server`), not to the upstream team's deployment; a release build would need HTTPS, as Android
  blocks plain HTTP by default.

## Left to the builder

- Exact Unity package versions, project structure inside `game/`, script names.
- Export format (glTF/GLB or FBX) and the Unity importer.
- Sheet layout and plan look, within the site's style.
- How "pointing at an exhibit" is detected, and the distance that opens a sheet.
- Converting the site's `yaw`/`pitch` of `lookAt` in commands to a 3D view direction from the node anchor.
