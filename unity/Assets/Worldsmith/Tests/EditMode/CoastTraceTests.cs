using System;
using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    public class CoastTraceTests
    {
        private static IEnumerable<IslandShape> Shapes()
        {
            var key = 1;
            foreach (var w in ShowcaseWorlds.Load().Values) yield return IslandShape.For(w, key++ * 7919);
            // And one made up here, so the test never runs on nothing.
            yield return IslandShape.For(new WorldSpec
            {
                seed = "A fishing village built on the slopes of a sleeping volcano",
                biome = "volcanic",
                structures = new List<StructurePlan>
                {
                    new StructurePlan { id = "a", kind = "house", cell = new Cell(5, 10) },
                    new StructurePlan { id = "b", kind = "house", cell = new Cell(11, 10) },
                    new StructurePlan { id = "c", kind = "tower", cell = new Cell(9, 2) },
                },
            }, 42);
        }

        private static int Trace(IslandShape shape, out float[] x, out float[] z, out float[] along)
        {
            var ring = shape.LayerRing(0);
            var count = CoastTrace.PointCount(ring);
            x = new float[count];
            z = new float[count];
            along = new float[count];
            return CoastTrace.Trace(ring, CoastTrace.Gap, x, z, along);
        }

        [Test]
        public void TheStrokeStartsAtTheFrontAndClosesWhereItBegan()
        {
            foreach (var shape in Shapes())
            {
                var count = Trace(shape, out var x, out var z, out var along);
                Assert.AreEqual(IslandShape.Segments + 1, count, "one point per segment and the first again");
                Assert.Less(z[0], -0.1f, "it starts on the reader's side of the island");
                Assert.AreEqual(0f, x[0], 1e-4f, "straight in front of the middle");
                Assert.AreEqual(x[0], x[count - 1], "it closes on its first point");
                Assert.AreEqual(z[0], z[count - 1], "it closes on its first point");
                Assert.AreEqual(0f, along[0]);
                Assert.AreEqual(1f, along[count - 1]);
                for (var i = 1; i < count; i++) Assert.Greater(along[i], along[i - 1], $"the pen only moves forward (point {i})");
                // Counter-clockwise seen from above: the second point is round toward +x from the front.
                Assert.Greater(x[1], x[0], "it runs counter-clockwise seen from above");
            }
        }

        [Test]
        public void ItRunsOnTheSeaJustOffTheRocksCoast()
        {
            foreach (var shape in Shapes())
            {
                var rock = shape.LayerRing(0);
                var count = Trace(shape, out var x, out var z, out _);
                for (var i = 0; i < count; i++)
                {
                    var d = (float)Math.Sqrt(x[i] * x[i] + z[i] * z[i]);
                    var a = (float)Math.Atan2(z[i], x[i]);
                    var coast = IslandShape.RadiusAt(rock, a);
                    Assert.AreEqual(coast + CoastTrace.Gap, d, 1e-4f, $"point {i} keeps its gap off the coast");
                    Assert.LessOrEqual(d + 0.5f * CoastTrace.Width, IslandShape.RadiusAt(shape.Sea, a), $"point {i} lies on the sea sheet");
                    Assert.IsFalse(shape.OnLand(x[i], z[i]), $"point {i} is on land");
                }
            }
        }

        [Test]
        public void TheBandKeepsItsWidthAllRoundWithItsOuterEdgeOutside()
        {
            foreach (var shape in Shapes())
            {
                var count = Trace(shape, out var x, out var z, out _);
                float[] ox = new float[count], oz = new float[count], ix = new float[count], iz = new float[count];
                var half = 0.5f * CoastTrace.Width;
                CoastTrace.Band(x, z, count, half, ox, oz, ix, iz);
                for (var i = 0; i < count; i++)
                {
                    float dx = ox[i] - ix[i], dz = oz[i] - iz[i];
                    Assert.AreEqual(CoastTrace.Width, (float)Math.Sqrt(dx * dx + dz * dz), 1e-5f, $"width at point {i}");
                    var outer = Math.Sqrt(ox[i] * ox[i] + oz[i] * oz[i]);
                    var inner = Math.Sqrt(ix[i] * ix[i] + iz[i] * iz[i]);
                    Assert.Greater(outer, inner, $"the outer edge is outside the inner one at point {i}");
                }
                Assert.AreEqual(ox[0], ox[count - 1], 1e-6f, "the band closes without a seam");
                Assert.AreEqual(iz[0], iz[count - 1], 1e-6f, "the band closes without a seam");
            }
        }

        [Test]
        public void ItIsDrawnOverTheRiseThenSettlesIntoAQuietRim()
        {
            Assert.AreEqual(0f, CoastTrace.Drawn(0f), "nothing before the rise");
            Assert.AreEqual(0f, CoastTrace.Drawn(-1f), "nothing before the rise");
            Assert.AreEqual(1f, CoastTrace.Drawn(CoastTrace.DrawnBy), 1e-6f, "closed by DrawnBy");
            Assert.AreEqual(1f, CoastTrace.Drawn(1f), "closed once risen");
            Assert.AreEqual(1f, CoastTrace.Drawn(3f), "and stays");
            Assert.AreEqual(0f, CoastTrace.Quiet(CoastTrace.DrawnBy), "fresh ink until it closes");
            Assert.AreEqual(1f, CoastTrace.Quiet(1f), 1e-6f, "quiet once risen");
            Assert.AreEqual(1f, CoastTrace.Quiet(2f), "and stays quiet");
            Assert.AreEqual(0f, CoastTrace.Drawn(float.NaN), "a bad progress draws nothing");
            float lastDrawn = 0f, lastQuiet = 0f;
            for (var k = 1; k <= 200; k++)
            {
                var rise = k / 200f;
                var drawn = CoastTrace.Drawn(rise);
                var quiet = CoastTrace.Quiet(rise);
                Assert.GreaterOrEqual(drawn, lastDrawn, $"the stroke never shrinks (rise {rise})");
                Assert.GreaterOrEqual(quiet, lastQuiet, $"the rim never freshens again (rise {rise})");
                Assert.That(drawn, Is.InRange(0f, 1f));
                Assert.That(quiet, Is.InRange(0f, 1f));
                if (rise < CoastTrace.DrawnBy) Assert.AreEqual(0f, quiet, $"no settling while it is drawn (rise {rise})");
                lastDrawn = drawn;
                lastQuiet = quiet;
            }
            // Like a pen, not a wipe: it is under way a tenth into the rise and well round by half.
            Assert.Greater(CoastTrace.Drawn(0.1f), 0.03f);
            Assert.Greater(CoastTrace.Drawn(0.5f), 0.6f);
        }

        [Test]
        public void ARingTooShortToTraceGivesNoStroke()
        {
            var arrays = new float[4];
            Assert.AreEqual(0, CoastTrace.PointCount(null));
            Assert.AreEqual(0, CoastTrace.Trace(null, CoastTrace.Gap, arrays, arrays, arrays));
            Assert.AreEqual(0, CoastTrace.Trace(new[] { 0.4f, 0.4f }, CoastTrace.Gap, arrays, arrays, arrays));
            Assert.Throws<ArgumentException>(() => CoastTrace.Trace(new[] { 0.4f, 0.4f, 0.4f, 0.4f }, CoastTrace.Gap, arrays, arrays, arrays),
                                             "arrays too short for the ring are refused, not overrun");
        }
    }
}
