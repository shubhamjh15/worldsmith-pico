# AI workflow log

This project is built with an AI coding agent (Claude Code) working alongside the PICO CLI. This log records what the agent did, so the agentic workflow is visible to judges.

## Dec 13, 2026
- Read the hackathon rules, judging criteria and setup guides, and wrote the build plan.
- Designed the data contract between the app and the relay (`relay/src/schema.ts`).
- Wrote the relay: forced tool calls for structured output, a validator that repairs bad model output, a rate limiter, and 14 tests.
- Wrote `Worldsmith.Core`: A* pathfinding on the island grid, day and hour simulation, bounded villager memory and scheduled events, with EditMode tests.
