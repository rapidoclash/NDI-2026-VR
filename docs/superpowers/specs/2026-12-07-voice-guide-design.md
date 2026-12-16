# Voice guide and learning knowledge base — design

Status: draft, 2026-12-07. Builds on [`2026-12-04-vr-game-design.md`](2026-12-04-vr-game-design.md) (goal 4, "AI guide,
by voice and by text") and on the site's guide ([`docs/guide.md`](../../guide.md)). Origin: the two chains sketched in
`docs/voice/chaine-guide-vocal.svg` and `docs/voice/chaine-speech-to-speech.svg`.

## Intent

The visitor in the headset talks to the guide out loud and hears it answer, like a real museum guide. The conversation
should feel **fluid** and the answers must be **right**. When the guide does not know, it says « Je vérifie ! », asks a
bigger model, and answers.

What the bigger model finds about **real** things is kept in a **knowledge base**, so that the next visitor gets the
answer straight away. The base must keep working when the museum grows (more rooms, more exhibits) and be **reusable
outside the museum** (another project, another dataset).

The voice guide is a **bonus for demos**, not an always-on service. It lives in the team's fork as an almost separate
project and is switched on only for a demo. It comes in **two tiers**, from the cheapest to the most immersive:

- **Light**: runs on any PC without a GPU. Push-to-talk, a short wait per answer.
- **Boost**: a GPU rented for the demo. Streamed both ways, the visitor can cut the guide off, and the expert can run on
  the same GPU.

Both tiers share the same server code, guide, knowledge base and protocol; only the engines behind two interfaces and a
few settings change.

## Goals

1. Voice conversation in the game, in French, in two tiers chosen by configuration (`VOICE_TIER=light|boost`).
2. The voice guide is **the same guide as the site's**: same prompt (`server/guide-prompt.txt`), same visit state, same
   MCP tools (`move_visitor`, `open_exhibit`, `spin_slot_machine`), run by the same server functions.
3. An **expert** model behind a provider-independent connector: external API (NVIDIA, Gemini, OpenRouter) or a local
   model on the Boost GPU, chosen by environment variables.
4. A **learning knowledge base**: expert answers about real things enter it only after an **automatic source check and a
   human validation**. Validated answers are served first next time.
5. The knowledge base is a **standalone module** with no museum code in it; the museum only plugs an adapter in.
6. Everything is **off by default** and costs nothing when no demo is running.

## Non-goals

- Shipping this to the upstream project or the production deployment (Portainer, `main`). It stays in the fork.
- An always-on GPU. The Boost GPU is rented for a demo and released afterwards.
- A true speech-to-speech model (Moshi, Qwen-Omni): Moshi speaks English only, and these models take injected context
  and tools badly. A second "brain" next to the guide could contradict it. (Approach B below.)
- A separate Python server deciding the conversation. Node is the orchestrator. Model *inference* processes (STT, TTS,
  local LLM) may be Python or Rust; they are services Node calls, with no museum logic in them.
- The Unity client in this first piece of work (see "Scope and order").
- Voice on the website.

## Anti-goals (failure even if it works)

- **Something imagined by the museum (source `fiction`, 2027-2046) researched by the expert or stored as knowledge.**
  Learning is for real things only; the real, present-day side of a fiction exhibit's subject is allowed (see "Fiction
  exhibits: the real side only").
- **An unchecked expert answer served later as a sure fact.** Only `validated` entries are served as knowledge.
- The knowledge base writing into the museum data (`src/data/`). It is a separate store. Museum content stays read-only
  for every AI.
- A provider key in the game build or sent to the browser. Keys live in the server's environment only.
- A visitor's personal details kept on the server (see "Privacy").
- The site's behaviour changing when the voice guide is off.

## Constraints

- **Development machine** (the team's tests): NVIDIA RTX 3070 Laptop with **8 GB** of video memory; WSL2 with 7.8 GB of
  RAM and 4 CPUs.
- **Kyutai's memory needs**, per its Unmute documentation (to confirm against Kyutai's own repo): about 2.5 GB for STT
  and 5.3 GB for TTS, plus CUDA overhead. The pair does **not** fit in 8 GB, which is why Boost means a rented GPU.
- **Rental prices seen (Dec 2026, indicative):** RTX 4090 24 GB about $0.34-0.89/h; L40S 48 GB about $0.86-1.10/h;
  A100 80 GB about $1.2-2.2/h (RunPod, Vast.ai, Lambda).
- Node.js ≥ 22.12, TypeScript, no framework (repo conventions). Code and docs in English, user-facing text in French.
- Content is read only through the data layer; rooms and exhibits are never hardcoded.
- The site's privacy page (`confidentialite.html`) says « Le serveur du musée ne conserve pas les conversations. »

## Approaches considered

**A. Streamed cascade orchestrated by Node, Kyutai STT + TTS → Boost tier.** Unity streams microphone audio over a
WebSocket to the Node server. Node streams it to Kyutai STT, sends the text to the existing guide, then streams the
answer sentence by sentence to Kyutai TTS and the audio back. Barge-in: when the STT's voice-activity detection fires
while the guide is speaking, Node aborts TTS and the model call. This is Kyutai's "Unmute" architecture with Node in
place of its Python orchestrator. It needs a GPU of at least 24 GB.

**C. Simple cascade, faster-whisper + Piper, push-to-talk → Light tier.** Same channel, guide and knowledge base. The
visitor holds a button, the whole sentence is transcribed on the CPU, the answer is synthesised sentence by sentence by
Piper on the CPU. No barge-in, about 2-3 s per answer. No GPU, no rental.

**Chosen: both, as two tiers of one design.** The team wants the cheapest version to work anywhere for a quick demo,
and a better experience when a GPU is rented. Only the engines behind `SpeechToText` / `TextToSpeech` and the interaction
mode (push-to-talk or continuous) differ.

**B. Speech-to-speech model + text expert in Node.** Most natural voice, but two brains that can disagree, weak context
injection and tool use, and Moshi is English only. Rejected.

**Who decides an answer is "real". Chosen: both checks combined.** The expert must cite a source, and a second model
call checks that the source supports the answer. Then a human validates it on an admin page. Each check alone was
rejected: human-only is slow and does not filter out garbage; source-only lets some errors through, and the base is
meant to be reused.

## Design

### Overview

```text
Unity (headset) / test client ⇄ WebSocket: audio up, guide audio + events down ⇄ Node server (server/voice/)
   ├─ SpeechToText   Light: faster-whisper (CPU), whole utterance   Boost: Kyutai STT (GPU), streamed + VAD
   ├─ Guide turn     server/guide.ts `answer`: same prompt, visit state, MCP tools
   │                 context: exhibit sheet in front of the visitor + validated knowledge hits
   │                 tool `check_with_expert` → expert flow (below)
   ├─ TextToSpeech   Light: Piper (CPU)                             Boost: Kyutai TTS (GPU)
   └─ Boost only: barge-in (speech detected while speaking → abort TTS + model call)
```

### Tiers

| | Light | Boost |
|---|---|---|
| Hardware | any PC, CPU only | rented GPU, 24 GB (voice) or 48 GB (voice + local expert) |
| STT | faster-whisper (small, int8) | Kyutai STT `stt-1b-en_fr` |
| TTS | Piper, French voice | Kyutai TTS `tts-1.6b-en_fr` |
| Interaction | push-to-talk | continuous, voice-activity detection, barge-in |
| Expert | API | API, or a local model on the same GPU (48 GB) |
| Target latency (end of speech → first audio) | ~2-3 s | ~1 s |

- `VOICE_TIER` selects the engines and mode. Each engine's URL is a setting, so a rented GPU is just a URL to point to.
- The protocol is the same in both tiers. In Light the client sends `start` / `stop` around the utterance; in Boost it
  streams continuously.
- A short documented procedure for a Boost demo: rent the GPU, start the Kyutai services (and optionally the local
  expert) from a provided container or command, set the URLs, start the server, release the GPU afterwards.

### Switching on and off

- `VOICE_ENABLED` (default off): without it the voice endpoint answers "disabled" and nothing is loaded.
- `KNOWLEDGE_ENABLED` (default off): without it the guide gets neither the knowledge context nor the
  `check_with_expert` tool. **The site's chat guide behaves exactly as today** unless this is turned on.

### Voice channel (`server/voice/`)

- A new WebSocket endpoint on the museum server, e.g. `GET /api/visits/:code/voice` (upgrade). It is bound to one visit
  code, like the guide's chat: the model never sees or chooses the code. One voice session per visit at a time.
- **Up:** raw PCM frames (16-bit mono; the sample rate is fixed by the STT engine and the client resamples) and small JSON
  control messages (`start`, `stop`, `mute`).
- **Down:** audio frames of the guide's voice and JSON events: `transcript` (partial/final), `guide_text`, `action` (a
  tool call), `thinking` (the expert is running), `error` (in French), `done`.
- Conversation history is held **in memory for the session only** and dropped when the session ends. Nothing is written
  to disk.
- Same rate and answer limits as the chat guide (`GUIDE_LIMITS`), plus a maximum session length and an idle timeout
  (builder's values).

### STT and TTS engines

- Server-side interfaces: `SpeechToText` (audio in → transcript events, plus voice-activity and partial-transcript
  events that Light may simply not emit) and `TextToSpeech` (text in → audio stream out, abortable).
- Kyutai's model server is reached over WebSocket. faster-whisper and Piper run as small local services or processes
  (builder's call).
- **First step: a spike.** Measure Light's latency on the development PC, and Boost on a rented 24 GB GPU (memory with at
  least 1 GB to spare, about 1 s from the end of a sentence to the first audio, with an API guide model).

### Guide turn

- The voice guide calls the **same `answer()`** as the chat guide (`server/guide.ts`): same prompt, visit note and tools.
  The voice channel adds a short extra system note (spoken answers, short sentences, no lists); the prompt is not forked.
- With knowledge on: before each turn, the server searches the knowledge base with the visitor's question, filtered by
  the exhibit and room in front of the visitor. It adds the **validated** hits to the context as data ("connaissances
  validées", with their source), like the visit note.
- The tool `check_with_expert(question, exhibitId?)`: the guide calls it for a factual question about a **real** subject
  that neither the exhibit sheet nor the validated knowledge answers. The prompt tells it to pass the exhibit the
  question is about.
- **Fiction exhibits: the real side only.** A fiction exhibit often stands on a real subject that is not finished yet
  (e.g. `reacteur-fusion-france`, 2039: the reactor is imagined, but fusion research, ITER and the tokamak are real
  today). Questions about **the real world as of today** are allowed in front of it; the imagined achievement itself is
  never researched nor stored.
  - The expert receives the fiction sheet **labelled as imagined by the museum** and the instruction: answer only about
    the real state of the subject today (with the date), never confirm or extend what the sheet imagines. A question
    that only makes sense inside the fiction (« qui a coupé le gâteau en 2039 ? ») gets no expert call: the guide
    answers as the prompt already says (« le musée imagine que… »).
  - A fiction sheet is never a valid source; sources must be real (a URL, or a `reel` exhibit).
  - The verifier gets the fiction sheet too and checks a second point: the answer presents nothing of the sheet as real.
  - Entries about the real side of a fiction exhibit are tagged with that exhibit and `scope: "present"`, carry an
    `asOf` date, and a **review date** (6 months, builder may tune): a subject still moving (research, records,
    construction) is sent back to the admin queue to be re-checked, and is not served once that date has passed.
  - When the guide uses such an entry, it says it is today's reality (« aujourd'hui, en vrai… ») and keeps the
    imagined part clearly separate (« …et le musée imagine qu'en 2039… »).
  - `propose()` refuses an entry tagged with a fiction exhibit that does not have `scope: "present"`.

### Expert flow

1. The guide says « Je vérifie ! » at once (a fixed phrase sent to TTS), then a short filler every ~8 s while the flow
   runs. Budget: 45 s, after which the guide says « je n'ai pas pu vérifier ». The answer comes in the same turn. In
   Boost the visitor can barge in to cancel.
2. **Expert call** with the question, the exhibit sheet and an instruction: answer briefly in French **and** cite at
   least one source (a museum exhibit id or a URL). No source, no answer.
3. **Source check:** the server fetches each cited URL (with size and time limits, protected against requests to
   internal addresses) or reads the cited museum sheet. A **verifier** model call answers "does this text support this
   answer? yes/no + quote". If it fails, the guide tells the visitor it could not confirm, and nothing is stored.
4. If it passes, the guide gives the answer marked as fresh (« d'après mes recherches… »). The entry is stored as
   `pending` (see "Privacy" for what is kept).
5. **Human validation** on the admin page: **validate**, **edit then validate** (the source check runs again), or
   **reject**. Only `validated` entries are served as knowledge.

### Privacy

- Before storing, the expert **rewrites the question as a general question** with nothing personal in it (« Qui a
  inventé… ? »). Only that version is kept, never the visitor's words or the conversation.
- Stored per entry: general question, answer, sources, quote, tags (exhibit id, room id), model names, dates, reviewer
  name. No visit code, no IP.
- Rejected entries are deleted after 3 months. Validated entries stay until withdrawn.
- The fork's privacy page (`confidentialite.html`) gets a paragraph on the voice guide: audio processed on the fly and
  not kept, general questions kept for checking, which providers can receive the questions.

### Knowledge base (`server/knowledge/`, reusable module)

- **No museum import** in the module. Its interface, roughly:
  - `search(text, { tags?, status?, limit })` returns hits with a score;
  - `propose(entry)` returns an id (status `pending`);
  - `validate(id, edits?, reviewer)`, `reject(id, reason, reviewer)`, `listPending()`;
  - `indexDocuments(source, docs)` indexes read-only reference documents (re-indexable).
- Entry kinds: `answer` (a learned Q/A, with a status) and `document` (reference text indexed from a data source).
- **Museum adapter** (outside the module, e.g. `server/knowledge-museum.ts`): indexes the sheets of `source: "reel"`
  exhibits from the data layer as `document`s tagged with exhibit and room ids. It runs on start and by a script when the
  museum grows (`npm run knowledge:index`). Fiction sheets are never indexed as knowledge.
- **Embeddings** go through the same OpenAI-compatible connector as the models (`/embeddings`), with a multilingual
  model; provider and model are set by environment variables. Changing the embedding model requires a re-index (the
  model name is stored with the base).
- **Store:** an embedded vector store on disk (builder's call, e.g. LanceDB or SQLite with a vector extension), so there
  is no extra service to run. The module hides it behind its interface so it can be swapped for Qdrant elsewhere.

### Model connectors and providers

- One **OpenAI-compatible** chat connector that generalises `server/openrouter.ts` (the `ChatModel` type is unchanged).
  It is configured per role: `GUIDE_*`, `EXPERT_*`, `VERIFIER_*`, `EMBEDDINGS_*`, each with `BASE_URL`, `API_KEY` and
  `MODEL`.
- Documented presets: OpenRouter, NVIDIA (`integrate.api.nvidia.com/v1`), Gemini (its OpenAI-compatible endpoint), and
  Ollama or vLLM (local; on Boost, a 32B expert in about 20 GB next to Kyutai on a 48 GB GPU). The current `OPENROUTER_*`
  variables keep working for the guide.
- Privacy: OpenRouter keeps `data_collection: "deny"`. The docs state NVIDIA's and Gemini's data policies and recommend
  a paid key whose terms exclude training on prompts (Gemini's free tier may use them).

### Admin page

- A static page served by the server (like `stats.html`), with a French UI. It lists pending entries with their sources
  and quote, offers validate / edit / reject buttons, and has a search over validated entries to correct or withdraw
  one.
- Protected by an `ADMIN_TOKEN` environment variable (a bearer token entered on the page). Without it, the admin API is
  disabled. Every decision records who (a name typed on the page) and when.

### Scope and order

1. Spike: Light on the development PC, Boost on a rented GPU (measurements above).
2. Server: connectors, knowledge module and museum adapter, expert flow, voice channel with both tiers, admin page,
   privacy page.
3. A **test client** (a small browser page using the microphone) that speaks the protocol, standing in for the headset.
4. Later, as a separate piece of work: the Unity client (microphone capture, playback, the game's `ISpeechToText` /
   `ITextToSpeech` / `IGuideConnector`) and, if wanted, a guide avatar that the voice comes from. Both are optional
   bonuses, switched on in the game's settings.

## Decided by the team

- The work lives in the fork, as an almost separate project, active only for demos. The voice guide is a bonus.
- Two tiers: Light (faster-whisper + Piper, CPU, push-to-talk) and Boost (Kyutai STT + TTS on a rented GPU, streamed,
  barge-in).
- Node orchestrates. No speech-to-speech model, no Python orchestrator.
- Learning is kept, for real things only, on a vector base that is reusable outside the museum and ready for a bigger
  museum.
- Validation: source check **and** human validation.
- The expert goes through an external API connector (NVIDIA, Gemini or similar) or runs locally.

## Calls made in this design (to check)

- Escalation is decided by the guide through the `check_with_expert` tool, rather than by the search score alone as in
  the original sketch. A score alone would also escalate requests like « emmène-moi en salle Espace », which need a tool,
  not an expert.
- The fiction rule (real side of a fiction exhibit allowed, dated, with a 6-month review), the expert wait (fillers, 45 s budget, answer in the same turn) and the spike's pass criteria are
  as written above.
- Expert answers that fail the source check are not stored.
- Privacy: only a rewritten general question is stored; rejected entries are deleted after 3 months; the fork's privacy
  page is updated.
- Unity comes after the server, with a browser test client in the meantime.
- An embedded vector store rather than a Qdrant service.
- Knowledge and voice are behind flags that are off by default; the site's chat guide is unchanged when they are off.

## Left to the builder

Exact endpoint paths and message formats, audio frame size, limits and timeouts, sentence splitting for TTS, the store
library, the embedding model, the French voices, how the Light engines are run, the admin page layout, deduplication of
similar pending questions, and the test strategy (scripted STT/TTS/models, like the existing scripted guide tests).
