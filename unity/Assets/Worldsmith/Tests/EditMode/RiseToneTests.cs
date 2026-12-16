using System;
using NUnit.Framework;
using Worldsmith.Core.Audio;

namespace Worldsmith.Tests
{
    public class RiseToneTests
    {
        [Test]
        public void TheFirstWorldRisesAsMadeAndLaterOnesFourDbUnder()
        {
            Assert.AreEqual(1f, RiseTone.Gain(0));
            Assert.AreEqual(-4.0, 20.0 * Math.Log10(RiseTone.Gain(1)), 1e-4);
            Assert.AreEqual(RiseTone.Gain(1), RiseTone.Gain(5), "every later world alike, not ever quieter");
        }

        [Test]
        public void EachLandHasItsOwnPitch()
        {
            Assert.AreEqual(Math.Pow(2, 3 / 12.0), RiseTone.Pitch("crystal"), 1e-5, "crystal three semitones up");
            Assert.AreEqual(Math.Pow(2, -2 / 12.0), RiseTone.Pitch(" Desert "), 1e-5, "the dunes two down");
            Assert.AreEqual(1f, RiseTone.Pitch("volcanic"), "the first world's volcano as made");
            Assert.AreEqual(1f, RiseTone.Pitch(null));
            Assert.AreNotEqual(RiseTone.Pitch("crystal"), RiseTone.Pitch("desert"), "the coda's two rises differ");
        }
    }
}
