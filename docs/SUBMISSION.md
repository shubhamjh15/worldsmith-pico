# Devpost submission

The full text for the Build with AI: PICO Space Program entry, section by section, ready to paste into Devpost.
Three things are filled in only once they exist: the APK release link, the demo video link and the emulator
results. They are marked [like this]. Submitting is done by the team on Devpost before **Feb 1, 2027,
12:00 PM PT** (Feb 2, 1:30 AM IST). Entrants from India can't receive cash prizes, so the team submits through
a representative from an eligible country.

---

## Project name
Worldsmith

## Elevator pitch (under 200 characters)
Write one sentence in a paper atlas on your real table. A village folds up off the page, its AI villagers notice
your hands and your gaze, and then they leave the book to settle your room.

## Track and categories
- **Track:** Unity
- **Best Use of Frontier Models:** Claude designs every world from one sentence and runs every villager's mind,
  turn by turn, through a relay that validates and repairs every answer before the headset sees it.
- **Best Use of Agentic Workflow:** the project was built end to end by Claude Code working with the PICO CLI and
  PICO's MCP knowledge servers, from installing the toolchain to the cloud APK build, and every step is logged
  in `docs/AI_WORKFLOW.md`.

---

## Inspiration

Generative AI is extraordinary at making text and pictures, and it almost never makes a *place*: somewhere you
can lean over, walk around and come back to. Mixed reality is extraordinary at putting things on your table, and
those things rarely have a life of their own once you stop touching them.

We wanted the two to meet in the most physical way we could think of. Not a chat window floating in front of
your face, but a tiny world sitting on the table you already eat at, made of the most familiar material there
is, paper, and full of small people who keep living when you look away, notice when you look back, and remember
what you did to them.

The image we kept coming back to was a pop-up book: the moment you open it and a whole scene unfolds out of a
flat page. Worldsmith is that moment, written by an AI from a single sentence, and then it keeps going.

## What it does

An old atlas lies open on your real table, in passthrough. Its blank page waits for a sentence.

**1. One sentence becomes a place.** Write a sentence with the headset keyboard, or pinch one of the seed cards
("A fishing village built on the slopes of a sleeping volcano"). The sentence writes itself across the page in
ink, letter by letter. The ink bleeds outwards into a coastline. Then the island folds up off the page in three
paper layers, rock, grass and paths, each cut with its own wobbling, hand-cut edge from the world's seed. Houses
unfold in a wave from the centre outwards, each with a door and windows cut into its walls. Stepping-stone paths
lay themselves from every building to the heart of the village, a ring of folded pines and rocks springs up along
the coast, and finally the villagers stand up like cut-outs and the first one turns and waves at you. The whole
moment takes about nine seconds, and every beat of it, picture and sound, runs off one tested timeline.

**2. A living village.** Every villager is an agent with a name, a role, a personality, a goal, a home and a
bounded memory. A time-stepped simulation runs the clock, plans paths across the island grid and schedules
events. Every few seconds the village mind decides what each villager does next, says, thinks and remembers.
The island has its own sun: it rises, crosses and sets, and at dusk the lanterns inside the paper houses and the
cut windows glow warm through the walls.

**3. You are the giant in the sky.** Every power is a hand gesture, so you never touch a menu:

| Gesture | What happens |
| --- | --- |
| Pinch a villager | Three whisper cards appear above them. Pick one and they act on it, in their own way. |
| Pinch a building | A card tells you what it is and who lives there. |
| Hold your palm flat over the island | Rain falls where your hand is. Palm up instead and the sun breaks through. |
| Pinch and hold the ground | You leave a gift. The village decides what it means. |
| Pull both hands apart | Time runs forward, hours at a stretch. |
| Look at a villager | They stop, turn and lean back to look up at you. Stare and the village talks about the giant's eye. |
| Pinch the atlas | The book closes over the island and opens its chronicle. |
| Swipe across the book | The page turns and a completely different world begins. |

**4. The village notices you.** The villagers react to everything you do, and they talk about it. Do the same
thing three times and it becomes part of their faith: *"It is written: the giant's lowered hand brings rain."*
Pinch the atlas and it shows the chronicle, the village's own history, day by day, with your deeds written in
red ink among theirs.

**5. Then the village outgrows the book.** This is the moment we built Worldsmith around. Using PICO's scene
understanding, the app reads your real room: the tables, the sofa, the floor. When the village is ready to grow,
it folds a paper bridge across to the next table, lowers a rope ladder down to your floor, and founds outposts on
your real furniture, each with three little paper houses, a red pennant and a name ("the Lowlands"). A porter
walks the bridge carrying the next fold of paper. Without a room scan, or in the emulator, the village raises
paper plateaus beside the book instead, so the moment always plays.

**How it uses PICO's spatial capabilities.** Passthrough: the world lives in your room, on your table. Hand
tracking: every power is a gesture, with no controllers. Eye tracking: villagers react to where you look, with
head direction as the fallback. Scene understanding: the village colonises your real tables, sofa and floor.

## How we built it

Worldsmith is three layers, and each one can be tested on its own.

```
  Headset (Unity 6.6, PICO OS 6 SDK, URP)            Worldsmith Relay (Cloudflare Worker)
  ┌──────────────────────────────────────┐            ┌───────────────────────────────────┐
  │ Views: atlas, island, villagers,     │            │ POST /v1/world  → Claude, forced  │
  │ weather, room expansion, sound       │  HTTPS     │   tool use, world schema          │
  │ Input: XR Hands, gaze, mouse         │ ─────────▶ │ POST /v1/tick   → Claude, village │
  │ WorldsmithApp (the conductor)        │ ◀───────── │   mind schema                     │
  ├──────────────────────────────────────┤  JSON      │ validate + repair every answer,   │
  │ Worldsmith.Core: no Unity at all     │            │ rate limit, seed limits, no keys  │
  │ simulation, pathfinding, timelines,  │            │ ever on the headset               │
  │ state machine, gestures, room plan   │            └───────────────────────────────────┘
  └──────────────────────────────────────┘
```

**Worldsmith.Core, the engine-free heart.** Everything that decides *what happens* lives in a plain C# library
that does not reference Unity at all, so it compiles and runs its tests anywhere: in the Unity Test Runner on the
laptop, and in GitHub Actions with .NET 8 on every push, with no Unity licence needed. It holds:
- A* pathfinding on the 16×16 island grid and a time-stepped village simulation (a quarter hour per step) with
  bounded villager memory and scheduled events.
- The ink-to-island creation timeline: writing, ink bleed, three layers, buildings in order from the centre,
  villagers standing, the first wave, and the exact sound cue for each, tested to fire once and only once at any
  frame rate.
- The app's state machine (closed, open, thinking, creating, living, reading), chronicle pagination with day
  headings, and the gesture router that turns raw pinches, palms, stretches and swipes into what they mean in the
  world, with thresholds tuned for noisy hand tracking.
- The room model and expansion planner that decide which real surface the village grows to next and how it
  crosses (bridge, rope or ladder), the village's faith, gaze attention, the island's daylight curve and the
  onboarding coach.
- A motion system: cubic-bezier easing, frame-rate-independent damping and sub-stepped springs.

**117 EditMode test cases** cover it, from pathfinding edge cases to "a seed of exactly 140 characters is
accepted and 141 is not".

**The AI proposes, the simulation decides.** Claude never moves anything directly. It says *"Mira walks to the
forge, proud of yesterday's catch"*; the simulation checks that the forge exists, plans the path, runs the clock
and writes the chronicle. An answer that names a building that isn't there, a cell off the island or a villager
who doesn't exist is repaired or dropped, never fatal. This is what lets a frontier model drive a live,
physical-feeling world without ever breaking it.

**The Worldsmith Relay.** A small serverless backend on Cloudflare Workers that keeps every API key off the
headset. It calls Claude with forced tool use, so every answer arrives as structured data against a schema rather
than prose to be parsed. The director model designs a whole world from one sentence: its title, palette,
structures on the grid, villagers with personalities and goals, and its first events. A faster model runs the
village mind on every turn. The relay validates every response, repairs missing or out-of-range fields, rate
limits each client and limits seeds to 8 to 140 characters, matching the headset exactly. Its test suite has 20
cases, including malformed and hostile model output.

**Offline first.** Three hand-written Showcase worlds ship inside the APK. They pass through the same validator as
live model output with zero repairs allowed, and an offline village brain runs them with the same simulation as
live mode. Any relay error, anywhere, falls back to it mid-turn. So the judge path never depends on the network,
and every demo take plays the same way.

**Reading the room.** `RoomSense` starts PICO's SceneCapture provider, queries the scene anchors and turns each
table, sofa or chair box into a walkable surface, the same way the SDK's own scene capture manager does.
`ExpansionView` draws the crossing in paper: a bridge with folded rails, a rope with pennants, a ladder with
rungs, and an outpost that pops up where it lands.

**The Folio look.** Everything in Worldsmith is paper and ink, so nothing ever looks pasted in:
- A custom URP paper shader: fibre grain from two octaves of stretched value noise, a soft two-band light with a
  crisp crease (folded paper has light and shade, not plastic gradients), edges that darken where the sheet
  turns away from the eye, light that shows through thin paper from behind, and lanterns that glow from inside
  at night. Single-pass instanced stereo for PICO.
- Procedural paper geometry: islands cut as rounded sheets with a hand-cut coastline unique to each world, folded
  gable roofs, flat-shaded pines from stacked hexagonal cones, hexagonal stepping stones, and stand-up cut-out
  villagers, every face split so each fold reads crisply.
- Fraunces and Hanken Grotesk as runtime TextMeshPro fonts, and one strict palette: paper, shade, ink, one
  vermilion accent and lantern gold.

**Sound made from numbers.** There are no audio files. A small synthesiser builds every sound at start-up: the
quill's scratch, the bleed, three paper folds, a pop for each building, a soft thump for each villager standing,
rain on paper and the closing chime. Each is placed in 3D and fired by the same creation timeline as the
visuals, and each is tested for length, loudness, clean starts and ends, and a click-free rain loop.

**Onboarding that never nags.** Each gesture is taught once, on a paper slip that slides out from under the
book's edge, only after a quiet moment, and never at all if you found the gesture yourself. What you have learned
is remembered across sessions.

**Built for the headset, measured against the judging criteria.** Before submitting we audited Worldsmith against
each criterion and fixed what we found:
- *Draw calls.* Every paper piece is tinted per object, which the SRP Batcher can't batch. We moved the tint and
  the lantern glow into per-instance shader properties, so the hundreds of pieces in a village draw through GPU
  instancing in a handful of batches per eye instead of one draw call each.
- *Shadows.* The shadow distance was the URP default of 50 m for an island 60 cm wide, which spread a 1024 shadow
  map over a football pitch. It is now 2.5 m at 2048, so a paper roof casts a crisp shadow on the street below.
- *Edges and text.* 4× MSAA, which costs little on the headset's tiled GPU, and full render scale, so thin paper
  edges don't shimmer and the atlas's text stays sharp.
- *Garbage.* The hand tracking source no longer allocates every frame while it waits for hands to start.
- *Reproducible builds.* Both APKs build in the cloud on every push with GameCI, from a clean checkout, with the
  exact Unity version, so a judge can rebuild what we shipped.

**Filmed in the real engine.** Every still and every second of footage on this page comes from the app itself: a
PlayMode test loads the real scene, plays the real demo (open the atlas, choose a seed, rain, sun, night, the
chronicle) and writes every frame from a slow camera move, at a locked 30 frames a second, in CI. Those shots show
the island on a plain dark table, because passthrough can't be filmed that way; the emulator capture in the video
shows it in a room. [Update once the video is cut.]

## How we used AI to build it (Best Use of Agentic Workflow)

Worldsmith was built by one person directing Claude Code, with the PICO CLI and PICO's MCP knowledge servers
connected. The agent:
- Installed and configured the whole toolchain on a Windows laptop from PICO's official setup prompt: pico-cli,
  the Unity CLI, Unity 6000.6.12f1 with the Android SDK, NDK and OpenJDK, and the PICO OS 6 XR template. It found
  and fixed a broken dependency in the PICO knowledge service, and found a pico-cli 1.0.0 bug where the emulator
  bundle labels its own version two different ways.
- Designed the data contract between the headset and the relay first, then wrote the relay, the validator and its
  tests, then the engine-free Core with its tests, then the Unity runtime on top.
- Compile-checked the Unity runtime against stand-in Unity types in a cloud session before Unity was even
  installed, then ran the first real compile and the EditMode tests on the laptop (100 of 100 passed at the time).
- Audited the project against the judging criteria twice and fixed what it found: once for the look (no fonts, no
  paper material, capsule villagers) and once for production readiness (draw calls, shadows, MSAA, allocations,
  the x86_64 target that Unity 6.6 removed).
- Set up the cloud build, diagnosed its first failure (the builder asked for a Docker image GameCI never made for
  Unity 6.6) and fixed it, and wrote the CI step that films the app for this page.

The full, dated log is in `docs/AI_WORKFLOW.md`, and every commit is in the public repository.

## AI tools and models
- **In the app:** Claude through the Anthropic API, behind the Worldsmith Relay. Claude Sonnet is the director that
  designs each world; Claude Haiku is the village mind that runs every villager's turn. Both are set in the
  relay's configuration and can be changed without a code change. Tripo can turn a structure's description into a
  3D hero model (optional; the paper kit is the default).
- **Building it:** Claude Code with the PICO CLI and PICO's MCP knowledge servers, for setup, code, tests, the
  cloud build and the in-engine capture.

## Challenges we ran into
- **Making AI output safe to render in someone's room.** A model will sometimes name a building that doesn't
  exist, put a house off the edge of the island or forget a field. Every world and every turn goes through a
  validator that repairs or drops bad parts before the headset sees them, and the simulation, not the model, has
  the final say on what moves.
- **Hands are noisy.** Hand tracking jitters, especially in the emulator's webcam simulation, so pinches use
  hysteresis (on at 2 cm, off at 3.5 cm), a hold needs 0.6 seconds, a palm 1.2 seconds, and stretches under 3 cm
  are ignored.
- **A reliable demo without a network or a room scan.** Every feature has an offline fallback: Showcase worlds and
  the offline brain instead of the relay, paper plateaus instead of scanned furniture.
- **Unity 6.6 moved under us.** XR Interaction Toolkit 3.4.0 from the PICO template doesn't compile on 6.6, so we
  moved to 3.7.0. Unity 6.6 also removed the x86_64 Android target, so the APK is arm64 only. The cloud builder's
  default Docker image didn't exist for 6.6 at all, so we pinned the image series that does.
- **Paper that batches.** Tinting every piece separately is what makes the village look hand-made, and it is
  exactly what stops Unity batching draw calls. Moving the tint into per-instance shader properties kept the look
  and the frame rate.
- [Add what comes up in the emulator runs.]

## Accomplishments that we're proud of
- The ink-to-island moment: a sentence becomes a place in about nine seconds, picture and sound on one timeline.
- A village that leaves the book and settles your real furniture, using PICO's scene understanding.
- Villagers who notice your gaze, remember what you did and turn it into their own scripture and history.
- 117 engine-free test cases and 20 relay test cases, both running in CI on every push, and APKs built in the
  cloud from a clean checkout.
- No art pipeline at all: every mesh, the shader, every sound and every island are generated from code and seeds.
- [Add emulator results: frame rate and the 60-second stability run.]

## What we learned
- Give a frontier model a strict schema and the last word to a simulation, and it can drive something live and
  physical without ever breaking it. The model is best at intent and voice; the engine is best at rules.
- In mixed reality the material matters more than the polygon count. Paper reads instantly as "made", holds up
  at 60 cm, and makes AI-generated content feel crafted instead of pasted in.
- Building offline-first from day one changes every design decision for the better: the demo can never fail on
  stage.
- An agentic workflow is strongest when the human sets direction and the agent owns verification: tests in CI,
  builds in the cloud, audits against the judging criteria.

## What's next for Worldsmith
- **Voice:** say your sentence aloud instead of typing it, and whisper to villagers in your own voice.
- **Shared tables:** two people around the same island in co-located mixed reality.
- **A postcard gesture:** frame your room's civilisation and save it as a picture.
- **Bigger atlases:** several islands on one table, with bridges and trade between them.

## Built with
unity, c#, pico-unity-sdk, pico-os-6, openxr, xr-hands, universal-render-pipeline, hlsl, pico-emulator, typescript,
cloudflare-workers, claude, anthropic-api, claude-code, pico-cli, tripo, node.js, github-actions, gameci, ffmpeg

## Links
- Code (MIT): https://github.com/shubhamjh15/worldsmith-pico
- APK: https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.1.0 (Worldsmith.apk, arm64, 46 MB)
- Demo video (public YouTube, under 3 minutes): [link]
- Testing instructions: https://github.com/shubhamjh15/worldsmith-pico/blob/main/docs/TESTING.md

---

## Before you press Submit
- [x] The APK release exists (v0.1.0) and will not change until winners are announced. A later build gets a new tag, and the link above is updated before submitting.
- [ ] The video is public on YouTube, under 3 minutes, includes real emulator capture, explains how the agent built
      the project (needed for both special categories), and has no copyrighted music.
- [ ] Every [bracketed] part above is filled in or removed.
- [ ] The repo is public with the MIT license, build steps (docs/SETUP.md) and testing steps (docs/TESTING.md).
- [ ] Team members are added on Devpost, with a representative from an eligible country submitting.
