# Worldsmith design direction

> **Superseded by [UI-CONCEPT.md](UI-CONCEPT.md); kept for history.** The gestures, look and onboarding that shipped
> are described in UI-CONCEPT.md and [TESTING.md](TESTING.md). Some ideas below (Tripo hero models, a music bed)
> were not built. The ribbon bookmark was built as two ribbons, "New page" and "Chronicle", rather than a time
> scrubber.
>
> The visual concept is **Folio**: worlds are written in ink in an open atlas on your table and rise from the page as paper pop-ups. See [UI-CONCEPT.md](UI-CONCEPT.md) for the full concept, tokens, motion and states. Where the two differ, UI-CONCEPT.md wins.

The goal is a piece that feels hand-crafted and confident, like an award site turned into a place you can hold. Generic AI output is the enemy, so every system below exists to give the world one coherent voice.

## Pillars

1. **Tiny, alive, yours.** The island is the size of a dinner plate. Everything on it moves a little: smoke, water, flags, villagers. Nothing is ever static.
2. **The player is a gentle giant.** Interactions are tactile and slow: pinch, cup, sprinkle, nudge. No laser pointers on the island itself.
3. **One art direction, no exceptions.** Generated models are restyled to the world's palette before they appear, so AI assets never look pasted in.
4. **Quiet UI.** Interface lives in the world: a ribbon bookmark for time, seed cards tucked in the book, the chronicle written on its pages. No flat floating panels except the onboarding title.

## Look

- **Shading:** stylized toon lighting with a soft rim light, two-band shadows and a warm key light that follows the in-world sun. Hand-painted gradient ramps per biome.
- **Palette:** five colors from the director, mapped to roles (ground, structure, accent, water, glow). A palette remap shader quantizes generated textures to these roles.
- **Island form:** a paper pop-up rising from the open atlas, with a soft contact shadow on the real table, so it reads as an object in the room.
- **Line work:** the island is drawn as well as cut, in the one iron-gall ink: a rim round every sheet and building, thin fold lines along wall corners, ridges and eaves, hachures down the landmark's shaded slopes, the same rim on every hand (never finer than the island's), and a coastline the pen traces round the island as it rises, which stays as a quiet rim. Lines are thin and darken with the night; none glows.
- **Light and time:** full day cycle. Night brings windows that glow, fireflies and a starfield dome over the island only.
- **Signature moment:** "ink to island". Your sentence writes itself in ink, bleeds into coastlines and folds up off the page into a village in about 9 seconds.

## Motion

- Every appearance eases with overshoot (spring, not linear). Buildings pop up from the ground with a squash and settle.
- Generated hero models arrive inside scaffolding: a wireframe lattice builds while Tripo works, then the model fades through the lattice.
- Villager emotes are readable at arm's length: bounce for joy, shiver for fear, little sparks for anger.

## Sound

- Spatial ambience from the island only (waves, birds, forge hammer), so turning your head finds it.
- A procedural music bed in the biome's mode that swells with events.
- Tiny voices: villagers speak in a warm gibberish synth with pitch per personality, subtitles in bubbles.

## Interactions (hands first, emulator safe)

| Gesture | Effect |
| --- | --- |
| Pinch a villager | Lift them gently; their thought appears above them |
| Pinch and drag the island rim | Rotate the island on the table |
| Open palm over the island, wiggle fingers | Rain |
| Point up and hold | Sunshine, time speeds up |
| Pull the ribbon bookmark | Scrub time forward |
| Tap a seed card | Start a new world |

Built: a controller fallback (point and trigger to pinch, grip for weather, both triggers to stretch time, B or Y
for a new page) that takes over whenever no hands are tracked, and a mouse fallback for the Unity Editor only. See
[TESTING.md](TESTING.md#gestures).

## Onboarding

1. A single seed card floats in front of you with the words "Hold out your hand."
2. Placing a hand under it drops the first world onto the nearest surface.
3. The island speaks its opening line, then the first villager waves and walks toward you.
4. Three soft hints appear in the world, one at a time, as you try things.
