# Worldsmith {{VERSION}}

The judges' build for Build with AI: PICO Space Program (Unity track).

## Install in the PICO Emulator
```
adb install -r Worldsmith.apk
adb shell monkey -p com.shubhamjh15.worldsmith 1
```
Or `pico-cli app install Worldsmith.apk`, then open Worldsmith from the emulator's app library. If an older build is
installed, `adb uninstall com.shubhamjh15.worldsmith` first.

Then follow [docs/TESTING.md at {{VERSION}}](https://github.com/shubhamjh15/worldsmith-pico/blob/{{VERSION}}/docs/TESTING.md).

This build runs in Showcase mode: three worlds are bundled and the villagers use the offline brain, so it needs no
network, account or API key. It ships with no relay address, so no AI model runs inside it. It is an arm64 build for
the PICO headset, package `com.shubhamjh15.worldsmith`.

## Status
Built and tested in the cloud: Core and relay tests pass, the APK builds from a clean checkout, and the real scene
plays in a recorded in-engine run. Not yet run in the PICO Emulator or on a headset: passthrough, hands, controllers,
eye tracking and the room scan are untested on PICO.

## New since v0.2.0
- Passthrough is turned on from code at launch, on every resume and after the system menu, and the log says so.
- Controllers and hands are both declared to PICO OS (v0.2.0 declared hands only), so the controller fallback can
  reach the app.
- Eye tracking is on for gaze, with head direction as the fallback; watched villagers stop and look back.
- The app asks for the spatial-data and eye-tracking permissions at launch, before reading the room.
- 90 Hz where the headset offers it. Hand poses are read in tracking space.
- The village turn can no longer stall, and pausing holds the village still.
- The mouse stand-in is left out of the headset build. The PICO SDK is pinned to an exact commit (6.3.2).
- Version 0.3.0, version code 3.

- Built from commit {{COMMIT}}
- `Worldsmith.apk` SHA-256: `{{SHA256}}`
