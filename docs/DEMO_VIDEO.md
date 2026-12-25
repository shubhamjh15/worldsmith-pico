# Demo video: script and shot list

Target length 2:55 at most (the limit is 3:00). Public on YouTube. Use music you have the rights to (the trailer's
score is synthesised in `tools/trailer`, so it qualifies) or none. Voiceover is optional; the lines below work read
aloud or as captions.

**The video must include footage of Worldsmith running in the PICO Emulator or on a PICO headset.** The rules require
it, and a video made only of in-engine renders and screen recordings does not meet them, however it is labelled.
On Dec 17 a build of `main` ran the whole locked guided tour in the PICO Emulator, three takes of about 163 s each.
The emulator drew it at about 2.5 frames a second on the laptop, so use those takes sped up (2 to 3 times) and say so
on screen, or record again on a faster machine. In-engine renders may still go in, as short
labelled inserts (see the end of this page). Label every shot honestly on screen: "PICO Emulator", "in-engine render,
no passthrough" or "screen recording".

## Before recording
- Use the newest release APK, built from `main` (v0.3.0 once published; v0.2.0 lacks the passthrough, controller,
  eye-tracking and look-back changes), in Showcase mode, so every take is the same.
- Say "on your real table" only over footage that shows passthrough. The emulator and the in-engine render don't.
- Turn on the emulator's webcam hand simulation, sit in good light, plain background behind your hands.
- 1920x1080, 30 or 60 fps. Hide the desktop and notifications.
- Do one full dry run: open, Ember Cove, whisper, rain, gaze, time to day 2, chronicle, new page (two presses).
- To reach day 2 quickly, pull both hands apart about 70 cm in total, or wait about 30 seconds ([TESTING.md](TESTING.md)).

## Shot list

| # | Time | Shot | Words (voiceover or caption) |
| --- | --- | --- | --- |
| 1 | 0:00 to 0:03 | Open mid-fold: Ember Cove's paper island is already rising off the page, houses unfolding | (none, paper sound only) |
| 2 | 0:03 to 0:14 | Cut back to the start: a hand pinches "A fishing village built on the slopes of a sleeping volcano". The whole ink-to-island moment, uncut, ending on the wave | "One sentence. A world." |
| 3 | 0:14 to 0:19 | Title card over the living island: WORLDSMITH, "a living world that grows in your hands" | "Worldsmith, for PICO." |
| 4 | 0:19 to 0:36 | Pinch and hold Tobin: his thought in italics. Pinch Mara: three whisper cards appear; pick one, she speaks and walks off | "Every villager has a goal, a home and a memory. Whisper, and they act on it." |
| 5 | 0:36 to 0:50 | Palm down over the Ash Terraces: rain falls there and the villagers react. Palm up: sun | "Bring rain. They notice." |
| 6 | 0:50 to 1:05 | Look straight at one villager. They stop, turn and lean back to look up. Hold the look until the village talks about the giant's eye | "They notice where you look." |
| 7 | 1:05 to 1:32 | The room escape. Pull both hands apart to reach day 2. A paper bridge grows to a new surface, a porter walks it, a rope lowers to the floor, an outpost unfolds with a red pennant and its name | "And then they leave the book." |
| 8 | 1:32 to 1:45 | Pinch the Chronicle ribbon. The chronicle: day headings, your deeds in red ink, a line that begins "It is written" | "They write their own history, and their faith in you." |
| 9 | 1:45 to 2:05 | **Needs relay deployed.** Pinch the quill, type a new sentence, and a world Claude designed rises. Caption the sentence on screen. Without a relay, replace with: pinch the New page ribbon twice and pick "Islands of singing crystal where people trade in echoes" (The Glass Reef), captioned "bundled Showcase world" | "Any sentence, a new world." (relay) or "Turn the page for a different world." (fallback) |
| 10 | 2:05 to 2:29 | The agentic build, about 24 seconds: Claude Code in a terminal running the setup and the tests; `docs/AI_WORKFLOW.md` scrolling; green core-ci and relay-ci runs; the Build PICO APKs run finishing and the release page with `Worldsmith.apk` | "Built by one person directing Claude Code with the PICO CLI: setup, code, tests, the cloud APK build, all logged." |
| 11 | 2:29 to 2:43 | Diagram ([media/architecture.svg](media/architecture.svg)): headset, relay, Claude, validator, simulation, offline brain. Then "570 + 47 tests in CI" | "Claude proposes, the simulation decides. Keys stay off the headset, and it runs offline." |
| 12 | 2:43 to 2:55 | The island at dusk, lanterns glowing through paper, a villager waves. End card: repo link and #PICOSpaceProgram | "Worldsmith. Open source on GitHub." |

## In-engine inserts (not a replacement for emulator footage)

The emulator footage carries the video. In-engine renders can add close-ups the emulator window can't show well, each
a few seconds long and labelled. If the app still can't be captured in the PICO Emulator by recording day, the video
does not meet the rules yet: keep working on the emulator (or a headset) rather than submitting renders alone.

1. Run the **Film in-engine footage** workflow (`.github/workflows/capture.yml`) from the Actions tab. It plays the
   real scene in a PlayMode test (about 105 seconds of film) and outputs a 1080p landscape cut, a vertical cut and 4K
   stills: the open atlas, the island folding up, the living village, a villager turning to the viewer's gaze, the
   whisper cards and the villager's reply, rain over a building, sun, night with lanterns, the paper bridge on day 2,
   the outpost on day 3 (where a villager says "Far Table needs a well, I think.") and the chronicle. After the
   chronicle the New page ribbon turns the page and two more Showcase worlds, The Glass Reef and Lanterns of the Long
   Dune, each rise in about three seconds (seed sentence, island folding up, name on the page; shots `second-world`
   and `third-world`, stills 14a and 14b), the page's leaf lifting and folding over at each turn. In the dune town a
   caravan of folded camels with a lit lantern sets out across the dunes and leaves a short trail of footprints (shot
   `caravan`, about 2.4 s). The film ends on the last world's named page, held 1.5 s (shot `end-page`), with the world's name printed under
   its island, then cuts in on that name for 1.5 s (shot `end-name`), then draws back over 1.2 s to the name with its lit island, held 0.8 s (shot `end-world`), under the closing fade. Pinches and palms go in through the same input path as a tracked hand; no hands are drawn. Sun after
   rain now draws the rainbow the villagers call out, and the cuts carry the app's own sound, recorded in step with
   the frames (`capture/audio.wav`). This version has been filmed in CI and passed every gate (Dec 24, from commit `da9e457`: a 108.5 second film,
   105 s of footage and a 3.5 s end card that carries the repo's address over a quiet room tone, with sound and 23
   stills, in the Unity editor, not on a headset; sound at -16.7 LUFS with a true peak of -2.5 dBTP). At night the
   dune town's sand now keeps its warmth under the moon. The rain shot now shows the shower landing in ink rings and the
   villagers standing under paper umbrellas while it falls, an idea from ducvuathuduc in the PICO Discord.
2. Cut short close-ups from it for shots 1 to 8 (shot 4 without the held thought) and 12, next to the emulator
   footage of the same moment. Caption each one "in-engine render, no passthrough".
3. The capture shows what the gestures do, not the hands doing them. If that reads unclearly, cut in the gestures
   diagram ([media/gestures.svg](media/gestures.svg)) for a second before shots 4, 5 and 7. The longer capture last ran
   in CI and passed on Dec 24 (a 108.5 second film with sound, an end card and 23 stills, from commit `da9e457`). If `main` has
   moved on since, film it again and use a run that passes.
4. Shot 9 uses the fallback line unless the relay is deployed. Shots 10 and 11 are screen recordings and don't
   change.
5. Before uploading, check that the emulator (or headset) footage is in the cut, and say plainly in the Devpost text
   which shots are in-engine renders.

## After recording
- Check the length is under 3:00 and the audio is clean.
- Upload to YouTube as Public, title "Worldsmith: a living world that grows in your hands (PICO Space Program)".
- Put the link in the Devpost form and in the README.
