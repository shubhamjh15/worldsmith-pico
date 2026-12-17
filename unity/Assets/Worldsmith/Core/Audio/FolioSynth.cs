// The sounds FolioAudio plays that PaperSynth doesn't make: a page turning, a new page's leaf sliding over, a soft
// wooden tick, a breathy whisper, small birds, the rainbow's shimmer, and the looping beds (paper-and-air ambience, the
// sea or wind round a coast, crickets). Made from numbers, with no engine, so every one of them can be checked outside
// Unity: each comes back finite and inside -1..1, whatever its maths does at the edges. A shape raised to a power is
// clamped at zero first (the sine of the float nearest pi is a hair below zero, and a negative number to the power 1.6
// is not a number: the page turn was silent NaN for five rounds because of it), and Normalize drops anything that isn't
// a number instead of letting one bad sample turn the whole clip into NaN.
using System;

namespace Worldsmith.Core.Audio
{
    public enum FolioSound { PageTurn, Tick, Whisper, Bird, Shimmer, Ambience, Sea, Wind, Crickets, Owl, LeafSlide }

    public static class FolioSynth
    {
        public const int SampleRate = PaperSynth.SampleRate;
        /// <summary>Beds lose everything under this (Hz): brown noise's sub-bass is rumble on headphones, not air.</summary>
        public const float BedHighPass = 80f;

        private const float Pi = (float)Math.PI;

        /// <summary>How many takes of each sound the app makes (seeds 1 to this), so repeats don't sound mechanical.</summary>
        public static int Takes(FolioSound sound)
        {
            switch (sound)
            {
                case FolioSound.PageTurn:
                case FolioSound.Tick:
                case FolioSound.Whisper: return 2;
                case FolioSound.Bird: return 3;
                case FolioSound.Owl: return 2;
                case FolioSound.LeafSlide: return 2;
                case FolioSound.Ambience:
                case FolioSound.Sea:
                case FolioSound.Wind:
                case FolioSound.Crickets: return BedSides; // the left and the right
                default: return 1;
            }
        }

        /// <summary>
        /// Each bed is made twice, one for the left and one for the right (side 0 and 1): the same sound from other
        /// noise, so the two sides don't move together and the bed is wide rather than a mono point between the ears.
        /// For Make, seed 1 is the left and seed 2 the right.
        /// </summary>
        public const int BedSides = 2;

        private static int Side(int seed) => seed == 2 ? 1 : 0;

        /// <summary>The noise seed of a bed's side: the bed's own seed for the left (0), another for the right (1).</summary>
        public static int SideSeed(int seed, int side) => side == 1 ? seed * 31 + 1013 : seed;

        /// <summary>Whether the sound is a looping bed (it loops without a seam) rather than a one-shot (it fades to silence).</summary>
        public static bool IsBed(FolioSound sound) =>
            sound == FolioSound.Ambience || sound == FolioSound.Sea || sound == FolioSound.Wind || sound == FolioSound.Crickets;

        /// <summary>Mono samples at SampleRate, every one finite and inside -1..1. Same seed, same sound.</summary>
        public static float[] Make(FolioSound sound, int seed = 1)
        {
            switch (sound)
            {
                case FolioSound.PageTurn: return PageTurn(seed);
                case FolioSound.Tick: return Tick(seed);
                case FolioSound.Whisper: return Whisper(seed);
                case FolioSound.Bird: return Bird(seed);
                case FolioSound.Shimmer: return Shimmer();
                case FolioSound.Ambience: return Ambience(Side(seed));
                case FolioSound.Sea: return Shore(sea: true, Side(seed));
                case FolioSound.Wind: return Shore(sea: false, Side(seed));
                case FolioSound.Crickets: return Crickets(Side(seed));
                case FolioSound.Owl: return Owl(seed);
                case FolioSound.LeafSlide: return LeafSlide(seed);
                default: throw new ArgumentOutOfRangeException(nameof(sound));
            }
        }

        /// <summary>
        /// A page turning, 0.5 s: band-limited noise (paper) that swells and fades, with grainy crackle
        /// as the sheet bends, and a low soft flap as it lands.
        /// </summary>
        public static float[] PageTurn(int seed)
        {
            var rate = SampleRate;
            var n = (int)(0.5f * rate);
            var s = new float[n];
            var rng = new Random(seed * 104729 + 17);
            float hpState = 0f, hpPrev = 0f, lp = 0f;
            var hpA = Exp(-2f * Pi * 600f / rate);        // high-pass around 600 Hz
            var lpA = 1f - Exp(-2f * Pi * 5200f / rate);  // low-pass around 5 kHz
            var landAt = 0.78f;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / n;
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // One-pole high-pass then low-pass: a soft band of noise, no hiss, no rumble.
                hpState = hpA * (hpState + white - hpPrev);
                hpPrev = white;
                lp += lpA * (hpState - lp);
                // The swell's base is clamped at zero: past 90% of the clip it is sin(pi), which in floats is just under 0.
                var swell = Pow(Math.Max(0f, Sin(Pi * Clamp01(t / 0.9f))), 1.6f);
                var crackle = rng.NextDouble() < 0.04 ? 1.8f : 1f;
                var rustle = lp * swell * crackle;
                // The flap: a short low thump where the page lands.
                var since = (t - landAt) * 0.5f;
                var flap = since > 0f ? Sin(2f * Pi * 110f * since) * Exp(-since / 0.03f) * 0.5f : 0f;
                s[i] = rustle + flap;
            }
            Fade(s, rate, 0.004f, 0.03f);
            Normalize(s, 0.6f);
            return s;
        }

        /// <summary>How long a new page's leaf takes to slide over (BookView.NewPageTurnSeconds), seconds.</summary>
        public const float LeafSlideTurnSeconds = 0.4f;

        /// <summary>The leaf slide's whole length, seconds: the turn and a short hush after it.</summary>
        public const float LeafSlideSeconds = 0.5f;

        /// <summary>The leaf slide's top, Hz: rolled off above it, so it is a soft hush of paper on paper, not a hiss.</summary>
        public const float LeafSlideTop = 2600f;

        /// <summary>
        /// A new page's leaf sliding over the spine, LeafSlideSeconds: a soft, low band of noise (about 250 Hz to
        /// LeafSlideTop) that swells and ebbs with the leaf's own speed as it eases over (in from silence, loudest
        /// mid-turn), with a slow, uneven grain like a sheet's fibres drawn across another, and a short hush after. No
        /// crackle and no flap: it lies under the page turn's rustle (PageTurn), quieter.
        /// </summary>
        public static float[] LeafSlide(int seed)
        {
            var rate = SampleRate;
            var n = (int)(LeafSlideSeconds * rate);
            var s = new float[n];
            var rng = new Random(seed * 48611 + 23);
            float hpState = 0f, hpPrev = 0f, lp = 0f, grain = 0f;
            var hpA = Exp(-2f * Pi * 250f / rate);
            var lpA = 1f - Exp(-2f * Pi * LeafSlideTop / rate);
            var grainA = 1f - Exp(-2f * Pi * 18f / rate);   // the fibres: a slow wander of the level, 18 Hz and under
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / rate;
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                hpState = hpA * (hpState + white - hpPrev);
                hpPrev = white;
                lp += lpA * (hpState - lp);
                grain += grainA * ((float)(rng.NextDouble() * 2.0 - 1.0) - grain);
                // The leaf's speed as it eases in and out over the turn, clamped at zero before the power; after it, a hush.
                var x = Clamp01(t / LeafSlideTurnSeconds);
                var speed = Pow(Math.Max(0f, 4f * x * (1f - x)), 1.5f);
                var after = t > LeafSlideTurnSeconds ? 0.12f * Exp(-(t - LeafSlideTurnSeconds) / 0.03f) : 0f;
                s[i] = lp * (speed + after) * Math.Max(0.2f, 1f + 6f * grain);
            }
            LowPass(s, rate, LeafSlideTop);
            Fade(s, rate, 0.01f, 0.04f);
            Normalize(s, 0.5f);
            return s;
        }

        /// <summary>
        /// The tick's top, Hz: above it the tick is rolled off at 24 dB an octave, so a card press is wood, not a snap. 5 kHz:
        /// round 9's film still had the seed card's press at -8.6 dBFS above 4 kHz with a 6 kHz top; this takes about 4 dB
        /// more off at 6 kHz and leaves the two resonances (under 3.2 kHz) all but untouched.
        /// </summary>
        public const float TickTop = 5000f;

        /// <summary>
        /// A soft wooden tick, 70 ms: two quickly damped resonances and a soft breath of noise at the start (a raised-cosine
        /// swell over 2.5 ms, never a bare click), rolled off above TickTop (two two-pole low-passes), the whole swelling in
        /// over TickAttackSeconds.
        /// </summary>
        public static float[] Tick(int seed)
        {
            var rate = SampleRate;
            var n = (int)(0.07f * rate);
            var s = new float[n];
            var rng = new Random(seed * 7907 + 3);
            var f1 = 1750f + 60f * seed;
            var f2 = 2900f + 90f * seed;
            const float clickSeconds = 0.0025f;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / rate;
                var body = Sin(2f * Pi * f1 * t) * Exp(-t / 0.009f)
                         + 0.45f * Sin(2f * Pi * f2 * t) * Exp(-t / 0.005f);
                var click = t < clickSeconds ? (float)(rng.NextDouble() * 2.0 - 1.0) * Sin(Pi * t / clickSeconds) * 0.3f : 0f;
                s[i] = body + click;
            }
            LowPass(s, rate, TickTop);
            LowPass(s, rate, TickTop);
            // The whole tick swells in over TickAttackSeconds on a raised cosine: round 14 (A4) still had the card fan's and
            // the ribbon pinch's ticks as the film's highest peaks above 4 kHz, from a body struck at full level on its first
            // sample.
            Swell(s, rate, TickAttackSeconds);
            Fade(s, rate, 0f, 0.01f);
            Normalize(s, TickPeak);
            return s;
        }

        /// <summary>
        /// Swells the start in, in place, over <paramref name="seconds"/> on a raised cosine (0 on the first sample, half
        /// way at half the time, whole from the end of it), so a sound is never struck at full level on its first sample.
        /// </summary>
        public static void Swell(float[] s, int rate, float seconds)
        {
            if (s == null || rate <= 0) return;
            var swell = Math.Max(1, (int)(seconds * rate));
            for (var i = 0; i < swell && i < s.Length; i++) s[i] *= 0.5f - 0.5f * (float)Math.Cos(Math.PI * i / swell);
        }

        /// <summary>Seconds the tick swells in over (A4: about 2 ms, where it was struck in 0.8).</summary>
        public const float TickAttackSeconds = 0.002f;

        /// <summary>
        /// The tick's peak once made: 3 dB under round 14's 0.5 (A4). The softer attack alone takes little off its top
        /// band once the tick is normalised back to its peak, so it is lowered as well.
        /// </summary>
        public const float TickPeak = 0.354f;

        /// <summary>A two-pole (Butterworth) low-pass in place, from silence.</summary>
        public static void LowPass(float[] s, int rate, float cutoff)
        {
            if (s == null || s.Length == 0 || rate <= 0 || !(cutoff > 0f) || cutoff >= 0.49f * rate) return;
            double w = 2 * Math.PI * cutoff / rate, alpha = Math.Sin(w) / (2 * 0.70710678), cos = Math.Cos(w), a0 = 1 + alpha;
            double b0 = (1 - cos) / 2 / a0, b1 = (1 - cos) / a0, b2 = b0, a1 = -2 * cos / a0, a2 = (1 - alpha) / a0;
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (var i = 0; i < s.Length; i++)
            {
                double x = s[i];
                if (double.IsNaN(x) || double.IsInfinity(x)) x = 0;
                var y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                s[i] = (float)y;
            }
        }

        /// <summary>
        /// A whisper, 0.4 s: noise band-passed around 2 to 5 kHz (breath, no voice) under two soft swells,
        /// like a short word said under the breath. It plays as the whisper cards fan out, and swells in over
        /// WhisperSwellSeconds on a raised cosine to WhisperPeak.
        /// </summary>
        public static float[] Whisper(int seed)
        {
            var rate = SampleRate;
            var n = (int)(0.4f * rate);
            var s = new float[n];
            var rng = new Random(seed * 3571 + 11);
            float hpState = 0f, hpPrev = 0f, lp = 0f;
            var hpA = Exp(-2f * Pi * 1900f / rate);
            var lpA = 1f - Exp(-2f * Pi * (4600f + 300f * seed) / rate);
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / n;
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                hpState = hpA * (hpState + white - hpPrev);
                hpPrev = white;
                lp += lpA * (hpState - lp);
                // Two syllables: a longer one, then a shorter, quieter one (squared, so never below zero).
                var a = Math.Max(0f, Sin(Pi * Clamp01(t / 0.55f)));
                var b = t > 0.5f ? 0.6f * Math.Max(0f, Sin(Pi * Clamp01((t - 0.5f) / 0.45f))) : 0f;
                s[i] = lp * (a * a + b * b);
            }
            // Round 15 (A2, 0:30.8): the card fan's whisper was among the film's highest peaks above 4 kHz (-7.8 dBFS), its
            // breath starting on a straight 10 ms ramp. It swells in on a raised cosine now, and sits 3 dB lower.
            Swell(s, rate, WhisperSwellSeconds);
            Fade(s, rate, 0f, 0.04f);
            Normalize(s, WhisperPeak);
            return s;
        }

        /// <summary>Seconds the whisper swells in over, on a raised cosine: longer than a tick's TickAttackSeconds, as it is breath.</summary>
        public const float WhisperSwellSeconds = 0.01f;

        /// <summary>The whisper's peak once made: 3 dB under the 0.45 it had until round 15 (A2).</summary>
        public const float WhisperPeak = 0.318f;

        /// <summary>
        /// About eleven seconds (AmbienceSeconds, not a round number) of quiet room air with a paper hush: brown noise
        /// kept between 80 and 900 Hz (no sub-bass rumble), steady. It breathes when it plays (FolioAudio swells it with
        /// a PaperSynth.BedSwell whose period changes every breath): a swell baked into the loop came round on the
        /// loop's own period (round 7's film pulsed every 8.0 s). The end is crossfaded into the start, so the loop has no
        /// seam.
        /// </summary>
        /// <summary>The ambience loop's length, seconds.</summary>
        public const float AmbienceSeconds = 11.3f;

        public static float[] Ambience(int side = 0)
        {
            var rate = SampleRate;
            var n = (int)(AmbienceSeconds * rate);
            var overlap = rate / 2;
            var raw = new float[n + overlap];
            var rng = new Random(SideSeed(4241, side));
            float brown = 0f, lp = 0f, air = 0f;
            var lpA = 1f - Exp(-2f * Pi * 900f / rate);
            var airA = 1f - Exp(-2f * Pi * 3000f / rate);
            for (var i = 0; i < raw.Length; i++)
            {
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                brown = brown * 0.996f + white * 0.06f; // leaky integrator: brown noise that never drifts off
                lp += lpA * (brown - lp);
                air += airA * (white - air);
                raw[i] = lp + air * 0.04f;
            }
            var s = new float[n];
            for (var i = 0; i < n; i++)
            {
                var v = raw[i];
                if (i < overlap)
                {
                    // The tail past the loop point fades in over the head, so the end meets the start.
                    var k = (float)i / overlap;
                    v = v * k + raw[n + i] * (1f - k);
                }
                s[i] = v;
            }
            HighPassLoop(s, rate, BedHighPass);
            Normalize(s, 0.5f);
            return s;
        }

        /// <summary>
        /// A small bird, about 0.45 s: two or three quick whistled notes, each a sine that sweeps up (a chirp) under a
        /// short swell, with a breath of noise. Different takes have different note counts and pitches.
        /// </summary>
        public static float[] Bird(int seed)
        {
            var rate = SampleRate;
            var rng = new Random(seed * 6151 + 29);
            var notes = 2 + Math.Abs(seed) % 2;
            var note = 0.075f;
            var gap = 0.05f + 0.01f * seed;
            var n = Math.Max(1, (int)((notes * (note + gap) + 0.05f) * rate));
            var s = new float[n];
            var phase = 0.0;
            var baseHz = 3100f + 260f * seed;
            for (var k = 0; k < notes; k++)
            {
                var start = (int)(k * (note + gap) * rate);
                var len = (int)(note * (k == notes - 1 ? 1.4f : 1f) * rate);
                var from = baseHz * (k == notes - 1 ? 0.92f : 1f);
                var to = from * (k == notes - 1 ? 1.12f : 1.32f);
                for (var i = 0; i < len && start + i < n; i++)
                {
                    var t = (float)i / len;
                    var hz = Lerp(from, to, (float)Math.Sqrt(t));
                    phase += 2.0 * Math.PI * hz / rate;
                    var env = Sin(Pi * t);
                    env *= env;
                    var breath = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.04f;
                    s[start + i] += ((float)Math.Sin(phase) + breath) * env;
                }
            }
            Fade(s, rate, 0.002f, 0.02f);
            Normalize(s, 0.5f);
            return s;
        }

        /// <summary>
        /// A distant owl at night, about 1.6 s: a soft "hoo ... hoo-hoooo", each hoot a low sine (about 390 Hz) that
        /// leans up into its note and sags at its end, with a little warble, a breath of its second harmonic and a hush of
        /// low noise, every note swelling in rather than struck. Take 2 is a little lower and slower.
        /// </summary>
        public static float[] Owl(int seed)
        {
            var rate = SampleRate;
            var rng = new Random(seed * 7919 + 61);
            var low = Math.Abs(seed) % 2 == 0;
            var baseHz = low ? 360f : 392f;
            var slow = low ? 1.1f : 1f;
            // Each hoot: when it starts, how long it lasts, how loud, its pitch against the base.
            (float at, float len, float amp, float pitch)[] hoots =
            {
                (0.02f, 0.30f, 0.85f, 1f),
                (0.62f, 0.16f, 0.6f, 1.02f),
                (0.84f, 0.62f, 1f, 1f),
            };
            var n = (int)((hoots[2].at + hoots[2].len) * slow * rate + 0.08f * rate);
            var s = new float[n];
            float noise = 0f;
            var nA = Exp(-2f * Pi * 700f / rate);
            foreach (var h in hoots)
            {
                var start = (int)(h.at * slow * rate);
                var len = (int)(h.len * slow * rate);
                var phase = 0.0;
                for (var i = 0; i < len && start + i < n; i++)
                {
                    var t = (float)i / len;
                    // Leans up a little into the note, holds, and sags at the end.
                    var bend = 0.94f + 0.06f * Clamp01(t / 0.18f) - 0.05f * Clamp01((t - 0.7f) / 0.3f);
                    var warble = 1f + 0.006f * Sin(2f * Pi * 5.5f * i / rate);
                    var hz = baseHz * h.pitch * bend * warble;
                    phase += 2.0 * Math.PI * hz / rate;
                    // Swells in over its first fifth and dies away over its last third: never a struck onset.
                    var env = Sin(0.5f * Pi * Clamp01(t / 0.2f)) * Sin(0.5f * Pi * Clamp01((1f - t) / 0.35f));
                    env *= env;
                    var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                    noise = nA * noise + (1f - nA) * white;
                    var v = (float)Math.Sin(phase) + 0.18f * (float)Math.Sin(2.0 * phase) + 0.9f * noise;
                    s[start + i] += v * env * h.amp;
                }
            }
            LowPass(s, rate, 2400f);
            Fade(s, rate, 0.01f, 0.06f);
            Normalize(s, 0.5f);
            return s;
        }

        /// <summary>
        /// The rainbow's shimmer, 2.4 s: four soft bell notes rising a major arpeggio (C, E, G, C), each starting
        /// 0.14 s after the last and ringing on, over a faint high sparkle of noise that fades with them.
        /// </summary>
        public static float[] Shimmer()
        {
            var rate = SampleRate;
            var n = (int)(2.4f * rate);
            var s = new float[n];
            var rng = new Random(5113);
            float[] notes = { 1046.5f, 1318.5f, 1568f, 2093f };
            for (var k = 0; k < notes.Length; k++)
            {
                var start = (int)(k * 0.14f * rate);
                var amp = 1f - 0.12f * k;
                for (var i = start; i < n; i++)
                {
                    var t = (float)(i - start) / rate;
                    var attack = Clamp01(t / 0.006f);
                    var ring = Exp(-t / 0.55f);
                    var v = Sin(2f * Pi * notes[k] * t) + 0.3f * Sin(2f * Pi * notes[k] * 2.01f * t) * Exp(-t / 0.2f);
                    s[i] += v * amp * attack * ring;
                }
            }
            float hp = 0f, prev = 0f;
            var a = Exp(-2f * Pi * 6000f / rate);
            for (var i = 0; i < n; i++)
            {
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                hp = a * (hp + white - prev);
                prev = white;
                var t = (float)i / n;
                s[i] += hp * 0.12f * Sin(Pi * Math.Min(1f, t * 3f)) * (1f - t);
            }
            Fade(s, rate, 0.004f, 0.3f);
            Normalize(s, 0.5f);
            return s;
        }

        /// <summary>
        /// Sixteen seconds of shore: low-passed noise under slow swells, three waves washing in and drawing back
        /// (each with a brighter hiss as it breaks); or, without a sea, wind over sand or snow, a band of noise that
        /// gusts more slowly. Nothing under 80 Hz. Whole cycles and a crossfaded end, so the loop has no seam.
        /// </summary>
        public static float[] Shore(bool sea, int side = 0)
        {
            var rate = SampleRate;
            var n = 16 * rate;
            var overlap = rate;
            var raw = new float[n + overlap];
            var rng = new Random(SideSeed(sea ? 7307 : 7309, side));
            float low = 0f, hiss = 0f, hpState = 0f, hpPrev = 0f;
            var lowA = 1f - Exp(-2f * Pi * (sea ? 420f : 700f) / rate);
            var hissA = 1f - Exp(-2f * Pi * 4200f / rate);
            var hpA = Exp(-2f * Pi * (sea ? 60f : 240f) / rate);
            for (var i = 0; i < raw.Length; i++)
            {
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                hpState = hpA * (hpState + white - hpPrev);
                hpPrev = white;
                low += lowA * (hpState - low);
                hiss += hissA * (white - hiss);
                var phase = 2f * Pi * (i % n) / n;
                float v;
                if (sea)
                {
                    // Three waves: a swell that rises, breaks (a brighter hiss) and draws back.
                    var wave = 0.5f - 0.5f * (float)Math.Cos(phase * 3f);
                    var swell = 0.25f + 0.75f * wave * wave;
                    var breakHiss = Pow(Math.Max(0f, Sin(phase * 3f - 0.6f)), 6f);
                    v = low * swell + hiss * 0.18f * breakHiss;
                }
                else
                {
                    var gust = 0.45f + 0.3f * Sin(phase * 2f + 0.4f) + 0.2f * Sin(phase * 5f + 1.9f);
                    v = (low * 0.8f + hiss * 0.08f) * gust;
                }
                raw[i] = v;
            }
            var s = new float[n];
            for (var i = 0; i < n; i++)
            {
                var v = raw[i];
                if (i < overlap)
                {
                    var k = (float)i / overlap;
                    v = v * k + raw[n + i] * (1f - k);
                }
                s[i] = v;
            }
            HighPassLoop(s, rate, BedHighPass);
            Normalize(s, 0.5f);
            return s;
        }

        /// <summary>
        /// Four seconds of crickets: a few insects, each a high tone (4.2 to 5 kHz) trilled about 30 times a second in
        /// short bursts, at their own pace, so the chorus never lines up. No burst crosses the loop point, so it has no seam.
        /// </summary>
        public static float[] Crickets(int side = 0)
        {
            var rate = SampleRate;
            var n = 4 * rate;
            var s = new float[n];
            var rng = new Random(SideSeed(9029, side));
            for (var c = 0; c < 3; c++)
            {
                var hz = 4200f + 380f * c + (float)rng.NextDouble() * 120f;
                var trill = 28f + 4f * c;
                var period = 0.62f + 0.17f * c;          // a burst every this many seconds
                var burst = 0.22f + 0.05f * c;           // of this length
                var offset = (float)rng.NextDouble() * period;
                var amp = 1f - 0.25f * c;
                for (var i = 0; i < n; i++)
                {
                    var t = (float)i / rate;
                    var inBurst = Repeat(t + offset, period);
                    if (inBurst > burst || t < inBurst || t + (burst - inBurst) > 4f) continue; // no burst crosses the loop point
                    var shape = Math.Max(0f, Sin(Pi * inBurst / burst));
                    var pulse = Math.Max(0f, Sin(2f * Pi * trill * t));
                    s[i] += Sin(2f * Pi * hz * t) * pulse * pulse * shape * amp;
                }
            }
            Normalize(s, 0.4f);
            return s;
        }

        // ---- shared shaping ---------------------------------------------------------------------------------

        /// <summary>
        /// Fades the ends in place: a linear attack and release. A sample that isn't a number stays one (Normalize
        /// clears it), so a fade never hides a broken clip.
        /// </summary>
        public static void Fade(float[] s, int rate, float attackSeconds, float releaseSeconds)
        {
            if (s == null || s.Length == 0) return;
            var a = Math.Max(1, (int)(attackSeconds * rate));
            var r = Math.Max(1, (int)(releaseSeconds * rate));
            for (var i = 0; i < s.Length && i < a; i++) s[i] *= (float)i / a;
            for (var i = 0; i < r && i < s.Length; i++) s[s.Length - 1 - i] *= (float)i / r;
        }

        /// <summary>
        /// A looping bed's low end taken away, in place: two one-pole high-passes at the corner (12 dB an octave). Each
        /// is run once round the loop to settle before the pass that is kept, so the filter's state at the loop point
        /// is the one it would have coming round again, and the loop stays seamless.
        /// </summary>
        public static void HighPassLoop(float[] s, int rate, float corner)
        {
            if (s == null || s.Length < 2 || rate <= 0 || corner <= 0f) return;
            Repair(s);
            var a = Exp(-2f * Pi * corner / rate);
            for (var stage = 0; stage < 2; stage++)
            {
                float y = 0f, prev = s[s.Length - 1];
                for (var i = 0; i < s.Length; i++) { y = a * (y + s[i] - prev); prev = s[i]; }
                prev = s[s.Length - 1];
                for (var i = 0; i < s.Length; i++)
                {
                    var x = s[i];
                    y = a * (y + x - prev);
                    prev = x;
                    s[i] = y;
                }
            }
        }

        /// <summary>
        /// Scales a clip in place so its loudest sample is at peak (at most 1). Samples that aren't numbers are made
        /// silent first and play no part in the peak, so one bad value can't turn the whole clip into NaN. A clip with
        /// nothing in it is left silent. Returns how many samples had to be cleared.
        /// </summary>
        public static int Normalize(float[] s, float peak)
        {
            if (s == null) return 0;
            var bad = Repair(s);
            var max = 0f;
            for (var i = 0; i < s.Length; i++) max = Math.Max(max, Math.Abs(s[i]));
            if (max < 1e-6f) return bad;
            var k = Math.Min(1f, Math.Max(0f, peak)) / max;
            for (var i = 0; i < s.Length; i++) s[i] *= k;
            return bad;
        }

        /// <summary>Makes every sample that isn't a finite number silent, in place, and says how many there were.</summary>
        public static int Repair(float[] s)
        {
            if (s == null) return 0;
            var bad = 0;
            for (var i = 0; i < s.Length; i++)
            {
                var v = s[i];
                if (float.IsNaN(v) || float.IsInfinity(v)) { s[i] = 0f; bad++; }
            }
            return bad;
        }

        /// <summary>Why a made-up sound can't be played, or null: a sample that isn't a number, or one past full scale.</summary>
        public static string Fault(float[] s)
        {
            if (s == null || s.Length == 0) return "no samples";
            for (var i = 0; i < s.Length; i++)
            {
                var v = s[i];
                if (float.IsNaN(v) || float.IsInfinity(v)) return $"a non-finite sample at {i}";
                if (v > 1f || v < -1f) return $"a sample past full scale ({v:F3}) at {i}";
            }
            return null;
        }

        // Single-precision maths, as the engine's own Mathf does it.
        private static float Sin(float x) => (float)Math.Sin(x);
        private static float Exp(float x) => (float)Math.Exp(x);
        private static float Pow(float x, float y) => (float)Math.Pow(x, y);
        private static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
        private static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);

        private static float Repeat(float t, float length)
        {
            var r = t - (float)Math.Floor(t / length) * length;
            return r < 0f ? 0f : r > length ? length : r;
        }
    }
}
