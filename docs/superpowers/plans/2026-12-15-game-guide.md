# Game goal 4: AI guide by text and voice — implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The game's player talks to the site's AI guide (text on PC, push-to-talk voice on PC and VR) through the museum server, and the guide's `move` / `open` / `slot` orders are carried out in the game.

**Architecture:** Two new assemblies. `Museum.Live` links the game to a server visit (create/reuse, view reports, SSE commands carried out with `NodeTravel`, `ExhibitInteractor`, `SlotMachine`). `Museum.Guide` holds the text chat (SSE answer of `POST /guide`), the voice link (WebSocket `/voice`, microphone, streamed playback) and their PC and XR views. Protocol and math are pure classes with EditMode tests; MonoBehaviours only move bytes and call them.

**Tech Stack:** Unity 6000.5.4f1, C#, Newtonsoft.Json (already in the project), `UnityWebRequest` with a streaming `DownloadHandlerScript`, `System.Net.WebSockets.ClientWebSocket`, `Microphone`, streaming `AudioClip`; server: Node (`npm run dev:server`), Ollama, speaches (Docker).

**Spec:** [`docs/superpowers/specs/2026-12-15-game-guide-design.md`](../specs/2026-12-15-game-guide-design.md)

## Global Constraints

- Work in the Windows clone `/mnt/d/Workspace/Unity/NDI-2026-VR`, branch `feature/game-guide` from `dev` (726de6c or later); Unity paths passed as Windows paths (`wslpath -w`).
- Unity test run: `"/mnt/d/Unity/Hub/Editor/6000.5.4f1/Editor/Unity.exe" -batchmode -nographics -projectPath "$(wslpath -w game)" -runTests -testPlatform EditMode -testResults "$(wslpath -w game/Logs/tests.xml)"`; scene tests need `-batchmode -projectPath … -executeMethod Museum.Editor.SceneBuilder.Build -quit` first (with graphics; `MUSEUM_QUICK_BAKE=1` + `WSLENV=MUSEUM_QUICK_BAKE` while iterating, full bake before the final commit).
- The build holds no AI key, model URL or prompt: only the museum server URL, default `http://localhost:3000`, overridden by the command-line argument `-museum-server=<url>`.
- Server contract (do not change the server): `POST /api/visits` → `201 { code, ttlMinutes, view }`; `GET /api/visits/:code` (404 if unknown); `PUT /api/visits/:code/view` body `{ node, item: string|null, yaw: number|null }`, yaw in [-180, 180] → 204; `GET /api/visits/:code/events` SSE (`ready`, `command` with `{type:"move",node,lookAt|null}`, `{type:"open",item,node,lookAt}`, `{type:"slot",node,lookAt,room}`); `GET /api/guide` → `{ enabled }`; `POST /api/visits/:code/guide` `{ messages }` → SSE `text {text}`, `action {tool}`, `done {}`, `error {message}`, or JSON errors 400/404/409/429/503 before the stream; voice protocol as in `docs/voice.md` § Voice protocol (PCM16 LE mono 24 000 Hz, `start`/`stop`, messages `ready`, `transcript`, `guide_text`, `action`, `thinking`, `speaking`, `interrupted`, `done`, `error`, close codes 4400/4403/4404/4408/4409/4429/1009/1011).
- Guide limits as the site: send the last 20 messages; a user message ≤ 1,000 characters.
- Player-facing text in French, code/comments/docs in English. No room, node or item id in code.
- Unavailable states show exactly « Guide indisponible »; busy (409, 4409, 4429) shows « Guide occupé, réessaie dans un instant ».
- Keys: PC `G` toggles the chat, hold `V` to talk (physical keys, as the rest of the PC controls); XR hold **B** (right controller `secondaryButton`) to talk.

## Review Focus

1. **Typing in the chat field with ZQSD/E/M/G/V** must type letters only: no walking, no sheet, no plan, no closing the panel, no push-to-talk (Task 7 test `TypingSuspendsThePlayer`).
2. **Server not running at start, or restarted mid-visit (visit 404)**: no exception, no frame freeze, retries with backoff, a new visit created (Task 4 tests `BackoffDoublesUpTo30s`, `NotFoundRestartsTheSession`).
3. **A guide order arriving while a trip, a slot game or the plan is busy**, or naming an id the game's copy lacks: ignored or queued until free, never a stuck fade (Task 5 tests `OrderWhileTravellingRunsAfterArrival`, `UnknownIdsAreIgnored`).
4. **Microphone at 44.1/48 kHz or absent**: audio resampled to 24 kHz; no microphone → « Micro introuvable », no crash (Task 8 test `ResamplesTo24k`, Task 9 test `NoMicrophoneSaysSo`).
5. **Guide busy (409) because voice and text overlap**, or SSE answer cut mid-way: the conversation keeps what arrived and shows the French message (Task 6 test `ErrorKeepsPartialAnswer`).

---

### Task 1: Local guide stack (Ollama + speaches + server)

**Files:**
- Modify: `docs/voice.md` (§ Running a demo › Light: the exact speaches command, model and voice ids, the measured `pcm` sample rate; § Measurements: Light line)
- Modify: `.env.example` (comment: Ollama example values for `GUIDE_*`)

**Interfaces:**
- Produces: a running server on `http://localhost:3000` with `GET /api/guide` → `{"enabled":true}` and voice Light enabled; the `.env` values (not committed).

- [ ] **Step 1:** Check `qwen3:8b` is in Ollama (`curl -s localhost:11434/api/tags` lists it).
- [ ] **Step 2:** Start Docker Desktop, run speaches CPU image on port 8000 with a faster-whisper model (`Systran/faster-whisper-small`) and a French Piper voice; record the ids from its model list.
- [ ] **Step 3:** `.env`: `GUIDE_BASE_URL=http://localhost:11434/v1`, `GUIDE_API_KEY=ollama`, `GUIDE_MODEL=qwen3:8b`, `VOICE_ENABLED=true`, `VOICE_TIER=light`, `VOICE_STT_URL`/`VOICE_TTS_URL=http://localhost:8000`, `VOICE_STT_MODEL`, `VOICE_TTS_MODEL`, `VOICE_TTS_VOICE`.
- [ ] **Step 4:** `npm run dev:server`; create a visit with `curl -X POST localhost:3000/api/visits`, then `curl -N -X POST localhost:3000/api/visits/<code>/guide -H 'content-type: application/json' -d '{"messages":[{"role":"user","content":"Emmène-moi dans la salle Espace"}]}'`.
  Expected: an `action` event with `move_visitor`, `text` events in French, `done`.
- [ ] **Step 5:** `npm run dev`, open `/voice-test` with the visit, hold to talk « Où suis-je ? ». Expected: a transcript, a spoken French answer. Record speaches' output sample rate (the server assumes 24 kHz).
- [ ] **Step 6:** Commit the doc changes: `docs(voice): Light stack with Ollama and speaches, measured`.

If qwen3:8b does not call tools reliably (Step 4 without `action`), try `qwen2.5:7b-instruct` and note the choice in `docs/voice.md`.

### Task 2: `Museum.Live` protocol (settings, SSE, messages)

**Files:**
- Create: `game/Assets/Museum/Scripts/Live/Museum.Live.asmdef` (refs: `Museum.Data`, `Museum.World`, `Museum.Sheets`, `Museum.Player`, `Museum.Plan`, `Museum.Slot`, `Unity.InputSystem`, `Unity.XR.CoreUtils`, `Unity.TextMeshPro`, `UnityEngine.UI`; precompiled `Newtonsoft.Json.dll`)
- Create: `Live/ServerSettings.cs`, `Live/SseParser.cs`, `Live/LiveMessages.cs`
- Test: `game/Assets/Museum/Tests/Editor/LiveProtocolTests.cs` (add `Museum.Live` to the tests asmdef)

**Interfaces:**
- Produces:
  - `static class ServerSettings { const string DefaultUrl = "http://localhost:3000"; static string Url(string[] args); }` — `-museum-server=<url>` wins, trailing `/` removed.
  - `class SseParser { IEnumerable<SseEvent> Feed(string chunk); }`, `readonly struct SseEvent { string Name; string Data; }` — handles chunks split anywhere (inside a line, between `\r\n`), multi-line `data:`, comments (`:`), default name `message`.
  - `static class LiveMessages`: `GuideCommand ParseCommand(string json)` (null for an unknown type), `class GuideCommand { string Type; string Node; string Item; string Room; float? LookYaw; }`, `string ViewJson(string node, string item, float? yaw)` (yaw clamped to [-180, 180], rounded to 0.1), `string CreatedCode(string json)`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void ServerUrlFromArgs() {
    Assert.AreEqual("http://localhost:3000", ServerSettings.Url(new string[0]));
    Assert.AreEqual("http://10.0.0.5:3000", ServerSettings.Url(new[] { "-museum-server=http://10.0.0.5:3000/" }));
}
[Test] public void SseSplitAnywhere() {
    var p = new SseParser();
    var all = p.Feed("event: comm").Concat(p.Feed("and\r\ndata: {\"type\":\"move\",")).Concat(p.Feed("\"node\":\"n1\",\"lookAt\":null}\r\n\r\n: ping\n\n")).ToList();
    Assert.AreEqual(1, all.Count);
    Assert.AreEqual("command", all[0].Name);
    Assert.AreEqual("{\"type\":\"move\",\"node\":\"n1\",\"lookAt\":null}", all[0].Data);
}
[Test] public void SseMultiLineData() {
    var e = new SseParser().Feed("data: a\ndata: b\n\n").Single();
    Assert.AreEqual("message", e.Name); Assert.AreEqual("a\nb", e.Data);
}
[Test] public void ParsesTheThreeCommands() {
    var m = LiveMessages.ParseCommand("{\"type\":\"move\",\"node\":\"n\",\"lookAt\":{\"yaw\":120,\"pitch\":2}}");
    Assert.AreEqual(("move", "n", 120f), (m.Type, m.Node, m.LookYaw.Value));
    Assert.IsNull(LiveMessages.ParseCommand("{\"type\":\"move\",\"node\":\"n\",\"lookAt\":null}").LookYaw);
    Assert.AreEqual("i", LiveMessages.ParseCommand("{\"type\":\"open\",\"item\":\"i\",\"node\":\"n\",\"lookAt\":{\"yaw\":0,\"pitch\":0}}").Item);
    Assert.AreEqual("espace", LiveMessages.ParseCommand("{\"type\":\"slot\",\"node\":\"hall\",\"lookAt\":{\"yaw\":5,\"pitch\":0},\"room\":\"espace\"}").Room);
    Assert.IsNull(LiveMessages.ParseCommand("{\"type\":\"dance\"}"));
}
[Test] public void ViewJsonClampsYaw() {
    Assert.AreEqual("{\"node\":\"n\",\"item\":null,\"yaw\":180.0}", LiveMessages.ViewJson("n", null, 200f));
    Assert.AreEqual("{\"node\":\"n\",\"item\":\"i\",\"yaw\":null}", LiveMessages.ViewJson("n", "i", null));
}
```

- [ ] **Step 2:** Run the Unity tests. Expected: compile errors / FAIL for these tests.
- [ ] **Step 3:** Implement the three files with the signatures above.
- [ ] **Step 4:** Run the Unity tests. Expected: all PASS.
- [ ] **Step 5:** Commit `feat(game): live visit protocol (server URL, SSE, commands)`.

### Task 3: View yaw in the data's frame

The site's yaws (markers, links, `lookAt`) are measured on each node's panorama, whose 0 may not match the game's world. The offset is derived per node from the data, not assumed.

**Files:**
- Create: `Live/YawFrame.cs`
- Test: `Tests/Editor/YawFrameTests.cs`

**Interfaces:**
- Consumes: `Coordinates.YawDirection(float)` (`Museum.World`), `Node.Markers` (`Item`, `Yaw`), `ExhibitAnchor` (`ItemId`, position), `NodeAnchor`.
- Produces: `class YawFrame { static YawFrame For(Node node, Vector3 nodePosition, IReadOnlyDictionary<string, Vector3> exhibitPositions); float ToData(Vector3 worldDirection); Vector3 ToWorld(float dataYaw); float Offset { get; } }` — `GameYaw(dir) = atan2(-dir.x, -dir.z)` in degrees (inverse of `YawDirection`); `Offset` = circular mean over the node's markers whose item has a position of `(marker.Yaw − GameYaw(exhibit − node))`; 0 when none. `ToData` returns degrees in (-180, 180].

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void GameYawInvertsYawDirection() {
    foreach (var y in new[] { -170f, -90f, 0f, 45f, 179f })
        Assert.AreEqual(y, new YawFrame().ToData(Coordinates.YawDirection(y)), 0.01f);
}
[Test] public void OffsetFromMarkers() {
    var node = new Node { Id = "n", Markers = { new Marker { Item = "a", Yaw = 30 }, new Marker { Item = "b", Yaw = 120 } } };
    var pos = new Dictionary<string, Vector3> { ["a"] = Coordinates.YawDirection(10) * 3, ["b"] = Coordinates.YawDirection(100) * 3 };
    var f = YawFrame.For(node, Vector3.zero, pos);
    Assert.AreEqual(20f, f.Offset, 0.01f);
    Assert.AreEqual(30f, f.ToData(Coordinates.YawDirection(10)), 0.01f);
    Assert.AreEqual(0f, Vector3.Angle(Coordinates.YawDirection(10), f.ToWorld(30)), 0.01f);
}
[Test] public void OffsetWrapsAround180() {
    var node = new Node { Id = "n", Markers = { new Marker { Item = "a", Yaw = -175 }, new Marker { Item = "b", Yaw = 175 } } };
    var pos = new Dictionary<string, Vector3> { ["a"] = Coordinates.YawDirection(-175) * 3, ["b"] = Coordinates.YawDirection(175) * 3 };
    Assert.AreEqual(0f, YawFrame.For(node, Vector3.zero, pos).Offset, 0.01f);
}
[Test] public void NoMarkerNoOffset() =>
    Assert.AreEqual(0f, YawFrame.For(new Node { Id = "n" }, Vector3.zero, new Dictionary<string, Vector3>()).Offset);
```

Also a scene test (in the same file, scene opened as in `SlotPlayTests`): for every node anchor with ≥ 2 markers whose exhibits exist, each marker's `ToData(exhibit − node)` is within 20° of the marker's yaw (the data and the export agree).

- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement `YawFrame` (a parameterless constructor = offset 0).
- [ ] **Step 4:** Run. Expected: PASS. If the scene test fails for some nodes, report the per-node residuals instead of widening the tolerance.
- [ ] **Step 5:** Commit `feat(game): view yaw in the data's frame`.

### Task 4: Visit session, events and view reports

**Files:**
- Create: `Live/Backoff.cs`, `Live/VisitSession.cs` (MonoBehaviour), `Live/EventStream.cs`, `Live/ViewReporter.cs` (MonoBehaviour), `Live/SseDownloadHandler.cs`
- Test: `Tests/Editor/VisitSessionTests.cs`

**Interfaces:**
- Consumes: `ServerSettings`, `SseParser`, `LiveMessages`, `YawFrame`, `NodeTravel` (`CurrentNode`, `Arrived`, `Head`, `Nodes`, `Content`), `ExhibitInteractor.Panel.ShownItemId`.
- Produces:
  - `static class Backoff { static float Next(float previous); }` — 2, 4, 8, 16, 30, 30… (previous 0 → 2).
  - `class VisitSession : MonoBehaviour { string Code { get; } bool Online { get; } event Action<GuideCommand> Command; event Action<string> CodeChanged; string BaseUrl; const string CodeKey = "museum.visitCode"; void RestartAfterNotFound(); }` — start: saved code checked with `GET`, else `POST`; then `EventStream`; any 404 → `RestartAfterNotFound()` (forget code, create a new one). Network errors → retry after `Backoff`.
  - `class SseDownloadHandler : DownloadHandlerScript` feeding an `SseParser`, events queued and drained on the main thread.
  - `class ViewReporter : MonoBehaviour { VisitSession Session; NodeTravel Travel; ExhibitInteractor Exhibits; const float SettleSeconds = 0.5f; }` — sends on arrival, sheet change, and when the head yaw stayed within 5° for `SettleSeconds` after moving > 10°; identical views skipped; one request in flight at most (latest wins).

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void BackoffDoublesUpTo30s() {
    var d = 0f; var seen = new List<float>();
    for (var i = 0; i < 7; i++) seen.Add(d = Backoff.Next(d));
    CollectionAssert.AreEqual(new[] { 2f, 4f, 8f, 16f, 30f, 30f, 30f }, seen);
}
[Test] public void NotFoundRestartsTheSession() {
    PlayerPrefs.SetString(VisitSession.CodeKey, "MUSE-OLD0-CODE");
    var s = new GameObject().AddComponent<VisitSession>();
    s.RestartAfterNotFound();
    Assert.IsFalse(PlayerPrefs.HasKey(VisitSession.CodeKey));
    Assert.IsNull(s.Code);
    Object.DestroyImmediate(s.gameObject);
}
```

- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement. `VisitSession` does not start networking in EditMode tests (`Application.isPlaying` guard in `Start`).
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5: Manual check** with the Task 1 server: enter Play mode (PC), `curl localhost:3000/api/visits/<code>` shows the node and yaw changing as you walk and turn; with the server stopped, Play mode runs and the Console shows retries, no exception.
- [ ] **Step 6:** Commit `feat(game): visit session, events and view reports`.

### Task 5: Carry out the guide's orders

**Files:**
- Create: `Live/CommandRunner.cs` (MonoBehaviour)
- Modify: `Scripts/Editor/SceneBuilder.cs` (add a `Live` object: `VisitSession`, `ViewReporter`, `CommandRunner`, wired to `Travel`, the interactor, the slot machine)
- Test: `Tests/Editor/CommandRunnerTests.cs` (scene opened, as `SlotPlayTests`)

**Interfaces:**
- Consumes: `GuideCommand`, `VisitSession.Command`, `NodeTravel.GoTo(string)`, `NodeTravel.MoveNow(Pose)`, `NodeTravel.Arrived`, `NodeTravel.Busy`, `ExhibitInteractor.Open(string itemId, Vector3 eye)`, `SlotMachine.Play(string roomId)`, `YawFrame`.
- Produces: `class CommandRunner : MonoBehaviour { NodeTravel Travel; ExhibitInteractor Exhibits; SlotMachine Slot; void Run(GuideCommand c); void Tick(); }` — one pending order at most (a new one replaces it); `move`: `GoTo(node)` (or already there), on arrival face `lookAt.yaw` via `YawFrame.ToWorld` + `MoveNow(Pose)`; `open`: same move, then `Open(item, head)`; `slot`: `Slot.Play(room)` (it brings the player). While `Travel.Busy` or the slot game is busy, the order waits; unknown node/item/room → `Debug.LogWarning`, dropped.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void MoveTravelsAndFaces() { /* Run(move to another node of the content, lookAt yaw 90); tick Travel until !Busy; Travel.CurrentNode == node; head forward within 2° of YawFrame.ToWorld(90) */ }
[Test] public void OpenShowsTheSheet() { /* Run(open item i at node n); tick; Exhibits.Panel.ShownItemId == i */ }
[Test] public void SlotPlaysTheDrawnRoom() { /* Run(slot room r); tick until the game is busy; machine.Game result room == r */ }
[Test] public void OrderWhileTravellingRunsAfterArrival() { /* Travel.GoTo(a); Run(move b) while Busy; tick to the end; CurrentNode == b */ }
[Test] public void UnknownIdsAreIgnored() { /* LogAssert.Expect(LogType.Warning, new Regex("unknown")); Run(move "nope"); Travel.Busy false; no exception */ }
```

Pick ids from `MuseumLoader.LoadFromResources()` (never literal ids); tick with `Travel.Tick(0.1f)` and `CommandRunner.Tick()` as `NodeTravelTests` do.

- [ ] **Step 2:** Run (after `SceneBuilder.Build`, quick bake). Expected: FAIL.
- [ ] **Step 3:** Implement `CommandRunner`, wire it in `SceneBuilder`.
- [ ] **Step 4:** Rebuild the scene, run. Expected: PASS, all earlier tests still PASS.
- [ ] **Step 5: Manual check:** Play mode + Task 1 server; on the site's MCP or with `curl` on the guide (« Emmène-moi dans la salle Énergie »), the game player travels there.
- [ ] **Step 6:** Commit `feat(game): carry out the guide's move, open and slot orders`.

### Task 6: Text guide client

**Files:**
- Create: `game/Assets/Museum/Scripts/Guide/Museum.Guide.asmdef` (refs: `Museum.Live` + those of `Museum.Live`), `Guide/GuideConversation.cs`, `Guide/GuideChat.cs`
- Test: `Tests/Editor/GuideConversationTests.cs`

**Interfaces:**
- Consumes: `VisitSession.Code`, `ServerSettings`, `SseParser`.
- Produces:
  - `class GuideConversation { IReadOnlyList<GuideLine> Lines; event Action Changed; void AddUser(string text); void AppendGuide(string piece); void EndGuide(); void Fail(string frenchMessage); string RequestJson(); const int MaxSent = 20, MaxUserChars = 1000; }`, `class GuideLine { bool FromUser; string Text; bool Error; }` — `AddUser` trims and cuts at 1,000 characters; `AppendGuide` adds to the open guide line (creates it); `RequestJson` = last 20 non-error lines as `{ "messages": [{role, content}] }`, ending with the user's.
  - `class GuideChat : MonoBehaviour { GuideConversation Conversation; bool Busy; bool Available; void Send(string text); }` — checks `GET /api/guide` at start (`Available`); `Send` → `POST` with `RequestJson()`, SSE `text` → `AppendGuide`, `done` → `EndGuide`, `error` or HTTP 409/429/503 → `Fail` (« Guide occupé, réessaie dans un instant » for 409/429, « Guide indisponible » for 503 or network).

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void RequestHoldsTheLast20() {
    var c = new GuideConversation();
    for (var i = 0; i < 15; i++) { c.AddUser("q" + i); c.AppendGuide("r" + i); c.EndGuide(); }
    c.AddUser("dernière");
    var msgs = JObject.Parse(c.RequestJson())["messages"];
    Assert.AreEqual(20, msgs.Count());
    Assert.AreEqual(("user", "dernière"), ((string)msgs.Last["role"], (string)msgs.Last["content"]));
}
[Test] public void UserTextIsCutAt1000() {
    var c = new GuideConversation(); c.AddUser(new string('a', 1500));
    Assert.AreEqual(1000, c.Lines[0].Text.Length);
}
[Test] public void ErrorKeepsPartialAnswer() {
    var c = new GuideConversation(); c.AddUser("q"); c.AppendGuide("Début de ré"); c.Fail("Guide indisponible");
    Assert.AreEqual("Début de ré", c.Lines[1].Text);
    Assert.IsTrue(c.Lines[2].Error);
    StringAssert.DoesNotContain("Guide indisponible", c.RequestJson());
}
```

- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(game): text guide client`.

### Task 7: Chat panel on PC

**Files:**
- Create: `Guide/ChatPanel.cs` (screen overlay, right side: conversation lines, a `TMP_InputField`, a status line), `Guide/GuideKeys.cs`
- Modify: `game/Assets/Museum/Input/*.inputactions` (Player map: `Chat` = `<Keyboard>/g`, `Talk` = `<Keyboard>/v`), `Scripts/Editor/SceneBuilder.cs` (create the panel, hidden; the first-time hint « G : discuter avec le guide · V : parler »)
- Test: `Tests/Editor/ChatPanelTests.cs`

**Interfaces:**
- Consumes: `GuideChat`, `GuideConversation`, `PcPlayer.Frozen`, `ExhibitInteractor.Suspend(object, bool)`, `SheetFonts`.
- Produces: `class ChatPanel : MonoBehaviour { GuideChat Chat; PcPlayer Pc; ExhibitInteractor Exhibits; bool IsOpen; bool Typing; void Open(); void Close(); void Submit(); static GameObject Create(SheetFonts fonts); }` — `G` opens (not while typing); Enter submits a non-empty field and keeps focus; Escape closes; while `Typing`: `Pc.Frozen = true`, exhibits suspended, `Chat`/`Talk`/`Plan` actions ignored. When the guide is unavailable the field is disabled and the status says « Guide indisponible ».

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void PanelStartsHidden() { /* scene: All<ChatPanel>().Single(), !IsOpen, its canvas inactive */ }
[Test] public void TypingSuspendsThePlayer() { /* panel.Open(); focus field → Typing; Pc.Frozen && Exhibits.Suspended; panel.Close() → both released */ }
[Test] public void SubmitSendsAndClears() { /* field.text = "Bonjour"; Submit(); Conversation.Lines[0].Text == "Bonjour"; field empty (Chat with a stub sender: GuideChat.SendOverride delegate set in the test) */ }
```

`GuideChat` gets `public Action<string> SendOverride` for tests (no network when set).

- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement; wire in `SceneBuilder`.
- [ ] **Step 4:** Rebuild the scene, run. Expected: PASS.
- [ ] **Step 5: Manual check** (Play mode, server up): G, « Qu'est-ce que je regarde ? », Enter → the answer streams in French; ZQSD in the field types letters and the player does not move.
- [ ] **Step 6:** Commit `feat(game): guide chat panel on PC`.

### Task 8: Voice audio and protocol (pure)

**Files:**
- Create: `Guide/Pcm.cs`, `Guide/PcmQueue.cs`, `Guide/VoiceMessages.cs`
- Test: `Tests/Editor/VoiceAudioTests.cs`

**Interfaces:**
- Produces:
  - `static class Pcm { const int Rate = 24000; byte[] Encode(float[] samples, int count, int fromRate); float[] Decode(byte[] data, int count); }` — mono int16 little-endian, clamped to [-1, 1], linear resampling to 24 kHz.
  - `class PcmQueue { void Write(float[] s); int Read(float[] into); void Clear(); int Count; }` — thread-safe; `Read` fills the rest with zeros and returns the samples actually read.
  - `static class VoiceMessages { VoiceEvent Parse(string json); string Start = "{\"type\":\"start\"}"; string Stop = "{\"type\":\"stop\"}"; string CloseMessage(int code); }`, `class VoiceEvent { string Type; string Text; bool Final; bool Speaking; string Message; }`; `CloseMessage`: 4403/4404 → « Guide indisponible », 4409/4429 → « Guide occupé, réessaie dans un instant », others → « La connexion au guide a été coupée ».

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void ResamplesTo24k() {
    var one = Enumerable.Repeat(0.5f, 48000).ToArray();
    var bytes = Pcm.Encode(one, one.Length, 48000);
    Assert.AreEqual(24000 * 2, bytes.Length);
    Assert.AreEqual(0.5f, Pcm.Decode(bytes, bytes.Length)[100], 0.001f);
}
[Test] public void EncodeClampsAndIsLittleEndian() {
    var b = Pcm.Encode(new[] { 2f, -2f }, 2, 24000);
    CollectionAssert.AreEqual(new byte[] { 0xFF, 0x7F, 0x01, 0x80 }, b);
}
[Test] public void QueueUnderflowPadsWithSilence() {
    var q = new PcmQueue(); q.Write(new[] { 1f, 1f }); var buf = new float[4];
    Assert.AreEqual(2, q.Read(buf)); CollectionAssert.AreEqual(new[] { 1f, 1f, 0f, 0f }, buf);
}
[Test] public void ParsesVoiceEvents() {
    Assert.AreEqual(("transcript", "Où suis-je ?", true), (VoiceMessages.Parse("{\"type\":\"transcript\",\"final\":true,\"text\":\"Où suis-je ?\"}") is var e ? (e.Type, e.Text, e.Final) : default));
    Assert.IsFalse(VoiceMessages.Parse("{\"type\":\"speaking\",\"speaking\":false}").Speaking);
    Assert.AreEqual("Guide occupé, réessaie dans un instant", VoiceMessages.CloseMessage(4409));
}
```

- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit `feat(game): voice audio and protocol`.

### Task 9: Voice link, push-to-talk and the XR panel

**Files:**
- Create: `Guide/VoiceLink.cs` (MonoBehaviour: WebSocket, microphone, playback), `Guide/TalkButton.cs` (PC `V`, XR `<XRController>{RightHand}/secondaryButton`), `Guide/XrGuidePanel.cs` (TextMeshPro above the right controller, turned to the head; last heard line + guide answer; hidden 6 s after `done`)
- Modify: `Scripts/Editor/SceneBuilder.cs` (wire them; XR first-time hint « Maintenir B : parler au guide » next to the locomotion hint), `Guide/ChatPanel.cs` (status line « À l'écoute… » / « Le guide répond… »)
- Test: `Tests/Editor/VoiceLinkTests.cs`

**Interfaces:**
- Consumes: `VisitSession.Code`, `ServerSettings`, `Pcm`, `PcmQueue`, `VoiceMessages`, `GuideConversation` (shared with the chat: transcript → `AddUser`, `guide_text` → `AppendGuide`, `done` → `EndGuide`, error → `Fail`).
- Produces: `class VoiceLink : MonoBehaviour { GuideConversation Conversation; enum State { Idle, Listening, Answering, Unavailable } State Current; event Action<State> StateChanged; void PressTalk(); void ReleaseTalk(); string StatusText; Func<string[]> Devices = () => Microphone.devices; }` — the socket opens on the first `PressTalk` (`ws://` from the server URL + `/api/visits/{code}/voice`); `PressTalk`: send `Start`, record (device rate, 20 ms frames → `Pcm.Encode`); `ReleaseTalk`: send `Stop`; received binary → `PcmQueue` played by a streaming 24 kHz `AudioClip`; `interrupted` → `PcmQueue.Clear()`; close → `VoiceMessages.CloseMessage` into `StatusText` and `Conversation.Fail`; at most 30 s per press (auto release). Socket I/O on background tasks, events marshalled to the main thread through a `ConcurrentQueue<Action>`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public void NoMicrophoneSaysSo() {
    var v = new GameObject().AddComponent<VoiceLink>(); v.Devices = () => new string[0];
    v.PressTalk();
    Assert.AreEqual("Micro introuvable", v.StatusText); Assert.AreEqual(VoiceLink.State.Idle, v.Current);
    Object.DestroyImmediate(v.gameObject);
}
[Test] public void VoiceUrlFromServerUrl() {
    Assert.AreEqual("ws://localhost:3000/api/visits/MUSE-AAAA-BBBB/voice", VoiceLink.SocketUrl("http://localhost:3000", "MUSE-AAAA-BBBB"));
    Assert.AreEqual("wss://musee.example/api/visits/C/voice", VoiceLink.SocketUrl("https://musee.example", "C"));
}
[Test] public void SceneWiresTalkOnBothPlayers() { /* scene: TalkButton with PC action bound to <Keyboard>/v and XR binding <XRController>{RightHand}/secondaryButton; XrGuidePanel parented under the right controller, inactive */ }
```

- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement and wire.
- [ ] **Step 4:** Rebuild the scene, run. Expected: PASS.
- [ ] **Step 5: Manual check** (Play mode PC, Task 1 stack): hold V, « Emmène-moi dans la salle Espace », release → transcript in the panel, a French spoken answer, the player travels to Espace. Then with the Meta XR Simulator: B held works the same and the panel above the right controller shows the exchange.
- [ ] **Step 6:** Commit `feat(game): push-to-talk voice guide on PC and XR`.

### Task 10: Docs, full rebuild, PR

**Files:**
- Modify: `game/README.md` (guide section: stack to run, `-museum-server`, PC and XR controls), `docs/voice.md` (§ Voice protocol: the Unity client exists, where), `docs/superpowers/specs/2026-12-04-vr-game-design.md` (goal 5 now: show the visit code for an external assistant; orders already carried out)

- [ ] **Step 1:** Full-bake `SceneBuilder.Build`, run all EditMode tests. Expected: all PASS (204 earlier + new).
- [ ] **Step 2:** `npm run build` and `npm test` in the repo. Expected: PASS (server untouched apart from docs/env example).
- [ ] **Step 3:** Update the docs above.
- [ ] **Step 4:** Commit `docs(game): AI guide in the game`; push `feature/game-guide`; PR into the fork's `dev` listing what was checked by hand (Tasks 4, 5, 7, 9) and that XR was checked in the simulator only.
