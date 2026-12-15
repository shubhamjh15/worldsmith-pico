# Worldsmith {{VERSION}}

The judges' build for Build with AI: PICO Space Program (Unity track).

## Install in the PICO Emulator
```
pico-cli app install Worldsmith.apk
pico-cli app launch
```
Or with adb: `adb install -r Worldsmith.apk`, then `adb shell monkey -p com.shubhamjh15.worldsmith 1`.

Then follow [docs/TESTING.md at {{VERSION}}](https://github.com/shubhamjh15/worldsmith-pico/blob/{{VERSION}}/docs/TESTING.md).

This build runs in Showcase mode: three worlds are bundled and the villagers use the offline brain, so it needs no
network, account or API key. It is an arm64 build for the PICO headset, package `com.shubhamjh15.worldsmith`.

## Status
Built and tested in the cloud: Core and relay tests pass, the APK builds from a clean checkout, and the real scene
plays in a recorded in-engine run. Not yet run end to end in the PICO Emulator or on a headset.

## New since v0.1.0
- The island fits the right page and rises off it on paper struts; colours come from each world's own palette.
- Villagers act on whispers (help, mischief, wonder), finish goals, react to rain where it fell, and remember it.
- Safer hands: a still pinch counts as a tap, villager taps are forgiving, and a new page needs two presses.
- Controller fallback, hover outlines, a pointer ring, page turns and paper sounds.
- Foveated rendering on, mixed reality capture off, lighter shadows and budgeted building.

- Built from commit {{COMMIT}}
- `Worldsmith.apk` SHA-256: `{{SHA256}}`
