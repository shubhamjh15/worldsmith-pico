# Roadmap

| Dates (2026-27) | Milestone | Done when |
| --- | --- | --- |
| Dec 13 to 15 | Setup | Repo live, toolchain installed with the official setup prompt, Worldsmith running in the PICO Emulator (not done yet: blocked by a pico-cli 1.0.0 bug, see [SETUP.md](SETUP.md#known-issue-pico-cli-100-emulator-version-label)) |
| Dec 16 to 22 | Vertical slice | Island placed on a table, pinch works, one villager walks and thinks through the relay |
| Dec 23 to Jan 4 | AI systems | Relay deployed so the director builds worlds live, 4 to 6 villagers with memory and events, optional Tripo hero models |
| Jan 5 to 15 | Polish | Toon shading, creation sequence, VFX, spatial audio, onboarding, chronicle, time scrubbing |
| Jan 16 to 24 | Hardening | Showcase mode, steady frame rate, 60 second stability runs, bug bash, APK release |
| Jan 25 to 29 | Story | Demo video, judge testing guide, Devpost write-up |

## Done
- Relay with director, village turn and asset routes, validation and tests
- Engine-free simulation core with pathfinding, time, memory and events, with EditMode tests
- Showcase worlds (3) and the offline village brain, so the app runs with no network
- Ink-to-island creation timeline, app state machine, chronicle pagination, gesture meanings and whisper cards, all tested
- Core tests run outside Unity with .NET in CI (C# 9, same as Unity)
- Unity runtime: the atlas, island and villager views, PICO hands through XR Hands with a mouse fallback, weather, one-component scene setup
- Laptop setup guide with the prompt that makes `unity/` a PICO OS 6 project (docs/SETUP.md)
- Building cards: pinch a building to see its name and who lives there (tested)
- Judge docs: README quick start, step-by-step testing table, relay deploy guide, release script for the APK
- Drafts: Devpost write-up (docs/SUBMISSION.md) and demo video script with shot list (docs/DEMO_VIDEO.md)
- Spatial paper sound with no audio files: synthesised scratch, folds, pops, rain and chime, cued by the creation timeline (tested)
- The village leaves the book: room map, expansion planner and faith in Core (tested), scene-anchor reading and paper bridges, ropes, ladders and outposts in Unity, with paper plateaus when there is no room scan
- Gaze: villagers notice where the player looks (eye tracking, head direction as fallback), with tested attention rules
- The Folio look: URP paper shader, cut-out villagers, folded roofs, hand-cut coastlines, Fraunces and Hanken Grotesk fonts
- `unity/` is a PICO OS 6 XR project on Unity 6000.6.12f1; first Unity compile and EditMode tests on the laptop
- Cloud APK build with GameCI on GitHub Actions from a clean checkout
- In-engine capture: a PlayMode test films the demo in CI (no passthrough)
- v0.1.0 released: [Worldsmith.apk](https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.1.0), arm64, 46 MB

## Not done yet
- Run the app end to end in the PICO Emulator (blocked by the pico-cli 1.0.0 emulator version-label bug) and on a headset
- Tune gesture thresholds on PICO hand tracking, and profile frame rate and draw calls
- Deploy the relay, so a typed sentence becomes a new world instead of opening a Showcase world
- Controller fallback (ray and trigger)
- Load Tripo hero models in the app (the relay route exists; the app doesn't call it)
- Demo video
