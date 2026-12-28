using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;

namespace Worldsmith.Tests
{
    /// <summary>
    /// How a world keeps its hours and what it sounds like (WorldBehaviour, WorldTone): a day town works from 6 to 18,
    /// gathers in the evening and sleeps from 21; a night town sleeps through the day, gathers at dusk and before dawn,
    /// and works through the dark. Villagers' lines and the film's night shots lean on both, so a town never wakes at
    /// the wrong hour and every biome has words of its own for each line that asks for them.
    /// </summary>
    public class WorldBehaviourTests
    {
        private static readonly string[] Biomes = { "meadow", "desert", "volcanic", "tundra", "jungle", "archipelago", "crystal" };

        private static WorldBehaviour Day() => WorldBehaviour.For(new WorldSpec { seed = "a fishing village" });
        private static WorldBehaviour Night() => WorldBehaviour.For(new WorldSpec { seed = "a town", nocturnal = true });

        [Test]
        public void ADayTownWorksByDayGathersInTheEveningAndSleepsAtNight()
        {
            var day = Day();
            for (var h = 0; h < 24; h++)
            {
                var want = h < 6 || h >= 21 ? DayPhase.Asleep : h >= 18 ? DayPhase.Social : DayPhase.Working;
                Assert.AreEqual(want, day.PhaseAt(h), $"{h}:00");
            }
        }

        [Test]
        public void ANightTownSleepsThroughTheDayAndWorksThroughTheDark()
        {
            var night = Night();
            for (var h = 0; h < 24; h++)
            {
                var want = h >= 6 && h < 17 ? DayPhase.Asleep
                    : h >= 17 && h < 20 || h >= 4 && h < 6 ? DayPhase.Social
                    : DayPhase.Working;
                Assert.AreEqual(want, night.PhaseAt(h), $"{h}:00");
            }
            Assert.AreEqual(DayPhase.Asleep, night.PhaseAt(12f), "a night town is asleep at noon");
            Assert.AreEqual(DayPhase.Working, night.PhaseAt(0f), "and at work at midnight");
        }

        [Test]
        public void HoursPastADayOrBeforeItWrapRound()
        {
            foreach (var b in new[] { Day(), Night() })
                foreach (var h in new[] { 0.5f, 5.99f, 6f, 12.25f, 17.5f, 20f, 23.9f })
                {
                    Assert.AreEqual(b.PhaseAt(h), b.PhaseAt(h + 24f), $"{h} and a day later");
                    Assert.AreEqual(b.PhaseAt(h), b.PhaseAt(h + 72f), $"{h} and three days later");
                    Assert.AreEqual(b.PhaseAt(h), b.PhaseAt(h - 24f), $"{h} and a day before");
                }
        }

        [Test]
        public void ASimulationStartsWhenItsTownIsAwake()
        {
            Assert.AreEqual(8f, Day().StartHour);
            Assert.AreEqual(18f, Night().StartHour);
            Assert.AreNotEqual(DayPhase.Asleep, Day().PhaseAt(Day().StartHour));
            Assert.AreNotEqual(DayPhase.Asleep, Night().PhaseAt(Night().StartHour));
        }

        [Test]
        public void ANightTownSaysTonightAndLastNight()
        {
            var day = Day();
            Assert.AreEqual(("day", "today", "tomorrow", "yesterday"), (day.Waking, day.Now, day.Next, day.Prev));
            var night = Night();
            Assert.AreEqual(("night", "tonight", "tomorrow night", "last night"), (night.Waking, night.Now, night.Next, night.Prev));
        }

        [Test]
        public void ATownReadsAsNocturnalFromItsTitleSeedOrOpeningLine()
        {
            Assert.IsTrue(WorldBehaviour.For(new WorldSpec { title = "The Town That Sleeps By Day" }).Nocturnal);
            Assert.IsTrue(WorldBehaviour.For(new WorldSpec { seed = "lanterns", openingLine = "At nightfall the market stirs." }).Nocturnal);
            Assert.IsFalse(WorldBehaviour.For(new WorldSpec { seed = "a quiet village", openingLine = "Night falls. Everyone sleeps." }).Nocturnal,
                "night alone, without anyone waking, is not a night town");
            Assert.IsFalse(WorldBehaviour.For(null).Nocturnal);
        }

        [Test]
        public void EveryBiomeHasWordsForEveryLine()
        {
            foreach (var biome in Biomes)
            {
                var t = WorldTone.For(biome);
                foreach (var (what, words) in new[] { ("ground", t.Ground), ("sound", t.Sound), ("dusk", t.Dusk), ("dark", t.Dark), ("far", t.Far), ("air", t.Air) })
                    Assert.IsFalse(string.IsNullOrWhiteSpace(words), $"{biome} has no words for its {what}");
            }
        }

        [Test]
        public void NoTwoBiomesShareTheirGroundOrSound()
        {
            var ground = new HashSet<string>();
            var sound = new HashSet<string>();
            foreach (var biome in Biomes)
            {
                var t = WorldTone.For(biome);
                Assert.IsTrue(ground.Add(t.Ground), $"{biome} shares its ground, {t.Ground}");
                Assert.IsTrue(sound.Add(t.Sound), $"{biome} shares its sound, {t.Sound}");
            }
        }

        [Test]
        public void ABiomeIsReadWhateverItsCaseOrSpacingAndAnUnknownOneIsAMeadow()
        {
            Assert.AreEqual("sand", WorldTone.For("  Desert ").Ground);
            Assert.AreEqual("ash", WorldTone.For("VOLCANIC").Ground);
            foreach (var odd in new[] { null, "", "   ", "moon", "glacier" })
                Assert.AreEqual(WorldTone.For("meadow").Sound, WorldTone.For(odd).Sound, $"\"{odd}\"");
            Assert.AreEqual("glass", WorldBehaviour.For(new WorldSpec { biome = "crystal" }).Tone.Ground, "a world carries its biome's tone");
        }
    }
}
