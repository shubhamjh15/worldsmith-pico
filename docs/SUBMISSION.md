# Devpost submission

The Worldsmith entry to Build with AI: PICO Space Program, section by section, ready to paste into Devpost. Parts in
[brackets] are filled in before submitting.

## Fill-ins before submitting
- [ ] Demo video link (public YouTube, under 3 minutes, no copyrighted music) and team members.
- [ ] Status and Challenges, if the current build runs on PICO or the relay is deployed before the deadline.
- [ ] APK and testing links: v0.3.0, built from `main` with the Build PICO APKs workflow, once it has been released and
  run in the PICO Emulator (a published release never changes). v0.2.0 is older than `main` and lacks the fixes
  listed under Status.
- [ ] Submit before Feb 1, 2027, 12:00 PM PT.

---

## Project name
Worldsmith

## Elevator pitch (under 200 characters)
Write one sentence in a paper atlas on your real table. A village folds up off the page, notices your hands and your
gaze, and builds its way out of the book.

## The first nine seconds

An atlas lies open on your real table. You pinch a card that reads *"A fishing village built on the slopes of a
sleeping volcano"*. The sentence writes itself in ink, the ink bleeds into a coastline, and a paper island folds up
and lifts off the page on paper struts. Houses unfold, paths lay themselves, the villagers stand up like cut-outs,
and the first one turns and waves at you. About nine seconds, picture and sound on one tested timeline.

Worldsmith is that pop-up moment, and a village that keeps living after it.

## Track and special prizes

**Track:** Unity

**Best Use of Frontier Models.** From one sentence, Claude Sonnet returns a whole world through forced tool use
against a strict schema; Claude Haiku decides each villager's next action, line and memory, continuing the errand
the player whispered. The relay validates every answer and the simulation decides what moves. Live mode needs the
relay deployed; the judge build runs offline.

**Best Use of Agentic Workflow.** One person directed Claude Code with the PICO CLI and PICO's MCP knowledge servers,
from the toolchain install to the cloud APK build, an in-engine capture in CI and scored reviews by independent
reviewer agents. Every step is dated in `docs/AI_WORKFLOW.md`.

---

## What it does

**One sentence becomes a place.** Three Showcase worlds ship inside the APK: Ember Cove, The Glass Reef and
Lanterns of the Long Dune. With the relay deployed, any sentence of 8 to 140 characters becomes a new world.

**A village that acts on what you do.** Each villager has a personality, a goal, a home and a memory. Whisper to one
and they set out to help, make mischief or wonder at something. Rain names the building it fell on and breaks a
drought, sun after rain inks a paper rainbow over the island that a villager calls out, gifts are found, and
finished goals go into the chronicle.

**You are the giant.** Every power is a gesture:

![The six gestures and their controller equivalents](media/gestures.svg)

| Gesture | What happens |
| --- | --- |
| Pinch a villager, then a card | They act on your whisper |
| Palm down or up over the island | Rain where your hand is, or sunlight |
| Pull both hands apart | Time runs forward |
| Look at a villager | They stop, turn and look up at you |
| Pinch the Chronicle ribbon | The village's history, your deeds in red ink |
| Pinch the New page ribbon, or swipe, twice | A different world |

**It notices you, then outgrows the book.** Repeat a deed three times and it becomes faith (*"It is written: ..."*), and the village raises a small paper shrine to it: a paper hand on a plinth, in the pose of the deed.
From day 2 the village folds a paper bridge to the next surface and founds outposts with a red pennant and a name:
on real tables and floors from PICO's scene capture, or on paper plateaus beside the book without a room scan.

## Status
> **Verified**
> - The v0.2.0 APK (arm64, 47 MB) builds in the cloud from a clean checkout and is published as a GitHub release.
> - 563 Core tests and 47 relay tests pass; CI runs them on every push that touches them.
> - An early build launched in the PICO Emulator on the developer's laptop on Dec 13. Its screenshots showed text
>   errors and layout problems, which were fixed.
> - The demo plays in the real Unity scene in a CI PlayMode capture without passthrough. The longer capture passed
>   in CI on Dec 17: a 106.8 second film with its own sound and 23 stills, with a gaze, a whisper, rain, a rainbow,
>   night, the bridge on day 2, the outpost on day 3, the chronicle and two more worlds rising. It ran in the Unity
>   editor, not on a headset.
>
> **Not verified yet**
> - The capture now crossfades every cut in its soundtrack, trims the loudest moments of the mix and saves four
>   more stills. That version has not run yet.
> - After that first run a pico-cli 1.0.0 bug kept the emulator from starting until Dec 17, when a build of `main`
>   ran the whole locked guided tour in the PICO Emulator in three takes, with no step skipped. v0.2.0 itself has
>   not run in the emulator, and no build has run on a headset. Passthrough, hand, eye, controller and room input
>   are untested on PICO.
> - v0.2.0 is older than `main`. Since it, `main` turns passthrough on at launch and on every resume, declares
>   controllers and hands instead of hands only, turns on eye tracking, asks for the spatial-data permission before
>   reading the room, asks for 90 Hz where offered, keeps the village turn from stalling and drops the mouse
>   stand-in from the headset build. None of that has run on PICO yet.
> - The relay is not deployed and the APK ships with no relay address, so the judge build always runs on the offline
>   village brain: no AI model runs inside it. Frame rate has not been profiled.

## Inspiration
Generative AI rarely makes a place you can lean over and come back to, and mixed reality rarely puts things on your
table that have a life of their own. We wanted both, in paper.

## How we built it

![Worldsmith architecture: headset app, Core simulation, offline brain, optional relay to Claude, CI](media/architecture.svg)

**Worldsmith.Core.** Plain C# with no Unity references, so its 563 tests run in Unity and on .NET 8 in CI: the
simulation and village story, the ink-to-island timeline, gestures, the room expansion, faith and gaze. **The AI
proposes, the simulation decides:** Claude says *"Mara walks to the Long Pier"*; the simulation checks the pier
exists, plans the path and runs the clock. Bad output is repaired or dropped, never fatal.

**The relay and offline first.** A Cloudflare Worker keeps API keys off the headset, validates every answer, caps
requests at 32 KB and upstream calls at 40 seconds (6 for a village tick), and rate limits clients; 47 tests include hostile model output.
The Showcase worlds pass the same validator with zero repairs, and an offline village brain runs them on the same
simulation. Any relay error falls back to it mid-turn.

**Built for PICO.** Passthrough turned on at launch and again on every resume, scene capture behind PICO's
spatial-data permission, and eye tracking with head direction as the fallback, all written against the PICO SDK's
own calls but not yet tried on a headset. Hand tracking through XR Hands (PICO's own hand subsystem), guarded against
noise: pinch hysteresis, the tap ray taken at pinch start, no phantom swipe on the first tracked frame, swipes
measured across the book. A controller fallback that stands down whenever hands are tracked. Fixed foveated
rendering on, mixed reality capture off, 90 Hz where the headset offers it, a pause on focus loss.

**The Folio look and sound.** A custom URP paper shader, procedural paper geometry with a hand-cut coastline per
world, and no audio files: a small synthesiser builds every sound at start-up. The APK builds with GameCI on every
push that touches the app, and a PlayMode test films the demo in CI, labelled as an in-engine render.

## How we used AI to build it
One person directed Claude Code, with the PICO CLI and PICO's MCP knowledge servers connected. The agent:
- Installed the toolchain from PICO's setup prompt, ran an early build in the emulator, fixed what its screenshots
  showed, and found the pico-cli 1.0.0 emulator bug.
- Designed the headset-relay contract first, then wrote the relay, Core and the Unity runtime, each with tests, the
  cloud APK build and the CI capture.
- Ran scored reviews: six independent reviewer agents scored six areas (overall 5.2, then 6.3 after round 1's
  fixes), with further rounds on Dec 15 (see `docs/AI_WORKFLOW.md`).

In the app, Claude Sonnet (worlds) and Claude Haiku (village turns) run through the Anthropic API behind the relay.

## Challenges we ran into
- **Hands are noisy.** Pinches use hysteresis (2 cm on, 3.5 cm off), palms need 1.2 s, and a new page takes two
  presses so a stray swipe never wipes a world. These values still need tuning on PICO.
- **Unity 6.6 moved under us.** XR Interaction Toolkit 3.4.0 doesn't compile on it, and the x86_64 Android target
  is gone, so we moved to 3.7.0 and build arm64 only.
- **The emulator.** The first emulator run showed every text throwing (the template lacked TextMeshPro's essential
  resources) and a cover hiding the page; both were fixed. Then a pico-cli 1.0.0 bug kept the emulator from starting
  again, so testing the current build on PICO is still ahead.

## Accomplishments that we're proud of
- The ink-to-island moment: a sentence becomes a place in about nine seconds, picture and sound on one timeline.
- A village that acts on your whispers, leaves the book and turns what you do into scripture.
- No art pipeline: every mesh, the shader and every sound come from code, and 610 tests cover the logic.

## What we learned
- Give a frontier model a strict schema and a simulation the last word, and it can drive something live safely.
- An agentic workflow is strongest when the agent owns verification, and that has to reach the device.

## What's next for Worldsmith
- Run the current build on PICO, tune the gestures, profile the frame rate, publish the next release and deploy the
  relay.
- Voice seeds, shared tables for two people, and several islands on one atlas.

## Built with
unity, c#, pico-unity-sdk, pico-os-6, xr-hands, universal-render-pipeline, hlsl, typescript, cloudflare-workers,
claude, anthropic-api, claude-code, pico-cli, node.js, github-actions, gameci, ffmpeg

## Links
- Code (MIT): https://github.com/shubhamjh15/worldsmith-pico
- APK: [v0.3.0 release link] (Worldsmith.apk, arm64). Until then the latest is
  https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.2.0 (47 MB), which is older than `main`.
- Testing instructions: https://github.com/shubhamjh15/worldsmith-pico/blob/main/docs/TESTING.md
- Demo video (public YouTube, under 3 minutes): [link]
