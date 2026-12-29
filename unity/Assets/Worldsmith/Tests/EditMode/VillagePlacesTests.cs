using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;

namespace Worldsmith.Tests
{
    /// <summary>
    /// Where villagers go and what they hold (VillagePlaces): the gathering place, the island's landmark, the place a
    /// role or goal points to (never someone else's house), the structure nearest a cell or named in a line, and the
    /// tool in a villager's hands. The chronicle, the whispers and the film's framing all lean on these.
    /// </summary>
    public class VillagePlacesTests
    {
        private static StructurePlan S(string id, string kind, string name, int x = 0, int y = 0, string hero = null) =>
            new StructurePlan { id = id, kind = kind, name = name, cell = new Cell(x, y), heroPrompt = hero };

        private static WorldSpec Village() => new WorldSpec
        {
            structures = new List<StructurePlan>
            {
                S("h1", "house", "Salt Cottage", 2, 2),
                S("h2", "house", "The Blue Door", 3, 9),
                S("forge", "workshop", "Ember Smithy", 8, 3),
                S("pier", "dock", "Long Pier", 14, 8),
                S("well", "well", "The Warm Well", 7, 7),
                S("tower", "tower", "Gull Tower", 12, 12),
            },
        };

        [Test]
        public void TheVillageGathersAtTheWellThenTheMarketThenItsFirstStructure()
        {
            Assert.AreEqual("well", VillagePlaces.Gathering(Village()));
            var market = new WorldSpec { structures = { S("m", "market", "Fig Market"), S("t", "tower", "Gull Tower") } };
            Assert.AreEqual("m", VillagePlaces.Gathering(market));
            var bare = new WorldSpec { structures = { S("t", "tower", "Gull Tower"), S("h", "house", "Salt Cottage") } };
            Assert.AreEqual("t", VillagePlaces.Gathering(bare));
            Assert.IsNull(VillagePlaces.Gathering(new WorldSpec()));
            Assert.IsNull(VillagePlaces.Gathering(null));
        }

        [Test]
        public void TheLandmarkIsTheHeroModelThenAMonumentTowerTempleOrBridge()
        {
            Assert.AreEqual("tower", VillagePlaces.Landmark(Village()));
            var w = Village();
            w.structures.Add(S("arch", "monument", "Giant's Arch"));
            Assert.AreEqual("arch", VillagePlaces.Landmark(w), "a monument comes before a tower");
            w.structures[2].heroPrompt = "a smithy with a chimney like a curled fern";
            Assert.AreEqual("forge", VillagePlaces.Landmark(w), "a structure with its own hero model comes first");
            var plain = new WorldSpec { structures = { S("h", "house", "Salt Cottage"), S("w", "well", "The Warm Well") } };
            Assert.AreEqual("w", VillagePlaces.Landmark(plain), "with none of those, the gathering place");
            Assert.IsNull(VillagePlaces.Landmark(null));
        }

        [Test]
        public void ARoleLeadsToItsWorkplace()
        {
            var w = Village();
            Assert.AreEqual("forge", VillagePlaces.RolePlace(w, new VillagerPlan { role = "blacksmith", home = "h1" }));
            Assert.AreEqual("pier", VillagePlaces.RolePlace(w, new VillagerPlan { role = "fisher", home = "h1" }));
            Assert.AreEqual("tower", VillagePlaces.RolePlace(w, new VillagerPlan { role = "lookout", home = "h1" }));
            Assert.AreEqual("workshop", VillagePlaces.RoleKind(new VillagerPlan { role = "Lens Grinder" }));
            Assert.AreEqual("temple", VillagePlaces.RoleKind(new VillagerPlan { role = "keeper of the shrine" }));
            Assert.IsNull(VillagePlaces.RoleKind(new VillagerPlan { role = "storyteller" }));
        }

        [Test]
        public void AGoalThatNamesAPlaceLeadsThere()
        {
            var plan = new VillagerPlan { role = "storyteller", goal = "Tell a story at the Long Pier every night", home = "h1" };
            Assert.AreEqual("pier", VillagePlaces.GoalPlace(Village(), plan));
            Assert.AreEqual("well", VillagePlaces.GoalPlace(Village(), plan, "Keep the Warm Well clean"), "a goal passed in wins over the plan's");
        }

        [Test]
        public void AVillagerNeverHeadsForSomeoneElsesHouse()
        {
            var w = Village();
            var guest = new VillagerPlan { role = "painter", goal = "Paint the blue door", home = "h1" };
            Assert.IsNull(VillagePlaces.GoalPlace(w, guest), "the Blue Door is someone else's house");
            var owner = new VillagerPlan { role = "painter", goal = "Paint the blue door", home = "h2" };
            Assert.AreEqual("h2", VillagePlaces.GoalPlace(w, owner), "but its own house is fine");
        }

        [Test]
        public void NoPlaceWhenNothingFitsOrNothingIsGiven()
        {
            Assert.IsNull(VillagePlaces.GoalPlace(Village(), new VillagerPlan { role = "dreamer", goal = "See the moon", home = "h1" }));
            Assert.IsNull(VillagePlaces.RolePlace(null, new VillagerPlan { role = "fisher" }));
            Assert.IsNull(VillagePlaces.RolePlace(Village(), null));
        }

        [Test]
        public void TheNearestStructureToACellAndTiesGoToTheEarlierOne()
        {
            var w = Village();
            Assert.AreEqual("well", VillagePlaces.Nearest(w, new Cell(7, 6)).id);
            Assert.AreEqual("pier", VillagePlaces.Nearest(w, new Cell(15, 8)).id);
            var tie = new WorldSpec { structures = { S("a", "house", "A", 0, 0), S("b", "house", "B", 2, 0) } };
            Assert.AreEqual("a", VillagePlaces.Nearest(tie, new Cell(1, 0)).id);
            Assert.IsNull(VillagePlaces.Nearest(new WorldSpec(), new Cell(1, 1)));
            Assert.IsNull(VillagePlaces.Nearest(null, new Cell(1, 1)));
        }

        [Test]
        public void AStructureNamedInALineIsFoundAndTheLongestNameWins()
        {
            var w = Village();
            Assert.AreEqual("well", VillagePlaces.Named(w, "Rain poured over the warm well all night.").id, "found without its \"The\", in any case");
            Assert.AreEqual("h1", VillagePlaces.Named(w, "Smoke rose from Salt Cottage.").id);
            var nested = new WorldSpec { structures = { S("p", "dock", "Pier"), S("lp", "dock", "Long Pier") } };
            Assert.AreEqual("lp", VillagePlaces.Named(nested, "Boats tied up at the Long Pier.").id);
            Assert.IsNull(VillagePlaces.Named(w, "Nothing happened today."));
            Assert.IsNull(VillagePlaces.Named(w, ""));
        }

        [Test]
        public void EachTradeHasItsOwnToolInHand()
        {
            var cases = new (string role, string goal, string prop)[]
            {
                ("blacksmith", null, "the anvil"), ("lantern maker", null, "the lantern paper"), ("lens grinder", null, "the grinding wheel"),
                ("bell ringer", null, "the tuning fork"), ("stone carver", null, "the chisel"), ("fisher", null, "the nets"),
                ("merchant", null, "the scales"), ("lookout", null, "the spyglass"), ("farmer", null, "the roots"),
                ("water carrier", null, "the water jars"), ("priest", null, "the candles"), ("storyteller", "Tell a good one", "my tools"),
            };
            foreach (var (role, goal, prop) in cases)
                Assert.AreEqual(prop, VillagePlaces.Prop(new VillagerPlan { role = role, goal = goal }), role);
            Assert.AreEqual("the anvil", VillagePlaces.Prop(new VillagerPlan { role = "helper", goal = "Learn to forge a nail" }), "the goal counts too");
            Assert.AreEqual("my tools", VillagePlaces.Prop(null));
        }
    }
}
