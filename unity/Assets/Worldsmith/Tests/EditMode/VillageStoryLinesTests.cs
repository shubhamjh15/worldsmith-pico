using NUnit.Framework;
using System.Linq;
using Worldsmith.Core;

namespace Worldsmith.Tests
{
    /// <summary>
    /// The lines the village writes when something real happens (VillageStory): how a villager visits a landmark, the
    /// sight they bring back, a goal reached, the smaller goal that follows, the giant's gift and the rainbow, and the
    /// "cell:x,y" targets the planner speaks in (Cell.TryParseTarget). The chronicle reads these aloud on film.
    /// </summary>
    public class VillageStoryLinesTests
    {
        private static StructurePlan S(string kind, string name) => new StructurePlan { id = kind, kind = kind, name = name };

        [Test]
        public void EachLandmarkIsVisitedInItsOwnWay()
        {
            Assert.AreEqual("climbed the Ember Watch", VillageStory.Visit(S("tower", "Ember Watch")));
            Assert.AreEqual("put both hands on Giant's Arch", VillageStory.Visit(S("monument", "Giant's Arch")), "a name with 's takes no article");
            Assert.AreEqual("leaned far over the Warm Well", VillageStory.Visit(S("well", "The Warm Well")));
            Assert.AreEqual("walked to the very end of the Long Pier", VillageStory.Visit(S("dock", "Long Pier")));
            Assert.AreEqual("went alone to the Salt Cottage", VillageStory.Visit(S("house", "Salt Cottage")));
            Assert.AreEqual("went alone to the square", VillageStory.Visit(null), "no landmark at all");
        }

        [Test]
        public void ASightBelongsToItsBiomeAndAnyPickFindsOne()
        {
            var a = VillageStory.SightFor("desert", 0);
            StringAssert.Contains("sand", a.Told);
            Assert.AreEqual(a.Told, VillageStory.SightFor(" DESERT ", 0).Told, "case and spacing don't matter");
            Assert.AreEqual(a.Told, VillageStory.SightFor("desert", 3).Told, "a pick past the list wraps round");
            foreach (var pick in new[] { -7, -1, 0, 1, 99, int.MaxValue, int.MinValue })
            {
                var s = VillageStory.SightFor("volcanic", pick);
                Assert.IsFalse(string.IsNullOrWhiteSpace(s.Told), $"pick {pick}");
                Assert.IsFalse(string.IsNullOrWhiteSpace(s.Seen), $"pick {pick}");
            }
            Assert.AreEqual(VillageStory.SightFor("meadow", 1).Told, VillageStory.SightFor("moon", 1).Told, "an unknown biome sees what a meadow sees");
            Assert.AreEqual(VillageStory.SightFor("meadow", 0).Told, VillageStory.SightFor(null, 0).Told);
        }

        [Test]
        public void ADiscoveryLineJoinsTheVisitAndTheSight()
        {
            var sight = new Sight { Told = "swore the sea glowed", Seen = "The sea was glowing." };
            Assert.AreEqual("Ilsa climbed the Ember Watch and swore the sea glowed.",
                VillageStory.DiscoveryLine("Ilsa", S("tower", "Ember Watch"), sight));
        }

        [Test]
        public void AGoalReachedIsToldInThreeShapesAndCountsItsDays()
        {
            var forge = S("workshop", "Ember Smithy");
            var first = VillageStory.GoalDoneLine("Tobin", "forge a bell for the tower", forge, 5, 0);
            StringAssert.StartsWith("After 5 days at the Ember Smithy, Tobin finally managed to ", first);
            StringAssert.StartsWith("Tobin set out to ", VillageStory.GoalDoneLine("Tobin", "forge a bell for the tower", forge, 5, 1));
            StringAssert.EndsWith("The Ember Smithy was witness.", VillageStory.GoalDoneLine("Tobin", "forge a bell for the tower", forge, 5, 1));
            StringAssert.StartsWith("It is done: Tobin managed to ", VillageStory.GoalDoneLine("Tobin", "forge a bell for the tower", forge, 5, 2));
            StringAssert.StartsWith("After a single day at the village, ", VillageStory.GoalDoneLine("Tobin", "forge a bell", null, 1, 0));
            Assert.AreEqual(first, VillageStory.GoalDoneLine("Tobin", "forge a bell for the tower", forge, 5, 3), "the shapes cycle");
            StringAssert.EndsWith(".", VillageStory.GoalDoneLine("Tobin", "forge a bell", forge, 2, -1), "a negative pick still finds a shape");
        }

        [Test]
        public void TheNextGoalFitsWhereTheWorkHappenedAndIsSteady()
        {
            var smith = new VillagerPlan { id = "tobin", role = "smith", goal = "forge a bell" };
            var forge = S("workshop", "Ember Smithy");
            for (var done = 0; done < 6; done++)
            {
                var next = VillageStory.NextGoal(smith, forge, "Ilsa", Temper.Steady, done);
                Assert.IsFalse(string.IsNullOrWhiteSpace(next));
                Assert.AreEqual(next, VillageStory.NextGoal(smith, forge, "Ilsa", Temper.Steady, done), "the same villager picks the same next goal");
                Assert.IsFalse(next.Contains("{"), next);
            }
            var any = string.Join(" | ", new[] { 0, 1, 2 }.Select(d => VillageStory.NextGoal(smith, forge, "Ilsa", Temper.Steady, d)));
            StringAssert.Contains("Ilsa", any, "a friend's name shows up among a smith's next goals");
            var noFriend = string.Join(" | ", new[] { 0, 1, 2 }.Select(d => VillageStory.NextGoal(smith, forge, "  ", Temper.Steady, d)));
            StringAssert.Contains("a neighbour", noFriend, "without a friend it's a neighbour");
            var fisher = new VillagerPlan { id = "mara", role = "fisher", goal = "a full net" };
            var dock = string.Join(" | ", new[] { 0, 1, 2, 3 }.Select(d => VillageStory.NextGoal(fisher, null, "Ilsa", Temper.Steady, d)));
            StringAssert.Contains("water", dock, "a fisher with no place still gets a dock goal from the role");
        }

        [Test]
        public void TheGiantsGiftFitsTheFindersTrade()
        {
            Assert.AreEqual("a hammer that weighs nothing at all", VillageStory.GiftThing(new VillagerPlan { role = "blacksmith" }, "meadow", 0));
            Assert.AreEqual("a fish folded out of silver paper", VillageStory.GiftThing(new VillagerPlan { role = "fisher" }, "meadow", 0));
            var odd = VillageStory.GiftThing(new VillagerPlan { role = "storyteller" }, "meadow", 4);
            Assert.AreEqual(VillageStory.GiftThing(new VillagerPlan { role = "storyteller" }, "meadow", 1), odd, "any other trade picks from three, wrapping round");
            Assert.AreEqual("Tobin found the giant's gift by the Warm Well: a cup that is never quite empty.",
                VillageStory.GiftFoundLine("Tobin", S("well", "The Warm Well"), "a cup that is never quite empty"));
            StringAssert.Contains("by the square:", VillageStory.GiftFoundLine("Tobin", null, "a key"));
        }

        [Test]
        public void TheRainbowStandsOverAPlaceOrTheVillage()
        {
            Assert.AreEqual("Sun through the giant's rain: a rainbow stood over the Ash Terraces.", VillageStory.RainbowLine(S("farm", "Ash Terraces")));
            Assert.AreEqual("Sun through the giant's rain: a rainbow stood over the village.", VillageStory.RainbowLine(null));
        }

        [Test]
        public void ATargetCellIsReadOnlyWhenItIsWellFormedAndOnTheIsland()
        {
            Assert.IsTrue(Cell.TryParseTarget("cell:3,12", out var c));
            Assert.AreEqual(new Cell(3, 12), c);
            Assert.IsTrue(Cell.TryParseTarget("cell:0,15", out _));
            foreach (var bad in new[] { null, "", "3,12", "cell:", "cell:3", "cell:3,12,1", "cell:a,b", "cell:16,0", "cell:-1,4", "Cell:3,12", "structure:well" })
                Assert.IsFalse(Cell.TryParseTarget(bad, out _), $"\"{bad}\"");
        }
    }
}
