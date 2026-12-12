# Devpost submission draft

Draft text for the Build with AI: PICO Space Program entry. Fill in the bracketed parts once the APK and video
exist. Submitting is done by the team on Devpost, before Feb 1, 2027, 12:00 PM PT (Feb 2, 1:30 AM IST).

## Project name
Worldsmith

## Elevator pitch (under 200 characters)
Write one sentence in an atlas on your table and a living paper island rises from the page, full of AI villagers
who react to your hands and write their own history.

## Track and categories
- Track: Unity
- Categories: pick on the form. Worldsmith uses Claude inside the app (world director and village minds) and was
  built with an agentic coding workflow, so check the category descriptions on the form against both.

## About the project

### Inspiration
AI is very good at making text and pictures, and almost never makes a place you can be in. Mixed reality is very
good at putting things on your table, and those things rarely have a life of their own. We wanted the two to meet:
a tiny world you can lean over, that keeps going when you stop touching it, and that remembers you.

### What it does
An old atlas lies open on your real table. Write a sentence on its blank page, or pinch one of the seed cards. The
sentence writes itself in ink, the ink bleeds into a coastline, and a paper island folds up off the page in layers.
Houses unfold one after another, villagers stand up like cut-outs, and the first one turns and waves at you.

Every villager is an agent with a role, a personality, a goal, a home and a memory. You are the giant in the sky:

- Pinch a villager and three whisper cards appear above them. Choose one and they act on it.
- Hold your palm over the island to bring rain, or turn it up for sunlight. The villagers notice and talk about it.
- Pinch and hold the ground to leave a gift. Pull your hands apart to move time forward.
- Pinch the atlas to read the chronicle: the village's history, day by day, with your deeds in red ink.
- Swipe across the book for a new page and a completely different world.

### How we built it
- **Unity 6.6 with the PICO OS 6 Unity SDK** in XR Mode with passthrough, hands only, tested in the PICO Emulator
  with webcam hand simulation.
- **Worldsmith.Core:** an engine-free C# library with grid pathfinding, a time-stepped village simulation,
  villager memory and scheduled events, the ink-to-island timeline, the app's state machine, chronicle
  pagination and a gesture router that turns pinches, palms, stretches and swipes into what they mean in the world.
  67 unit tests run in Unity and in CI with .NET.
- **The Worldsmith Relay:** a small serverless backend (Cloudflare Workers) that keeps every API key off the
  headset. It calls Claude with forced tool use so answers come back as structured data, validates and repairs
  every response, rate limits clients and limits seeds to 8 to 140 characters. 20 tests.
- **Sound made from numbers:** every sound (quill scratch, paper folds, a pop from each building, rain on paper,
  the closing chime) is synthesised at start-up and placed in 3D, timed by the same creation timeline as the visuals.
- **The AI proposes, the simulation decides.** Claude says "Mira walks to the forge, proud"; the simulation
  checks the target exists, plans the path and runs the clock. A bad answer is repaired or ignored, never fatal.
- **Showcase mode:** three hand-written worlds, checked by the same validator as live output with zero repairs
  allowed, plus an offline village brain, so the app runs with no network and every demo take is the same.
- **One visual language:** everything is folded, lit paper and ink, including AI-generated models, so nothing
  looks pasted in.

### AI tools and models
- **In the app:** Claude via the Anthropic API. Claude Sonnet designs each world (the director) and Claude Haiku
  runs the villagers' turns (the village mind); both are set in the relay's config. Tripo turns text into 3D
  hero models (optional).
- **Building it:** Claude Code with the PICO CLI and its MCP knowledge servers did the setup, the code, the tests
  and the emulator runs. The full log is in [docs/AI_WORKFLOW.md](AI_WORKFLOW.md).

### Challenges we ran into
- Making AI output safe to render: every world and every villager turn goes through a validator that repairs
  missing or out-of-range fields before the headset sees it.
- Hands in an emulator: webcam hand tracking is noisy, so pinches use hysteresis, holds need 0.6 seconds, palms
  1.2 seconds, and stretches under 3 cm are ignored.
- Keeping a demo reliable without a network: Showcase worlds and the offline brain run the same simulation as
  live mode.
- [Add what came up on the laptop and in the emulator.]

### Accomplishments that we're proud of
- The ink-to-island moment: a sentence becomes a place in about nine seconds.
- Villagers that remember what you did and write it into their own history.
- [Add emulator results: frame rate, 60 second stability run.]

### What we learned
[Fill in after the emulator work.]

### What's next for Worldsmith
- Voice: say your sentence instead of writing it, and whisper to villagers out loud.
- Shared tables: two people watching the same island in co-located mixed reality.
- Bigger worlds: several islands on one atlas, with trade between them.

## Built with
unity, c#, pico-unity-sdk, pico-emulator, xr-hands, openxr, typescript, cloudflare-workers, claude, anthropic-api,
claude-code, tripo, node.js, github-actions

## Links
- Code: https://github.com/shubhamjh15/worldsmith-pico
- APK: [release link]
- Demo video (public YouTube, under 3 minutes, real emulator capture): [link]
- Testing instructions: https://github.com/shubhamjh15/worldsmith-pico/blob/main/docs/TESTING.md

## Before you press Submit
- [ ] The APK release exists and will not change until winners are announced.
- [ ] The video is public on YouTube, under 3 minutes, shows real emulator capture, and has no copyrighted music.
- [ ] The repo is public with the MIT license, build steps (docs/SETUP.md) and testing steps (docs/TESTING.md).
- [ ] The write-up names the AI tools and models (above).
- [ ] Team members are added on Devpost. Entrants from India can't receive cash prizes, so the team needs a
      representative from an eligible country to submit.
