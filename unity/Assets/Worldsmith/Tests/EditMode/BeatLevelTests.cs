using System;
using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Audio;

namespace Worldsmith.Tests
{
    /// <summary>The film's story beats set by intent under the loudness ceiling (BeatLevel; round 16, A2).</summary>
    public class BeatLevelTests
    {
        private const int Rate = 48000;

        /// <summary>Ten seconds of noise, the same on both channels (so both meters agree), with a 0.3 s burst standing
        /// <paramref name="overDb"/> over it at each of <paramref name="at"/> seconds.</summary>
        private static float[] BedWithBursts(double overDb, params double[] at)
        {
            var rng = new Random(11);
            var frames = 10 * Rate;
            var s = new float[frames * 2];
            for (var i = 0; i < frames; i++) s[i * 2] = s[i * 2 + 1] = (float)((rng.NextDouble() * 2 - 1) * 0.1);
            var lift = (float)Math.Pow(10.0, overDb / 20.0);
            foreach (var a in at)
                for (var i = (int)(a * Rate); i < (int)((a + 0.3) * Rate); i++) { s[i * 2] *= lift; s[i * 2 + 1] *= lift; }
            return s;
        }

        /// <summary>The loudest tenth of a second, on the mono fold-down, between two times, in dB over the whole mix's median.</summary>
        private static double LoudestBetween(float[] s, double from, double to)
        {
            var median = MixCeiling.Median(s, 2, Rate, MixCeiling.Meter.Mono);
            var a = (int)(from * Rate);
            var span = new float[((int)(to * Rate) - a) * 2];
            Array.Copy(s, a * 2, span, 0, span.Length);
            return MixCeiling.Loudest(span, 2, Rate, median, MixCeiling.Meter.Mono, 1)[0].db;
        }

        private static (int, int, string) Shot(double at, string name) => ((int)(at * Rate), (int)(0.3 * Rate), name);

        [Test]
        public void TheGlassAndTheOwlTopTheOrderTheChimesAndPopsSitUnder()
        {
            Assert.AreEqual(BeatLevel.TopDb, BeatLevel.Under("Glass"));
            Assert.AreEqual(BeatLevel.TopDb, BeatLevel.Under("Owl"));
            Assert.AreEqual(BeatLevel.StepDb, BeatLevel.Under("Rainbow"));
            foreach (var name in new[] { "Notice chime", "Stare chime", "Pop", "Fold", "Chime", "Write" })
                Assert.AreEqual(BeatLevel.ChimeDb, BeatLevel.Under(name), name);
            Assert.That(BeatLevel.ChimeDb - BeatLevel.TopDb, Is.InRange(2.0, 4.0), "round 16 (A2): the chimes and pops 2 to 3 dB under as heard (round 17: a line 1 dB lower than that)");
            Assert.Less(BeatLevel.TopDb, BeatLevel.StepDb);
            Assert.Less(BeatLevel.StepDb, BeatLevel.ChimeDb);
            foreach (var name in new[] { "Tick", "Whisper", "Leaf slide", "", null })
                Assert.IsNull(BeatLevel.Under(name), "small sounds name no beat: they are held at their source");
            // Round 18 (A1): the planks stood over the chimes' line; they have a line of their own, under it.
            Assert.AreEqual(BeatLevel.SmallDb, BeatLevel.Under("Plank"));
            Assert.Less(BeatLevel.ChimeDb, BeatLevel.SmallDb);
        }

        [Test]
        public void AWindowTakesTheLineOfTheMostImportantBeatSoundingInIt()
        {
            var shots = new List<(int, int, string)> { (1000, 500, "Pop"), (1200, 2000, "Glass"), (5000, 400, "Tick"), (6000, 400, "Pop") };
            Assert.AreEqual(BeatLevel.TopDb, BeatLevel.WindowUnder(shots, 1100, 1300), "the glass with pops under it may stand at the ceiling");
            Assert.AreEqual(BeatLevel.ChimeDb, BeatLevel.WindowUnder(shots, 900, 1200), "pops alone sit under it");
            Assert.AreEqual(0.0, BeatLevel.WindowUnder(shots, 5000, 5400), "a tick names no beat: the window is the ceiling's");
            Assert.AreEqual(BeatLevel.ChimeDb, BeatLevel.WindowUnder(shots, 5000, 6001), "a tick and a pop: the pop's line");
            Assert.AreEqual(0.0, BeatLevel.WindowUnder(shots, 3200, 5000), "nothing sounding");
            Assert.AreEqual(0.0, BeatLevel.WindowUnder(null, 0, 100));
            Assert.AreEqual(0.0, BeatLevel.WindowUnder(shots, 1300, 1300), "an empty window");
        }

        [Test]
        public void HoldLowersThePopsUnderTheGlassAndLeavesTheGlassAndTheRestAlone()
        {
            // Three bursts each +6.8 dB over the bed, under the ceiling: one is the glass, one is a rise's pops, one has no
            // one-shot in it at all (a bed swelling).
            var s = BedWithBursts(6.8, 2.0, 5.0, 8.0);
            var shots = new List<(int, int, string)> { Shot(2.0, "Glass"), Shot(5.0, "Pop"), Shot(5.05, "Tick") };
            var glass = LoudestBetween(s, 1.9, 2.4);
            var pops = LoudestBetween(s, 4.9, 5.4);
            Assert.Greater(pops, 6.0, "the pops stand where the glass does before the hold");
            var original = (float[])s.Clone();

            Assert.Greater(BeatLevel.Hold(s, 2, Rate, shots), 0);
            Assert.AreEqual(glass, LoudestBetween(s, 1.9, 2.4), 0.05, "the glass keeps its height");
            Assert.LessOrEqual(LoudestBetween(s, 4.9, 5.4), MixCeiling.OverDb - BeatLevel.ChimeDb + 0.05, "the pops sit under the glass");
            Assert.GreaterOrEqual(glass - LoudestBetween(s, 4.9, 5.4), 2.0, "an order: the glass 2 dB or more over the pops");
            for (var i = (int)(7.5 * Rate) * 2; i < s.Length; i++) Assert.AreEqual(original[i], s[i], "no beat, no hold: the ceiling's");
            for (var i = 0; i < (int)(4.5 * Rate) * 2; i++) Assert.AreEqual(original[i], s[i], "the glass's window untouched");
            Assert.LessOrEqual(MixCeiling.Worst(s, 2, Rate).db, MixCeiling.GateDb, "never over the gate");
        }

        [Test]
        public void HoldWithNoBeatsChangesNothingAndTheCeilingStillHoldsAfterIt()
        {
            var s = BedWithBursts(6.8, 3.0);
            var original = (float[])s.Clone();
            Assert.AreEqual(0, BeatLevel.Hold(s, 2, Rate, new List<(int, int, string)>()));
            Assert.AreEqual(0, BeatLevel.Hold(s, 2, Rate, new List<(int, int, string)> { Shot(3.0, "Tick") }));
            Assert.AreEqual(0, BeatLevel.Hold(s, 2, Rate, null));
            CollectionAssert.AreEqual(original, s);

            // A beat over the ceiling itself: the hold takes it to its own line, and the ceiling has nothing left to do.
            var loud = BedWithBursts(10.0, 3.0);
            Assert.Greater(BeatLevel.Hold(loud, 2, Rate, new List<(int, int, string)> { Shot(3.0, "Owl") }), 0);
            Assert.LessOrEqual(LoudestBetween(loud, 2.9, 3.4), MixCeiling.OverDb + 0.05);
            Assert.AreEqual(0, MixCeiling.Trim(loud, 2, Rate));
        }

        [Test]
        public void TheCeilingWithAPerWindowLineOfNothingIsTheCeiling()
        {
            var a = BedWithBursts(12.0, 4.0);
            var b = (float[])a.Clone();
            var c = (float[])a.Clone();
            MixCeiling.Trim(a, 2, Rate);
            MixCeiling.Trim(b, 2, Rate, _ => 0.0);
            MixCeiling.Trim(c, 2, Rate, _ => double.NaN);
            CollectionAssert.AreEqual(a, b);
            CollectionAssert.AreEqual(a, c);
        }
    }
}
