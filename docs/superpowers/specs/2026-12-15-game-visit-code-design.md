# Game goal 5: visit code for an external AI — design

Status: approved approach (C), design awaiting approval. Builds on goal 4 (`feature/game-guide`, PR #7).

## Intent

The player, **headset on**, talks to their own AI assistant (Claude, ChatGPT… in voice mode, on a phone or on the PC)
connected to the museum's MCP server, and that assistant drives the visit in the game as it drives the site. The
assistant needs the visit code; the player cannot see a screen, so the game must show the code **in the headset**,
readable aloud, and explain once where it goes.

Already there since goal 4: the game has a visit (`MUSE-XXXX-XXXX`, kept in `PlayerPrefs`) and carries out the MCP
`move_visitor`, `open_exhibit` and `spin_slot_machine` orders. Codes use no ambiguous characters and the server accepts
them in any case, with or without dashes, so dictating « MUSE K7HY PCPW » works.

## Goals

- **Hall panel** (approach C, chosen by the user): a sign in the hall, readable from the start position, mirroring the
  site's help popover:
  - title « Pilotez votre visite depuis votre IA »;
  - « Branchez le serveur MCP du musée à votre assistant IA (Claude, ChatGPT, Cursor…), puis donnez-lui votre code de
    visite : il pourra vous guider en direct, vous emmener devant une exposition et en ouvrir la fiche. »;
  - « Code de visite » + the code, large;
  - « Serveur MCP » + `<server URL>/mcp`, the URL the game really uses (`ServerSettings.Current`);
  - « Essayez : « Mon code de visite est <code>. Emmène-moi voir l'exposition la plus ancienne du musée. » ».
- **Code on the left controller** (XR): a small permanent label « Code de visite : MUSE-XXXX-XXXX », so the player
  reads it anywhere by raising the hand. It sits apart from the locomotion hint (which stays as is).
- **PC**: the code in a screen corner (« Code de visite : … »), like the site's top-left chip.
- All three follow the session: the code appears once the visit exists, changes when a 404 starts a new visit, and
  without a server they say « Serveur du musée injoignable » instead of a code (the hall panel keeps its explanation).
- **End-to-end check with a real assistant**: a Claude Code session given only the MCP URL (one-off `--mcp-config`,
  the user's config untouched) and the code shown by the game moves the player, opens a sheet and plays the slot
  machine in a running build.

## Non-goals

- Deploying the server, or changing the server or the MCP tools (they already work for the game).
- A copy button or clipboard (no keyboard in the headset); QR codes.
- Pairing flows, accounts, or hiding the code: like the site, whoever has the code drives the visit.

## Anti-goals

- No AI key, model or prompt in the build (as in goal 4).
- No hardcoded room, node or exhibit for the panel's place: it is derived from the hall's data or anchors.
- The panel must not hide an exit, an exhibit or the slot machine, and must not block teleport or walking.

## Constraints

- The assistant must reach the same server as the game: a local server (`http://localhost:3000`) works only for an
  assistant on the same PC; a phone needs a public server and the game started with `-museum-server=<url>`. The panel
  shows the URL actually used, so the player sees which case they are in. Documented in `game/README.md`.
- The museum content and UI text are French; the code and docs are English.

## Approaches considered

- A. Code on the left controller only: always at hand, but nothing explains what to do with it.
- B. Hall panel only: clear the first time, but the player must walk back to the hall to reread the code.
- **C. Both (chosen)**: the panel explains once, the controller keeps the code at hand; the controller label reuses the
  existing label approach, so it costs little.

## Left to the builder

- The panel's exact place and size in the hall (from the hall's geometry/anchors, readable at the start position,
  TextMeshPro like the exhibit labels).
- The label's offset on the left controller, so it does not overlap the locomotion hint.
- The PC corner (top left, matching the site, unless it collides with the existing hint line at the bottom left).
