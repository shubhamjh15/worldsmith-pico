using System;
using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    public class IslandShapeTests
    {
        private static WorldSpec Cove() => new WorldSpec
        {
            seed = "A fishing village built on the slopes of a sleeping volcano",
            biome = "volcanic",
            structures = new List<StructurePlan>
            {
                new StructurePlan { id = "well", kind = "well", cell = new Cell(8, 8) },
                new StructurePlan { id = "a", kind = "house", cell = new Cell(5, 10) },
                new StructurePlan { id = "b", kind = "house", cell = new Cell(11, 10) },
                new StructurePlan { id = "farm", kind = "farm", cell = new Cell(6, 5) },
                new StructurePlan { id = "pier", kind = "dock", cell = new Cell(8, 14) },
                new StructurePlan { id = "smithy", kind = "workshop", cell = new Cell(10, 6) },
                new StructurePlan { id = "smoke", kind = "workshop", cell = new Cell(6, 13) },
                new StructurePlan { id = "watch", kind = "tower", cell = new Cell(9, 2) },
            },
            events = new List<WorldEvent> { new WorldEvent { day = 4, kind = "eruption" } },
        };

        [Test]
        public void EveryBuildingStandsOnLand()
        {
            foreach (var key in new[] { 1, 42, -7, 123456, int.MaxValue })
            {
                var shape = IslandShape.For(Cove(), key);
                foreach (var s in Cove().structures)
                {
                    IslandShape.CellCentre(s.cell, out var x, out var z);
                    Assert.IsTrue(shape.OnLand(x, z, 0.03f), $"{s.id} at {s.cell} is in the sea for key {key}");
                }
            }
        }

        [Test]
        public void CornerBuildingsInsideTheAllowedAreaStayOnLand()
        {
            var world = new WorldSpec
            {
                biome = "meadow",
                structures = new List<StructurePlan>
                {
                    new StructurePlan { id = "a", kind = "house", cell = new Cell(2, 2) },
                    new StructurePlan { id = "b", kind = "house", cell = new Cell(13, 13) },
                    new StructurePlan { id = "c", kind = "house", cell = new Cell(2, 13) },
                    new StructurePlan { id = "d", kind = "house", cell = new Cell(13, 2) },
                },
            };
            var shape = IslandShape.For(world, 99);
            foreach (var s in world.structures)
            {
                IslandShape.CellCentre(s.cell, out var x, out var z);
                Assert.IsTrue(shape.OnLand(x, z, 0.02f), $"{s.id} is in the sea");
            }
        }

        [Test]
        public void CoastIsAnIslandNotASlab()
        {
            // A rounded square has nearly the same radius all round; a cut island has bays and capes.
            var raw = IslandShape.RawCoast(1234);
            float lo = float.MaxValue, hi = 0f;
            foreach (var r in raw) { lo = Math.Min(lo, r); hi = Math.Max(hi, r); }
            Assert.Greater(hi - lo, 0.08f);
            for (var i = 0; i < raw.Length; i++)
                Assert.LessOrEqual(raw[i], IslandShape.Box(IslandShape.AngleOf(i), IslandShape.MaxTop) + 2f * IslandShape.TerraceStep + 1e-5f, "the rock stays on the page");
            Assert.AreNotEqual(IslandShape.RawCoast(1)[10], IslandShape.RawCoast(2)[10], "each world cuts its own coast");
            CollectionAssert.AreEqual(IslandShape.RawCoast(77), IslandShape.RawCoast(77), "the same key, the same coast");
        }

        [Test]
        public void SheetsStepInAndTheSeaSurroundsThem()
        {
            var shape = IslandShape.For(Cove(), 5);
            for (var i = 0; i < IslandShape.Segments; i++)
            {
                Assert.Greater(shape.LayerRadius(0, i), shape.LayerRadius(1, i));
                Assert.Greater(shape.LayerRadius(1, i), shape.LayerRadius(2, i));
                Assert.GreaterOrEqual(shape.Sea[i], shape.LayerRadius(0, i));
                Assert.LessOrEqual(shape.Sea[i], IslandShape.Box(IslandShape.AngleOf(i), IslandShape.MaxSea) + 1e-5f);
            }
        }

        [Test]
        public void TheSentenceChoosesTheLandmark()
        {
            Assert.AreEqual(Landmark.Volcano, IslandShape.LandmarkFor("meadow", "a town under a sleeping volcano"));
            Assert.AreEqual(Landmark.Crystals, IslandShape.LandmarkFor("crystal", "Islands of singing crystal"));
            Assert.AreEqual(Landmark.Dunes, IslandShape.LandmarkFor("desert", "A caravan town"));
            Assert.AreEqual(Landmark.Peak, IslandShape.LandmarkFor("tundra", ""));
            Assert.AreEqual(Landmark.Islets, IslandShape.LandmarkFor("archipelago", null));
            Assert.AreEqual(Landmark.Hill, IslandShape.LandmarkFor(null, null));
        }

        [Test]
        public void TheVolcanoStandsClearOfTheVillageAndTheBoatsComeOut()
        {
            var shape = IslandShape.For(Cove(), 5);
            Assert.AreEqual(Landmark.Volcano, shape.Landmark);
            Assert.Greater(shape.LandmarkRadius, 0.08f);
            foreach (var s in Cove().structures)
            {
                IslandShape.CellCentre(s.cell, out var x, out var z);
                var gap = Math.Sqrt((x - shape.LandmarkX) * (x - shape.LandmarkX) + (z - shape.LandmarkZ) * (z - shape.LandmarkZ));
                Assert.Greater(gap, shape.LandmarkRadius, $"the volcano sits on {s.id}");
            }
            Assert.IsTrue(shape.OnLand(shape.LandmarkX, shape.LandmarkZ, shape.LandmarkRadius * 0.9f), "the volcano stands on land");
            Assert.AreEqual(Shore.Sea, shape.Shore);
            Assert.GreaterOrEqual(shape.Boats, 2, "a fishing village has boats");
            Assert.IsFalse(float.IsNaN(shape.Harbour), "boats gather off the pier");
        }

        [Test]
        public void DesertsStandInSandWithNoBoats()
        {
            var world = new WorldSpec { biome = "desert", seed = "A desert caravan town", structures = new List<StructurePlan> { new StructurePlan { id = "w", kind = "well", cell = new Cell(8, 8) } } };
            var shape = IslandShape.For(world, 3);
            Assert.AreEqual(Shore.Sand, shape.Shore);
            Assert.AreEqual(0, shape.Boats);
            Assert.AreEqual(Landmark.Dunes, shape.Landmark);
        }

        [Test]
        public void EruptionRumblesEruptsAndCalms()
        {
            var w = Cove();
            Assert.AreEqual(0f, IslandShape.Eruption(w, 2 * 24f + 12f));
            var rumble = IslandShape.Eruption(w, 4 * 24f - 3f);
            Assert.That(rumble, Is.InRange(0.1f, 0.4f));
            Assert.AreEqual(1f, IslandShape.Eruption(w, 4 * 24f + 6f), 1e-4f);
            var calming = IslandShape.Eruption(w, 5 * 24f + 6f);
            Assert.That(calming, Is.InRange(0.01f, 0.99f));
            Assert.AreEqual(0f, IslandShape.Eruption(w, 7 * 24f));
            Assert.AreEqual(0f, IslandShape.Eruption(new WorldSpec(), 100f));
        }

        [Test]
        public void EmptyWorldsStillMakeAnIsland()
        {
            var shape = IslandShape.For(new WorldSpec(), 0);
            Assert.AreEqual(IslandShape.Segments, shape.Top.Length);
            Assert.IsTrue(shape.OnLand(0f, 0f));
            shape = IslandShape.For(null, 0);
            Assert.AreEqual(IslandShape.Segments, shape.Sea.Length);
        }
    }
}
