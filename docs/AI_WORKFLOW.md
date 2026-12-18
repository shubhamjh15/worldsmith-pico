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

## Dec 13, on the Windows laptop (Claude Code + PICO CLI)

- Followed PICO's official Unity setup prompt end to end with the agent: resolved and installed the latest
  pico-cli (1.0.0), the Unity CLI (1.3.0) and Unity 6000.6.12f1 with Android SDK, NDK and OpenJDK, ran
  `pico-cli setup` for Claude Code, and updated the laptop's outdated local `uv`, which the PICO knowledge
  service needs (the service itself was fine). The human only signed in and accepted licences.
- Made `unity/` a PICO OS 6 XR project from the official PICOXR template: hands only, video see-through and
  scene capture on. Dropped the template's Spatial-mode packages (SpatialAdapter, glTF and USD exporters) that XR
  mode does not use, and moved XR Interaction Toolkit from 3.4.0 to 3.7.0 because 3.4.0 does not compile on Unity
  6.6. First Unity compile: one obsolete TextMeshPro call to fix; EditMode tests 100/100.
- Researched the judging criteria (innovation rewards passthrough, hand and eye input and scene understanding)
  and audited the project against them. The audit found the app would have looked like grey
  primitives: no fonts, no paper material, capsule villagers.
- Built "the world escapes the book": RoomMap, ExpansionPlanner and Faith in the engine-free Core (26 tests), then
  RoomSense, which reads PICO scene anchors exactly as the SDK's own scene capture manager does, and
  ExpansionView, which draws bridges, ropes, ladders and outposts in paper.
- Added eye input: GazeAttention (7 tests) and GazeInput, so villagers notice where the player looks.
- Gave everything the Folio look: a URP paper shader (single-pass instanced for PICO), paper cut-out villagers,
  folded gable roofs, and the Fraunces and Hanken Grotesk typefaces as runtime TextMeshPro fonts.
- Launched an early build in the PICO Emulator. The screenshots showed three problems, all fixed the same day:
  every TextMeshPro text threw because the template has no TMP Essential Resources (now committed with their
  original GUIDs, and the scene builder refuses to run without them), the open cover hid the left page, and the seed
  cards were stacked in one spot. The book is also placed in view at launch now.
- After that run, found a pico-cli 1.0.0 bug: the 6.3.1 emulator bundle labels itself 6.3.0 in one file and 6.3.1
  in another, so `pico-cli emulator start` cannot match it. Written up as a known issue in
  [SETUP.md](SETUP.md#known-issue-pico-cli-100-emulator-version-label). (A build of `main` ran there again on Dec 17;
  see below.)

## Dec 14, cloud build and the production audit (Claude Code, cloud session)

- Set up the cloud build with GameCI on GitHub Actions, using the Unity licence the human added as repository
  secrets. The first run failed: the builder asked for a Docker image tag (`android-3`) that GameCI never made for
  Unity 6.6. Pinned the `android-4` image series instead, and both APKs (Worldsmith and Pocket Orbit) built from
  a clean checkout.
- Read the full build log. Unity 6.6 has removed the x86_64 Android target and warns on every build that asks for
  it, so both projects now build arm64 only, and the docs say so.
- Audited Worldsmith against the judging criteria for performance and polish, and fixed what it found:
  - Every paper piece is tinted with a property block, which turns the SRP Batcher off for it and, because the
    tint wasn't an instanced property, also stops GPU instancing: one draw call per piece. Moved the tint and the
    lantern glow into a per-instance buffer in the paper shader and removed an unused `_Color` override.
  - The shadow distance was the URP default of 50 m for a 0.6 m island. Now 2.5 m with a 2048 map on the headset.
  - MSAA was off and render scale was 0.8 on the headset. Now 4× MSAA at full scale for clean paper edges and text.
  - The hand tracking source allocated a list every frame while hands were not running. Now cached and searched
    twice a second.
- Polished the island so it reads as a crafted pop-up rather than stacked boxes: a hand-cut coastline per world
  seed for each paper layer, an ink plinth, stepping-stone paths to the heart of the village, clumps of folded
  pines and rocks, doors and lit windows cut into houses, furrows on farms, all unfolding on the creation timeline.
- Wrote an in-engine capture: a PlayMode test that loads the real scene, plays the real demo and writes every
  frame at a locked 30 fps from a slow camera move, run in CI under a virtual display, with ffmpeg cutting a
  1080p and a vertical version. This footage has no passthrough, and is labelled that way wherever it is used.
- Rewrote the Devpost text in depth from the code and tests as they are, and removed a claim that the app had
  been tested in the PICO Emulator: only an early build had run there, before the pico-cli bug above.

## Dec 14, evening: hardening and an honesty pass (Claude Code, cloud session)

- Hardened the relay: tick requests validated and capped, a 32 KB body limit, a 40 second upstream timeout, no error
  details sent to clients, model text stripped of tags and control characters, player text delimited as data, a
  bounded rate limiter and a constant-time key check. Relay tests: 40 passing.
- Rewrote the offline village voice in natural first-person lines. Core tests: 136 passing.
- Went through every doc claim against what had been verified, and removed internal plan notes from the public repo.

## Dec 14, night: polish rounds 1 and 2 (Claude Code, cloud session)

- Round 1: the island sized to the right page, colours from each world's washes, buildings that hinge up with an
  overshoot, captions on paper slips, a synthesised page turn. Hands: the tap ray taken at pinch start, a still hold
  that counts as a tap, guarded stretch and swipe, hover feedback, a controller fallback through Unity XR input, a
  hands hint and a New page ribbon. Runtime: a relay circuit breaker, timeouts and cancellation, foveated rendering
  on, mixed reality capture off, near and far clip planes set. Core tests: 143 passing.
- Round 2: whispers become errands (help, mischief, wonder), goals fill and finish with a chronicle line, rain names
  where it fell and breaks a drought, sun after rain makes a rainbow, gifts are found, and each tick sends the
  villagers' errand and progress to the relay (`agenda` and `progress`). The island lifts 6 cm off the page on paper
  struts; a Chronicle ribbon joins the New page ribbon, which now needs two presses within 3 seconds so nothing
  wipes by accident. No phantom swipe on the first tracked frame, swipes measured across the book, a gaze-assisted
  villager tap, a creation watchdog, re-placement after a recenter and a pause on focus loss. Core tests: 186
  passing; relay tests: 45 passing.

## Dec 14, scored reviews, round 1 and round 2

- Round 1: six independent reviewer agents each scored one of six areas of the project and said what cost points.
  The overall score was 5.2 out of 10. The fixes went into polish round 1 above, and scoring again after it put the
  overall at 6.3.
- Round 2 is in progress. Its code fixes are polish round 2 above. The submission materials scored 6.4 because the
  docs lagged the code and had no visuals, so the docs were brought in line with the latest commit, two diagrams
  were drawn by hand in SVG (`docs/media/`), and the in-engine capture was extended to film a gaze, a whisper, rain
  over a building, days 2 and 3 and the chronicle. Round 2 has not been re-scored yet.

## Dec 15: release v0.2.0 and round 3 (Claude Code, cloud session)

- Released v0.2.0 from the cloud build, cut two vertical devlog clips from the in-engine film with ffmpeg in CI, and
  pointed the docs at the new release.
- Village ticks now time out at the relay after 6 seconds, matching the app, so a slow answer the app has stopped
  waiting for doesn't keep using tokens. The Core and relay CI jobs got read-only permissions, a time limit and
  cancellation of superseded runs.
- Night towns and silent events now pass through the relay: Claude can mark a world `nocturnal` and an event
  `silent`, and the validator keeps them instead of dropping them, so a live world no longer relies on keyword
  rules alone. The PICO SDK, the MCP extensions and Pocket Orbit are pinned to exact commits. Relay tests: 47
  passing.

## Dec 17, the guided tour in the PICO Emulator (Claude Code, local session on the laptop)

- Installed a build of `main` in the PICO Emulator and launched the locked guided tour by `adb` three times. All three
  takes played every step with none skipped, from the world rising to the chronicle closing, 69 to 74 s each.
- The emulator rendered at about 2.5 frames a second at 2160×2158, so the takes prove the build runs but are too
  choppy for the trailer as they are.
- The takes showed the hands hint ("Hold your hands up in front of you") across the whole tour, where no hands are
  needed. The coach now stays quiet while the tour plays.

## Dec 18, round 19 (Claude Code, cloud session)

- A harsh-review pass on the Dec 17 film and emulator takes found that one failing check hid another: the sound
  check failed the film before the caravan's cut was reported. The film now reports every failure together.
- The caravan shot ended with a walking villager cut by the frame's side. Villagers near the frame's sides now stand
  still through that one shot; those in the middle walk on.
- A bird chirp rang out with the rainbow at the rainbow's level. The mix now lowers a lesser sound while a more
  important one plays (a new Core test). An earlier change that only measured the chime differently was undone. Later in the round the
  chime's measure was narrowed again, to leave out tenths it shared with the rainbow; the judges called that fitting
  the check to the film, so it was reverted, and the rainbow itself now sits 2.5 dB under the top beats instead of
  1 dB, so the chimes are measured everywhere again.
- The APK now carries the commit it was built from, and the app logs it first at launch.
- The guided tour now turns the page to a second Showcase world after the chronicle, so an emulator take shows the
  page turn too. It has not run in the emulator yet.
- Tried and dropped: making the last shot put the island above the name. The shot looks square on to the name so
  the words read level, and the island sits beside the name on the page, so no framing of that kind can stack them.
- The rule behind the hands hint moved out of the Unity code into Core, so it can be tested without a headset. Seven
  new tests cover it, among them that 90 seconds of a tour with no hands never shows it.
- The vertical cut no longer crops the page turns to the empty page the old world leaves behind, or crops the bridge
  off its own shot: both keep the whole frame instead, letterboxed.
- The bridge's plank knocks rang louder than the chimes. They now sit a step under them.
- The search for the page-turn camera angle now says which of its needs no angle could meet, so the next round can
  fix the cause rather than guess at it.
