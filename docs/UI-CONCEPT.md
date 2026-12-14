# Worldsmith UI concept

Worked out with a structured UI design process (competing concepts, a signature moment, a demo arc, a design system), adapted for a Unity spatial app: tokens live in a C# `DesignTokens` asset instead of CSS, type is TextMeshPro, and motion uses our own easing and spring code.

## 1. What it does, and who is in the room

**One line:** you write one sentence, and a living miniature world rises out of a book on your real table, full of AI villagers who live, talk and react to your hands.

**In the room:** PICO platform people plus judges from Unity and NVIDIA/Khronos. They will watch a 3 minute video and install the APK in the PICO Emulator. They have seen many floating panels and many chatbots. They reward correct, confident use of spatial space, real polish and AI that changes what you see and do.

## 2. Three competing concepts

### A. Glass (physical)
- **Metaphor:** the world lives inside a hand-blown glass globe you can pick up.
- **Palette:** cold clear glass, brass fittings, one warm amber accent for life inside.
- **Type:** Italiana for titles, Hanken Grotesk for labels.
- **Signature moment:** shake the globe and a storm rolls through the village inside it; villagers run for cover and talk about it afterwards.
- **Weakness:** shaking is unreliable with webcam hand simulation in the emulator, and glass refraction is expensive on a standalone headset.

### B. Folio (world)
- **Metaphor:** an old atlas lies open on your table. Worlds are written in ink and rise from the page as paper pop-ups.
- **Palette:** warm paper `#F2EBDD`, iron-gall ink `#1F1B24`, faded wash colors per world, one vermilion accent `#E0472B` (wax seal, active state, the ink of a new world).
- **Type:** Fraunces (soft, high optical size) for titles and the chronicle, Hanken Grotesk for small labels.
- **Signature moment:** your sentence writes itself across the page in ink, the ink lines bleed and pool into coastlines, and the island folds up off the paper with a crisp paper sound while houses unfold one after another.
- **Strength:** paper unifies every asset, including AI-generated ones, under one material. The book is also the menu, the loading state and the history log.

### C. Words become land (typographic)
- **Metaphor:** the seed sentence is the world. Huge letters fall onto your table and become terrain: the "v" of volcano is a mountain, the "o"s are wells.
- **Palette:** one ink color on bone white.
- **Type:** Big Shoulders Display at huge sizes.
- **Signature moment:** letters fall, kern into place, then morph into landforms.
- **Weakness:** striking for 10 seconds, but the world that follows has no visual language of its own.

## 3. The pick: Folio

Folio is the only concept that tells the whole product story with one object: the book is where you write the seed, where the AI shows it is thinking (ink writing itself), where the world lives (the pop-up) and where its history is kept (the chronicle pages). It could not be pasted onto another app. It also solves our biggest risk, a mismatched "AI slop" look from generated 3D models, because every model is restyled into folded, lit paper.

We keep the best of C inside it: the seed sentence is the first thing that physically appears, in ink.

## 4. The signature moment

**"Ink to island," about 9 seconds, repeatable on demand.**

1. You pinch the quill and write, or tap a seed card. Your sentence appears on the left page in handwriting-style ink, letter by letter.
2. The ink bleeds outward across the right page, drawing coastlines and rivers while the director plans the world.
3. A soft paper creak. The island folds up off the page in layers (rock, then grass, then paths), with springy overshoot.
4. Buildings unfold one after another, leader first, followers staggered 90 ms. Generated hero models arrive inside a pencil-sketch lattice that "inks in" when ready.
5. Villagers stand up like cut-outs, shake once and start walking. The first one turns and waves at you.

## 5. Demo arc (4 beats)

1. **Hook, first 5 seconds:** a closed book on a real table. A hand opens it and a whole village rises.
2. **Problem:** AI makes text and images, but rarely a world that lives with you.
3. **Magic moment:** the villagers notice the player. Rain from your hand ruins the harvest, they argue, the chronicle writes it down, and the next day they build a granary.
4. **Result:** turn the page and write a different sentence. A completely different world rises.

## 6. Design system (spatial version)

### Color roles
| Role | Value | Used for |
| --- | --- | --- |
| `paper` | `#F2EBDD` | page, pop-up base |
| `paperShade` | `#D9CDB4` | folds, shadows on paper |
| `ink` | `#1F1B24` | text, outlines, the seed sentence |
| `inkDim` | `#5C5466` | secondary text |
| `accent` | `#E0472B` | wax seal, active state, the new-world ink, under 5% of pixels |
| `night` | `#18202E` | night sky dome over the island |
| `glow` | `#FFC870` | lanterns shining through paper at night |
| `ok` / `danger` | `#4F7A4A` / `#B3261E` | rare system states |

Each world adds five wash colors from the director, applied as watercolor tints on paper, never as flat saturated fills.

### Type
- **Fraunces** (display and chronicle), optical size high, soft axis on, tracking -2%.
- **Hanken Grotesk** (labels), uppercase, +8% tracking, used sparingly.
- Both are open source (OFL) and bundled as TextMeshPro SDF assets.
- In world, text sits on paper, never floating on nothing. Minimum readable size is 1.2 degrees of visual angle.

### Shape and depth
- One shape language: folded paper with crisp edges. No rounded glass panels.
- One light logic: a warm key light from the window side of the book, plus the in-world sun.
- Paper gets subtle translucency, so light glows through it at night.

## 7. Motion system

Implemented in `Worldsmith.Core.Design` (pure C#, unit tested).

- **Easing:** ease-out `cubic-bezier(.16,1,.3,1)` for entrances, ease-in-out `cubic-bezier(.76,0,.24,1)` for page turns.
- **Durations:** micro 0.2 s, hover 0.35 s, page turn 0.55 s, signature sequence 9 s. Exits run 0.6× entrances.
- **Springs:** stiffness 300, damping 30 for UI; stiffness 180, damping 14 for paper pop-ups (playful overshoot).
- **Motion verbs, only these three:** *ink-in* (strokes draw on), *unfold* (paper rises with overshoot), *settle* (a small bounce and paper sound).
- **Choreography:** one leader per moment; followers stagger 90 ms for buildings and 40 ms for letters. At most three independent motions at once.
- **Damping:** always frame-rate independent, `Damp(current, target, lambda, dt)` with dt capped at 0.1 s.
- **Comfort (the reduced-motion equivalent):** the island never moves relative to the room on its own; a comfort setting replaces long sequences with short crossfades.

## 8. States are designed, not afterthoughts

| State | Design |
| --- | --- |
| **Empty** | A blank page with one line in faint pencil: "Write the first line of a world…" |
| **Loading** | Ink writing itself and bleeding into coastlines. Always at least 0.4 s, never a spinner. |
| **Generating a model** | A pencil-sketch lattice where the building will stand, slowly shading in. |
| **Error** | The ink blots, the page curls gently and the book offers "Try another sentence" or a ready-made world. Never a blank scene. |
| **Offline** | The book opens on the Showcase worlds tab, which needs no network. |
| **Success** | The wax seal stamps the page with the world's title. |

## 9. Never break live

- Showcase mode (built): three finished worlds and an offline village brain bundled in the APK, used whenever no relay is set or the relay is unreachable.
- Planned, not built: two days of recorded village turns played back in Showcase mode, and a hidden demo toggle.
- Every network call has a timeout and a designed fallback state.
- Planned, not built: generated hero models cached on device after the first load (the app doesn't load generated models yet).

## 10. Self-review (score 0 to 10 before every milestone; under 7 gets fixed)

1. Could this UI belong to another app?
2. Would a judge lean forward in the first 5 seconds of the video?
3. Is "ink to island" smooth, meaningful and repeatable?
4. Type and color: no banned fonts, one accent, contrast measured on paper?
5. One idea per moment, with breathing room?
6. Motion choreographed with a leader, using only our three verbs?
7. Loading, empty, error, offline and success states all designed?
8. Slop scan: any glow on everything, purple gradients, floating glass cards, emoji icons, fake numbers or "AI-powered" copy?

Then a removal pass: every decorative element must name its job, or it goes.
