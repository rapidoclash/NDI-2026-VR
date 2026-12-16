# Game Goal 5: Visit Code Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Show the game's visit code in the headset (left controller), on a hall panel that explains the MCP setup, and in a PC screen corner, then prove a real external assistant drives the game with it.

**Architecture:** One formatting class (`VisitCodeText`) and one component (`VisitCodeLabel`) that polls the existing `VisitSession` each frame and rewrites its TextMeshPro text only when the online state, code or URL changed. The scene builder adds three labels (XR left controller, PC overlay, hall panel); the hall panel's place is computed from the start node and raycasts on the hall's walls, never hardcoded.

**Tech Stack:** Unity 6000.5.4f1, C#, TextMeshPro, NUnit EditMode tests, existing `Museum.Live` assembly.

**Spec:** `docs/superpowers/specs/2026-12-15-game-visit-code-design.md`

## Global Constraints

- UI text in French, everything else in English. Exact copy (from the spec, mirroring the site's `src/ui/visit-code.ts`):
  - title « Pilotez votre visite depuis votre IA »
  - body « Branchez le serveur MCP du musée à votre assistant IA (Claude, ChatGPT, Cursor…), puis donnez-lui votre code de visite : il pourra vous guider en direct, vous emmener devant une exposition et en ouvrir la fiche. »
  - field labels « Code de visite » and « Serveur MCP »
  - example « Essayez : « Mon code de visite est <code>. Emmène-moi voir l'exposition la plus ancienne du musée. » »
  - offline « Serveur du musée injoignable »
- MCP URL shown = `ServerSettings`-resolved server URL (`VisitSession.Url`) without trailing slash + `/mcp`.
- No AI key, model or prompt in the build. No server or MCP tool change.
- No hardcoded room, node or exhibit: the panel is placed from `content.Meta.StartNode` and the scene's colliders/anchors.
- The panel must not hide an exit, an exhibit or the slot machine.
- Conventional Commits, each ending with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Commands (Windows clone `/mnt/d/Workspace/Unity/NDI-2026-VR`, Unity `/mnt/d/Unity/Hub/Editor/6000.5.4f1/Editor/Unity.exe`, all paths passed to Unity as absolute Windows paths via `wslpath -w`):
  - tests: `Unity.exe -batchmode -projectPath <game> -runTests -testPlatform EditMode -testResults <abs xml> [-testFilter <Class>] -logFile <abs log>`, then read `total=/passed=/failed=` from the XML root and `error CS` lines from the log (the executor recreates the `ut.sh [filter]` helper in the plan workspace);
  - scene: `Unity.exe -batchmode -quit -projectPath <game> -executeMethod Museum.Editor.SceneBuilder.Build -logFile <abs log>`, with `MUSEUM_QUICK_BAKE=1` for the quick bake (`build.sh [quick]` helper).
- Do not commit Unity reserializations of `game/Assets/Settings/*`, `game/ProjectSettings/*`, `Generated/SlotDrum.mat` or the untracked OpenXR Editor Settings; the scene is committed once, full bake, in Task 4.

## Review Focus

1. Server down at start, then up: every label goes from « Serveur du musée injoignable » to the code without a restart — `LabelFollowsTheSession` (Task 1).
2. Visit expired (404) and recreated: the new code replaces the old one everywhere — `LabelFollowsTheSession` (Task 1).
3. Game started with `-museum-server=https://host/` (trailing slash): the panel shows `https://host/mcp`, not `//mcp` — `McpUrlHasNoDoubleSlash` (Task 1).
4. The panel lands on a doorway, an exhibit, the slot machine or out of the hall — `HallPanelStaysClear` (Task 3).
5. The left controller code overlaps the locomotion hint or is unreadable — `ControllerCodeSitsBelowTheHint` (Task 2).

---

### Task 1: Visit code text and label

**Files:**
- Create: `game/Assets/Museum/Scripts/Live/VisitCodeText.cs`, `game/Assets/Museum/Scripts/Live/VisitCodeLabel.cs`
- Test: `game/Assets/Museum/Tests/Editor/VisitCodeTests.cs`

**Interfaces:**
- Consumes: `VisitSession.Online`, `.Code`, `.Url` (existing).
- Produces:
  - `static class VisitCodeText`: `const string Offline = "Serveur du musée injoignable"`, `Title`, `Intro`; `string McpUrl(string serverUrl)`; `string Chip(bool online, string code)` → `"Code de visite : MUSE-…"` or `Offline`; `string Panel(bool online, string code, string serverUrl)` → the full panel copy (title, intro, code or `Offline`, MCP URL, example with the code; the example and code lines replaced by `Offline` when offline).
  - `class VisitCodeLabel : MonoBehaviour`: `public enum Style { Chip, Panel }`, fields `VisitSession Session`, `TMP_Text Label`, `Style Kind`, `Transform Head` (optional: when set, `LateUpdate` turns the label to face it like `LocomotionSettings`); `public bool Refresh(bool online, string code, string url)` rewrites `Label.text` only when one of the three changed and returns whether it did; `Update` calls it with the session's values.

- [ ] **Step 1: Write the failing tests** in `VisitCodeTests.cs` (namespace `Museum.Tests`):

```csharp
[Test] public void ChipShowsTheCodeOnlyWhenOnline()
{
    Assert.AreEqual("Code de visite : MUSE-K7HY-PCPW", VisitCodeText.Chip(true, "MUSE-K7HY-PCPW"));
    Assert.AreEqual("Serveur du musée injoignable", VisitCodeText.Chip(false, "MUSE-K7HY-PCPW"));
    Assert.AreEqual(VisitCodeText.Offline, VisitCodeText.Chip(true, null));
}
[Test] public void McpUrlHasNoDoubleSlash()
{
    Assert.AreEqual("http://localhost:3000/mcp", VisitCodeText.McpUrl("http://localhost:3000"));
    Assert.AreEqual("https://host/mcp", VisitCodeText.McpUrl("https://host/"));
}
[Test] public void PanelMirrorsTheSiteHelp()
{
    var t = VisitCodeText.Panel(true, "MUSE-K7HY-PCPW", "http://localhost:3000");
    StringAssert.Contains("Pilotez votre visite depuis votre IA", t);
    StringAssert.Contains("Branchez le serveur MCP du musée à votre assistant IA (Claude, ChatGPT, Cursor…)", t);
    StringAssert.Contains("MUSE-K7HY-PCPW", t);
    StringAssert.Contains("http://localhost:3000/mcp", t);
    StringAssert.Contains("« Mon code de visite est MUSE-K7HY-PCPW. Emmène-moi voir l'exposition la plus ancienne du musée. »", t);
    var off = VisitCodeText.Panel(false, "MUSE-K7HY-PCPW", "http://localhost:3000");
    StringAssert.Contains(VisitCodeText.Offline, off);
    StringAssert.DoesNotContain("MUSE-K7HY-PCPW", off);
    StringAssert.Contains("Pilotez votre visite depuis votre IA", off);   // the explanation stays
}
[Test] public void LabelFollowsTheSession()
{
    var go = new GameObject("label", typeof(RectTransform));
    var label = go.AddComponent<VisitCodeLabel>();
    label.Label = go.AddComponent<TextMeshPro>();
    label.Kind = VisitCodeLabel.Style.Chip;
    Assert.IsTrue(label.Refresh(false, null, "http://x"));
    Assert.AreEqual(VisitCodeText.Offline, label.Label.text);
    Assert.IsTrue(label.Refresh(true, "MUSE-AAAA-BBBB", "http://x"));        // server came up
    Assert.IsFalse(label.Refresh(true, "MUSE-AAAA-BBBB", "http://x"));       // nothing changed: no rewrite
    Assert.IsTrue(label.Refresh(true, "MUSE-CCCC-DDDD", "http://x"));        // 404: new visit
    StringAssert.Contains("MUSE-CCCC-DDDD", label.Label.text);
    Object.DestroyImmediate(go);
}
```

- [ ] **Step 2: Run** `ut.sh VisitCodeTests`. Expected: compile errors `VisitCodeText` / `VisitCodeLabel` not found.
- [ ] **Step 3: Implement** both classes in `Museum.Live` (namespace `Museum.Live`). `Panel` uses TextMeshPro rich text: bold title, the code on its own line at a larger size (`<size=150%>`), `<noparse>` around the code and the URL.
- [ ] **Step 4: Run** `ut.sh VisitCodeTests`. Expected: `total="4" passed="4"`.
- [ ] **Step 5: Commit** `feat(game): visit code text and label`.

### Task 2: Code on the left controller and in the PC corner

**Files:**
- Modify: `game/Assets/Museum/Scripts/Live/VisitCodeLabel.cs` (factories), `game/Assets/Museum/Scripts/Editor/SceneBuilder.cs` (new `AddVisitCode(VisitSession session, PlayerMode mode, SheetFonts fonts)` called right after `AddGuide`)
- Test: `game/Assets/Museum/Tests/Editor/VisitCodeTests.cs`

**Interfaces:**
- Consumes: `VisitCodeLabel` (Task 1), `LocomotionSettings.HintOffset` (0, 0.09, -0.02), `mode.XrSheetHand` (left hand, the parent of the locomotion hint), the PC overlay canvas built by `ChatPanel.Create` (hint line at bottom left, anchoredPosition (32, 64)).
- Produces:
  - `public static readonly Vector3 VisitCodeLabel.ControllerOffset = new Vector3(0f, 0.045f, -0.02f)`;
  - `static VisitCodeLabel CreateOnController(TMP_FontAsset font, Transform hand, Transform head)`: world `TextMeshPro`, sizeDelta (0.28, 0.035), autosize 0.04–0.15, white with the hint's black outline, **active** (permanent, unlike the hint);
  - `static VisitCodeLabel CreateOnScreen(TMP_FontAsset font, Transform canvas)`: `TextMeshProUGUI` anchored top left, pivot (0, 1), anchoredPosition (32, -32), font size 22, same style as the PC hint line.

- [ ] **Step 1: Write the failing tests**:

```csharp
[Test] public void ControllerCodeSitsBelowTheHint()
{
    Assert.Less(VisitCodeLabel.ControllerOffset.y + 0.035f / 2, LocomotionSettings.HintOffset.y - 0.07f / 2,
                "code label top under the hint label bottom");
}
[Test] public void SceneShowsTheCodeOnBothPlayers()
{
    EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
    var session = All<VisitSession>().Single();
    var labels = All<VisitCodeLabel>().Where(l => l.Kind == VisitCodeLabel.Style.Chip).ToList();
    Assert.AreEqual(2, labels.Count);
    Assert.IsTrue(labels.All(l => l.Session == session));
    var xr = labels.Single(l => l.Label is TextMeshPro);
    Assert.AreSame(All<LocomotionSettings>().Single().Hint.transform.parent, xr.transform.parent);
    Assert.IsTrue(xr.gameObject.activeSelf);
    Assert.IsNotNull(xr.Head);
    Assert.IsTrue(labels.Single(l => l.Label is TextMeshProUGUI).GetComponentInParent<Canvas>() != null);
}
```

(`All<T>()` as in `VoiceLinkTests`: all instances including inactive.)

- [ ] **Step 2: Run** `ut.sh VisitCodeTests`. Expected: compile error on `ControllerOffset` / factories.
- [ ] **Step 3: Implement** the factories and `SceneBuilder.AddVisitCode`; `Head` = the XR rig's main camera, as for `LocomotionSettings.Head`.
- [ ] **Step 4: Run** `build.sh quick`, then `ut.sh VisitCodeTests`. Expected: `total="6" passed="6"`. If the top-left PC chip collides with an existing overlay element, move it and ledger the ruling.
- [ ] **Step 5: Commit** `feat(game): visit code on the left controller and the PC screen` (scripts and tests only, not the scene).

### Task 3: Hall panel

**Files:**
- Create: `game/Assets/Museum/Scripts/Live/PanelSpot.cs`
- Modify: `game/Assets/Museum/Scripts/Editor/SceneBuilder.cs` (`AddVisitCode` also builds the panel)
- Test: `game/Assets/Museum/Tests/Editor/VisitCodeTests.cs`

**Interfaces:**
- Consumes: `Spawn.At(NodeAnchor)` (start pose), `content.Meta.StartNode`, `RoomGeometry` (the hall is the start node's room), `ExhibitAnchor`, the `slot` transform, `VisitCodeLabel` Panel style.
- Produces: `static class PanelSpot` with `const float EyeHeight = 1.5f, MinDistance = 2f, MaxDistance = 8f, Clearance = 1.2f, HalfWidth = 0.6f`; `static Pose? Choose(Pose start, Transform room, IList<Vector3> avoid)`; the scene object `VisitCodePanel` (child of the hall's `RoomGeometry`) holding a `VisitCodeLabel` with `Kind = Panel`, world `TextMeshPro` sized 1.2 × 0.9 m on a dark backing quad.

`Choose` algorithm (the tests do not determine it): try yaw offsets 0, +45, −45, +90, −90, +135, −135, 180 from the start pose's forward. For each, raycast from `start.position + up * EyeHeight` up to `MaxDistance`. Accept the first hit that: is a collider under `room`; is at least `MinDistance` away; has a near-horizontal normal (`|normal.y| < 0.3`); has two more rays offset ±`HalfWidth` sideways hitting the same collider within 0.3 m of the centre distance (a flat wall, not a doorway edge); and whose point is at least `Clearance` (horizontal) from every point in `avoid`. Return the pose at `hit.point + hit.normal * 0.03`, height `EyeHeight`, rotation `LookRotation(-hit.normal)` (text faces the room). `null` when none fits: the builder then throws `MuseumDataException("visit code panel: no clear wall in the hall")`. `avoid` = every `ExhibitAnchor` position in the hall, the slot machine, and every `NodeAnchor` of the hall (exits and standing spots).

- [ ] **Step 1: Write the failing test**:

```csharp
[Test] public void HallPanelStaysClear()
{
    EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
    var panel = All<VisitCodeLabel>().Single(l => l.Kind == VisitCodeLabel.Style.Panel);
    var content = MuseumContent.LoadFromAssets();   // same loader as SceneBuilderTests
    var start = All<NodeAnchor>().Single(n => n.NodeId == content.Meta.StartNode);
    var hall = start.GetComponentInParent<RoomGeometry>();
    Assert.AreSame(hall, panel.GetComponentInParent<RoomGeometry>());
    var p = panel.transform.position;
    var flat = new Vector3(p.x - start.transform.position.x, 0, p.z - start.transform.position.z);
    Assert.That(flat.magnitude, Is.InRange(PanelSpot.MinDistance, PanelSpot.MaxDistance));
    Assert.Greater(Vector3.Dot(panel.transform.forward, flat.normalized), 0.5f, "text faces the start position");
    foreach (var a in hall.GetComponentsInChildren<ExhibitAnchor>(true).Select(x => x.transform.position)
                 .Concat(hall.GetComponentsInChildren<NodeAnchor>(true).Select(x => x.transform.position))
                 .Append(GameObject.Find("slot").transform.position))
        Assert.GreaterOrEqual(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(a.x, a.z)), PanelSpot.Clearance);
    Assert.AreSame(All<VisitSession>().Single(), panel.Session);
}
```

(Use whatever content loader `SceneBuilderTests` uses; if the name differs, adapt and ledger.)

- [ ] **Step 2: Run** `ut.sh VisitCodeTests`. Expected: compile error on `PanelSpot`.
- [ ] **Step 3: Implement** `PanelSpot.Choose` and the panel in `AddVisitCode` (`Physics.SyncTransforms()` before choosing: the builder raycasts in edit mode).
- [ ] **Step 4: Run** `build.sh quick`, `ut.sh VisitCodeTests` (expected `total="7" passed="7"`), then the full `ut.sh` (expected all passing, 251 + 7).
- [ ] **Step 5: Commit** `feat(game): visit code panel in the hall`.

### Task 4: Docs, full bake, real assistant check, PR

**Files:**
- Modify: `game/README.md` (visit code section), `docs/superpowers/specs/2026-12-04-vr-game-design.md` (goal 5 done note), scene files (full bake)

- [ ] **Step 1: README**: a "Drive the game from your AI (goal 5)" paragraph: where the code shows (hall panel, left controller, PC top left), the MCP URL `<server>/mcp`, the reach rule (local server = assistant on the same PC; phone = public server + `-museum-server=<url>`), and the example sentence. Goal 5 note in the 2026-12-04 design: done on 2026-12-15, link to the spec.
- [ ] **Step 2: Full bake** `build.sh` (no quick), then full `ut.sh`. Expected: all passing.
- [ ] **Step 3: Windows dev build** (as in goal 4: `/mnt/d/Workspace/Unity/Builds/dev-guide`), start it with the local server running, read the code from `Player.log` (`[museum] visit MUSE-…`).
- [ ] **Step 4: Real assistant check**: run a one-off Claude Code session that knows only the MCP URL, without touching the user's config:

```bash
cat > $SCRATCH/museum-mcp.json <<'EOF'
{ "mcpServers": { "museum": { "type": "http", "url": "http://localhost:3000/mcp" } } }
EOF
claude -p --strict-mcp-config --mcp-config $SCRATCH/museum-mcp.json --allowedTools "mcp__museum__*" \
  "Mon code de visite est <code>. Emmène-moi voir l'exposition la plus ancienne du musée, ouvre sa fiche, puis lance la machine à sous."
```

Expected: the player log shows the move, the sheet opening and the slot travel (`move`, `open`, `slot` commands), and `get_visit_state` returns the room drawn. Stop the game afterwards. Ledger the outcome.
- [ ] **Step 5: Commit** docs (`docs(game): drive the game from your AI`) and the scene (`chore(game): rebuild the scene with the visit code (full bake)`), push `feature/game-visit-code`, open the PR into the fork's dev (`gh pr create --repo Rapidoclash/NDI-2026-VR --base dev`), stating it stacks on PR #7 and that the panel was not checked in a headset.
