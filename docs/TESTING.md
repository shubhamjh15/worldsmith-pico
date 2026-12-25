# Testing Worldsmith

This file has two parts: how judges install and run the app, and how we test it while building.

## For judges

> **Which build this page describes:** the code on `main`, version 0.3.0, which the next release (v0.3.0) will be
> built from. The published release today is [v0.2.0](https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.2.0),
> which is older than `main`: it declares hands only (so the controllers may be set aside by PICO OS), never turns
> passthrough on from code, uses head direction for gaze, keeps the mouse stand-in in the headset build, and a villager
> you look at may keep walking instead of stopping. Where v0.2.0 differs, this page says so.
>
> **Status:** an early build launched in the PICO Emulator on Dec 13 and showed text and layout problems, which were
> fixed. A pico-cli 1.0.0 bug then kept the emulator from starting
> ([known issue](SETUP.md#known-issue-pico-cli-100-emulator-version-label)) until Dec 17, when a build of `main` ran
> the whole locked guided tour in the PICO Emulator in three takes, at about 2.5 frames a second. v0.2.0 itself has
> not run in the emulator, and no build has run on a headset. If anything below doesn't match what you see, the
> [Troubleshooting](#troubleshooting) section and a logcat capture help us most.

### Install (about 5 minutes once the PICO Emulator is set up)

| | |
| --- | --- |
| Release | the [latest release](https://github.com/shubhamjh15/worldsmith-pico/releases/latest) (v0.2.0 today; v0.3.0 once published) |
| File | `Worldsmith.apk`, arm64 (v0.2.0: 47 MB) |
| Package id | `com.shubhamjh15.worldsmith` |
| SHA-256 | listed in that release's notes |

1. Install the standalone PICO Emulator (Windows or macOS) with PICO's official setup guide, and turn on its webcam
   hand simulation.
2. Download `Worldsmith.apk` from the release.
3. Start the emulator, then install and launch with adb (the emulator, or a headset in developer mode):
   ```
   adb install -r Worldsmith.apk
   adb shell monkey -p com.shubhamjh15.worldsmith 1
   ```
   Or install with `pico-cli app install Worldsmith.apk` and open Worldsmith from the emulator's app library.
   If `pico-cli emulator start` fails on the version label ([known issue](SETUP.md#known-issue-pico-cli-100-emulator-version-label)),
   starting the emulator from its own app and then using adb may get round it; we haven't confirmed that route yet.
4. From v0.3.0 the app asks for PICO's spatial-data (room scan) and eye-tracking permissions at first launch. If the
   headset shows a dialog, allow both for the full experience; either way the app goes on (paper plateaus instead of
   your room, head direction instead of your eyes).

The release APK runs in Showcase mode: three finished worlds are bundled, and villagers think with the offline
village brain. The APK ships with no relay address, so nothing in it calls an AI model. No network, account or API
key is needed, and every take plays the same way. With no relay configured, a sentence you type with the quill opens
one of the Showcase worlds instead of a new one.

### What to try (about 3 minutes)

| Step | Do this | You should see |
| --- | --- | --- |
| 1 | Look at the table in front of you | An open atlas with a blank page, three seed cards of one size propped up in an evenly spaced column on the right page (none hiding another, clear of the left page's words and the hint slip) and two ribbons, "New page" and "Chronicle" |
| 2 | Pinch the first seed card, "A fishing village built on the slopes of a sleeping volcano" | The sentence writes itself in ink, the ink bleeds into a coastline, the island folds up and lifts about 6 cm off the page on paper struts, houses unfold one by one, villagers stand up and the first one waves at you. With sound on, each house pops from where it stands and a chime plays at the wave |
| 3 | Look straight at one villager and keep looking | After a moment they stop, turn and look up at you (in v0.2.0 they look up but may keep walking). Keep looking for about 4 seconds and the village notices the giant's stare; look away and they go back to work. Gaze uses your eyes on a headset with eye tracking, and head direction in the emulator and on headsets without it |
| 4 | Pinch a villager, then pinch one of the three whisper cards | The bottom card asks them to help, the middle one to make mischief, the top one to go and wonder at something. They act on it over the next turns and talk about it afterwards. The whisper goes into the chronicle |
| 5 | Pinch and hold a villager, then pinch a building | The villager's current thought in italics; a card naming the building and who lives there |
| 6 | Hold your palm face down over a building for about 1.2 seconds | Rain falls where your hand is, with the sound of rain on paper. The villagers name where it fell, and rain during a drought (Lanterns of the Long Dune has one on day 2) breaks it. Palm up brings sunlight; sun soon after rain inks a paper rainbow over the island (six strips, red outside to violet inside, with a soft bell shimmer), a villager calls it out and the chronicle keeps a line. The arc stands about 10 seconds and fades; it goes at once at dusk or when time is pulled forward past it, and none appears from dusk on. The weather can change once every 8 seconds |
| 7 | Pinch and hold the ground | You leave a gift there. A few turns later a villager finds it, and the chronicle says what it was |
| 8 | Pinch with both hands and pull them wide apart, twice | Time jumps forward and goals fill; a finished goal gets its own chronicle line. From day 2 the village leaves the book: a paper rope bridge (a handrail each side) is laid plank by plank to a new surface (a paper table past the desk edge when the room is not scanned) while a paper-doll porter carries planks along it, and on day 3 the outpost unfolds with a red pennant and its name. See "Reaching day 2" below |
| 9 | Do the same deed three times (for example rain, 8 seconds apart) | The village writes a belief about you into the chronicle, a line that begins "It is written", and a small paper shrine (a paper hand on a two-step plinth, posed as the deed: palm down for rain) pops up near where the deed was done |
| 10 | Pinch the Chronicle ribbon | The chronicle opens on the newest page: the village's history by day, with your deeds in red ink. Swipe to turn back through earlier pages, pinch the ribbon or the page to close |
| 11 | Pinch the New page ribbon, or swipe across the book | A note asks you to do it again. Do it again within 3 seconds: the page turns, the world is cleared, and you can pick another card for a completely different world. Anything else in between cancels it, so nothing wipes by accident |

**Your real room:** on a headset with a room captured in PICO room setup, and with spatial data allowed, the village
is meant to grow onto your real tables, sofa and floor instead of the paper plateaus; this hasn't been tried on a
headset yet. In the emulator, without a room scan or without the permission, it uses paper plateaus that rise beside
the book, so the moment always plays.

**Reaching day 2:** a new world starts at 08:00 on day 1 and its clock runs at half an hour per real second, so day 2
arrives on its own after about 30 seconds of watching. Pulling your hands apart moves 24 hours per metre of stretch
(counted in steps of 3 cm, after the first 5 cm), so about 70 cm of stretching in total gets there at once: two wide
pulls of about 35 cm each.

### Gestures

Hands come first. When no hands are tracked, the PICO controllers take over, and they stand down again as soon as
hands are seen, so the two never act at once. From `main` (v0.3.0) the app declares controllers and hands to PICO OS;
v0.2.0 declared hands only, so there the controllers may not reach the app. The controller path has not been tried
on a device. The mouse and keyboard are meant for the Unity Editor: from `main` the headset build leaves the mouse
stand-in out, but v0.2.0 still includes it.

| Hands | Controllers | Editor mouse | What happens |
| --- | --- | --- | --- |
| Pinch a seed card | Point and pull the trigger | Click a card | That world rises from the book |
| Pinch the quill | Trigger on the quill | Click the quill | Write your own sentence with the system keyboard, where the headset offers one |
| Pinch a villager | Trigger on a villager | Click a villager | Three whisper cards appear within reach, a little below eye level, just above the villager as you see them |
| Pinch a whisper card | Trigger on a card | Click a card | The villager sets out on an errand: help, mischief or wonder |
| Pinch and hold a villager (0.6 s) | Hold the trigger on a villager | Hold click on a villager | Their current thought |
| Pinch a building | Trigger on a building | Click a building | A card with its name and who lives there |
| Pinch and hold the ground | Hold the trigger on the ground | Hold click on the ground | Leave a gift; a villager finds it |
| Palm down over the island for about 1.2 s | Hold the grip, pointing at the island | Hold R | Rain on that spot |
| Palm up over the island | Hold the grip and A or X | Hold Shift+R | Sunlight |
| Both hands pinch and pull apart | Hold both triggers and pull the controllers apart | Scroll up | Time moves forward |
| Look at a villager (eyes where tracked, else head direction) | Look at a villager (same) | (none) | They stop and look up at you |
| Pinch the Chronicle ribbon | Trigger on the Chronicle ribbon | Click the ribbon | Open the chronicle; again to close |
| Pinch the New page ribbon twice within 3 s, or swipe across the book twice | Trigger on the New page ribbon twice, or B or Y twice | Click the ribbon twice, or N twice | A new page and a different world |
| In the chronicle: swipe across the book | B or Y | N | Turn back through earlier pages |

Guards against noisy tracking, all in code: a pinch closes at 2 cm and opens at 3.5 cm; a tap acts on what the hand
pointed at when the pinch began, and a slow, steady pinch on a card or ribbon still counts as a tap; a stretch must
build 5 cm before time moves; a swipe is measured along the book's left-right axis and never fires on the first
frame a hand is tracked; weather has an 8 second cooldown and page swipes a 1 second one. A tap that just misses a
tiny villager tries a wider ray, then the villager you are looking at. These values still need tuning on PICO hand
tracking.

### Notes for judges

- **Why it works offline:** the AI runs behind the Worldsmith Relay so no key ships in the APK. Showcase worlds were
  checked by the same validator as live model output, with zero repairs allowed, so they are exactly what a live
  world looks like.
- **Live mode:** a world from your own sentence needs a deployed relay ([RELAY.md](RELAY.md)). The relay is ready to
  deploy but not deployed for this release. Showcase mode exercises every system except the network call.
- **Hands or controllers:** if the app sees no hands or controllers for a few seconds, the book asks you to hold your
  hands up. The app pauses when the headset loses focus and puts the book back in front of you after a recenter.
- **Guided tour (main, after v0.2.0):** launch with
  `adb shell am start -S -n com.shubhamjh15.worldsmith/com.unity3d.player.UnityPlayerActivity --ez tour true` and the
  book plays itself for about a minute, through gestures injected into the same input path a pinch or a palm takes:
  Ember Cove rises, a villager is whispered to, rain, sun and its rainbow, six hours pass, the chronicle opens and
  closes, and (from Dec 18) the New page ribbon is pinched twice, the old world lifts away on its leaf and a second
  Showcase world rises. Each move waits for the moment before it, a move that misses is tried again four times and then skipped,
  and any gesture of your own stops the tour. Add `--ez tourLock true` (or `-tourLock` on a desktop command line) to
  lock it: your own gestures still reach the app but no longer stop the tour, which is what you want when recording
  with webcam hand simulation on, since one stray pinch would otherwise end the take. The log has a
  `[Worldsmith] Guided tour:` line per move, one per gesture a locked tour ignored, and a
  `[Worldsmith] Guided tour stopped: ...` line with the reason whenever the tour stops early. If the
  activity name differs on your build, `adb shell cmd package resolve-activity --brief com.shubhamjh15.worldsmith`
  prints it. Ran start to finish in the PICO Emulator on Dec 17, in three takes.

### Troubleshooting

| Problem | Try this |
| --- | --- |
| No hands seen | Launch the guided tour above to see everything without hands. In the emulator, check that webcam hand simulation is on and the camera is allowed, sit in good light with a plain background, and hold both hands in view. On a headset, put the controllers down so hand tracking takes over, or keep them and use the controller column above (v0.3.0 and later; v0.2.0 declares hands only). About 5 seconds after launch the log has a line starting `[Worldsmith] Inputs:` that says whether the hand subsystem is running and how many controllers are connected. |
| No passthrough (black behind the book) | From v0.3.0 the log says `[Worldsmith] Passthrough on (launch)` at start and again on each resume; send us that part of the log. v0.2.0 relies on the project setting alone and never turns see-through on from code. |
| Black screen after launch | Give it a few seconds to load. If it stays black, quit the app and launch it again, then capture logcat (below). |
| Old build or odd behaviour | Reinstall over the old one: `adb uninstall com.shubhamjh15.worldsmith`, then install again as above. |
| See what the app reports | `adb logcat -s Unity` shows Unity's log; the app's own log lines start with `[Worldsmith]`. Filter for it with `adb logcat -s Unity \| grep Worldsmith` (macOS, Linux) or `adb logcat -s Unity \| findstr Worldsmith` (Windows). The first, `[Worldsmith] Build ...`, names the version and the commit the APK was built from (builds from Dec 18 on). |
| Check the download | Compare the file's SHA-256 with the value in the notes of the release you downloaded: `certutil -hashfile Worldsmith.apk SHA256` (Windows) or `shasum -a 256 Worldsmith.apk` (macOS, Linux). |

## While building

| Layer | How | Where |
| --- | --- | --- |
| Relay (TypeScript) | `cd relay && npm ci && npm run typecheck && npm test` (47 tests, Node 22.18+) | `relay/test/` |
| Showcase worlds | Validated by the same code that checks live AI output, with zero repairs allowed | `relay/test/showcase.test.ts` |
| Core (C#) | `dotnet test tools/core-tests` (570 tests) here and in CI, and the Unity Test Runner (EditMode) on the laptop | `unity/Assets/Worldsmith/Tests/EditMode/` |
| In-engine capture | A PlayMode test plays the demo in the real scene and records it (no passthrough): the island rising, a gaze, a whisper sent through the same input path as a pinch, rain over a building, sun, night, the bridge and outpost on days 2 and 3, and the chronicle. An earlier version ran in CI on Dec 15 and passed (a 66 second film and 13 stills, no sound). It now also records the sound in step with the frames (`capture/audio.wav`), which the workflow lays under both cuts, and films the rainbow (cap12, Dec 15). Since then: a take that clips, sticks, drops out or sits off zero is refused for the clean frame-locked mix, the master removes DC and holds the true peak under -3 dBTP at -16 LUFS (2 dB of headroom for the AAC encoder, which the workflow also measures and backs off from), and the workflow fails on a true peak over -1 dBTP or a waveform stuck for over 20 ms; the film logs every text that leaves the 94% safe area or overlaps a slip or card (`[DemoCapture] Text`). That version has run: on Dec 17 CI filmed 106.8 seconds with sound and 23 stills, and passed. Since then the film crossfades every splice and fails on a click at a cut, trims any 100 ms of the finished mix over +7 dB above the film's median and fails over +7.5 dB, names its loudest windows by sound, and reports every failing gate together; that version passed on Dec 18 (105.1 seconds, 23 stills). The film with the shower, the umbrellas and a 3.5 s end card passed on Dec 23 (108.4 seconds, 23 stills, commit `5d4de75`); the latest, whose end card also carries the repo's address with its footer clear of a phone's controls, passed on Dec 24 (108.5 seconds, commit `2f9e815`), and again with a quiet room tone under the card and warm night sand (commit `da9e457`) | `.github/workflows/capture.yml` |
| Emulator | `pico-cli` install, launch, 60 second stability capture, screenshots, logcat, perf trace each milestone. An early build ran once on Dec 13; after the pico-cli 1.0.0 bug, a build of `main` ran the whole guided tour on Dec 17 | your laptop |

### Manual checklist before each release

- Cold start to first island in under 10 seconds in Showcase mode.
- All three Showcase worlds open, unfold and keep villagers moving for 5 minutes.
- Turn off the network mid-session: villagers keep acting (offline brain takes over).
- Relay returns an error or bad JSON: the island still appears from the Showcase fallback.
- Every event kind (storm, eruption, festival, drought, visitor, discovery) shows on camera, and rain breaks the drought.
- Hands and controllers each do every gesture in the table above; picking up a controller mid-gesture fires nothing.
- No error lines in logcat during a 60 second capture.
