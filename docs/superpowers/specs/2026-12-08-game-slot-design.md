# Museum game, goal 3: hall slot machine

Date: 2026-12-08. Builds on [`2026-12-04-vr-game-design.md`](2026-12-04-vr-game-design.md) (goal 3, "Hall slot machine
as a real machine", and its "Slot machine" section), on goal 1 (rooms, sheets) and goal 2 (plan, `NodeTravel`), both
merged into the fork's `dev`. Unity project: `game/` (see `game/README.md`).

## Intent

The site's hall has a slot machine that sends the visitor to a room drawn at random (`src/ui/slot-machine.ts`). The game
already shows that machine in the hall, but as a still part of the hall's mesh. Goal 3 makes it a machine you play: a
lever you pull, three reels that really turn and stop on a room, then the trip to that room. It is the fun way to pick a
room, and goal 5 will reuse it when an AI plays it for the visitor.

## Goals

1. **A lever that moves.** VR: grab the lever ball and pull it down; releasing it past 60 % of its travel plays, as on
   the site (`PULL_THRESHOLD`); released before, it springs back and nothing happens. PC: aim at the lever and press
   E or click (the same input as opening a sheet); the lever goes down and comes back by itself.
2. **Reels that turn.** Three 3D drums behind the machine's windows. Each face shows one themed room: its colour and
   its name. They spin and stop one after the other on the same room, like the site's (three identical rooms, every
   time).
3. **The trip.** After the stop: "<room name> ! Départ dans 3… 2… 1", then `NodeTravel.GoTo(room.entryNode)` (fade,
   arrival facing the exhibits, as with the plan).
4. **Ready for goal 5.** A `Play(roomId)` entry point that pulls the lever and stops the reels on the given room, with
   the site's meaning (`slotMachine.play`): returns false if the room is not on the reels or a game is running. As the
   site's `slot` command does (`src/live/remote.ts`), a player who is not near the machine is first taken to it: `Play`
   travels to the `slot` anchor's front (fade, facing the machine), then pulls. Builder's call, so that goal 5 only has
   to call `Play`.

## Non-goals

- No network code (goal 5 wires the `slot` command to `Play`).
- No sound (no audio in the game yet).
- No picture on the faces (option B, rejected by the user: the faces carry colour and name).
- No change to the site's renders: the Blender change applies to the game export only.

## Anti-goals (failure even if it works)

- A room, colour or label written in the game's code: the faces come from `MuseumLoader` (rooms of kind `theme`, in
  data order). Adding a themed room to the data adds it to the reels without touching Blender or the scene.
- A machine that looks pasted on: the drums sit inside the cabinet's openings, lit by the hall's baked light and the
  machine's own light, not floating in front of flat windows.
- A teleport the player did not see coming: there is always the visible countdown first, and walking away cancels it.
- Input leaking: the pull that plays must not also open a sheet, and the plan or a sheet must not be usable to start a
  second game while one runs.

## Constraints

- Everything from the game design's constraints carries over: PC and XR (Meta XR Simulator only until a headset is
  available, reported as "tested in the simulator only"), Quest budget (the reels are three small meshes and one
  generated texture), French user-facing text, English code.
- Existing input: PC E or click opens a sheet (`ExhibitInteractor`, ray from the eye, 2.5 m); XR right trigger opens a
  sheet (ray, 4 m), the XR rig has `NearFarInteractor`s (grab with grip). The plan (goal 2) uses M on PC and the left
  wrist in XR.
- Blender: the hall is built by `blender/museum/themes.py` `slot_machine()`, whose parts go into one mesh per material
  (`RoomBuilder.mb`), so the lever and the reel windows are welded to the cabinet. Re-exporting the hall runs on Windows
  (`blender -b --factory-startup --python blender/export_game.py -- --only hall`) and replaces `game/Assets/Museum/Rooms/
  hall.glb` (Git LFS, ~40 MB).
- Tests are EditMode, run in batch mode (`game/README.md`); the Blender side has its pytest suite (`blender/tests/`).

## Approaches

1. **Blender exports the cabinet and the lever, Unity builds the reels from the data (chosen).** The game export
   leaves out the lever and the flat "7" screens from the welded mesh, opens a hollow behind each window, exports the
   lever as its own object pivoting at its hinge, and adds anchors for the lever hinge and the three reel centres.
   Unity builds the drums at start from the themed rooms. Data-driven, sharp text (TextMeshPro), no re-export when rooms
   change.
2. **Reels built in Blender with the room names baked in their texture.** Every room change would need a hall
   re-export, and baked text is blurry at the game's texel density. Dropped.
3. **Unity only, Blender untouched.** Impossible: the lever and windows are part of the cabinet mesh and cannot move or
   be hidden. Dropped.
4. **Scrolling strip behind flat windows, as on the site (option B).** Simpler, but flat up close in VR; the user chose
   real drums (option A).

The user chose option A; approach 1 is the builder's pick to build it, approved by the user.

## Design

### Blender (game export only)

- `slot_machine()` gets a game flag (the export sets it; the site's render build does not). With the flag:
  - the lever (pivot cylinder, rod, ball) is built into its own mesh builders and becomes an object named
    `slot_lever`, with its origin at the hinge and its rest pose as built today;
  - the three screens and their "7" texts are not built; behind each window the reel box is hollowed into a dark
    recess deep enough for a drum (the drum's radius is the builder's call; the window opening stays as today,
    0.17 × 0.26 m);
  - anchors are added: `slot:lever` at the hinge with the hinge axis as its yaw reference, and `slot:reel-0`,
    `slot:reel-1`, `slot:reel-2` at the drum centres (left to right seen from the front). The existing `slot` anchor
    stays.
- Without the flag the hall is built exactly as today (the site's panoramas must not change); a Blender test checks
  that the render build is unchanged in its mesh count and anchor list for the hall.
- `anchors.json` carries the new anchors; Unity's `AnchorCheck` reports a hall with a `slot` but no lever or reel
  anchors, as it does for nodes.
- The `slot_lever` object is baked like the rest (chrome and ball materials), so it keeps the Blender look.

### Reels (Unity)

- One drum per reel anchor: a prism with F faces around a horizontal axis parallel to the machine's front. F is the
  number of themed rooms repeated until there are at least 8 faces (6 rooms → 12 faces, each room twice), so the drum
  reads as round and the face in the window is flat enough. The faces of one drum are in data order.
- The faces' look comes from one texture generated at start (an atlas: one cell per room, its colour as background, its
  name in white Inter Bold, like the site's symbol tiles); the drum material is lit (URP Lit), so the hall's light
  reaches it. Builder's call between a generated texture and TextMeshPro labels on each face, as long as the text stays
  sharp at 1 m.
- Spin: each drum turns forward (top towards the back, as a real reel) for a set time, then eases into the face of the
  room drawn, centred in the window. Times as on the site: 1.4 s, 1.9 s, 2.4 s, so they stop left to right. Each drum
  makes at least two full turns before its stop. Between games the drums keep showing the last room.

### Lever

- PC: the eye's ray (same pick as `ExhibitInteractor`, 2.5 m) on the lever's collider shows "E ou clic : tirer le
  levier" in place of the sheet hint; pressing plays. The lever animates down (0.22 s, ease in) and springs back
  (0.6 s, elastic), as on the site.
- XR: the lever ball is grabbable (grip, near or far); while held, the lever's angle follows the hand around the hinge,
  clamped between rest and fully down. Released past 60 % of its travel: play; before: spring back. Builder's call on
  the XR Interaction Toolkit component, as long as the lever only turns about its hinge.
- While a game runs (spin and countdown), the lever cannot be pulled again (PC hint hidden, XR grab disabled).

### Messages

- A small text line on the machine, below the reels (on the chrome deck or just above it, builder's call), in French,
  as on the site: "Tentez votre chance !" at rest, "Ça tourne…" during the spin, "<room name> ! Départ dans N" during
  the countdown (N = 3, 2, 1).

### A game, from pull to trip

- The room is drawn uniformly at random among the themed rooms when the lever plays, unless `Play(roomId)` gave it.
- After the last reel stops, a 3 s countdown, then `NodeTravel.GoTo(entryNode)`.
- Walking away cancels: if the player's head goes more than 3 m (horizontally) from where it was when the game started
  (after `Play`'s trip, if any) during the spin or the countdown, the countdown stops, the text goes back to "Tentez votre chance !" and the machine is free again (the
  reels stay where they stopped). Builder's call on the radius.
- `NodeTravel` busy (another trip in progress) at the end of the countdown: the trip is dropped and the machine is free
  again.
- While a game runs, the sheet interactor is suspended near the machine (no sheet can open from the same press) and the
  plan stays usable (choosing a position on it travels and so walks away: the game is cancelled).

### Scene

- `SceneBuilder` finds the `slot_lever` object and the `slot:*` anchors in the hall and adds the slot machine
  component under the hall, wired to `NodeTravel`, the PC eye and the XR rig, with one empty drum object per reel
  anchor and the message line. The drums' meshes, faces and texture are generated at start from the data (like the
  plan panel), so a data change needs no scene rebuild. Builder's call. No position typed in code: everything is
  placed from the anchors.
- `slot_lever` is not marked static (it moves), so it is not lightmapped.

### Lighting

- Every light of the scene is Baked and the rooms are lightmapped (`game/README.md`: no realtime light cost on Quest),
  so the drums and the lever, which move, need light probes to receive the hall's baked light and the machine's own
  light (`machine_a_sous`). `SceneBuilder` adds a small light probe group around the machine's front (a box of probes
  around the reels and the lever, placed from the `slot` anchors), included in the bake. The drums and the lever use
  Blend Probes. Builder's call: it keeps the Quest rule, costs a handful of probes and a few seconds of bake.

## Tests (EditMode)

- Faces: themed rooms only, in data order, repeated to at least 8 faces; a museum with 3 themed rooms gives 9 faces.
- Draw: `Play("ia")` stops every drum on an "IA" face; `Play("hall")` and `Play("nope")` return false; a second `Play`
  during a game returns false.
- Drum stop angle: after the spin the face of the drawn room is centred in the window (angle within 1°).
- Lever threshold: released at 0.59 of the travel does nothing, at 0.61 plays.
- Countdown: after the stop, 3 s of ticks call `NodeTravel.GoTo` with the room's `entryNode` once; walking 3.1 m away
  from the start position during the countdown cancels it and the machine plays again.
- `Play` from far away: the player is first taken to the machine, then the game starts and is not cancelled by that
  trip.
- Scene: the built scene has one slot machine in the hall with a lever, three drum objects at the reel anchors and a
  light probe group around the machine.
- Anchors: `AnchorCheck` reports a hall with a `slot` but no `slot:lever` or a missing `slot:reel-N`.
- Blender (pytest): the game build of the hall has a `slot_lever` object and the four new anchors; the render build has
  neither and its "7" screens are still there.

## Left to the builder

- Drum radius and depth of the recess, within the cabinet's reel box.
- Texture atlas vs per-face labels for the faces.
- The XR Interaction Toolkit component for the lever.
- Where the message line sits on the machine.
- The walk-away radius (3 m proposed).
