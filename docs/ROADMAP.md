# Roadmap

| Dates (2026-27) | Milestone | Done when |
| --- | --- | --- |
| Dec 13 to 15 | Setup | Repo live, toolchain installed with the official setup prompt, sample running in the PICO Emulator |
| Dec 16 to 22 | Vertical slice | Island placed on a table, pinch works, one villager walks and thinks through the relay |
| Dec 23 to Jan 4 | AI systems | Director builds worlds, Tripo hero models stream in, 4 to 6 villagers with memory and events |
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
