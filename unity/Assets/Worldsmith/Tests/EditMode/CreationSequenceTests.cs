using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Flow;

namespace Worldsmith.Tests
{
    public class CreationSequenceTests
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
        public void PhasesRunInOrder()
        {
            var s = new CreationSequence("a jungle temple of frogs", World());
            Assert.Less(0f, s.WritingEnd);
            Assert.Less(s.WritingEnd, s.InkBleedEnd);
            Assert.Less(s.InkBleedEnd, s.FoldUpEnd);
            Assert.Less(s.FoldUpEnd, s.BuildingsEnd);
            Assert.Less(s.BuildingsEnd, s.VillagersEnd);
            Assert.Less(s.VillagersEnd, s.WaveAt);
            Assert.AreEqual(CreationPhase.Writing, s.PhaseAt(0f));
            Assert.AreEqual(CreationPhase.Done, s.PhaseAt(s.Duration + 0.01f));
        }

        [Test]
        public void WholeMomentFitsTheDesignedNineSeconds()
        {
            var longSeed = new string('x', 140);
            var s = new CreationSequence(longSeed, World(6));
            Assert.LessOrEqual(s.WritingEnd, CreationSequence.MaxWritingSeconds + 1e-4f, "long seeds are squeezed, not slowed");
            Assert.LessOrEqual(s.Duration, 9.5f);
        }

        [Test]
        public void LettersAppearOneAtATimeThenAll()
        {
            var s = new CreationSequence("hello world", World());
            Assert.AreEqual(0, s.LettersVisible(0f));
            Assert.AreEqual(1, s.LettersVisible(0.001f));
            Assert.AreEqual(11, s.LettersVisible(s.WritingEnd));
            Assert.LessOrEqual(s.LettersVisible(s.WritingEnd * 0.5f), 7);
        }

        [Test]
        public void BuildingsUnfoldFromTheCentreOut()
        {
            var s = new CreationSequence("a quiet harbour town", World());
            CollectionAssert.AreEqual(new[] { "hearth", "mill", "edge" }, s.BuildingOrder);
            Assert.Less(s.BuildingStart("hearth").Value, s.BuildingStart("mill").Value);
            Assert.AreEqual(0.09f, s.BuildingStart("mill").Value - s.BuildingStart("hearth").Value, 1e-4f);
            Assert.IsNull(s.BuildingStart("nope"));
            Assert.AreEqual(1f, s.Building("nope", 0f), "unknown ids never stay hidden");
        }

        [Test]
        public void ProgressValuesStayInRangeAndFinish()
        {
            var s = new CreationSequence("a desert of lanterns", World());
            for (float t = -1f; t < s.Duration + 1f; t += 0.05f)
            {
                foreach (var v in new[] { s.InkBleed(t), s.Layer(0, t), s.Layer(2, t), s.Building("edge", t), s.Villager(2, t) })
                    Assert.That(v, Is.InRange(0f, 1.0001f));
            }
            Assert.AreEqual(1f, s.Layer(2, s.FoldUpEnd), 1e-4f);
            Assert.AreEqual(1f, s.Building("edge", s.BuildingsEnd), 1e-4f);
            Assert.AreEqual(1f, s.Villager(2, s.VillagersEnd), 1e-4f);
        }

        [Test]
        public void InkBleedsWhileTheSentenceIsStillBeingWritten()
        {
            var s = new CreationSequence("a fishing village on a sleeping volcano", World());
            Assert.Less(s.InkBleedStart, s.WritingEnd, "the ink starts before the last letter");
            Assert.Greater(s.InkBleedStart, 0f, "but only once a few words are down");
            Assert.Greater(s.InkBleed(s.WritingEnd), 0f);
            Assert.Less(s.InkBleed(s.WritingEnd), 1f);
            Assert.AreEqual(0f, s.InkBleed(s.InkBleedStart), 1e-5f);
            var bleed = System.Linq.Enumerable.First(s.Cues, c => c.Kind == CueKind.Bleed);
            Assert.AreEqual(s.InkBleedStart, bleed.Time, 1e-5f);
        }

        [Test]
        public void LayersFoldOneAfterAnotherAndHousesWaitForTheLastSheet()
        {
            var s = new CreationSequence("a fishing village", World());
            Assert.AreEqual(CreationSequence.LayerStagger, s.LayerStart(1) - s.LayerStart(0), 1e-5f);
            Assert.AreEqual(0f, s.LayerLinear(2, s.LayerStart(2)), 1e-5f);
            Assert.AreEqual(1f, s.LayerLinear(2, s.FoldUpEnd), 1e-5f);
            var firstHouse = s.BuildingStart(s.BuildingOrder[0]).Value;
            Assert.Greater(s.LayerLinear(2, firstHouse), 0.7f, "the last sheet has landed before the first house pops");
        }

        [Test]
        public void EmptyWorldStillEnds()
        {
            var s = new CreationSequence("", new WorldSpec());
            Assert.AreEqual(CreationPhase.Done, s.PhaseAt(s.Duration));
            Assert.AreEqual(0, s.LettersVisible(5f));
        }
    }
}
