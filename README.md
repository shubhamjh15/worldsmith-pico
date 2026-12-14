# Worldsmith

**A living world that grows in your hands.**

Worldsmith is a mixed reality app for PICO. An old atlas lies open on your real table. Write one sentence on its
blank page ("a fishing village on the slopes of a sleeping volcano") and the ink bleeds into a coastline, a paper
island folds up off the page, houses unfold one by one and the villagers stand up like cut-outs. One of them turns
and waves at you.

Then the island lives. Every villager is an AI agent with a personality, a goal, a friend and a memory, and you
are the giant they look up to:

- **Pinch a villager** and three whisper cards appear above them. Pick one and they act on it, and talk about it later.
- **Hold your palm over the island** to make it rain there. Turn your palm up for sunlight.
- **Pinch and hold the ground** to leave a gift. **Pull your hands apart** to move time forward.
- **Pinch the atlas** to read the chronicle: the village's own history, written day by day, with your deeds in red ink.
- **Swipe across the book** to turn the page and grow a completely different world.

Built for **Build with AI: PICO Space Program** (Unity track). Three finished worlds ship inside the APK, so the
whole experience is built to run offline, in the PICO Emulator or on a headset, with no keys.

> Status: in active development. See [docs/ROADMAP.md](docs/ROADMAP.md).

## Try it in 2 minutes (judges)

1. Install the PICO Emulator with PICO's official setup guide.
2. Download `Worldsmith.apk` from the [latest release](https://github.com/shubhamjh15/worldsmith-pico/releases/latest).
3. `pico-cli app install Worldsmith.apk` then `pico-cli app launch`.
4. Pinch a seed card on the open page. Full steps and what to look for: [docs/TESTING.md](docs/TESTING.md).

## How it works

```
 Player (hands, quill, seed cards)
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
- **Every sound is made in code.** Paper folds, a quill scratch, a soft pop from each building as it unfolds, rain on paper and a chime when the villagers wave, all synthesised at start-up and timed by the same creation timeline, so the APK ships no audio files.

## Repository layout

| Path | What it is |
| --- | --- |
| `unity/` | Unity 6 project (PICO Unity SDK for OS 6, XR Mode) |
| `unity/Assets/Worldsmith/Core` | Engine-free C#: simulation, creation timeline, app flow, chronicle, gesture meanings |
| `unity/Assets/Worldsmith/Runtime` | Unity views: the atlas, island, villagers, hands, weather, relay client |
| `tools/core-tests` | Runs the Core tests with .NET outside Unity (also in CI) |
| `relay/` | Serverless relay (Cloudflare Workers compatible), Node tests |
| `docs/` | Setup, testing, design, UI concept, roadmap, AI workflow log, submission and demo video drafts |

## Build and run

### Relay
```bash
cd relay
npm test            # Node 22.18+, no dependencies
```
Deploying needs `ANTHROPIC_API_KEY`, `CLIENT_KEY` and optionally `TRIPO_API_KEY` as secrets. See [docs/RELAY.md](docs/RELAY.md).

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
