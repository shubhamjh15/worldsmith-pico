# Worldsmith

[![core-ci](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/core-ci.yml/badge.svg)](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/core-ci.yml)
[![relay-ci](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/relay-ci.yml/badge.svg)](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/relay-ci.yml)
[![Build PICO APKs](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/apk.yml/badge.svg)](https://github.com/shubhamjh15/worldsmith-pico/actions/workflows/apk.yml)
[![Latest release](https://img.shields.io/github/v/release/shubhamjh15/worldsmith-pico)](https://github.com/shubhamjh15/worldsmith-pico/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

**A living world that grows in your hands.**

| | |
| --- | --- |
| ![The paper island risen on the right page of the atlas beside its seed sentence, "A fishing village built on the slopes of a sleeping volcano", with the name "Ember Cove", the inked houses, trees, villagers and a volcano](docs/media/still-dec24-03-island-risen.jpg) | ![A villager's speech slip, "What does Ilsa say about me? Typical.", over the paper village beside the volcano](docs/media/still-dec24-07-whisper-reply.jpg) |
| The island has folded up out of the page beside its sentence. | Whisper to a villager and they answer back. |
| ![A paper cloud rains over the village: the drops land in little ink rings, two villagers stand under paper umbrellas, and a slip reads "I'd never. Not about you."](docs/media/still-dec24-08-rain.jpg) | ![The village at night, lit by lanterns, beside the shrine to the giant hand: a villager rimmed in lantern light answers, "It's on our side. Why else a rainbow?"](docs/media/still-dec24-15-faith-answer.jpg) |
| Hold your palm over the island and a cloud rains there; villagers caught under it put up umbrellas. | After rain and sun, a rainbow and a shrine to the hand; by night the villagers say what they think it means. |
| ![The leaf turns with the paper village riding it, while the chronicle beside it keeps the days in ink](docs/media/still-dec24-16-leaf-turn.jpg) | ![A desert caravan town at night: lit windows, glowing paper camels and warm moonlit sand among the cacti](docs/media/still-dec24-18-caravan.jpg) |
| Pinch the "New page" ribbon and the leaf turns to a new world; the chronicle keeps what happened. | The third world, a caravan town that only wakes at night. |

*In-engine render from the CI PlayMode capture of the real Unity scene, with a plain table in place of passthrough.
These are not headset or emulator captures. The villagers run on the offline village brain.*

Worldsmith is a mixed reality app for PICO. An old atlas lies open on your real table. Write one sentence on its
blank page, or pinch a seed card such as "A fishing village built on the slopes of a sleeping volcano", and the ink
bleeds into a coastline, a paper island folds up and lifts off the page on paper struts, houses unfold one by one and
the villagers stand up like cut-outs. One of them turns and waves at you.

Then the island lives. Every villager has a personality, a goal, a home and a memory, and you are the giant they look
up to. With the relay deployed, Claude designs each world and runs the villagers' turns; without it, the app runs on
three bundled worlds with an offline village brain:

- **Pinch a villager** and three whisper cards appear. Pick one and they set out on an errand to help, make mischief
  or go and wonder at something, and talk about it later.
- **Hold your palm over a building** to make it rain there. A paper cloud gathers over that spot and its shower lands
  on the roofs in little ink rings; villagers caught under it put up paper umbrellas in their own colours and fold
  them away when it stops. Rain names where it fell, and it breaks a drought. Turn
  your palm up for sunlight; sun after rain inks a paper rainbow over the island, a villager calls it out, and the
  chronicle keeps it.
- **Pinch and hold the ground** to leave a gift. A villager finds it. **Pull your hands apart** to move time forward,
  and watch goals fill and finish.
- **Look at a villager** and they stop, turn and look up at you. Gaze follows your eyes on a headset with eye
  tracking, and where your head points everywhere else.
- **Pinch the Chronicle ribbon** to read the village's own history, written day by day, with your deeds in red ink.
- **Pinch the New page ribbon twice** (or swipe across the book twice) within 3 seconds to grow a different world.

No hands tracked? The PICO controllers stand in: trigger to pinch, grip to make weather, both triggers to stretch
time, B or Y for a new page. (The code on `main` declares controllers and hands to PICO OS; v0.2.0 declared hands
only, and the controller path has not been tried on a device yet.)

Built for **Build with AI: PICO Space Program** (Unity track). Three finished worlds ship inside the APK, so the
judge build needs no network, account or API key. The APK ships with no relay address, so it always runs on the
offline village brain; Claude runs inside the app only in a build configured with a deployed relay's URL.

## Status

> **Verified:** the [v0.2.0 APK](https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.2.0) (arm64, 47 MB)
> builds in the cloud from a clean checkout. 570 Core tests and 47 relay tests pass, and CI runs them on every push
> that touches them. An early build launched in the PICO Emulator on the developer's laptop on Dec 13; its
> screenshots showed text errors and layout problems, which were fixed. The demo plays in the real Unity scene in a
> CI PlayMode capture (no passthrough). On Dec 17 a build of `main` ran the whole locked guided tour in the PICO
> Emulator in three takes, with no step skipped: the world rises, a villager is whispered to, rain and sun,
> time runs, the chronicle opens and closes. The emulator renders that build at about 2.5 frames a second on the
> developer's laptop, so its recordings are proof that it runs, not smooth footage.
>
> ![The PICO Emulator's bedroom: Worldsmith's book lies open in front of the bed. On the left page the chronicle
> records the rainbow and the bridge; on the right the fishing village stands on its island under the volcano, a
> villager's sign reads "It happened! It really happened!", and the new bridge runs off the page's edge](docs/media/emulator-dec17-tour.jpg)
> *PICO Emulator, Dec 17, guided tour, take 3 at 1:34: the village has just finished its bridge. Cropped from the
> emulator's square eye view.*
>
> **Not verified yet:** v0.2.0 itself has not run in the emulator (the Dec 17 run was a newer build of `main`), and
> nothing has ever run on a headset. So passthrough, real hand and controller input,
> eye tracking and the room scan are untested on PICO. The relay is ready to deploy but not deployed.
> Frame rate has not been profiled.
>
> **v0.2.0 is behind `main`.** Since that release, `main` turns passthrough on at launch and on every resume, declares
> controllers and hands instead of hands only, turns on eye tracking, asks for the spatial-data permission before
> reading the room, asks for 90 Hz where the headset offers it, keeps the village turn from stalling, leaves the mouse
> stand-in out of the headset build and makes watched villagers stop and look back. None of these changes has run on
> PICO yet. The next release, v0.3.0, will be built from `main`.
>
> Plan and progress: [docs/ROADMAP.md](docs/ROADMAP.md).

## Try it (judges)

About 5 minutes to install once the PICO Emulator is set up, and about 3 minutes to try.

1. Install the PICO Emulator with PICO's official setup guide.
2. Download `Worldsmith.apk` from the [latest release](https://github.com/shubhamjh15/worldsmith-pico/releases/latest).
3. With adb: `adb install -r Worldsmith.apk`, then `adb shell monkey -p com.shubhamjh15.worldsmith 1`. Or
   `pico-cli app install Worldsmith.apk`, then open Worldsmith from the emulator's app library.
4. Pinch a seed card on the open page. Steps:
   [docs/TESTING.md](docs/TESTING.md).

No hands free, or the emulator's hand simulation doesn't reach the app? Launch the guided tour instead, and the book
plays itself for about a minute through the same gestures a hand makes: a world rises, a villager is whispered to,
rain and sun, time runs, the chronicle opens, and the page turns to a second world. Any gesture of your own stops it, unless you lock it with
`--ez tourLock true` (or `-tourLock` on the command line), so a stray pinch from the emulator's webcam hand simulation
can't end a recording take; every stop is logged with its reason.
`adb shell am start -S -n com.shubhamjh15.worldsmith/com.unity3d.player.UnityPlayerActivity --ez tour true --ez tourLock true`
(The tour is new on `main`; it ran start to finish in the PICO Emulator on Dec 17. The page turn to a second world at
the end was added after that run and has not run in the emulator yet.)

## How it works

![Worldsmith architecture: the headset app runs the Core simulation and the offline village brain; an optional relay calls Claude and validates every answer; GitHub Actions tests the code and builds the APK](docs/media/architecture.svg)

- **The AI proposes, the simulation decides.** Claude returns intents ("Mara walks to the Long Pier");
  `Worldsmith.Core` checks targets, plans paths and runs time. Bad model output is repaired, never fatal.
- **Keys never ship in the APK.** The relay holds them, validates every request and response, caps request size and
  upstream time, and rate limits each client.
- **Showcase mode** bundles three hand-written worlds and an offline village brain, so the app runs fully offline.
  Whispers become errands, goals finish with a chronicle line, rain breaks droughts and gifts are found, all offline.
  Without a relay, a sentence you type opens one of these worlds.
- **Every sound is made in code.** Paper folds, a quill scratch, a soft pop from each building, rain on paper, a page
  turn and a chime when the villagers wave, all synthesised at start-up, so the APK ships no audio files. A living
  island also has quiet sounds of its own: the sea round its coast (or wind over sand and ice), small birds by day,
  crickets after dark and a bell shimmer when a rainbow inks in.
- **Tuned for PICO.** Fixed foveated rendering on, mixed reality capture off, shadows over 1.2 m, 90 Hz asked for
  where the headset offers it, paper pieces drawn with GPU instancing, and hand input guarded against noise (see
  [docs/TESTING.md](docs/TESTING.md#gestures)). None of this has been profiled on a headset yet.

### Gestures

![Six gestures: pinch, pinch and hold, palm down, palm up, stretch and swipe, each with its controller equivalent](docs/media/gestures.svg)

The full table, with controller and Editor mouse equivalents, is in [docs/TESTING.md](docs/TESTING.md#gestures).

## Repository layout

| Path | What it is |
| --- | --- |
| `unity/` | Unity 6 project (PICO Unity SDK for OS 6, XR Mode) |
| `unity/Assets/Worldsmith/Core` | Engine-free C#: simulation, village story, creation timeline, app flow, chronicle, gesture meanings |
| `unity/Assets/Worldsmith/Runtime` | Unity views: the atlas, island, villagers, hands and controllers, weather, relay client |
| `tools/core-tests` | Runs the Core tests with .NET outside Unity (also in CI) |
| `relay/` | Serverless relay (Cloudflare Workers compatible), Node tests |
| `docs/` | Setup, testing, design, UI concept, roadmap, AI workflow log, submission and demo video drafts |

## Build and run

### Relay
```bash
cd relay
npm test            # 47 tests; Node 22.18+; npm ci first for the typecheck
```
Deploying needs `ANTHROPIC_API_KEY` and `CLIENT_KEY` as secrets (`TRIPO_API_KEY` only for the optional Tripo route,
which the app doesn't call yet). See [docs/RELAY.md](docs/RELAY.md).

### Core simulation (no Unity needed)
```bash
dotnet test tools/core-tests   # 570 tests; .NET 8 SDK; compiles Core with C# 9 like Unity
```

### App
See [docs/SETUP.md](docs/SETUP.md): the official PICO setup prompt installs Unity 6.6, the PICO OS 6 SDK and the
emulator, then one more prompt turns `unity/` into the app. Build the APK and install it with `adb install -r` or
`pico-cli app install`. In the Unity Editor, a mouse and keyboard stand in for hands; from `main` the headset build
uses hands or controllers only (v0.2.0 still carries the mouse stand-in).

## AI tools used
Claude Code with the PICO CLI and its MCP knowledge servers for development; Claude (director and village mind)
inside the app when the relay is deployed. See [docs/AI_WORKFLOW.md](docs/AI_WORKFLOW.md).

## License
MIT. See [LICENSE](LICENSE). Bundled third-party files keep their own licences: the fonts' OFL texts sit next to
them, and the `PXR_*` settings and prefabs in `unity/Assets/Resources` come from the PICO Unity SDK.
