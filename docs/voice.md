# Voice guide and learning knowledge base

A bonus for demos, in the fork only: the visitor talks to the guide out loud and hears it answer. When the guide does not
know, it says « Je vérifie ! » and asks a bigger model, which must cite its sources. What is found about **real**
things is kept, after checks, so the next visitor gets it at once. Everything is **off by default** and costs nothing
when no demo is running.

Design: [`superpowers/specs/2026-12-07-voice-guide-design.md`](superpowers/specs/2026-12-07-voice-guide-design.md).
Plan: [`superpowers/plans/2026-12-07-voice-guide.md`](superpowers/plans/2026-12-07-voice-guide.md).

## How it works

```text
Headset / voice-test page ⇄ WebSocket /api/visits/:code/voice (PCM16 24 kHz + JSON) ⇄ server/voice/
   SpeechToText   Light: speaches (faster-whisper, CPU), push-to-talk   Boost: Kyutai STT (GPU), continuous
   Guide turn     server/guide.ts answer(): same prompt, visit state and MCP tools as the site's chat
                  + validated knowledge of the room + check_with_expert tool + voice prompt
   TextToSpeech   Light: speaches (Piper, CPU)                         Boost: Kyutai TTS (GPU)
   Boost only     the visitor speaks while the guide answers → model, expert and voice stop at once
```

- **One guide.** The voice guide runs the same `answer()` as the site's chat: same prompt, same tools (move the visitor,
  open an exhibit, spin the slot machine), same visit state. One answer at a time per visit, chat and voice together.
- **Sentences.** The answer is spoken sentence by sentence as the model writes it (`server/voice/sentences.ts`).
- **Nothing on disk** about the visitor: the conversation lives in memory for the session only.

## Tiers

| | Light | Boost |
|---|---|---|
| Hardware | any PC, CPU only | rented GPU: 24 GB (voice), 48 GB (voice + local expert) |
| STT | faster-whisper through speaches | Kyutai STT `kyutai/stt-1b-en_fr` through moshi-server |
| TTS | Piper (French voice) through speaches | Kyutai TTS `kyutai/tts-1.6b-en_fr` through moshi-server |
| Interaction | push-to-talk (button or Space bar) | continuous, the visitor can cut the guide off |
| Expert | API | API, or a local model on the same GPU |
| Target latency (end of speech → first audio) | ~2-3 s | ~1 s |

Kyutai's memory needs, per its Unmute documentation (to confirm): about 2.5 GB (STT) + 5.3 GB (TTS) + CUDA overhead.
They do not fit together in the 8 GB of the team's development laptop: that is why Boost means a rented GPU.

## Configuration

All variables are in [`.env.example`](../.env.example), commented. Secrets (API keys, `ADMIN_TOKEN`) go in `.env` only.

| Variables | Role |
|---|---|
| `GUIDE_BASE_URL`, `GUIDE_API_KEY`, `GUIDE_MODEL` | Guide model, any OpenAI-compatible endpoint. Without them, `OPENROUTER_*` as before |
| `KNOWLEDGE_ENABLED` | Knowledge base and `check_with_expert` (needs `EXPERT_*`, `VERIFIER_*`, `EMBEDDINGS_*`) |
| `EXPERT_*`, `VERIFIER_*`, `EMBEDDINGS_*` | Expert model (big), verifier (checks sources), embeddings (search) |
| `KNOWLEDGE_FILE` | JSON file of the base (a volume in Docker); in memory when empty |
| `KNOWLEDGE_REVIEW_MONTHS` (6), `KNOWLEDGE_REJECTED_TTL_MONTHS` (3) | Review of "present" answers; deletion of rejected ones |
| `ADMIN_TOKEN` | Token of the admin page, ≥ 16 characters; admin API disabled without it |
| `VOICE_ENABLED`, `VOICE_TIER` (`light` / `boost`) | Voice guide and its tier |
| `VOICE_STT_URL`, `VOICE_TTS_URL` | Light: speaches base URL. Boost: moshi-server URL (`ws://…`) |
| `VOICE_STT_MODEL`, `VOICE_TTS_MODEL`, `VOICE_TTS_VOICE` | Engine model and voice ids (`VOICE_TTS_VOICE` required) |
| `KYUTAI_API_KEY` | Boost: key of moshi-server (`public_token` when empty) |
| `VOICE_MAX_SESSION_MINUTES` (15), `VOICE_IDLE_SECONDS` (120) | Session limits |

### Providers

| Provider | Base URL | Data |
|---|---|---|
| OpenRouter | `https://openrouter.ai/api/v1` (use `OPENROUTER_*` for the guide: it adds `data_collection: "deny"`) | Only providers that do not train on prompts |
| NVIDIA | `https://integrate.api.nvidia.com/v1` | Check NVIDIA's API terms for the key used |
| Gemini | `https://generativelanguage.googleapis.com/v1beta/openai` | The free tier may use prompts to improve Google's products: use a paid key |
| Ollama / vLLM | `http://localhost:11434/v1` / `http://host:8000/v1` | Local, nothing leaves the machine |

Recommendation: a paid key whose terms exclude training on prompts, for every role. The questions reaching the expert
can come from visitors.

## Running a demo

### Light, on any PC

1. Start speaches (CPU image) and download its models:

   ```bash
   docker run -d --name speaches -p 8000:8000 -v speaches-hf:/home/ubuntu/.cache/huggingface/hub ghcr.io/speaches-ai/speaches:latest-cpu
   curl -X POST localhost:8000/v1/models/Systran/faster-whisper-small
   curl -X POST localhost:8000/v1/models/speaches-ai/piper-fr_FR-siwis-medium
   ```

2. For a local guide model, Ollama with `qwen2.5:7b-instruct` and an 8,192-token context (Ollama's default 4,096 is too
   short for the prompt, the tools and their results): a Modelfile `FROM qwen2.5:7b-instruct` + `PARAMETER num_ctx 8192`,
   then `ollama create museum-guide -f <Modelfile>`. `qwen3:8b` thinks before answering (about 15 s for one sentence,
   past the 90 s answer limit with tools) and the server cannot turn that off.
3. In `.env`: `GUIDE_BASE_URL=http://localhost:11434/v1`, `GUIDE_MODEL=museum-guide`, `VOICE_ENABLED=true`,
   `VOICE_TIER=light`, `VOICE_STT_URL=http://localhost:8000`, `VOICE_TTS_URL=http://localhost:8000`,
   `VOICE_STT_MODEL=Systran/faster-whisper-small`, `VOICE_TTS_MODEL=speaches-ai/piper-fr_FR-siwis-medium`,
   `VOICE_TTS_VOICE=siwis`, and optionally the knowledge variables.
4. `npm run dev:server` and `npm run dev`, open the museum on `http://localhost:5173`, then
   `http://localhost:5173/voice-test` in the same browser: the page takes the museum's visit code.
5. Hold « Maintenir pour parler » (or the Space bar), speak, release.

### Boost, on a rented GPU

1. Rent a GPU with 24 GB (RTX 4090 class; about $0.34-0.89/h at the end of 2026) or 48 GB (L40S class, about
   $0.86-1.10/h) to also run the expert there.
2. On it, start moshi-server with Kyutai's STT and TTS configurations (`kyutai-labs/delayed-streams-modeling`), and
   optionally vLLM with the expert model (OpenAI-compatible, port 8000).
3. In `.env`: `VOICE_TIER=boost`, `VOICE_STT_URL` and `VOICE_TTS_URL` pointing to moshi-server, `VOICE_TTS_VOICE` (a
   French voice of Kyutai's voice repository), `KYUTAI_API_KEY`, and `EXPERT_BASE_URL` to the vLLM server if used.
4. Same steps 3-4 as Light, without the button: speak, and cut the guide off by speaking.
5. **Release the GPU** after the demo.

## Knowledge base

- **What is stored**: answers of the expert that passed the source check, as `pending`: the question **rewritten as a
  general question without personal details**, the answer, its sources, the supporting quote, tags (exhibit, room), the
  scope, `asOf` date and model names. Never the visitor's words, the visit code or an IP address. Plus the sheets of
  the **real** exhibits, indexed as reference documents.
- **What is never stored**: what the museum imagines (`source: "fiction"`). In front of a fiction exhibit, only the
  real, present-day side of its subject may be researched (e.g. the reactor of `reacteur-fusion-france` is imagined,
  fusion research today is real): such answers get `scope: "present"`, the guide says « aujourd'hui, en vrai… », and
  they come back for review after 6 months. A fiction sheet is never a source.
- **Checks**: the expert must cite a source; the server fetches it (never an internal address: loopback, private
  networks, cloud metadata, through DNS or a redirect; `server/fetch-source.ts`); a verifier model checks that the
  source supports the answer and that nothing imagined is presented as real; then **a person validates** it on
  `/admin`. Only validated answers are served.
- **Admin page**: `/admin`, with `ADMIN_TOKEN` and a reviewer name: validate, edit then validate (the sources are
  checked again), reject with a reason, withdraw a validated answer.
- **Re-index** after the museum data changes: `npm run knowledge:index` (also done in the background at each server
  start; if the embeddings provider is down, the server starts anyway and logs it).
- **Sources**: at most 3 per answer, `http`/`https` only; an entry keeps only the sources the server could read.
- **Reuse**: `server/knowledge/` imports nothing from the museum. It takes an `Embedder`, a JSON file and an optional
  `Guard` (rules to refuse an entry); the museum's rules live in `server/knowledge-museum.ts`.

## Voice protocol (for the Unity client)

The game's client is `game/Assets/Museum/Scripts/Guide/VoiceLink.cs` (push-to-talk, Light tier only).

`GET /api/visits/:code/voice`, WebSocket.

- **Binary frames**: PCM, 16-bit little-endian, mono, 24 000 Hz. Up: microphone (20 ms frames recommended, at most
  48 000 bytes). Down: the guide's voice.
- **Text frames, client → server** (JSON): `{"type":"start"}` / `{"type":"stop"}` around an utterance (Light),
  `{"type":"mute","muted":true|false}`.
- **Text frames, server → client** (JSON):

| Message | Meaning |
|---|---|
| `{"type":"ready","tier":"light"|"boost","sampleRate":24000}` | Session open |
| `{"type":"transcript","final":bool,"text":…}` | What the visitor said (partial in Boost) |
| `{"type":"guide_text","text":…}` | A piece of the guide's answer as text |
| `{"type":"action","tool":…}` | The guide uses a tool (moves the visitor…) |
| `{"type":"thinking","phrase":…}` | « Je vérifie ! » and fillers, also spoken |
| `{"type":"speaking","speaking":bool}` | The guide starts / stops sending speech; keep playing the audio already received |
| `{"type":"interrupted"}` | Boost: the visitor cut the guide off; drop the audio received and not played yet |
| `{"type":"done"}` | Answer complete |
| `{"type":"error","message":…}` | French message for the visitor |

- **Close codes**: 4400 invalid message, 4403 voice disabled, 4404 unknown visit, 4408 idle or too long, 4409 a voice
  session is already open for the visit, 4429 more than 2 voice sessions from one IP (the forwarded address behind a
  trusted proxy), 1009 frame too large, 1011 speech engine lost (an `error` message comes first).
- **Limits**: the chat's turn limits apply (`RATE_LIMIT_GUIDE` per IP, `RATE_LIMIT_GUIDE_VISIT` per visit, per minute)
  and its 90 s answer timeout; a push-to-talk utterance keeps at most 30 s of audio.
- Capture with echo cancellation on, or the guide's own voice triggers a barge-in in Boost.

## Measurements

**Light measured** (2026-12-15, laptop with an RTX 3070 8 GB, speaches CPU image, guide `museum-guide` on Ollama);
**Boost not measured yet** (moshi-server on a rented GPU). Record here:

- Light: STT `Systran/faster-whisper-small`, TTS `speaches-ai/piper-fr_FR-siwis-medium` voice `siwis`; speaches' `pcm`
  and `wav` output is 24 kHz mono 16-bit. A 1.6 s question: final transcript 6 s after the end of speech (15 s on the
  first call, model load), first guide audio about 1 s later. A warm text answer: about 3 s; the first one after a model
  switch: about 55 s. With a 7B local model the guide sometimes says it moves the visitor without calling the tool (1 of
  3 tries): fine for development, not for a demo.
- Boost: peak video memory with STT + TTS loaded, time from the end of a sentence to the final transcript, time from a
  text to the first audio; pass if ≥ 1 GB is left and ≤ ~1 s from the end of speech to the first audio.
- **Kyutai protocol as observed**: the code (`server/voice/kyutai.ts`) assumes `/api/asr-streaming` and
  `/api/tts_streaming?voice=…&format=PcmMessagePack`, the `kyutai-api-key` header, msgpack messages `Audio{pcm}` (1920
  float samples per STT frame), `Word{text}`, `Step{prs}` with the end-of-turn probability at `prs[2]` (threshold 0.6),
  `Text{text}` then `Eos` for TTS. Correct the adapter if the server differs.

## Manual checks

With the knowledge base on, on `/voice-test`:

1. « Emmène-moi dans la salle Énergie » → the museum tab of the visit moves, and the guide says where you are.
2. In front of `reacteur-fusion-france`: « Où en est la fusion aujourd'hui ? » → « Je vérifie ! », then an answer that
   separates « aujourd'hui, en vrai » from « le musée imagine », and a pending entry on `/admin`.
3. « Qui a coupé le gâteau en 2039 ? » → no expert call, an answer framed as the museum's invention.
4. Boost: interrupt the guide mid-sentence → its voice stops within about 200 ms.

## Tests

- `server/test-cases/`: the critical cases, written before the code. `ssrf.ts` covers internal addresses, DNS and
  redirects; `fiction.ts` covers the fiction guard and the expert flow.
- `server/voice/chain.test.ts`: end to end from a fake STT to a fake TTS through the real session, guide, expert flow
  and knowledge base. It fixes the interfaces between these modules.
- The models, the speech engines and the network are scripted or faked; no test calls a real provider.
