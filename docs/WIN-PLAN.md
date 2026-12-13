# Win plan

Written Dec 13, 2026 after researching the competition and auditing the project. Deadline: **Feb 1, 2027**.

## What we are competing for

| Prize | Amount | Why Worldsmith can win it |
| --- | --- | --- |
| Unity track, 1st / runner-up / 8 honourable mentions | $5,000 / $2,000 / $1,000 | The main target |
| Best Use of Frontier Models | $1,500 (runner-up $1,000) | Claude designs each world and runs every villager's mind, live |
| Best Use of Agentic Workflow | $1,500 (runner-up $1,000) | Built end to end by Claude Code with the PICO CLI, logged in docs/AI_WORKFLOW.md |
| Finalist (top 20) | Live demo in San Jose, Feb 2027 | The signature moments are built to be shown live |

Judging: innovation and creativity (25%), spatial experience design, technical implementation, polish and presentation.
Mission Control badges (Pilot 140, Captain 250, Commander 600) unlock perks such as Claude and Tripo credits.

## The pitch, sharpened

**A living world that escapes the book and settles your room.** You write one sentence. A paper village rises from an
atlas on your real table, full of AI villagers with memories. Then they leave the book: they fold a bridge to the next
surface, lower a rope to your floor and found outposts on your real furniture, using PICO's scene understanding. They
watch what your hands do, argue about it, and write a scripture about you.

Why it wins innovation: AI agents living in the judge's *actual* room is something nobody else will show. Why it wins
spatial design: it is built around the table, the floor and the player's hands, not a floating panel.

## Audit (Dec 13)

| # | Finding | Severity | Fix |
| --- | --- | --- | --- |
| 1 | No fonts bundled; TextMeshPro would fall back or show nothing | Critical | Bundle Fraunces + Hanken Grotesk (OFL), generate SDF assets in an editor step |
| 2 | No paper material: buildings are cubes, villagers capsules, default lit material | Critical | Paper shader (fibre, two-band toon light, ink edges, translucency at night) and folded-paper meshes |
| 3 | Tripo hero models are routed by the relay but never loaded in the app | High | glTF loader with the pencil-lattice reveal, cached on device |
| 4 | Relay not deployed, so only Showcase mode runs | High | Deploy to Cloudflare Workers (needs the owner's Cloudflare account and Anthropic key) |
| 5 | Never compiled in Unity | Critical | First compile and EditMode run on the laptop (in progress) |

## Build order

1. **Baseline (Dec 13–14):** compile, EditMode tests, scene, APK, emulator 60 s run, push. Earns "Project started".
2. **Room escape (done in Core, wiring in progress):** RoomMap, ExpansionPlanner, Faith (93 Core tests); RoomSense reads
   PICO scene anchors with a paper-plateau fallback; ExpansionView draws bridges, ropes, ladders and outposts.
3. **Look (Dec 15–22):** paper shader, folded-paper buildings, cut-out villagers with ink outlines, the two fonts.
4. **Live AI (Dec 22–Jan 4):** deploy the relay; voice or keyboard seeds; villagers reference the room and the faith.
5. **Hero models (Jan 5–10):** Tripo models restyled to paper, inked in through a lattice.
6. **Share (Jan 10–15):** a "postcard" gesture that saves a framed capture of your room's civilisation.
7. **Harden (Jan 16–24):** 60 s stability runs per milestone, frame rate, every state designed, bug bash, release APK.
8. **Story (Jan 25–31):** demo video, Devpost write-up, final AI workflow log.

Every feature ships with an offline fallback, so the judge path never depends on the network or a room scan.
