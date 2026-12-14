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

- Built from commit {{COMMIT}}
- `Worldsmith.apk` SHA-256: `{{SHA256}}`
