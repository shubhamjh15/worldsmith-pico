# Worldsmith

[![core-ci](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/core-ci.yml/badge.svg)](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/core-ci.yml)
[![relay-ci](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/relay-ci.yml/badge.svg)](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/relay-ci.yml)
[![Build PICO APKs](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/apk.yml/badge.svg)](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/apk.yml)
[![Latest release](https://img.shields.io/github/v/release/shubhamjh15/worldsmith-pico)](https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.1.0)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

**A living world that grows in your hands.**

Worldsmith is a mixed reality app for PICO. An old atlas lies open on your real table. Write one sentence on its
blank page, or pinch a seed card such as "A fishing village built on the slopes of a sleeping volcano", and the ink
bleeds into a coastline, a paper island folds up off the page, houses unfold one by one and the villagers stand up like cut-outs. One of them turns
and waves at you.

Then the island lives. Every villager has a personality, a goal, a home and a memory, and you are the giant they look
up to. With the relay deployed, Claude designs each world and runs the villagers' turns; without it, the app runs on
three bundled worlds with an offline village brain:

- **Pinch a villager** and three whisper cards appear above them. Pick one and they act on it, and talk about it later.
- **Hold your palm over the island** to make it rain there. Turn your palm up for sunlight.
- **Pinch and hold the ground** to leave a gift. **Pull your hands apart** to move time forward.
- **Pinch the atlas** to read the chronicle: the village's own history, written day by day, with your deeds in red ink.
- **Swipe across the book** to turn the page and grow a completely different world.

Built for **Build with AI: PICO Space Program** (Unity track). Three finished worlds ship inside the APK, so the
judge build needs no network, account or API key.

## Status

> **Verified so far:** the [v0.1.0 APK](https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.1.0)
> (arm64, 46 MB) builds in the cloud from a clean checkout; 136 Core EditMode test cases and 40 relay tests pass in CI; the full demo plays in the real Unity scene
> in a CI PlayMode capture (no passthrough).
>
> **Not yet verified:** the app has not yet been tested end to end in the emulator or on a headset (a pico-cli 1.0.0
> emulator bug blocked the run, see [docs/SETUP.md](docs/SETUP.md#known-issue-pico-cli-100-emulator-version-label)).
> The relay is ready to deploy but not deployed. Frame rate has not been profiled.
>
> Plan and progress: [docs/ROADMAP.md](docs/ROADMAP.md).

## Try it (judges)

About 5 minutes to install once the PICO Emulator is set up, and about 3 minutes to try.

1. Install the PICO Emulator with PICO's official setup guide.
2. Download `Worldsmith.apk` from the [v0.1.0 release](https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.1.0).
3. `pico-cli app install Worldsmith.apk` then `pico-cli app launch`, or with adb:
   `adb install -r Worldsmith.apk` then `adb shell monkey -p com.shubhamjh15.worldsmith 1`.
4. Pinch a seed card on the open page. Full steps, what to look for and troubleshooting: [docs/TESTING.md](docs/TESTING.md).

## How it works

```
 Player (hands, gaze, quill, seed cards)
        |
        v
 Unity app on PICO (XR Mode, URP)            Worldsmith Relay (serverless, not deployed yet)
 ├─ Island renderer + paper shader  <----->  ├─ /v1/world  director (Claude)
 ├─ Worldsmith.Core simulation               ├─ /v1/tick   village mind (Claude)
 │   (paths, time, memory, events)           ├─ /v1/asset  optional Tripo route (unused by the app)
 ├─ Showcase worlds (offline)                └─ validation + rate limits
 └─ Offline village brain
```

- **The AI proposes, the simulation decides.** Claude returns intents ("Mara walks to the Long Pier"); `Worldsmith.Core` checks targets, plans paths and runs time. Bad model output is repaired, never fatal.
- **Keys never ship in the APK.** The relay holds them and validates every response.
- **Showcase mode** bundles three hand-written worlds and an offline village brain, so the app runs fully offline.
  Without a relay, a sentence you type opens one of these worlds.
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
npm test            # Node 22.18+; npm ci first for the typecheck
```
Deploying needs `ANTHROPIC_API_KEY` and `CLIENT_KEY` as secrets (`TRIPO_API_KEY` only for the optional Tripo route,
which the app doesn't call yet). See [docs/RELAY.md](docs/RELAY.md).

### Core simulation (no Unity needed)
```bash
dotnet test tools/core-tests   # .NET 8 SDK; compiles Core with C# 9 like Unity and runs the EditMode tests
```

### App
See [docs/SETUP.md](docs/SETUP.md): the official PICO setup prompt installs Unity 6.6, the PICO OS 6 SDK and the emulator, then one more prompt turns `unity/` into the app. Build the APK and run it with `pico-cli app install` and `pico-cli app launch`.

Judge testing steps are in [docs/TESTING.md](docs/TESTING.md).

## AI tools used
Claude Code with the PICO CLI and its MCP knowledge servers for development; Claude (director and village mind) inside the app when the relay is deployed. See [docs/AI_WORKFLOW.md](docs/AI_WORKFLOW.md).

## License
MIT. See [LICENSE](LICENSE).
