using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Flow;

namespace Worldsmith.Tests
{
    public class CreationCueTests
    {
        private static WorldSpec World(int villagers = 3) => new WorldSpec
        {
            structures = new List<StructurePlan>
            {
                new StructurePlan { id = "edge", cell = new Cell(0, 0) },
                new StructurePlan { id = "hearth", cell = new Cell(7, 8) },
                new StructurePlan { id = "mill", cell = new Cell(10, 10) },
            },
            villagers = new List<VillagerPlan>(new VillagerPlan[villagers]),
        };

        [Test]
        public void EveryMomentHasOneCue()
        {
            var s = new CreationSequence("a lighthouse on a cliff", World());
            var cues = s.Cues;
            Assert.AreEqual(1, cues.Count(c => c.Kind == CueKind.Write));
            Assert.AreEqual(1, cues.Count(c => c.Kind == CueKind.Bleed));
            Assert.AreEqual(CreationSequence.LayerCount, cues.Count(c => c.Kind == CueKind.Fold));
            Assert.AreEqual(3, cues.Count(c => c.Kind == CueKind.Pop));
            Assert.AreEqual(3, cues.Count(c => c.Kind == CueKind.Stand));
            Assert.AreEqual(1, cues.Count(c => c.Kind == CueKind.Wave));
        }

        [Test]
        public void CuesAreInTimeOrderAndMatchTheTimeline()
        {
            var s = new CreationSequence("a lighthouse on a cliff", World());
            for (int i = 1; i < s.Cues.Count; i++) Assert.LessOrEqual(s.Cues[i - 1].Time, s.Cues[i].Time);
            foreach (var pop in s.Cues.Where(c => c.Kind == CueKind.Pop))
                Assert.AreEqual(s.BuildingStart(pop.StructureId).Value, pop.Time, 1e-5f);
            Assert.AreEqual(s.WaveAt, s.Cues.Last().Time, 1e-5f);
            Assert.AreEqual(CueKind.Wave, s.Cues.Last().Kind);
        }

        [TestCase(1f / 72f)]
        [TestCase(1f / 90f)]
        [TestCase(0.25f)]
        public void AnyFrameRateHearsEachCueExactlyOnce(float frame)
        {
            var s = new CreationSequence("a lighthouse on a cliff", World());
            var heard = new List<CreationCue>();
            float last = -1f;
            for (float t = 0f; t <= s.Duration + 1f; t += frame)
            {
                heard.AddRange(s.CuesBetween(last, t));
                last = t;
            }
            Assert.AreEqual(s.Cues.Count, heard.Count);
        }

        [Test]
        public void NoVillagersMeansNoWave()
        {
            var s = new CreationSequence("an empty dune", World(0));
            Assert.IsFalse(s.Cues.Any(c => c.Kind == CueKind.Wave || c.Kind == CueKind.Stand));
        }

        [Test]
        public void BackwardsOrEmptyWindowsHearNothing()
        {
            var s = new CreationSequence("a lighthouse on a cliff", World());
            Assert.IsEmpty(s.CuesBetween(2f, 2f));
            Assert.IsEmpty(s.CuesBetween(3f, 1f));
        }
    }
}
