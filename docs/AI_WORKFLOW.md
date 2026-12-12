# AI workflow log

This project is built with an AI coding agent (Claude Code) working alongside the PICO CLI. This log records what the agent did, so the agentic workflow is visible to judges.

## Dec 13, 2026
- Read the hackathon rules, judging criteria and setup guides, and wrote the build plan.
- Designed the data contract between the app and the relay (`relay/src/schema.ts`).
- Wrote the relay: forced tool calls for structured output, a validator that repairs bad model output, a rate limiter, and 14 tests.
- Wrote `Worldsmith.Core`: A* pathfinding on the island grid, day and hour simulation, bounded villager memory and scheduled events, with EditMode tests.
- Re-tested the concept against a UI design process (three competing concepts, signature moment, demo arc) and chose "Folio": an ink-and-paper pop-up atlas (docs/UI-CONCEPT.md).
- Added the motion system (`Worldsmith.Core.Design`): cubic-bezier easing, frame-rate independent damping and sub-stepped springs, with tests.

## Dec 13, night

- Added three hand-written Showcase worlds and a test that runs them through the same validator as live
  model output, with zero repairs allowed. Relay tests: 18 passing.
- Added the offline village brain so Showcase mode and network drops still give a living village.
  Deterministic, so the demo plays the same every take.
- Added the Unity runtime: relay client, Showcase loader, paper island builder with the staggered unfold,
  villager views and the world director that falls back offline on any relay error.
- Not yet compiled in Unity: this work happens in a cloud session with no Unity. First compile and the
  EditMode tests run on the Windows laptop with PICO's official Unity setup.

## Dec 13, late night

- Ran the Core tests outside Unity: a .NET 8 project (`tools/core-tests`) compiles Core with C# 9, the
  same language version as Unity, and runs every EditMode test. Added it to CI (`core-ci`).
- Fixed a mismatch the tests found: the relay cut seeds at 200 characters while the headset allows 140.
  Both now accept 8 to 140 characters and collapse whitespace. Relay tests: 20 passing.
- Added the ink-to-island timeline (writing, ink bleed, fold up, buildings, villagers, first wave), the
  app state machine, chronicle pagination with day headings, and the gesture router that turns pinches,
  palms, stretches and swipes into what they mean in the world. Core tests: 49 passing.
- Added the Unity side of the experience: the atlas with its quill and seed cards, whisper cards,
  procedural rain and sun, PICO hand tracking through XR Hands with a mouse fallback, and one component
  (`WorldsmithBootstrap`) that builds the whole scene.
- Compile-checked the Unity runtime against stand-in Unity types, with and without XR Hands and the Input
  System. The first real Unity compile happens on the laptop (docs/SETUP.md).

## Dec 13, overnight

- Checked every control in the docs against the code and fixed the ones that didn't match (the atlas opens on
  start; stretching time moves the village's clock, not the sun).
- Found that pinching a building did nothing: the inspect action only looked for villagers. Added a tested
  building card (name, kind, who lives there). Core tests: 53 passing.
- Wrote the judge quick start, the testing table, the relay deploy guide (Cloudflare Workers config included),
  a release script that refuses to change a published release, the Devpost write-up draft and the demo video
  script with a shot list.
- Added spatial sound with no audio files. The creation timeline now lists its cues (scratch, bleed, three folds,
  one pop per building, one per villager standing, the wave), tested to fire exactly once at any frame rate. A
  small synthesiser makes each paper sound from numbers, tested for length, loudness, clean starts and ends and a
  click-free rain loop. Core tests: 67 passing.
