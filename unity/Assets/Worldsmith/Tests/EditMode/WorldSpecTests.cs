using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;

namespace Worldsmith.Tests
{
    /// <summary>
    /// The world's plain data (WorldSpec, Cell, TickResponse): a cell's bounds, distance, equality and text form, finding
    /// a structure or villager by id, and that a freshly made world or tick is empty rather than null, so the simulation
    /// and the offline brain can read a world the relay sent with fields left out.
    /// </summary>
    public class WorldSpecTests
    {
        [Test]
        public void ACellIsOnTheIslandOnlyInsideTheGrid()
        {
            Assert.IsTrue(new Cell(0, 0).InBounds);
            Assert.IsTrue(new Cell(WorldLimits.Grid - 1, WorldLimits.Grid - 1).InBounds);
            foreach (var off in new[] { new Cell(-1, 0), new Cell(0, -1), new Cell(WorldLimits.Grid, 0), new Cell(0, WorldLimits.Grid) })
                Assert.IsFalse(off.InBounds, off.ToString());
        }

        [Test]
        public void TheManhattanDistanceIsSymmetricAndZeroToItself()
        {
            var a = new Cell(2, 9);
            var b = new Cell(11, 4);
            Assert.AreEqual(14, a.Manhattan(b));
            Assert.AreEqual(a.Manhattan(b), b.Manhattan(a));
            Assert.AreEqual(0, a.Manhattan(a));
        }

        [Test]
        public void EqualCellsAreOneKeyAndPrintAsXCommaY()
        {
            var a = new Cell(3, 7);
            Assert.IsTrue(a.Equals(new Cell(3, 7)));
            Assert.IsTrue(a.Equals((object)new Cell(3, 7)));
            Assert.IsFalse(a.Equals(new Cell(7, 3)), "x and y are not interchangeable");
            Assert.IsFalse(a.Equals("3,7"));
            var set = new HashSet<Cell> { a, new Cell(3, 7), new Cell(7, 3) };
            Assert.AreEqual(2, set.Count);
            Assert.AreEqual("3,7", a.ToString());
            Assert.IsTrue(Cell.TryParseTarget("cell:" + a, out var back), "a cell's text form reads back as a target");
            Assert.AreEqual(a, back);
        }

        [Test]
        public void AStructureOrVillagerIsFoundByItsId()
        {
            var w = new WorldSpec
            {
                structures = { new StructurePlan { id = "well", name = "The Warm Well" }, new StructurePlan { id = "forge" } },
                villagers = { new VillagerPlan { id = "tobin", name = "Tobin" } },
            };
            Assert.AreEqual("The Warm Well", w.FindStructure("well").name);
            Assert.AreEqual("Tobin", w.FindVillager("tobin").name);
            Assert.IsNull(w.FindStructure("Well"), "ids are matched exactly");
            Assert.IsNull(w.FindVillager("nobody"));
            Assert.IsNull(w.FindStructure(null));
        }

        [Test]
        public void ANewWorldAndTickAreEmptyNotNull()
        {
            var w = new WorldSpec();
            Assert.IsNotNull(w.palette);
            Assert.IsNotNull(w.structures);
            Assert.IsNotNull(w.villagers);
            Assert.IsNotNull(w.events);
            Assert.IsFalse(w.nocturnal);
            Assert.IsNull(w.FindStructure("well"));
            var tick = new TickResponse();
            Assert.IsNotNull(tick.intents);
            Assert.IsEmpty(tick.intents);
        }
    }
}
