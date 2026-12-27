// Every sound in Worldsmith is made from numbers at start-up, so the app ships no audio files and
// every sound fits the paper world: a quill scratch, paper folding up, a soft pop as a building
// unfolds, rain pattering on paper, and a small chime when the villagers wave; for a crossing, a wooden knock as each
// plank of a bridge goes down, a cloth snap as the settlers' flag goes up, and a small two-voice cheer. Every one-shot
// swells in and fades out on raised-cosine edges, so none starts or ends on a step. Same seed, same sound.
using System;

namespace Worldsmith.Core.Audio
{
    public enum PaperSound { Scratch, Fold, Pop, Chime, Rain, Plank, Flag, Cheer }

    public static class PaperSynth
    {
        public const int SampleRate = 44100;
        public const float Peak = 0.8f;

        /// <summary>
        /// The rain loop's length: long, and not a round number of seconds, so its pattern isn't heard coming round
        /// (a 3 s loop of the same ticks was heard repeating on film).
        /// </summary>
        public const float RainSeconds = 7.3f;
        /// <summary>Drops a second in the rain: heavy ones that pat the paper, and the light patter between them.</summary>
        public const float HeavyDrops = 38f, LightDrops = 150f;

        /// <summary>The rain bed swells in over this long when a shower starts.</summary>
        public const float RainFadeIn = 1f;
        /// <summary>It fades out over this long when a shower ends by itself, as its cloud folds away.</summary>
        public const float RainFadeOut = 0.5f;
        /// <summary>
        /// And over this long when the rain is cleared at once (WeatherView.ClearRain): the streaks are gone, so the
        /// sound goes with them, quickly but never with a click.
        /// </summary>
        public const float RainCut = 0.15f;

        /// <summary>
        /// The rain bed's level after <paramref name="dt"/> seconds: rising toward <paramref name="full"/> while it
        /// rains, falling to silence when it stops, over RainFadeIn, RainFadeOut or (when <paramref name="cleared"/>)
        /// RainCut. Always a finite number between 0 and the larger of full and the level it had.
        /// </summary>
        public static float RainLevel(float level, bool raining, bool cleared, float dt, float full)
        {
            if (float.IsNaN(full) || float.IsInfinity(full) || full < 0f) full = 0f;
            if (float.IsNaN(level) || float.IsInfinity(level) || level < 0f) level = 0f;
            var top = Math.Max(full, level);
            if (float.IsNaN(dt) || !(dt > 0f)) return level;
            var target = raining && !cleared ? full : 0f;
            var seconds = target > level ? RainFadeIn : cleared ? RainCut : RainFadeOut;
            var step = top * dt / seconds;
            var next = target > level ? Math.Min(target, level + step) : Math.Max(target, level - step);
            return Math.Max(0f, Math.Min(top, next));
        }

        /// <summary>The paper sounds that go with a crossing, for FolioAudio to make takes of.</summary>
        public static bool ForCrossing(PaperSound sound) => sound == PaperSound.Plank || sound == PaperSound.Flag || sound == PaperSound.Cheer;

        public static float Seconds(PaperSound sound)
        {
            switch (sound)
            {
                case PaperSound.Scratch: return 0.12f;
                case PaperSound.Fold: return 0.35f;
                case PaperSound.Pop: return 0.18f;
                case PaperSound.Chime: return 1.4f;
                case PaperSound.Rain: return RainSeconds;
                case PaperSound.Plank: return 0.3f;
                case PaperSound.Flag: return 0.5f;
                case PaperSound.Cheer: return 1.05f;
                default: throw new ArgumentOutOfRangeException(nameof(sound));
            }
        }

        /// <summary>Mono samples in [-Peak, Peak], every one a finite number. Rain loops without a click; the rest fade to silence.</summary>
        public static float[] Make(PaperSound sound, int seed = 1, int sampleRate = SampleRate)
        {
            var n = Math.Max(1, (int)(Seconds(sound) * sampleRate));
            var rng = new Random(seed * 7919 + (int)sound);
            float[] s;
            switch (sound)
            {
                case PaperSound.Scratch: s = Scratch(n, sampleRate, rng); break;
                case PaperSound.Fold: s = Fold(n, sampleRate, rng); break;
                case PaperSound.Pop: s = Pop(n, sampleRate, rng); break;
                case PaperSound.Chime: s = Chime(n, sampleRate); break;
                case PaperSound.Plank: s = Plank(n, sampleRate, rng); break;
                case PaperSound.Flag: s = Flag(n, sampleRate, rng); break;
                case PaperSound.Cheer: s = Cheer(n, sampleRate, rng); break;
                default: s = Rain(n, sampleRate, rng); break;
            }
            Normalize(s);
            return s;
        }

        /// <summary>
        /// The seed's sentence being written onto the page as a world rises (FolioAudio's CueKind.Write): the scratch, swelled
        /// in on a raised cosine over RiseTone.WriteSwellSeconds, so that even pitched up to RiseTone.WritePitch on the
        /// highest-tuned world it comes in over a tick's 2 ms as heard (round 16, A1).
        /// </summary>
        public static float[] Writing(int seed = 1)
        {
            var s = Make(PaperSound.Scratch, seed);
            FolioSynth.Swell(s, SampleRate, RiseTone.WriteSwellSeconds);
            return s;
        }

        // Bright, short noise with a fast attack: a nib catching the grain. The grain comes and goes over about half a
        // millisecond, not sample by sample, and the whole is rolled off above OneShotTop, so it scratches without the
        // needle-sharp edges a lossy encoder rings past full scale (round 10's encoded film went over on these).
        private static float[] Scratch(int n, int rate, Random rng)
        {
            var s = new float[n];
            var hp = new HighPass(2500f, rate);
            var smooth = new LowPass(1500f, rate);
            var every = Math.Max(1, (int)(0.0006f * rate));
            var grain = 0.35f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float env = Attack(i, rate, 0.004f) * (float)Math.Pow(1f - t, 2.2f);
                if (i % every == 0) grain = rng.NextDouble() < 0.3 ? 1f : 0.35f;
                s[i] = hp.Next(Noise(rng)) * env * smooth.Next(grain);
            }
            Soften(s, rate, ScratchTop);
            // Round 15 (A2, 0:33.0): the scratch as a whisper card is picked was the film's highest peak above 4 kHz
            // (-6.5 dBFS). It swells in over a tick's 2 ms on a raised cosine as well as its straight 4 ms rise, so its
            // first grains come in round, not on a corner (FolioAudio plays it 3 dB lower too).
            FolioSynth.Swell(s, rate, FolioSynth.TickAttackSeconds);
            return s;
        }

        // Crinkles: a run of tiny ticks of falling density over band-passed noise, as a sheet lifts and creases. Each tick
        // is a single push rung through a band-pass (a damped few cycles round 2.6 kHz), never a bare one-sample click,
        // and the whole is rolled off above OneShotTop: the bare clicks the fold used to have were the film's hottest
        // peaks once encoded (round 10, +0.3 dBTP).
        private static float[] Fold(int n, int rate, Random rng)
        {
            var s = new float[n];
            var bp = new BandPass(1800f, 1.2f, rate);
            var ring = new BandPass(2600f, 1.4f, rate);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float env = Attack(i, rate, 0.01f) * (float)Math.Pow(1f - t, 1.6f);
                float density = 0.02f + 0.08f * (1f - t);
                float push = rng.NextDouble() < density ? (float)(rng.NextDouble() * 2 - 1) * 9f : 0f;
                s[i] = (bp.Next(Noise(rng)) * 0.6f + ring.Next(push)) * env;
            }
            Soften(s, rate, OneShotTop);
            Shelve(s, rate, ShelfHz, ShelfGain);
            return s;
        }

        /// <summary>The bright one-shots' top (Scratch, Fold), Hz: two one-pole low-passes (12 dB an octave above it).</summary>
        private const float OneShotTop = 6500f;

        /// <summary>
        /// The scratch's own top, Hz (the same two low-passes). Round 22's judges still heard the scratch of a picked card and
        /// the chronicle's quill as the film's brightest moments (centroid 7.2 to 7.4 kHz), and the fold's high shelf barely
        /// moved them (Dec 26's film), so the scratch's top comes down from OneShotTop: about 2 dB less from 8 kHz up. It
        /// goes no lower because the scratch is high-passed at 2.5 kHz: at 4.8 kHz its band narrowed into peaks between the
        /// samples, past the needle-click test's 1.1 times its sample peak.
        /// </summary>
        private const float ScratchTop = 5600f;

        /// <summary>
        /// Where the paper one-shots' high shelf turns, Hz, and how much of what lies above it is kept (0.5 is -6 dB): about
        /// -3 dB at the turn, -5 dB by 4 kHz and -6 dB from 6 kHz up, with the paper's own band near 1 kHz kept whole.
        /// Round 22's judges measured the card fan and the chronicle's one-shots as the film's brightest transients, their
        /// spectral centroid at 7.2 to 7.4 kHz: paper on paper, not a hiss, wants its top lower than the low-passes alone put
        /// it. The fold (the card fan, a building unfolding, a gift) takes it. The scratch keeps its round-15 shaping: it is
        /// high-passed at 2.5 kHz, so a shelf leaves it a narrow band whose peaks fall between samples (its true peak rose
        /// past the needle-click test's 1.1 times the sample peak), and FolioAudio already plays it 3 dB lower.
        /// </summary>
        public const float ShelfHz = 3000f;
        public const float ShelfGain = 0.5f;


        /// <summary>
        /// A high shelf in place: the part of the signal above <paramref name="cornerHz"/> (what two one-pole low-passes
        /// leave out) is scaled by <paramref name="gain"/>; below it the signal passes unchanged. Starts from silence.
        /// </summary>
        public static void Shelve(float[] s, int rate, float cornerHz, float gain)
        {
            if (s == null || s.Length == 0 || rate <= 0 || !(cornerHz > 0f)) return;
            if (float.IsNaN(gain) || float.IsInfinity(gain)) return;
            var a = 1f - (float)Math.Exp(-2.0 * Math.PI * cornerHz / rate);
            float y1 = 0f, y2 = 0f;
            for (var i = 0; i < s.Length; i++)
            {
                y1 += a * (s[i] - y1);
                y2 += a * (y1 - y2);
                s[i] = y2 + gain * (s[i] - y2);
            }
        }

        /// <summary>Two one-pole low-passes in place, from silence (for a one-shot, which starts and ends silent).</summary>
        private static void Soften(float[] s, int rate, float cutoff)
        {
            if (s == null || s.Length == 0) return;
            var a = 1f - (float)Math.Exp(-2.0 * Math.PI * cutoff / rate);
            for (var stage = 0; stage < 2; stage++)
            {
                var y = 0f;
                for (var i = 0; i < s.Length; i++)
                {
                    y += a * (s[i] - y);
                    s[i] = y;
                }
            }
        }

        // A soft low thump that bends up a little: card stock springing upright.
        private static float[] Pop(int n, int rate, Random rng)
        {
            var s = new float[n];
            double phase = 0;
            var lp = new LowPass(3000f, rate);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float f = 140f + 160f * t;
                phase += 2 * Math.PI * f / rate;
                float env = Attack(i, rate, 0.002f) * (float)Math.Exp(-t * 7f);
                float body = (float)Math.Sin(phase);
                float snap = i < rate * 0.006f ? lp.Next(Noise(rng)) * 0.8f : 0f;
                s[i] = (body + snap) * env;
            }
            return s;
        }

        // Two bell partials a fifth apart, decaying slowly: the village waves hello.
        private static float[] Chime(int n, int rate)
        {
            var s = new float[n];
            double[] freqs = { 880, 1320, 2217 };
            float[] amps = { 1f, 0.5f, 0.18f };
            float[] decays = { 3.2f, 4.5f, 7f };
            for (int i = 0; i < n; i++)
            {
                double time = (double)i / rate;
                float t = (float)i / n;
                float v = 0f;
                for (int k = 0; k < freqs.Length; k++)
                    v += amps[k] * (float)(Math.Sin(2 * Math.PI * freqs[k] * time) * Math.Exp(-t * decays[k]));
                s[i] = v * Attack(i, rate, 0.003f) * (1f - t * t);
            }
            return s;
        }

        // A plank laid on the bridge: a soft wooden knock, a few damped modes of a board (their pitches a little
        // different every take) over a short low thump, swelling in over 4 ms and rolled off above PlankTop, so it
        // knocks rather than clicks.
        private static float[] Plank(int n, int rate, Random rng)
        {
            var s = new float[n];
            var tune = 0.9f + 0.2f * (float)rng.NextDouble();
            double[] freqs = { 185 * tune, 452 * tune, 815 * tune, 1290 * tune };
            float[] amps = { 1f, 0.55f, 0.3f, 0.14f };
            float[] decays = { 0.07f, 0.045f, 0.028f, 0.018f };
            var thump = new LowPass(260f, rate);
            for (var i = 0; i < n; i++)
            {
                var time = (double)i / rate;
                var v = 0f;
                for (var k = 0; k < freqs.Length; k++)
                    v += amps[k] * (float)(Math.Sin(2 * Math.PI * freqs[k] * time) * Math.Exp(-time / decays[k]));
                if (time < 0.012) v += thump.Next(Noise(rng)) * 2.2f * (float)(1.0 - time / 0.012);
                s[i] = v;
            }
            Soften(s, rate, PlankTop);
            Edges(s, rate, 0.004f, 0.04f);
            return s;
        }

        /// <summary>The plank's top, Hz (two one-pole low-passes): wood, not a snap.</summary>
        private const float PlankTop = 3200f;

        // The settlers' flag going up: a cloth snap that flutters out, band-passed noise (about 0.9 kHz) shaken at 11 to
        // 16 Hz, swelling in over 6 ms and fading over the last 0.1 s, rolled off above OneShotTop.
        private static float[] Flag(int n, int rate, Random rng)
        {
            var s = new float[n];
            var bp = new BandPass(900f + 300f * (float)rng.NextDouble(), 0.9f, rate);
            var air = new BandPass(2400f, 1.2f, rate);
            var flutter = 11f + 5f * (float)rng.NextDouble();
            double phase = rng.NextDouble() * Math.PI;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / n;
                phase += 2 * Math.PI * flutter * (1f - 0.35f * t) / rate;
                var shake = 0.55f + 0.45f * (float)Math.Sin(phase);
                var env = (float)Math.Exp(-t * 4.5f) * (0.35f + 0.65f * shake * shake);
                var noise = Noise(rng);
                s[i] = (bp.Next(noise) + 0.35f * air.Next(noise)) * env;
            }
            Soften(s, rate, OneShotTop);
            Edges(s, rate, 0.006f, 0.1f);
            return s;
        }

        // A small, soft cheer from the settlers, heard from across the table: three voices, each a little higher and a
        // beat behind the one before, each a short breathy "hey!" whose pitch lifts and falls, made of its harmonics (none
        // above CheerTop, so it never buzzes) weighted by two vowel formants gliding from "eh" to "ay", half of it breath
        // (noise through the same two formants). Each voice swells in over 60 ms and fades over its last 0.2 s, and the
        // whole is rolled off above 3.6 kHz: a cheer, not a shout.
        private static float[] Cheer(int n, int rate, Random rng)
        {
            var s = new float[n];
            AddVoice(s, rate, rng, 0, 240f + 25f * (float)rng.NextDouble(), 0.6f, 1f, CheerBreath, CheerTop, 0.06f, 0.2f);
            AddVoice(s, rate, rng, (int)((0.08f + 0.05f * rng.NextDouble()) * rate), 310f + 30f * (float)rng.NextDouble(), 0.56f, 0.75f, CheerBreath, CheerTop, 0.06f, 0.2f);
            AddVoice(s, rate, rng, (int)((0.19f + 0.06f * rng.NextDouble()) * rate), 275f + 30f * (float)rng.NextDouble(), 0.5f, 0.55f, CheerBreath, CheerTop, 0.06f, 0.2f);
            Soften(s, rate, 3600f);
            Edges(s, rate, 0.012f, 0.08f);
            return s;
        }

        /// <summary>Harmonics of a voice stop under this, Hz.</summary>
        private const float VoiceTop = 4200f;
        /// <summary>The cheer's voices stop lower, so it reads as soft and far.</summary>
        public const float CheerTop = 3000f;
        /// <summary>How much of a cheering voice is breath (0 none, 1 all).</summary>
        public const float CheerBreath = 0.45f;

        private static void AddVoice(float[] s, int rate, Random rng, int start, float pitch, float seconds, float level,
                                     float breathShare = 0.12f, float top = VoiceTop, float attackSeconds = 0.03f, float releaseSeconds = 0.18f)
        {
            var length = Math.Min(s.Length - start, (int)(seconds * rate));
            if (length <= 0) return;
            double phase = 0;
            var breath = new BandPass(1800f, 0.7f, rate);
            // Breath shaped like the vowel: noise through its two formants.
            var airLow = new BandPass(600f, 1.6f, rate);
            var airHigh = new BandPass(1900f, 2f, rate);
            var b = Math.Max(0f, Math.Min(1f, breathShare));
            var vibrato = 5.5f + (float)rng.NextDouble();
            var attack = Math.Max(1f, attackSeconds * rate);
            var release = Math.Max(1f, releaseSeconds * rate);
            for (var i = 0; i < length; i++)
            {
                var u = (float)i / length;
                // Up a third and back down a little, with a small vibrato.
                var f0 = pitch * (1f + 0.22f * (float)Math.Sin(Math.PI * Math.Min(1f, u * 1.6f)) - 0.08f * u)
                         * (1f + 0.012f * (float)Math.Sin(2 * Math.PI * vibrato * i / rate));
                phase += 2 * Math.PI * f0 / rate;
                var f1 = 560f + 80f * u;
                var f2 = 1750f + 450f * u;
                var v = 0f;
                for (var k = 1; k * f0 < top; k++)
                {
                    var fk = k * f0;
                    var weight = Formant(fk, f1, 130f) + 0.55f * Formant(fk, f2, 220f) + 0.03f;
                    v += weight / k * (float)Math.Sin(k * phase);
                }
                var noise = Noise(rng);
                if (b <= 0.12f) v += 0.12f * breath.Next(noise);
                else v = (1f - b) * v + b * 2.2f * (airLow.Next(noise) + 0.6f * airHigh.Next(noise));
                var env = i < attack ? 0.5f - 0.5f * (float)Math.Cos(Math.PI * i / attack)
                        : i > length - release ? 0.5f + 0.5f * (float)Math.Cos(Math.PI * (i - (length - release)) / release) : 1f;
                s[start + i] += v * env * level;
            }
        }

        private static float Formant(float f, float centre, float width)
        {
            var d = (f - centre) / width;
            return (float)Math.Exp(-0.5 * d * d);
        }

        /// <summary>
        /// A one-shot's edges: a raised-cosine swell from silence over <paramref name="attack"/> seconds and a
        /// raised-cosine fade to silence over the last <paramref name="release"/> seconds, so it never starts or ends on
        /// a step (the film is click-gated).
        /// </summary>
        private static void Edges(float[] s, int rate, float attack, float release)
        {
            if (s == null || s.Length == 0) return;
            var a = Math.Max(1, (int)(attack * rate));
            var r = Math.Max(1, Math.Min(s.Length / 2, (int)(release * rate)));
            for (var i = 0; i < s.Length && i < a; i++) s[i] *= 0.5f - 0.5f * (float)Math.Cos(Math.PI * i / a);
            for (var i = 0; i < r; i++) s[s.Length - 1 - i] *= 0.5f - 0.5f * (float)Math.Cos(Math.PI * i / r);
        }

        // Rain on paper: hundreds of separate drops, each a short burst of noise (decaying over 2 to 5 ms) rung
        // through its own band-pass (1 to 4 kHz, rolled off above RainTop) that swells in over DropAttack on a smooth
        // (raised-cosine) curve, so a drop pats rather than clicks, the heavier ones with
        // a small low "pat" of the paper giving under them; at random times, sizes and pitches, under a quiet, slowly
        // breathing wash of far-off patter. No drop is a bare one-sample impulse, so it reads as rain, not crackle or a
        // hiss. Drops that run past the end wrap round to the start and the wash is crossfaded into itself, so the loop
        // has no seam. Soft-limited and normalised, so the loudest drop sits at Peak and the patter stays close under it.
        private static float[] Rain(int n, int rate, Random rng)
        {
            var s = new float[n];
            var seconds = (float)n / rate;
            AddDrops(s, rate, rng, (int)(HeavyDrops * seconds), 0.55f, 1f, 0.003f, 0.005f, 1000f, 2800f, true);
            AddDrops(s, rate, rng, (int)(LightDrops * seconds), 0.12f, 0.4f, 0.002f, 0.0035f, 1600f, 4000f, false);

            // The wash: band-limited noise (about 0.6 to 3 kHz) breathing slowly, well under the drops.
            var fade = Math.Min(n / 4, rate / 4);
            var wash = new float[n + fade];
            var lp = new LowPass(3000f, rate);
            var hp = new HighPass(600f, rate);
            var breathe = 2.0 * Math.PI * 3.0 / seconds; // three slow breaths a loop, so the loop point matches
            for (var i = 0; i < wash.Length; i++)
            {
                var swell = 0.75f + 0.25f * (float)Math.Sin(breathe * i / rate);
                wash[i] = hp.Next(lp.Next(Noise(rng))) * swell;
            }
            var washLevel = 0.09f;
            for (var i = 0; i < n; i++)
            {
                var w = i < fade ? wash[n + i] * (1f - (float)i / fade) + wash[i] * ((float)i / fade) : wash[i];
                s[i] += w * washLevel;
            }

            // Paper, not glass: the air above RainTop is rolled off (round the loop, so the seam stays clean), and a
            // soft limit rounds off the odd pile-up of drops instead of letting it stand out as a click.
            LowPassLoop(s, rate, RainTop);
            // The soft limit works on the rain brought to a set level first (its RMS at RainDrive), so only the rare
            // pile-up is rounded. Round 9 drove the raw sum, whose big drops came out of the tanh nearly square: flat
            // tops with a sharp edge between them, the transients the encoder rang on.
            double sum = 0;
            for (var i = 0; i < n; i++) sum += (double)s[i] * s[i];
            var rms = Math.Sqrt(sum / n);
            var drive = rms > 1e-9 ? (float)(RainDrive / rms) : 1f;
            for (var i = 0; i < n; i++) s[i] = (float)Math.Tanh(s[i] * drive);
            return s;
        }

        /// <summary>
        /// The rain's top, Hz: two one-pole low-passes here (12 dB an octave above it). Round 9's drops (a 0.4 ms
        /// attack, rolled off at 4.5 kHz) had transients sharp enough for the film's encoder to ring past its ceiling.
        /// </summary>
        private const float RainTop = 3800f;

        /// <summary>The rain's RMS going into its soft limit: its loudest drops land round tanh's knee, not past it.</summary>
        private const float RainDrive = 0.12f;

        /// <summary>How long a drop takes to swell in, seconds: a raised-cosine rise, so no drop starts on an edge.</summary>
        public const float DropAttack = 0.0015f;

        /// <summary>
        /// One drop as AddDrops lays it into the rain, on its own (for tests): a burst of noise of the given size
        /// (<paramref name="amp"/>, 0 to 1), decaying over <paramref name="decay"/> seconds, rung through a band-pass
        /// at <paramref name="centreHz"/>, with the paper's low pat under it when <paramref name="pat"/>. Starts at
        /// silence, swells in over DropAttack, every sample a finite number.
        /// </summary>
        public static float[] Drop(float amp, float decay, float centreHz, bool pat, int seed = 1, int sampleRate = SampleRate)
        {
            if (float.IsNaN(amp) || float.IsInfinity(amp)) amp = 0f;
            amp = Math.Max(0f, Math.Min(1f, amp));
            if (float.IsNaN(decay) || !(decay > 0f)) decay = 0.003f;
            decay = Math.Min(0.05f, decay);
            if (float.IsNaN(centreHz) || !(centreHz > 20f)) centreHz = 2000f;
            centreHz = Math.Min(centreHz, sampleRate * 0.4f);
            var rng = new Random(seed);
            var into = new float[DropLength(decay, pat ? 0.008f : 0f, sampleRate)];
            LayDrop(into, 0, sampleRate, rng, amp, decay, centreHz, 3f, 350f + 550f * (float)rng.NextDouble(),
                    0.004f + 0.004f * (float)rng.NextDouble(), pat ? (0.35f + 0.3f * (float)rng.NextDouble()) * amp : 0f);
            return into;
        }

        /// <summary>Samples long enough for a drop's burst and pat to die away (e^-6), so no drop is cut off with a step.</summary>
        private static int DropLength(float decay, float patDecay, int rate) =>
            (int)(Math.Max(decay, patDecay) * 6f * rate) + 1 + (int)(DropAttack * rate);

        /// <summary>
        /// Two one-pole low-passes in place, each run once round the loop to settle before the pass that is kept, so
        /// the filter state at the loop point is the one it would have coming round again and the loop has no seam.
        /// </summary>
        private static void LowPassLoop(float[] s, int rate, float cutoff)
        {
            if (s == null || s.Length < 2) return;
            var a = 1f - (float)Math.Exp(-2.0 * Math.PI * cutoff / rate);
            for (var stage = 0; stage < 2; stage++)
            {
                var y = 0f;
                for (var i = 0; i < s.Length; i++) y += a * (s[i] - y);
                for (var i = 0; i < s.Length; i++)
                {
                    y += a * (s[i] - y);
                    s[i] = y;
                }
            }
        }

        /// <summary>
        /// Adds <paramref name="count"/> drops at random times round the loop: amplitude between the two levels,
        /// a decay between the two times (seconds), a band-pass centre between the two frequencies; with
        /// <paramref name="pat"/>, a damped low tone (350 to 900 Hz) under each, the paper giving.
        /// </summary>
        private static void AddDrops(float[] s, int rate, Random rng, int count, float quiet, float loud,
                                     float shortest, float longest, float lowHz, float highHz, bool pat)
        {
            var n = s.Length;
            for (var d = 0; d < count; d++)
            {
                var start = rng.Next(n);
                var amp = quiet + (loud - quiet) * (float)Math.Pow(rng.NextDouble(), 1.8); // mostly small, a few big
                var decay = shortest + (longest - shortest) * (float)rng.NextDouble();
                var centre = lowHz * (float)Math.Pow(highHz / lowHz, rng.NextDouble()); // even across octaves
                var q = 2.2f + 1.6f * (float)rng.NextDouble();
                var patHz = 350f + 550f * (float)rng.NextDouble();
                var patDecay = 0.004f + 0.004f * (float)rng.NextDouble();
                var patAmp = pat ? (0.35f + 0.3f * (float)rng.NextDouble()) * amp : 0f;
                LayDrop(s, start, rate, rng, amp, decay, centre, q, patHz, patDecay, patAmp);
            }
        }

        /// <summary>
        /// Adds one drop into <paramref name="s"/> from <paramref name="start"/>, wrapping round its end (the rain loops):
        /// noise decaying over <paramref name="decay"/> s through a band-pass at <paramref name="centre"/> Hz, lifted so
        /// the drop and not the wash carries, and a damped low tone under it (the paper giving) when
        /// <paramref name="patAmp"/> is above zero; both swell in over DropAttack on a raised cosine.
        /// </summary>
        private static void LayDrop(float[] s, int start, int rate, Random rng, float amp, float decay, float centre, float q,
                                    float patHz, float patDecay, float patAmp)
        {
            var n = s.Length;
            if (n == 0) return;
            var attack = Math.Max(2f, DropAttack * rate);
            var bp = new BandPass(centre, q, rate);
            var length = Math.Min(n, DropLength(decay, patAmp > 0f ? patDecay : 0f, rate));
            // A band-pass of white noise is quieter than the noise: lift it so the drop, not the wash, carries.
            var lift = 3f * amp;
            // Decays and the pat's tone are stepped sample by sample (no exp or sin per sample: this runs at start-up),
            // and the decay starts once the drop has swelled in, so a slow rise doesn't eat the drop.
            var fall = (float)Math.Exp(-1.0 / (decay * rate));
            var patFall = (float)Math.Exp(-1.0 / (patDecay * rate));
            var w = 2.0 * Math.PI * patHz / rate;
            var turn = (float)(2.0 * Math.Cos(w));
            float tone1 = 0f, tone2 = -(float)Math.Sin(w); // sin(0) now, sin(-w) a step before
            float env = 1f, patEnv = 1f;
            for (var i = 0; i < length; i++)
            {
                var rising = i < attack;
                var rise = rising ? 0.5f - 0.5f * (float)Math.Cos(Math.PI * i / attack) : 1f;
                var v = bp.Next(Noise(rng) * env * rise) * lift;
                if (patAmp > 0f) v += patAmp * rise * patEnv * tone1;
                s[(start + i) % n] += v;
                if (!rising)
                {
                    env *= fall;
                    patEnv *= patFall;
                }
                var next = turn * tone1 - tone2;
                tone2 = tone1;
                tone1 = next;
            }
        }

        private static float Noise(Random rng) => (float)(rng.NextDouble() * 2 - 1);

        private static float Attack(int i, int rate, float seconds)
        {
            float a = seconds * rate;
            return a <= 0 || i >= a ? 1f : i / a;
        }

        // Anything that isn't a number is made silent first, so it can neither become the peak nor spread NaN.
        private static void Normalize(float[] s) => FolioSynth.Normalize(s, Peak);

        private sealed class LowPass
        {
            private readonly float _a; private float _y;
            public LowPass(float cutoff, int rate) { var rc = 1f / (2f * (float)Math.PI * cutoff); var dt = 1f / rate; _a = dt / (rc + dt); }
            public float Next(float x) { _y += _a * (x - _y); return _y; }
        }

        private sealed class HighPass
        {
            private readonly float _a; private float _y, _x;
            public HighPass(float cutoff, int rate) { var rc = 1f / (2f * (float)Math.PI * cutoff); var dt = 1f / rate; _a = rc / (rc + dt); }
            public float Next(float x) { _y = _a * (_y + x - _x); _x = x; return _y; }
        }

        // RBJ biquad band-pass, constant peak gain.
        private sealed class BandPass
        {
            private readonly float _b0, _b2, _a1, _a2; private float _x1, _x2, _y1, _y2;
            public BandPass(float centre, float q, int rate)
            {
                double w = 2 * Math.PI * centre / rate, alpha = Math.Sin(w) / (2 * q), a0 = 1 + alpha;
                _b0 = (float)(alpha / a0); _b2 = (float)(-alpha / a0);
                _a1 = (float)(-2 * Math.Cos(w) / a0); _a2 = (float)((1 - alpha) / a0);
            }
            public float Next(float x)
            {
                float y = _b0 * x + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
                _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y; return y;
            }
        }
    }

    /// <summary>
    /// A bed's slow swell, as a gain to multiply its level by: a raised-cosine breath down and back up whose length is
    /// drawn afresh, between <see cref="Shortest"/> and <see cref="Longest"/> seconds, for every breath, and whose depth
    /// is too, so a looping bed never pulses on a fixed period (round 7's film breathed every 8.0 s). Every breath starts
    /// and ends at full level with no slope, so a new length or depth never makes a step. Always finite, between
    /// 1 - <see cref="DeepestDip"/> and 1. Each bed gets its own seed, so two beds never breathe together.
    /// </summary>
    /// <summary>
    /// How the island's beds share the air between day and night: the crickets come up with the night grade and the
    /// shore (sea or wind) gives way to them by as much, so the two together keep the same power through dusk and dawn
    /// and nothing steps when the light turns; the rain ducks the shore by its own level. Every bed follows its level over
    /// CrossfadeSeconds, so a cut from night to a dawn crossfades the beds with the light. Engine-free; every value finite.
    /// </summary>
    public static class BedMix
    {
        /// <summary>The shore's level by day, and the crickets' at full night (shares of the app's volume).</summary>
        public const float ShoreLevel = 0.09f, CricketLevel = 0.07f;
        /// <summary>The night grade over which the crickets come in.</summary>
        public const float CricketsFrom = 0.3f, CricketsFull = 0.8f;
        /// <summary>How much of the shore's power a full shower takes (0.6 of its level, as before).</summary>
        public const float RainDuck = 0.64f;
        /// <summary>A bed moves from silence to its full level (or back) over this many seconds.</summary>
        public const float CrossfadeSeconds = 0.6f;

        /// <summary>How far into the night the crickets are, 0 to 1.</summary>
        public static float NightShare(float night)
        {
            if (float.IsNaN(night) || float.IsInfinity(night)) return 0f;
            return Math.Max(0f, Math.Min(1f, (night - CricketsFrom) / (CricketsFull - CricketsFrom)));
        }

        /// <summary>The crickets' level at a night grade: equal power, so their rise is heard evenly.</summary>
        public static float Crickets(float night) => CricketLevel * (float)Math.Sqrt(NightShare(night));

        /// <summary>
        /// The shore's level at a night grade and with the rain at <paramref name="rain"/> of its full level (0 to 1):
        /// it gives the crickets as much power as they take, so shore and crickets together keep the shore's own.
        /// </summary>
        public static float Shore(float night, float rain)
        {
            var give = NightShare(night) * (CricketLevel * CricketLevel) / (ShoreLevel * ShoreLevel);
            var r = float.IsNaN(rain) || float.IsInfinity(rain) ? 0f : Math.Max(0f, Math.Min(1f, rain));
            return ShoreLevel * (float)Math.Sqrt(Math.Max(0f, 1f - give) * Math.Max(0f, 1f - RainDuck * r));
        }

        /// <summary>
        /// A bed's level one frame on: toward <paramref name="target"/> by at most <paramref name="full"/> over
        /// CrossfadeSeconds. Never negative, never past the larger of the two, always a number.
        /// </summary>
        public static float Toward(float level, float target, float dt, float full)
        {
            if (float.IsNaN(level) || float.IsInfinity(level) || level < 0f) level = 0f;
            if (float.IsNaN(target) || float.IsInfinity(target) || target < 0f) target = 0f;
            if (float.IsNaN(dt) || float.IsInfinity(dt) || !(dt > 0f)) return level;
            if (float.IsNaN(full) || float.IsInfinity(full) || !(full > 0f)) full = Math.Max(level, target);
            var step = full * dt / CrossfadeSeconds;
            return target > level ? Math.Min(target, level + step) : Math.Max(target, level - step);
        }
    }

    public sealed class BedSwell
    {
        public const float Shortest = 6f, Longest = 11f;
        public const float ShallowestDip = 0.08f, DeepestDip = 0.22f;

        private readonly Random _rng;
        private double _phase;
        private float _period, _dip;

        public BedSwell(int seed)
        {
            _rng = new Random(seed * 3571 + 17);
            NextBreath();
            _phase = _rng.NextDouble(); // the beds start part-way through a breath, not in step
        }

        /// <summary>The length of the breath under way, seconds.</summary>
        public float Period => _period;

        /// <summary>The gain now: 1 at the top of a breath, down to 1 - its dip half-way through.</summary>
        public float Gain => 1f - _dip * (0.5f - 0.5f * (float)Math.Cos(2.0 * Math.PI * _phase));

        /// <summary>Moves the swell on by <paramref name="dt"/> seconds and returns the gain. Anything that isn't a positive number holds it.</summary>
        public float Step(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || !(dt > 0f)) return Gain;
            dt = Math.Min(dt, Longest * 4f); // a long stall moves it on a few breaths at most
            _phase += dt / _period;
            while (_phase >= 1.0)
            {
                _phase -= 1.0;
                var left = _phase * _period;   // seconds already into the next breath
                NextBreath();
                _phase = Math.Min(0.999, left / _period);
            }
            return Gain;
        }

        private void NextBreath()
        {
            _period = Shortest + (Longest - Shortest) * (float)_rng.NextDouble();
            _dip = ShallowestDip + (DeepestDip - ShallowestDip) * (float)_rng.NextDouble();
        }
    }
}
