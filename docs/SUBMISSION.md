# Devpost submission

The text for the Worldsmith entry to Build with AI: PICO Space Program, section by section, ready to paste into
Devpost. Parts in [brackets] are filled in before submitting.

## Fill-ins before submitting
- [ ] Demo video link (public on YouTube, under 3 minutes, no copyrighted music).
- [ ] If the app runs in the PICO Emulator or on a headset before the deadline: update the status box,
      Challenges and Accomplishments with what was seen.
- [ ] If the relay is deployed: update the status box and the Frontier Models section.
- [ ] APK link: still v0.1.0, or the new tag if a later build is released. A published release is never changed.
- [ ] Team members added on Devpost.
- [ ] Submit before Feb 1, 2027, 12:00 PM PT.

---

## Project name
Worldsmith

## Elevator pitch (under 200 characters)
Write one sentence in a paper atlas on your real table. A village folds up off the page, its villagers notice your
hands and your gaze, and then they leave the book to settle your room.

## The first nine seconds

An atlas lies open on your real table. You pinch a card that reads *"A fishing village built on the slopes of a
sleeping volcano"*. The sentence writes itself across the page in ink, and the ink bleeds outwards into a
coastline. A paper island folds up off the page in three layers, houses unfold from the centre outwards,
stepping-stone paths lay themselves to the heart of the village, and the villagers stand up like cut-outs. The first
one turns and waves at you. About nine seconds, picture and sound on one tested timeline.

Worldsmith is that pop-up moment, and a village that keeps living after it.

## Status
> **Verified so far**
> - The v0.1.0 APK (arm64, 46 MB) is built in the cloud from a clean checkout and published as a GitHub release.
> - 136 Core EditMode test cases and 40 relay tests pass in CI on every push.
> - The full demo (open the atlas, pick a seed, rain, sun, night, the chronicle) plays in the real Unity scene in a
>   CI PlayMode capture, without passthrough.
>
> **Not yet verified**
> - The app has not yet been tested end to end in the emulator or on a headset. A pico-cli 1.0.0 bug, where the
>   emulator bundle labels its own version two different ways, blocked the emulator run.
> - Passthrough, hand and eye tracking and scene capture are written against the PICO OS 6 SDK but haven't run on PICO.
> - The relay is ready to deploy but not deployed, so the judge build runs offline.
> - Frame rate and draw calls have not been profiled.

## Track and special prizes

**Track:** Unity

### Best Use of Frontier Models
Claude is the director and the village mind. From one sentence, Claude Sonnet returns a whole world through forced
tool use against a strict schema; Claude Haiku decides each villager's next action, line and memory every few
seconds. The relay validates and repairs every answer, and the simulation decides what moves. Live mode needs the
relay deployed; the judge build runs offline on three hand-written worlds.

### Best Use of Agentic Workflow
One person directed Claude Code, connected to the PICO CLI and PICO's MCP knowledge servers, through the whole
build, from installing the toolchain to the cloud APK build and in-engine capture in CI. Every step is dated in
`docs/AI_WORKFLOW.md`, and every commit is public. Details are under "How we used AI to build it".

---

## Inspiration
Generative AI makes text and pictures, and rarely a place you can lean over and come back to. Mixed reality puts
things on your table that rarely have a life of their own. We wanted both on the table you already eat at, in paper,
with small people who keep living when you look away and remember what you did.

## What it does
**One sentence becomes a place.** Pinch a seed card or the quill. Three Showcase worlds ship inside the APK: Ember
Cove, The Glass Reef (*"Islands of singing crystal where people trade in echoes"*) and Lanterns of the Long Dune
(*"A desert caravan town that only wakes at night"*). With the relay deployed, any sentence of 8 to 140 characters
becomes a new world designed by Claude. Without it, a typed sentence opens one of the Showcase worlds.

**A living village.** Each villager has a role, a personality, a goal, a home and a memory. The village mind chooses
what each one does, says and remembers, and at dusk lanterns glow through the paper walls.

**You are the giant.** Every power is a hand gesture:

| Gesture | What happens |
| --- | --- |
| Pinch a villager | Three whisper cards appear. Pick one and they act on it. |
| Palm down or up over the island | Rain where your hand is, or sunlight. |
| Pull both hands apart | Time runs forward. |
| Look at a villager | They stop, turn and look up at you. |
| Pinch the atlas | The chronicle opens. |
| Swipe across the book | A new page and a different world. |

**The village notices you.** Repeat a deed three times and it becomes faith: *"It is written: the giant's lowered
hand brings rain."* The chronicle keeps the village's history by day, with your deeds in red ink.

**Then it outgrows the book.** From day 2 the village folds a paper bridge to the next surface, lowers a rope to the
floor and founds outposts with paper houses, a red pennant and a name. It is built to read tables, sofas and floors
from PICO's scene capture, and with no room scan it raises paper plateaus beside the book instead.

**Built on PICO:** passthrough, hand tracking through XR Hands, eye tracking with head direction as the fallback, and
scene capture.

## How we built it
**Worldsmith.Core.** Plain C# with no Unity references, so its 136 EditMode test cases run in Unity and in GitHub
Actions on .NET 8. It holds pathfinding, the simulation, the ink-to-island timeline with a sound cue per beat
(tested to fire exactly once at any frame rate), the gesture router, the room expansion planner, faith and gaze.

**The AI proposes, the simulation decides.** Claude says *"Mara walks to the Long Pier"*; the simulation checks that
the pier exists, plans the path and runs the clock. A missing building, a cell off the island or an unknown villager
is repaired or dropped, never fatal.

**The relay.** A Cloudflare Worker that keeps API keys off the headset. Forced tool use makes every answer
structured data against a schema; the relay validates and repairs it, rate limits clients and accepts the same 8 to
140 character seeds as the headset. Its 40 tests include malformed and hostile model output. It is ready to deploy
and not yet deployed.

**Offline first.** The Showcase worlds pass the same validator with zero repairs allowed, and an offline village
brain runs them on the same simulation. Any relay error falls back to it mid-turn.

**The Folio look and sound.** A custom URP paper shader (fibre grain, two-band light with a crisp crease, lanterns
glowing through at night), procedural paper geometry with a hand-cut coastline per world, and no audio files: a
small synthesiser builds every sound at start-up.

**Tuned for the headset.** Per-instance tint lets paper pieces use GPU instancing, so the village is designed to
draw in a handful of batches; not yet profiled. Shadows cover 2.5 m instead of 50 m, with 4× MSAA at full render
scale. The APK builds in the cloud with GameCI from a clean checkout on every push that touches the app.

**Filmed in the engine.** A PlayMode test plays the demo in the real scene and records it at 30 fps in CI, labelled
as an in-engine render with no passthrough.

## How we used AI to build it
One person directed Claude Code, with the PICO CLI and PICO's MCP knowledge servers connected. The agent:
- Installed the toolchain on a Windows laptop from PICO's setup prompt (pico-cli, the Unity CLI, Unity 6000.6.12f1
  with Android tools, the PICO OS 6 XR template), updated an outdated local `uv` the PICO knowledge service needs,
  and found the pico-cli 1.0.0 emulator version-label bug.
- Designed the headset-relay contract first, then wrote the relay, Core and the Unity runtime, each with tests.
- Audited the project against the judging criteria twice (the look, then batching, shadows, MSAA and allocations)
  and fixed what it found.
- Set up the cloud APK build, fixed its first failure (a missing GameCI image for Unity 6.6) and wrote the CI
  capture.

## AI tools and models
- **In the app (live mode):** Claude Sonnet (worlds) and Claude Haiku (village turns) through the Anthropic API,
  behind the relay. Without the relay, the offline village brain runs the bundled worlds.
- **Building it:** Claude Code with the PICO CLI and PICO's MCP knowledge servers.

## Challenges we ran into
- **Safe AI output.** Models sometimes name buildings that don't exist; the validator repairs or drops them.
- **Hands are noisy.** Pinches use hysteresis (on at 2 cm, off at 3.5 cm), holds need 0.6 s, palms 1.2 s, and
  stretches under 3 cm are ignored. These values still need tuning on PICO hand tracking.
- **Unity 6.6 moved under us.** XR Interaction Toolkit 3.4.0 doesn't compile on 6.6, so we moved to 3.7.0, and the
  x86_64 Android target is gone, so the APK is arm64 only.
- **The emulator run.** A pico-cli 1.0.0 bug kept the emulator from starting, so on-device testing is still ahead.

## Accomplishments that we're proud of
- The ink-to-island moment: a sentence becomes a place in about nine seconds, picture and sound on one timeline.
- A village that plans its own way out of the book, and turns what you do into scripture.
- 136 engine-free test cases and 40 relay tests in CI, an APK built from a clean checkout, and no art pipeline:
  every mesh, the shader and every sound come from code.

## What we learned
- Give a frontier model a strict schema and a simulation the last word, and it can drive something live without
  breaking it.
- In mixed reality the material matters more than the polygon count. Paper reads as made by hand.
- An agentic workflow is strongest when the agent owns verification, and verification has to reach the device. Our
  largest open item is the emulator run the tooling bug blocked.

## What's next for Worldsmith
- Run it end to end in the PICO Emulator and on a headset, tune the gestures and profile the frame rate.
- Deploy the relay so any sentence becomes a new world.
- Voice seeds, shared tables for two people, and several islands on one atlas.

## Built with
unity, c#, pico-unity-sdk, pico-os-6, xr-hands, universal-render-pipeline, hlsl, typescript, cloudflare-workers,
claude, anthropic-api, claude-code, pico-cli, node.js, github-actions, gameci, ffmpeg

## Links
- Code (MIT): https://github.com/shubhamjh15/worldsmith-pico
- APK: https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.1.0 (Worldsmith.apk, arm64, 46 MB)
- Demo video (public YouTube, under 3 minutes): [link]
- Testing instructions: https://github.com/shubhamjh15/worldsmith-pico/blob/main/docs/TESTING.md
