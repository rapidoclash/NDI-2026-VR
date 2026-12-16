# Deployment

Production runs as a single container (built site + API + MCP on one port), deployed by Portainer from the `main` branch.

| File | Role |
|---|---|
| [`Dockerfile`](../Dockerfile) | Multi-stage image: `npm run build` (data check, typecheck, site bundle), then a runtime with production dependencies only, running as `node` |
| [`compose.yaml`](../compose.yaml) | The stack Portainer deploys: build, port, environment, hardening, log rotation |
| [`.env.example`](../.env.example) | Every variable of the stack with its default value |
| [`.dockerignore`](../.dockerignore) | Keeps `node_modules`, `dist`, `.git`, docs and local secrets out of the build context |

## GitOps flow

1. A PR `dev` → `main` is merged, then tagged (`v0.1.0`, …).
2. Portainer notices the new commit on `main` (polling or webhook), builds the image from `compose.yaml` and recreates the container.
3. The container reports healthy once `GET /api/health` answers.

CI builds the image on every PR, so a broken `Dockerfile` never reaches `main`.

`compose.yaml` sets `pull_policy: build`: the image `ndi-2026:latest` exists only on the host, so it is rebuilt on every deployment and never looked for on a registry. Without it, once the image exists, a redeployment tries to pull it from Docker Hub and fails with "pull access denied". Leave Portainer's *Re-pull image* option off: there is nothing to pull.

## Portainer stack

*Stacks → Add stack → Repository*:

| Field | Value |
|---|---|
| Repository URL | `https://github.com/LePetit45/NDI-2026` |
| Repository reference | `refs/heads/main` |
| Compose path | `compose.yaml` |
| GitOps updates | On, polling (e.g. every 5 min) or webhook |

Environment variables: paste the content of [`.env.example`](../.env.example) in the stack's environment variables (*Advanced mode*) and adjust the values. They live in Portainer, never in the repo. All are optional; `compose.yaml` falls back to the same defaults. The main ones:

| Variable | Default | Role |
|---|---|---|
| `HOST_PORT` | `3000` | Port published on the host |
| `PUBLIC_URL` | | Public URL, shown in logs |
| `TRUST_PROXY` | `1` | Reverse proxies in front of the container; `0` if the port is exposed directly |
| `OPENROUTER_API_KEY` | | **Secret.** Enables the AI guide. Set a spending limit on this key in OpenRouter |
| `OPENROUTER_MODEL` | `qwen/qwen3.8-flash` | Model of the AI guide |

The other ones (limits, rate limits, guide limits) are described in [`server.md`](server.md#configuration).

The audience counters are kept in the `stats` volume (`/app/data/stats.json`), so they survive redeployments. Deleting the stack's volumes resets them.

## Reverse proxy

The proxy in front of the container must:

- forward `X-Forwarded-For` (rate limits and visit limits are per IP);
- not buffer `/api/visits/:code/events` (Server-Sent Events). The server sends `X-Accel-Buffering: no` and a keepalive every 25 s; keep the proxy read timeout above that.
- only if the voice guide is on (`VOICE_ENABLED`, demos): forward WebSocket upgrades on `/api/visits/:code/voice`
  (`Upgrade` and `Connection` headers) with a read timeout above `VOICE_IDLE_SECONDS`. Its per-IP limit also uses
  `X-Forwarded-For`, through `TRUST_PROXY`.

## Constraints

- **One replica only.** Visits live in memory: a second replica would not share them, and every redeploy ends the live visits (the site then creates a new one).
- The container filesystem is read-only; the server writes nothing to disk.

## Locally

```bash
cp .env.example .env         # optional: docker compose reads .env on its own
docker compose up --build    # http://localhost:3000 (HOST_PORT in .env if 3000 is taken)
docker compose down
```

For a local run without a proxy, set `TRUST_PROXY=0` in `.env`.
