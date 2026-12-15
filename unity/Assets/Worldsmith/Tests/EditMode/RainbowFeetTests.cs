using System;
using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    public class RainbowFeetTests
    {
        private static IEnumerable<IslandShape> Shapes()
        {
            var worlds = ShowcaseWorlds.Load();
            var key = 1;
            foreach (var w in worlds.Values) yield return IslandShape.For(w, key++ * 7919);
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

        [Test]
        public void BothFeetStandOnTheSeaOutsideTheIslandWhereverTheViewerStands()
        {
            foreach (var shape in Shapes())
                for (var deg = 0; deg < 360; deg += 15)
                {
                    var a = deg * (float)Math.PI / 180f;
                    float ax = (float)Math.Cos(a), az = (float)Math.Sin(a);
                    RainbowFeet.Place(shape, ax, az, out var cx, out var cz, out var tilt, out var radius);
                    Assert.Greater(cx * ax + cz * az, 0.1f, $"the arc stands behind the island's middle (looking {deg})");
                    Assert.Less(Math.Abs(tilt), 35f, $"and turned only a little from square-on (looking {deg})");
                    Assert.That(radius, Is.InRange(0.08f, RainbowFeet.Radius), "a believable size");
                    for (var side = -1; side <= 1; side += 2)
                    {
                        RainbowFeet.Foot(cx, cz, tilt, radius, side, ax, az, out var x, out var z);
                        var d = (float)Math.Sqrt(x * x + z * z);
                        var angle = (float)Math.Atan2(z, x);
                        var coast = RainbowFeet.Coast(shape, angle);
                        var sea = IslandShape.RadiusAt(shape.Sea, angle);
                        Assert.GreaterOrEqual(d, coast - 0.004f, $"foot {side} looking {deg}: on the island at {d:F3} (coast {coast:F3})");
                        Assert.LessOrEqual(d, sea + 0.004f, $"foot {side} looking {deg}: off the sea at {d:F3} (edge {sea:F3})");
                        Assert.IsFalse(shape.OnLand(x, z), $"foot {side} looking {deg} is on land");
                        Assert.AreEqual(RainbowFeet.BandMiddle(shape, angle), d, 0.006f, $"foot {side} looking {deg} is mid-band");
                    }
                }
        }

        [Test]
        public void TheArcCentresOnTheIslandAndStaysOnTheFarSide()
        {
            foreach (var shape in Shapes())
            {
                RainbowFeet.Place(shape, 0f, 1f, out var cx, out var cz, out var tilt, out var radius);
                Assert.Less(Math.Abs(cx), radius * 0.6f, "shifted across only a little, to meet an uneven coast");
                RainbowFeet.Foot(cx, cz, tilt, radius, -1, 0f, 1f, out var lx, out var lz);
                RainbowFeet.Foot(cx, cz, tilt, radius, 1, 0f, 1f, out var rx, out var rz);
                Assert.AreEqual(2f * RainbowFeet.Half(radius), (float)Math.Sqrt((rx - lx) * (rx - lx) + (rz - lz) * (rz - lz)), 1e-3f,
                                "the feet are the arc's own width apart");
                Assert.Greater(lz, 0f, "looking along +z, the feet are beyond the middle");
                Assert.Greater(rz, 0f);
                Assert.Less(lx, rx, "the left foot is on the viewer's left");
            }
        }
    }
}
