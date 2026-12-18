# Setting up Worldsmith on your laptop

The parts of Worldsmith that don't need a headset (the relay, the simulation, the creation timeline,
the chronicle, gesture meanings) are written and tested in CI. The Unity project settings, the PICO SDK
packages and the APK can only be made on a Windows or macOS machine with Unity and the PICO Emulator,
so this is the one stretch that happens on your laptop. It takes two prompts.

## Step 1: the official PICO setup (about an hour, mostly downloads)

1. Open Claude Code on your laptop.
2. Paste the official setup prompt from the Devpost Resources page. It points the agent at
   `https://picospaceprogram.com/setup/unity.md` (revision 2026-10-08).
3. When it asks, choose a folder such as `D:\SpaceProgram` and **XR Mode** (the recommended option).
4. Things only you can do, and the agent will stop and ask for each:
   - sign in to Unity and accept the Unity, PICO and Android terms;
   - allow camera access for the emulator's webcam hand tracking;
   - hold your hands in front of the webcam when it asks.
5. The guide's own last check is its sample Cup Toss game running in the PICO Emulator. Cup Toss is PICO's
   sample, not part of this repo. With pico-cli 1.0.0 that check can stop at the emulator version-label bug
   described below; the rest of the toolchain is installed by then.

What it installs: Unity 6.6 (6000.6.x) with Android Build Support, `pico-cli`, the Unity CLI, the
PICO OS 6 Unity SDK (`com.bytedance.pico.xr`) and the standalone PICO Emulator.

A note on the Unity version. Worldsmith is built and tested on the Unity 6.6 that the setup installs (6000.6.12f1 in CI).
On Dec 17 a PICO engineer said in the PICO developer Discord that Unity 6.3 LTS is the version PICO's QA has tested
across every mode of the PICO Unity SDK, and that 6.7 isn't supported yet. So if the SDK misbehaves on 6.6, 6.3 LTS
is the fallback to try. Worldsmith hasn't been built on 6.3, so treat that route as untested.

## Step 2: turn the repo into the Worldsmith app

In the same Claude Code chat, paste the prompt below. It reuses everything Step 1 installed.

```text
Clone https://github.com/shubhamjh15/worldsmith-pico into the SpaceProgram folder you set up.

Make unity/ inside that clone a Unity 6.6 project in XR Mode, the same way the setup made the Cup Toss sample:
use the official PICOXR template, the same PICO OS 6 SDK packages, XR Interaction Toolkit,
Input System and XR Hands, passthrough on, hands only. Keep everything already in unity/Assets
(Worldsmith/ and StreamingAssets/Showcase/) exactly as it is.

Then:
1. Fix any compile errors without changing behaviour, and run the EditMode tests in
   unity/Assets/Worldsmith/Tests (they must all pass).
2. Create Assets/Scenes/Worldsmith.unity: the XR Origin rig from the template with passthrough,
   a directional light, and an empty object named Worldsmith with the WorldsmithBootstrap
   component, placed about 0.75 m in front of the player at table height (about 0.8 m).
   Assign the XR Origin to its xrOrigin field and the light to sun. Make it the only scene in
   Build Settings.
3. Build the APK, install it on the emulator with pico-cli, launch it and watch it for 60 seconds.
   Pick the first Showcase card ("A fishing village built on the slopes of a sleeping volcano") and check
   the island rises from the book and the villagers walk.
4. Commit ProjectSettings/, Packages/ (manifest and lock file) and the new scene with a clear
   message, and push to main. Do not commit Library/, Temp/, Builds/ or the APK.
5. Tell me what worked, what didn't, and paste any errors.
```

## Step 3: publish the judges' APK (when the app is ready)

```powershell
powershell -ExecutionPolicy Bypass -File tools/release.ps1 -Apk unity/Builds/Worldsmith.apk -Version v0.3.0
```

The current judges' build, [v0.2.0](https://github.com/shubhamjh15/worldsmith-pico/releases/tag/v0.2.0), is already
published (by the cloud build below), so a later build needs a new tag such as `v0.3.0`. The script tags the commit, uploads `Worldsmith.apk` as a GitHub release with install notes and the file's SHA-256, and
refuses to overwrite an existing release (the rules say the submitted release must not change). Needs the GitHub
CLI signed in to your account.

## Known issue: pico-cli 1.0.0 emulator version label

What happened on the laptop on Dec 13, 2026, in order:

1. An early Worldsmith build launched in the PICO Emulator. Its screenshots showed three problems: every
   TextMeshPro text threw a NullReferenceException because the template lacks TMP Essential Resources, the open
   cover lay over the left page, and the seed cards were stacked in one spot. All three were fixed (commits
   `a7fc750` and `63c1085`), and the book is now placed in view at launch (`d9b2c36`).
2. After that, pico-cli 1.0.0 would no longer start the emulator: the PICO Emulator 6.3.1 bundle labels its own
   version 6.3.0 in one file and 6.3.1 in another, so `pico-cli emulator start` can't match the bundle.

So no build after those fixes has run in the emulator, and none has run on a headset.
What to check: whether a newer pico-cli or emulator bundle fixes the label, or whether PICO's setup guide gives
another way to start the emulator.

This is separate from the other setup fix on that day: the laptop's local `uv` was older than the PICO knowledge
service needs and was updated. The PICO service itself was fine.

## Controls

Hands, the PICO controllers and, in the Unity Editor only, the mouse and keyboard all drive the same gestures. The
full table is in [TESTING.md](TESTING.md#gestures). In the Editor: click = pinch, hold click = pinch and hold, hold R
= rain (Shift+R = sun), scroll = pull hands apart, N = swipe.

## Building the APKs in the cloud (no laptop)

`.github/workflows/apk.yml` builds `Worldsmith.apk` and Pocket Orbit's `PocketOrbit.apk` on GitHub Actions
with GameCI's Unity builder (Unity 6000.6.12f1, Android), using each app's own build script, so both APKs
are arm64 builds for the headset. Unity 6.6 removed the x86_64 Android target, so the PICO Emulator runs
the same arm64 APK; the Dec 17 emulator runs used one. The APKs appear as downloads on the run's page.

It needs a Unity Personal licence as three repository secrets (Settings > Secrets and variables > Actions):
`UNITY_LICENSE` (the whole text of `C:\ProgramData\Unity\Unity_lic.ulf` from a PC signed in to Unity Hub),
`UNITY_EMAIL` and `UNITY_PASSWORD`. Until they exist, pushes skip the build. Run it by hand from the Actions
tab, and fill in a new tag such as `v0.3.0` to also publish `Worldsmith.apk` as a GitHub release.
