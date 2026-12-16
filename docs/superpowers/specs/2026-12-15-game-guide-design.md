# Game goal 4: AI guide by text and voice — design

Part of the museum game ([`2026-12-04-vr-game-design.md`](2026-12-04-vr-game-design.md), goal 4).

## Intent

The player of the game (PC or VR) can talk to the same AI guide as the site's: ask what they are looking at, ask about
an exhibit, and ask to be taken somewhere. On PC by typing or by voice, in VR by voice. The guide stays one guide: its
prompt, tools, fiction rule and limits are the server's, never re-implemented in the game.

## Decisions taken with the user (2026-12-15)

- **Through the museum server (approach A).** The game is a client of the site's server, like the browser: it creates a
  visit, asks `POST /api/visits/:code/guide` (text) and opens `/api/visits/:code/voice` (voice). The server talks to the
  model; for tests the model is a local Ollama (`GUIDE_BASE_URL=http://localhost:11434/v1`).
- **The voice guide branch (PR #3) is merged whole into dev** (726de6c): it brings the OpenAI-compatible model connector
  (`server/llm.ts`, Ollama included) and the voice WebSocket with its Light tier (speaches: faster-whisper + Piper, CPU,
  push-to-talk). The knowledge base and the expert stay off.
- Both the text chat and the voice are in this goal.

## Approaches considered

- **A. Through the server (picked).** Same guide, same tools, no key or prompt in the build; the server already has
  everything (chat, voice, Ollama). Cost: the game needs the server running and a visit; for the guide's "take me there"
  to move the player, the game must carry out the visit's commands, which pulls the core of goal 5 into this goal.
- **B. Ollama called by the game, tools rewritten in C#.** Works without a server, but duplicates the guide's logic
  against the repo rule "the MCP tools and the AI guide share the same server functions".
- **C. Ollama called by the game, no tools.** Simple, but the prompt forbids speaking about exhibits without tools: the
  guide would invent exhibits, or present a fiction as a fact (an anti-goal).

## Goals

1. **Visit link.** At start the game gets a visit from the server (`POST /api/visits`, reused from `PlayerPrefs` if
   `GET /api/visits/:code` still knows it), reports what the player sees (`PUT /api/visits/:code/view`: node, open
   item, yaw) and listens to `GET /api/visits/:code/events`.
2. **The guide's orders.** `command` events `move`, `open`, `slot` are carried out with the game's existing pieces: travel
   to a node (`NodeTravel`, with the fade), open a sheet (`ExhibitInteractor.Open`), play the slot machine on the drawn
   room (`SlotMachine.Play(roomId)`). This is the part of goal 5 the guide needs (my call, see below).
3. **Text chat (PC).** A panel with the conversation and an input field; the answer is streamed as it comes.
4. **Voice (PC and VR), push-to-talk.** Hold a button, speak, release; the transcript and the guide's answer show as
   text, and the guide's voice plays.
5. **Off cleanly.** No server, guide disabled (`GET /api/guide` → `enabled: false`) or voice disabled (close code 4403):
   the game plays as today, and the guide's controls say « Guide indisponible ».

## Non-goals

- No text input in VR (no keyboard on PC VR; the Quest system keyboard waits for an Android build).
- No Boost tier (continuous listening, barge-in) in the game for now: push-to-talk only.
- No visit code shown for an external AI assistant: that stays goal 5, which becomes small (show the code, and check an
  MCP assistant drives the game).
- No server change beyond configuration, unless the game reveals a server bug.
- No Android/Quest build (needs HTTPS and the texture work, see the alpha notes).

## Anti-goals

- An AI key, a model URL or the guide's prompt in the build: the game only knows the museum server's URL.
- The game adding its own words to the guide's answers, or showing a fiction as a fact.
- Typing in the chat moving the player (ZQSD are both letters and movement keys).
- A guide failure (server down, 409 busy, 429, timeout) blocking the game or freezing a frame.

## Constraints

- **Contract:** the server API as documented in `docs/server.md`, `docs/guide.md` and `docs/voice.md` (voice protocol:
  PCM 16-bit LE mono 24 kHz binary frames, JSON control frames, close codes). One answer at a time per visit, chat and
  voice together (`409`).
- **Server URL is a setting**, default `http://localhost:3000`, overridable on the command line
  (`-museum-server=<url>`) so a build can point elsewhere without rebuilding.
- **Unity:** 6000.5.4f1, scripts in small assemblies under `game/Assets/Museum/Scripts/`, scene built by `SceneBuilder`,
  EditMode tests; network and audio code split from pure logic (SSE parsing, view yaw, message building, PCM
  conversion) so the logic is unit-tested.
- **Local test stack:** Ollama (installed at `D:\IA\Ollama`, no model pulled yet) with a tool-calling model that fits
  8 GB of VRAM next to the game (e.g. `qwen3:8b`); speaches in Docker (CPU image) for the voice; `npm run dev:server`
  with `.env` pointing at both.
- Repo rules carry over: code and docs in English, player-facing text in French.

## Design

### Visit link (`Museum.Live`)

- `MuseumServer`: base URL from the setting; small JSON helpers over `UnityWebRequest`.
- `VisitSession`: get or create the visit as the site does (saved code checked, then `POST /api/visits`), retries with
  a 2 s delay doubled up to 30 s; exposes the code and an "online" state.
- `EventStream`: reads `/events` as Server-Sent Events (streamed download handler), parses `event:`/`data:` lines into
  `ready` / `command` messages; reconnects like the site.
- `ViewReporter`: on arrival at a node, on sheet open/close and when the view settles, sends `{ node, item, yaw }`
  (debounced, identical views skipped). `node` is the nearest node of the player (`NodeLocator`); `yaw` is the camera's
  horizontal direction converted to the data's yaw frame (inverse of `Coordinates.YawDirection`).
- `CommandRunner`: `move` → travel to the node, then turn to `lookAt.yaw` if given; `open` → travel to the node, then open
  the item's sheet; `slot` → travel to the hall node, then `SlotMachine.Play(room)`. Unknown ids are ignored with a
  warning (data mismatch between the server and the game's copy).

### Guide (`Museum.Guide`)

- `GuideChat` (text): sends the conversation (last 20 messages, the site's limits: user ≤ 1,000 characters) to
  `POST /api/visits/:code/guide`, reads the SSE answer (`text`, `action`, `done`, `error`) and appends to the
  conversation, kept in memory for the session.
- `VoiceLink` (voice): opens the WebSocket on first use (`System.Net.WebSockets.ClientWebSocket`), sends `start`,
  microphone frames (20 ms, resampled to 24 kHz), `stop`; plays the received PCM through a streaming `AudioSource`;
  handles `transcript`, `guide_text`, `thinking`, `speaking`, `done`, `error` and the close codes (4403 → unavailable,
  4409/4429 → « Guide occupé », others → retry on the next press).
- The conversation shown is the same for text and voice: the voice's transcript and `guide_text` are added to it.

### Controls and display

- **PC:** `G` opens/closes the chat panel (screen overlay, right side): the conversation, an input field, Enter sends,
  Escape closes. While the field has focus, movement, `E`, `M` and the lever are suspended. Hold `V` to talk (also with
  the panel closed); a small « À l'écoute… » / « Le guide répond… » line shows the state.
- **VR:** hold **B** (right controller) to talk. A small panel above the right controller shows the last exchange (what
  was heard, the guide's answer) while the guide answers and for a few seconds after, turned towards the head like the
  locomotion hint.
- A first-time hint tells the controls (« G : discuter avec le guide · V : parler », « Maintenir B : parler au guide »).

## Left to the builder

- Names, assembly split, and how the conversation panel looks (within the sheets' and plan's style).
- Exact debounce delays and retry timings, within the site's.
- Microphone device choice and resampling method; the audio buffer size.
- How the "view settles" in the game (e.g. head/camera still for 0.5 s).

## Calls I made (to check)

- Carrying out the guide's `move` / `open` / `slot` orders is in this goal (from goal 5), else « emmène-moi… » does
  nothing in the game.
- Keys `G` (chat) and `V` (talk) on PC, **B** to talk in VR; no typing in VR.
- Visit code kept in `PlayerPrefs` like the site's `localStorage`.
- The guide's prompt still speaks of a 360° site (« comme un Street View ») — left as is: the server's prompt is the
  site's, and changing it is a site change.
