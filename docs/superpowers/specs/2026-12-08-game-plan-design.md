# Museum game, goal 2: museum plan

Date: 2026-12-08. Builds on [`2026-12-04-vr-game-design.md`](2026-12-04-vr-game-design.md) (goal 2, "Museum plan", and
its "Plan" section) and on goal 1, merged into the fork's `dev` (PR #2). Unity project: `game/` (see `game/README.md`).

## Intent

The player needs to know where they are among seven rooms and fourteen positions, and to get somewhere fast without
walking the whole ring. The plan does both: it shows where the player stands, and choosing a position on it teleports
there, as clicking a position does on the site's plan (`src/ui/plan.ts`).

## Goals

1. **Find your way.** A plan of the museum drawn from the data: the hall in the centre, the six rooms around it in their
   colour and with their name, the fourteen positions (`nodes[].plan`) and the passages between them (`links`). The
   player's real position is shown continuously, as a dot with an arrow pointing where they look, not snapped to the
   nearest node.
2. **Remember the visit.** Positions already visited are filled, as on the site, and remembered between sessions
   (`PlayerPrefs`, like `museum.smoothLocomotion`). A position counts as visited when the player stands within its
   radius (below) or teleports to it.
3. **Teleport.** Choosing a position on the plan sends the player there: fade to black, move onto the `NodeAnchor`,
   fade back.
4. **Both platforms.** VR: on the left wrist. PC: full on screen, toggled by a key.

## Non-goals

- No live-visit commands yet (goal 5). The teleport is written as a reusable "go to node X" so that goal 5's `move`
  command calls the same code, but no network code is added here.
- No exhibits on the plan (the site's plan shows none either).
- No change to the museum data or the Blender export.

## Anti-goals (failure even if it works)

- A room, position, colour or label written in the game's code or placed by hand in a scene: everything comes from
  `MuseumLoader`.
- A plan that is a picture exported from the site: it is drawn from the data at runtime.
- A teleport without a fade in VR (sudden jumps make people sick), or one that drops the player inside a wall or off the
  floor.
- A plan that blocks the view in VR when the player is not looking at it.

## Constraints

- Everything from the game design's constraints carries over: PC and XR (tested in the Meta XR Simulator only until a
  headset is available), Quest budget (72 fps target: the plan adds one small canvas, no extra camera), French
  user-facing text, English code.
- Existing input: PC keys are physical (WASD = ZQSD on AZERTY); Escape frees the cursor; E or click opens a sheet.
  XR: right stick teleports, sticks turn by 45°, right trigger opens a sheet, left menu button switches smooth
  movement. In XR the open sheet is held on the left controller (`PlayerMode.XrSheetHand`), where the plan also goes.
- Tests are EditMode, run in batch mode (`game/README.md`).

## Approaches

1. **uGUI canvas generated from the data (chosen).** A `PlanPanel` built at start from `MuseumLoader`: dots for nodes,
   lines for links, room labels in the room colour, using the sheets' Inter font atlases and paper style. The same panel
   is placed on the wrist in XR and in a screen-space canvas on PC. Matches the site's plan, cheap on Quest, clickable
   with the XR UI ray and the mouse once the scene has an EventSystem with the XR UI input module, which goal 1 did not
need and `SceneBuilder` adds.
2. **Top-down camera rendering a model of the museum.** Looks like a real map but not like the site's plan, costs one
   more render on Quest, and clicking needs a projection back from the render. Dropped.
3. **Picture of the site's plan with a dot on top.** Fast, but the game design forbids a plan that is a picture, and it
   would go stale on every content change. Dropped.

The user handed the how to the builder; approach 1 is the builder's pick.

## Design

### Drawing

- Same layout as the site: plan coordinates are 0–100 on both axes, `y` down; the site draws them in a
  `-12 -2 124 104` view box so that labels outside the ring fit. Room labels sit outside the ring as on the site
  (`LABEL_SPREAD`, side rooms beside their positions); the builder ports that placement logic.
- A node is a dot; visited dots are filled, others are rings; links are thin lines between dots of the room colour
  (or neutral for links between rooms).
- Caption under the plan: the name of the pointed or hovered position, as `<room name> · <node name>`
  (e.g. "Énergie · Entrée"), empty otherwise.
- Title "Plan du musée" on PC only (the wrist plan is too small for it).

### Player position on the plan

- A similarity transform (uniform scale, rotation, translation, possibly mirrored) from the Unity floor plane (x, z) to
  plan coordinates, fitted by least squares on the fourteen pairs (`NodeAnchor` world position, `node.plan`). Fitted
  at start; no constant in code.
- The player's dot is the transformed head (XR camera or PC eye) position; its arrow is the transformed horizontal view
  direction.
- Current node (for "visited" and for highlighting): the nearest `NodeAnchor` within 3 m horizontally, otherwise none
  (the player is between positions). Builder's call on the radius.
- On the current data the anchors match the plan coordinates exactly (1.667 plan units per metre).
- Health check: an EditMode test asserts the fit's residual on the real scene is under 5 plan units per node, so a
  future room that breaks the ring layout is caught instead of showing a wrong position.

### Teleport ("go to node")

- One component, `NodeTravel.GoTo(nodeId)`, used by the plan now and by goal 5 later.
- Sequence: fade to black (0.25 s), move the player so that their feet are on the `NodeAnchor` and they face into the
  room, fade back (0.25 s). Facing: towards the centroid of the room's exhibit anchors; if the room has none (the hall),
  yaw 0 of the data, as `Spawn.At`.
- XR: move the XR Origin so that the head (not the rig centre) lands on the anchor; snap-turn the origin for the facing.
  PC: set the `CharacterController` position (disabled during the move) and the yaw.
- Choosing the position where the player already stands does nothing, as on the site.
- With reduced motion there is nothing to change: the fade is not motion.

### VR: on the wrist

- The plan is a world-space canvas about 0.2 m wide, attached above the left controller, facing the eyes.
- Shown when the left wrist is turned towards the face: the panel's normal points within 40° of the direction to the
  head, held for 0.2 s; hidden when it goes past 55° (hysteresis, so it does not flicker). Angles are the builder's
  call, tuned in the simulator.
- Choosing: the right hand's existing UI ray hovers a dot (caption updates), the right trigger teleports. While the plan
  is shown the right trigger goes to the plan, not to the exhibit picker.
- Showing the plan closes an open sheet (both use the left hand).

### PC: on a key

- `Plan` action on the key printed M in the current layout (`<Keyboard>/#(M)`), not the physical key: for a single
  "open the plan" key the printed letter is what the player looks for, unlike ZQSD movement where position matters
  (builder's call). It toggles the plan, centred, about 60% of the screen height,
  over a dimmed background. Opening it frees the cursor and stops look and walking; closing it (`M`, Escape, or after a
  teleport) captures the cursor again.
- Hover shows the caption, click teleports.
- Opening the plan closes an open sheet. The hint "M : plan" is added next to the exhibit hint.

### Code layout

- New assembly `Museum.Plan` (`Assets/Museum/Scripts/Plan/`): `PlanModel` (pure data: dots, lines, labels from the
  museum; the fit), `PlanPanel` (canvas), `WristPlan` (XR show/hide and placement), `PlanToggle` (PC key),
  `NodeTravel` (teleport and fade), `VisitedNodes` (PlayerPrefs).
- `SceneBuilder` adds the plan objects to the generated scene, as it does for the sheets; `PlayerMode` wires the XR or
  PC variant.
- Tests (EditMode): `PlanModelTests` (one dot per node, one line per undirected link, labels and colours from the
  data, caption text), `PlanFitTests` (residual under 5 on the real scene; a known point maps back), `NodeTravelTests`
  (PC player lands on the anchor within 1 cm and faces the exhibit centroid; going to the current node does nothing),
  `VisitedNodesTests` (persists, ignores unknown ids), `WristPlanTests` (show/hide thresholds with hysteresis, on
  computed poses).

### Done when

- Tests pass; on PC in the editor, M opens the plan, the dot follows the player around the whole ring, clicking each
  room teleports there facing the exhibits, visited dots survive a restart.
- In the Meta XR Simulator: turning the wrist shows the plan, the trigger teleports with a fade; reported as "tested in
  the simulator only".
- `game/README.md` documents the plan controls.

## Left to the builder

- Exact sizes, colours of the player's dot, line widths, fade colour and curve, within the site's style.
- The wrist angles and the "current node" radius.
- How the fade is drawn (a quad in front of the camera, a URP full-screen pass, or a canvas).
