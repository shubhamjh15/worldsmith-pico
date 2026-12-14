# Testing Worldsmith

This file has two parts: how judges install and run the app, and how we test it while building.

## For judges

### Install (about 5 minutes once the PICO Emulator is set up)

> **Status:** the APK is built and released, but the app has not yet been tested end to end in the emulator or on a
> headset. If anything below doesn't match what you see, the [Troubleshooting](#troubleshooting) section and a
> logcat capture help us most.

| | |
| --- | --- |
| Release | [v0.1.0](https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.1.0) |
| File | `Worldsmith.apk`, arm64, 46 MB |
| Package id | `com.shubhamjh15.worldsmith` |
| SHA-256 | listed in the [v0.1.0 release notes](https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.1.0) |

1. Install the standalone PICO Emulator (Windows or macOS) with PICO's official setup guide, and turn on its webcam
   hand simulation.
2. Download `Worldsmith.apk` from the [v0.1.0 release](https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.1.0).
3. Start the emulator, then install and launch with `pico-cli`:
   ```
   pico-cli app install Worldsmith.apk
   pico-cli app launch
   ```
   Or with adb, for the emulator or a headset in developer mode:
   ```
   adb install -r Worldsmith.apk
   adb shell monkey -p com.shubhamjh15.worldsmith 1
   ```

The release APK runs in Showcase mode: three finished worlds are bundled, and villagers think with the offline
village brain. No network, account or API key is needed, and every take plays the same way. The three seed cards
and the quill all open these offline worlds: with no relay configured, a sentence you type with the quill opens one
of the Showcase worlds instead of a new one.

### What to try (about 3 minutes)

| Step | Do this | You should see |
| --- | --- | --- |
| 1 | Look at the table in front of you | An open atlas with a blank page and three seed cards |
| 2 | Pinch the first seed card, "A fishing village built on the slopes of a sleeping volcano" | The sentence writes itself in ink, the ink bleeds into a coastline, the island folds up in three layers, houses unfold one by one, villagers stand up and the first one waves at you. With sound on, each house pops from where it stands and a chime plays at the wave |
| 3 | Pinch a villager | Three whisper cards float above them. Pick one: they speak, act on it, and it goes into the chronicle |
| 4 | Pinch and hold a villager, then pinch a building | The villager's current thought in italics; a card naming the building and who lives there |
| 5 | Hold your palm face down over the island for about a second | Rain falls where your hand is, with the sound of rain on paper; the villagers react. Palm up brings sunlight |
| 6 | Look straight at one villager and keep looking | After a moment they stop, turn and lean back to look up at you. Keep looking for about 4 seconds and the village notices the giant's stare; look away and they go back to work |
| 7 | Pinch with both hands and pull them wide apart, twice | Time jumps forward. From day 2 the village leaves the book: a paper bridge grows to a new plateau with a tiny porter walking it, then a rope lowers to the real floor, and each new outpost unfolds with a red pennant and its name. See "Reaching day 2" below |
| 8 | Do the same deed three times (for example rain) | The village writes a belief about you into the chronicle: "It is written: the giant's lowered hand brings rain." |
| 9 | Pinch the atlas | The chronicle opens on the newest page: the village's history by day, with your deeds in red ink. Swipe to turn pages, pinch again to close |
| 10 | Swipe across the book | A new blank page. Pick another card for a completely different world |

**Your real room:** on a headset with a room captured in PICO room setup, the village grows onto your real tables,
sofa and floor instead of the paper plateaus. In the emulator, or without a room scan, it uses paper plateaus that
rise beside the book, so the moment always plays.

**Reaching day 2:** a new world starts at 08:00 on day 1 and its clock runs at half an hour per real second, so day 2
arrives on its own after about 30 seconds of watching. Pulling your hands apart moves 24 hours per metre of stretch
(counted in steps of 3 cm), so about 70 cm of stretching in total gets there at once: two wide pulls of about 35 cm
each. With the mouse fallback, one scroll notch counts as 5 cm, about 1.2 hours.

Mouse fallback (Editor or emulator without a webcam): click = pinch, hold click = pinch and hold, hold R = rain
(Shift+R = sun), scroll = pull hands apart, N = swipe.

### Notes for judges

- **Why it works offline:** the AI runs behind the Worldsmith Relay so no key ships in the APK. Showcase worlds were
  checked by the same validator as live model output, with zero repairs allowed, so they are exactly what a live
  world looks like.
- **Live mode:** a world from your own sentence needs a deployed relay ([RELAY.md](RELAY.md)). The relay is ready to
  deploy but not deployed for this release. Showcase mode exercises every system except the network call.
- **Hands only:** the app uses hand tracking (pinch, palm, two-hand stretch, swipe). There is no controller input
  yet; a controller fallback is planned.

### Troubleshooting

| Problem | Try this |
| --- | --- |
| No hands seen | In the emulator, check that webcam hand simulation is on and the camera is allowed, sit in good light with a plain background, and hold both hands in view. On a headset, put the controllers down so hand tracking takes over. In the emulator without a webcam, use the mouse fallback above. |
| Black screen after launch | Give it a few seconds to load. If it stays black, quit the app and launch it again, then capture logcat (below). |
| Old build or odd behaviour | Reinstall over the old one: `adb uninstall com.shubhamjh15.worldsmith`, then install again as above. |
| See what the app reports | `adb logcat -s Unity` shows Unity's log; the app's own log lines start with `[Worldsmith]`. Filter for it with `adb logcat -s Unity \| grep Worldsmith` (macOS, Linux) or `adb logcat -s Unity \| findstr Worldsmith` (Windows). |
| Check the download | Compare the file's SHA-256 with the value in the [v0.1.0 release notes](https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.1.0): `certutil -hashfile Worldsmith.apk SHA256` (Windows) or `shasum -a 256 Worldsmith.apk` (macOS, Linux). |

## While building

| Layer | How | Where |
| --- | --- | --- |
| Relay (TypeScript) | `cd relay && npm ci && npm run typecheck && npm test` (Node 22.18+) | `relay/test/` |
| Showcase worlds | Validated by the same code that checks live AI output, with zero repairs allowed | `relay/test/showcase.test.ts` |
| Core (C#) | `dotnet test tools/core-tests` here and in CI, and the Unity Test Runner (EditMode) on the laptop | `unity/Assets/Worldsmith/Tests/EditMode/` |
| In-engine capture | A PlayMode test plays the demo in the real scene and records it (no passthrough) | `.github/workflows/capture.yml` |
| Emulator (not run yet) | `pico-cli` install, launch, 60 second stability capture, screenshots, logcat, perf trace each milestone | your laptop |

### Manual checklist before each release

- Cold start to first island in under 10 seconds in Showcase mode.
- All three Showcase worlds open, unfold and keep villagers moving for 5 minutes.
- Turn off the network mid-session: villagers keep acting (offline brain takes over).
- Relay returns an error or bad JSON: the island still appears from the Showcase fallback.
- Every event kind (storm, eruption, festival, drought, visitor, discovery) shows on camera.
- No error lines in logcat during a 60 second capture.
