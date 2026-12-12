# Testing Worldsmith

This file has two parts: how judges install and run the app, and how we test it while building.
The judge steps are filled in for real once the first APK release exists.

## For judges

1. Install the standalone PICO Emulator (Windows or macOS) as described in PICO's setup guide.
2. Download `Worldsmith.apk` from the latest GitHub release of this repo.
3. Start the emulator, then install and launch:
   ```
   pico-cli app install Worldsmith.apk
   pico-cli app launch
   ```
4. The atlas opens on a blank page. Pinch one of the three Showcase cards. They are bundled in the APK and need
   no network and no API keys.
5. Hand input uses the emulator's webcam hand simulation. All controls are listed in [SETUP.md](SETUP.md#controls); a mouse works too.

A live world from your own sentence needs the Worldsmith Relay, which holds the API keys.
Showcase mode exercises every system except the network call.

## While building

| Layer | How | Where |
| --- | --- | --- |
| Relay (TypeScript) | `cd relay && npm test` (Node 22.18+, no dependencies) | `relay/test/` |
| Showcase worlds | Validated by the same code that checks live AI output, with zero repairs allowed | `relay/test/showcase.test.ts` |
| Core (C#) | `dotnet test tools/core-tests` here and in CI, and the Unity Test Runner (EditMode) on the laptop | `unity/Assets/Worldsmith/Tests/EditMode/` |
| Emulator | `pico-cli` install, launch, 60 second stability capture, screenshots, logcat, perf trace each milestone | your laptop |

### Manual checklist before each release

- Cold start to first island in under 10 seconds in Showcase mode.
- All three Showcase worlds open, unfold and keep villagers moving for 5 minutes.
- Turn off the network mid-session: villagers keep acting (offline brain takes over).
- Relay returns an error or bad JSON: the island still appears from the Showcase fallback.
- Every event kind (storm, eruption, festival, drought, visitor, discovery) shows on camera.
- No error lines in logcat during a 60 second capture.
