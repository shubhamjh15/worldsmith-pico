# Worldsmith

**A living world that grows in your hands.**

Worldsmith is a mixed reality app for PICO. A small floating island appears on your real table. You give it a seed ("a fishing village on a volcano", "frog monks in a rain temple"), and a director AI designs the island, its buildings, its villagers and the trouble ahead. Then the island comes alive: every villager is an AI agent with a personality, a goal and a memory, and you are the giant they look up to. Pinch a villager to hear what they're thinking. Sprinkle rain over a dry farm. Raise a hill. Scrub time forward and watch the village grow, argue, celebrate and write its own history.

Built for **Build with AI: PICO Space Program** (Unity track).

> Status: in active development. See [docs/ROADMAP.md](docs/ROADMAP.md).

## How it works

```
 Player (hands, voice, seed cards)
        |
        v
 Unity app on PICO (XR Mode, URP)            Worldsmith Relay (serverless)
 ├─ Island renderer + style pass   <------>  ├─ /v1/world  director (Claude)
 ├─ Worldsmith.Core simulation               ├─ /v1/tick   village mind (Claude)
 │   (paths, time, memory, events)           ├─ /v1/asset  hero models (Tripo)
 └─ Showcase worlds (offline)                └─ validation + rate limits
```

- **The AI proposes, the simulation decides.** Claude returns intents ("Mira walks to the forge, proud"); `Worldsmith.Core` checks targets, plans paths and runs time. Bad model output is repaired, never fatal.
- **Keys never ship in the APK.** The relay holds them and validates every response.
- **Showcase mode** bundles finished worlds so the app runs fully offline.

## Repository layout

| Path | What it is |
| --- | --- |
| `unity/` | Unity 6 project (PICO Unity SDK for OS 6, XR Mode) |
| `unity/Assets/Worldsmith/Core` | Engine-free C#: simulation, creation timeline, app flow, chronicle, gesture meanings |
| `unity/Assets/Worldsmith/Runtime` | Unity views: the atlas, island, villagers, hands, weather, relay client |
| `tools/core-tests` | Runs the Core tests with .NET outside Unity (also in CI) |
| `relay/` | Serverless relay (Cloudflare Workers compatible), Node tests |
| `docs/` | Design, architecture, roadmap, AI workflow log |

## Build and run

### Relay
```bash
cd relay
npm test            # Node 22.18+, no dependencies
```
Deploying needs `ANTHROPIC_API_KEY`, `CLIENT_KEY` and optionally `TRIPO_API_KEY` as secrets.

### Core simulation (no Unity needed)
```bash
dotnet test tools/core-tests   # .NET 8 SDK; compiles Core with C# 9 like Unity and runs the EditMode tests
```

### App
See [docs/SETUP.md](docs/SETUP.md): the official PICO setup prompt installs Unity 6.6, the PICO OS 6 SDK and the emulator, then one more prompt turns `unity/` into the app. Build the APK and run it with `pico-cli app install` and `pico-cli app launch`.

Judge testing steps are in [docs/TESTING.md](docs/TESTING.md).

## AI tools used
Claude Code with the PICO CLI and its MCP knowledge servers for development; Claude (director and village mind) and Tripo (text to 3D) inside the app. See [docs/AI_WORKFLOW.md](docs/AI_WORKFLOW.md).

## License
MIT. See [LICENSE](LICENSE).
