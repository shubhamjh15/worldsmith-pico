using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Interaction;
using Worldsmith.Core.Room;

namespace Worldsmith.Tests
{
    public class GazePickTests
    {
        private static readonly Vec3 Eye = new Vec3(0f, 0.05f, 0f);
        private static readonly Vec3 Ahead = new Vec3(0f, 0f, 1f);
        private const float Tall = 0.03f, Body = 0.008f;

        /// <summary>A villager standing on the table (y = 0) at (x, z), measured from the eye looking along +z.</summary>
        private static GazePick.Candidate At(string id, float x, float z, float k = 1f)
        {
            var eye = new Vec3(Eye.x * k, Eye.y * k, Eye.z * k);
            // The eye looks level at the height of the villagers' middles.
            Assert.IsTrue(GazePick.Measure(id, eye, Ahead, new Vec3(x * k, 0.035f * k, z * k), new Vec3(x * k, (0.035f + Tall) * k, z * k), Body * k, out var c));
            return c;
        }

        private static string Pick(string current, params GazePick.Candidate[] all)
        {
            var i = GazePick.Choose(new List<GazePick.Candidate>(all), current);
            return i < 0 ? null : all[i].Id;
        }

        [Test]
        public void TheVillagerOnTheAxisBeatsANearerOneOffIt()
        {
            // Round 6: the nearer villager 2 cm off the line of sight, the farther one on it; the farther must win.
            var near = At("near", 0.02f, 0.10f);
            var far = At("far", 0f, 0.20f);
            Assert.AreEqual("far", Pick(null, near, far));
            Assert.AreEqual("far", Pick(null, far, near), "the order they are listed in doesn't matter");
        }

        [Test]
        public void ANearerVillagerTheLineGrazesStillLosesToTheOneItRunsThrough()
        {
            // So close to the line that the edge of their body touches it: the line goes through the far one's middle.
            var near = At("near", 0.0085f, 0.10f);
            var far = At("far", 0f, 0.20f);
            Assert.Less(near.EdgeDegrees, GazePick.RadiusDegrees, "the near one is inside the cone");
            Assert.AreEqual("far", Pick(null, near, far));
        }

        [Test]
        public void TheRuleIsTheSameAtEveryDistance()
        {
            foreach (var k in new[] { 0.5f, 1f, 4f, 12f })
            {
                Assert.AreEqual("far", Pick(null, At("near", 0.02f, 0.10f, k), At("far", 0f, 0.20f, k)), $"scale {k}");
                Assert.AreEqual("b", Pick(null, At("a", 0.012f, 0.3f, k), At("b", 0.009f, 0.3f, k)), $"scale {k}");
                Assert.AreEqual(At("a", 0.012f, 0.3f, k).EdgeDegrees, At("a", 0.012f, 0.3f).EdgeDegrees, 1e-3f);
            }
        }

        [Test]
        public void NobodyIsPickedOutsideTheCone()
        {
            // 2.5 degrees at 30 cm is 1.3 cm: a villager whose body is 3 cm off the line is not looked at.
            var off = At("off", 0.03f + Body, 0.30f);
            Assert.Greater(off.EdgeDegrees, GazePick.RadiusDegrees);
            Assert.IsNull(Pick(null, off));
            Assert.AreEqual(-1, GazePick.Choose(new List<GazePick.Candidate>(), null));
            Assert.AreEqual(-1, GazePick.Choose(null, null));
        }

        [Test]
        public void AVillagerBehindTheEyeIsNotMeasured()
        {
            Assert.IsFalse(GazePick.Measure("back", Eye, Ahead, new Vec3(0f, 0f, -0.2f), new Vec3(0f, 0.03f, -0.2f), Body, out _));
            Assert.IsFalse(GazePick.Measure("none", Eye, new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 0.2f), new Vec3(0f, 0.03f, 0.2f), Body, out _));
        }

        [Test]
        public void TheLineThroughTheBodyIsZeroDegrees()
        {
            var c = At("on", 0.004f, 0.25f);
            Assert.AreEqual(0f, c.EdgeDegrees, 1e-4f);
            Assert.Greater(c.CentreDegrees, 0f);
            Assert.AreEqual(0.25f, c.Along, 0.01f);
            Assert.AreEqual(0.004f, c.Point.x, 1e-4f);
        }

        [Test]
        public void TheVillagerAlreadyLookedAtIsHeldAgainstASlightlyBetterOne()
        {
            // Two neighbours, b a little nearer the line than a: a held pick of a stays a, a fresh look takes b.
            var a = At("a", 0.0125f, 0.3f);
            var b = At("b", 0.0105f, 0.3f);
            Assert.Less(b.Score, a.Score);
            Assert.Less(a.Score - b.Score, GazePick.HoldDegrees);
            Assert.AreEqual("b", Pick(null, a, b));
            Assert.AreEqual("a", Pick("a", a, b));
            // A clearly better one takes over.
            var c = At("c", 0f, 0.3f);
            Assert.AreEqual("c", Pick("a", a, c));
        }

        [Test]
        public void TheHeldVillagerStaysPickedJustPastTheRadius()
        {
            // Edge angle a little over the radius but inside radius + hold: kept while held, not taken fresh.
            var x = Body + 0.3f * (float)System.Math.Tan((GazePick.RadiusDegrees + 0.5f) * System.Math.PI / 180.0);
            var edge = At("e", x, 0.3f);
            Assert.Greater(edge.EdgeDegrees, GazePick.RadiusDegrees);
            Assert.Less(edge.EdgeDegrees, GazePick.RadiusDegrees + GazePick.HoldDegrees);
            Assert.IsNull(Pick(null, edge));
            Assert.AreEqual("e", Pick("e", edge));
        }

        [Test]
        public void TheHoldDoesNotFlickerOverAWobble()
        {
            // The eye trembles a quarter of a degree either way between two villagers about equally near the line:
            // whoever is picked first stays picked.
            var picked = (string)null;
            var switches = 0;
            for (var i = 0; i < 120; i++)
            {
                var wobble = 0.3f * (float)System.Math.Tan(0.25 * System.Math.PI / 180.0) * (i % 2 == 0 ? 1f : -1f);
                var a = At("a", -0.011f + wobble, 0.3f);
                var b = At("b", 0.011f + wobble, 0.3f);
                var now = Pick(picked, a, b);
                if (picked != null && now != picked) switches++;
                picked = now;
            }
            Assert.IsNotNull(picked);
            Assert.AreEqual(0, switches);
        }

        [Test]
        public void AVillagerBehindAWallIsPassedOverForTheVisibleOneBeside()
        {
            // Round 7: the villager on the axis stands behind a house; the one a degree off it is in plain sight.
            var behind = At("behind", 0f, 0.30f);
            var seen = At("seen", 0.009f + Body, 0.30f);
            var all = new List<GazePick.Candidate> { behind, seen };
            Assert.AreEqual("behind", all[GazePick.Choose(all, null)].Id, "by angle alone the hidden one wins");
            var pick = GazePick.ChooseVisible(all, null, i => all[i].Id == "behind");
            Assert.AreEqual("seen", pick < 0 ? null : all[pick].Id);
            // The index returned is into the list given, whichever order it is in.
            var flipped = new List<GazePick.Candidate> { seen, behind };
            Assert.AreEqual(0, GazePick.ChooseVisible(flipped, null, i => flipped[i].Id == "behind"));
        }

        [Test]
        public void NobodyIsPickedWhenEveryoneInTheConeIsHidden()
        {
            var a = At("a", 0f, 0.30f);
            var b = At("b", 0.005f, 0.30f);
            var all = new List<GazePick.Candidate> { a, b };
            Assert.AreEqual(-1, GazePick.ChooseVisible(all, null, i => true));
            Assert.AreEqual(-1, GazePick.ChooseVisible(null, null, i => true));
            Assert.AreEqual(GazePick.Choose(all, "b"), GazePick.ChooseVisible(all, "b", null), "no sight test: the same as Choose");
        }

        [Test]
        public void AHeldVillagerWhoWalksBehindAWallIsLetGo()
        {
            var held = At("held", 0f, 0.30f);
            var other = At("other", 0.012f, 0.30f);
            var all = new List<GazePick.Candidate> { held, other };
            Assert.AreEqual(0, GazePick.ChooseVisible(all, "held", i => false), "in sight, the hold keeps them");
            Assert.AreEqual(1, GazePick.ChooseVisible(all, "held", i => i == 0), "hidden, the hold can't keep them");
        }

        [Test]
        public void OnlyAFewSightTestsAreMadeInACrowd()
        {
            var all = new List<GazePick.Candidate>();
            for (var i = 0; i < 10; i++) all.Add(At("v" + i, 0.001f * i, 0.30f));
            var tests = 0;
            Assert.AreEqual(-1, GazePick.ChooseVisible(all, null, i => { tests++; return true; }));
            Assert.AreEqual(GazePick.MaxSightTests, tests);
            Assert.AreEqual(3, GazePick.ChooseVisible(all, null, i => i < 3), "the fourth nearest the line, once the three nearer are hidden");
            Assert.AreEqual(-1, GazePick.ChooseVisible(all, null, i => i < GazePick.MaxSightTests), "the fifth is past the tests made");
        }
    }
}
