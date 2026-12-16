# AGENTS.md

## Project

Virtual museum of humanity's achievements (2006-2046), visited like Street View: 360° panoramas linked in a graph, clickable exhibits, an in-site AI guide, and an MCP server that lets external AI assistants query the museum and drive a live visit.
Full requirements: [`docs/spec.md`](docs/spec.md). Reference prototype: branch `poc`.

## Commands

Node.js ≥ 22.12 (`.nvmrc`).

```bash
npm install
npm run dev        # site on http://localhost:5173 (proxies /api and /mcp to the server)
npm run dev:server # API + MCP server on http://localhost:3000, restarts on change
npm test           # tests (Vitest)
npm run coverage   # tests + coverage report (coverage/lcov.info, read by SonarCloud in the challenge CI)
npm run typecheck  # TypeScript check
npm run check:data # validate the museum data (schema, links, exhibits, files)
npm run data:schema # regenerate museum.schema.json and room.schema.json after editing src/data/schema.ts
npm run knowledge:index # re-index the real exhibits in the knowledge base (voice guide, docs/voice.md)
npm run build      # check:data + typecheck + production build to dist/
npm run preview    # serve the production build (site only)
npm start          # production server: built site + API + MCP
docker compose up --build # production container, as deployed by Portainer (docs/deployment.md)
```

Run `npm run build` and `npm test` before opening a PR.

## Layers

| Layer | Location | Role |
|---|---|---|
| Content | `src/data/museum.json`, `src/data/rooms/<id>.json`, `public/panoramas/`, `public/images/<room-id>/` | Single source of truth. `museum.json`: metadata and room order. One file per room: the room, its positions and the items exhibited in it |
| Data | `src/data/` | Types, loading and validation of the content |
| Viewer | `src/viewer/` | 360° tour (Photo Sphere Viewer), transitions |
| UI | `src/ui/` | Panels, plan, navigation, visit code, guide chat |
| Live visit | `src/live/` | Browser side of the live visit: visit code, SSE channel, view reports, AI orders carried out on screen |
| Server | `server/` | Serves the site, API, realtime events (SSE), MCP endpoint, AI guide, anonymous audience counters (`/stats`). See [`docs/server.md`](docs/server.md), [`docs/mcp.md`](docs/mcp.md) and [`docs/guide.md`](docs/guide.md) |
| Knowledge base | `server/knowledge/` (reusable, no museum code), `server/knowledge-museum.ts`, `server/expert.ts`, `server/admin.ts` | Answers learned by an expert model, checked against their sources, validated by a person on `/admin`. Off by default. See [`docs/voice.md`](docs/voice.md) |
| Voice guide | `server/voice/`, test page `voice-test.html` | Spoken guide over WebSocket, Light (CPU) and Boost (rented GPU) tiers. Off by default, for demos. See [`docs/voice.md`](docs/voice.md) |

Rules: content is read only through the data layer. The MCP tools and the AI guide share the same server functions. Rooms, positions and exhibits are never hardcoded.

## Conventions

- Everything in the repo is in **English**: code, comments, docs, commit messages. Only the user-facing UI and museum content are in French.
- TypeScript, no framework. Keep modules small, one responsibility each.
- Angles in the museum data are in degrees. On a real panorama `yaw` is measured on the image (0 = centre); on a placeholder, `yaw` 0 = top of the plan.
- Adding a room = adding `src/data/rooms/<id>.json` and its id to `rooms` in `museum.json`. The file name is the room id.
- `three` stays pinned to the version used by Photo Sphere Viewer.
- Secrets live in environment variables only.

## Git workflow

- `main`: **releases only**. Updated by a PR `dev` → `main`, then tagged (`v0.1.0`, …). Portainer deploys from `main`.
- `dev`: integration branch.
- Every change starts from `dev` on a branch named `feature/<topic>`, `fix/<topic>` or `docs/<topic>`, and ends with a PR into `dev`.
- Commits follow [Conventional Commits](https://www.conventionalcommits.org/): `feat(mcp): add move_visitor tool`.

## Never

- Push directly to `main` or `dev`, or force-push a shared branch.
- Open a feature PR against `main`.
- Commit secrets (`.env`, API keys) or send the OpenRouter key to the browser.
- Let an MCP tool or the AI guide modify museum content; actions only affect a visit, and require its visit code.
- Hardcode rooms, positions or exhibits outside the museum data files (`src/data/museum.json`, `src/data/rooms/`).
- Upgrade `three` independently of Photo Sphere Viewer.
- Present a fictional invention as a real fact.
