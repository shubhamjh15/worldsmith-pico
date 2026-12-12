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
