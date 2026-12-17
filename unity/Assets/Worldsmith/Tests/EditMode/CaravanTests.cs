using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>
    /// The dune town's caravan (Caravan): when it sets out, how each folded camel walks from the town's edge across the
    /// dunes, how it folds away at the far side and comes back, and how its trail fades. Round 22's judges asked for the
    /// dune world to do something of its own on film: "a caravan that leaves at dawn".
    /// </summary>
    public class CaravanTests
    {
        [Test]
        public void ADayTownsCaravanLeavesAtDawnAndANightTownsOnceTheLanternsAreLit()
        {
            Assert.AreEqual(Daylight.Sunrise, Caravan.DepartHour(false));
            Assert.AreEqual(Daylight.Sunset + Caravan.HoursIntoTheDark, Caravan.DepartHour(true));
            Assert.Greater(Daylight.At(Caravan.DepartHour(true)).Night, 0.9f, "a night town's caravan leaves in the dark, its lantern lit");
        }

        [Test]
        public void ItSetsOutOnceAsTheClockPassesItsHourMidnightIncluded()
        {
            Assert.IsTrue(Caravan.Departs(5.9f, 6.1f, false));
            Assert.IsTrue(Caravan.Departs(5.9f, 6f, false), "on the step that reaches it");
            Assert.IsFalse(Caravan.Departs(6f, 6.2f, false), "not again on the step after");
            Assert.IsFalse(Caravan.Departs(18.5f, 18.9f, true));
            Assert.IsTrue(Caravan.Departs(18.9f, 19.1f, true));
            Assert.IsFalse(Caravan.Departs(19f, 19f, true), "a clock that stood still");
            // Past midnight: from 23:50 to 06:10 the day town's hour went by; the night town's didn't.
            Assert.IsTrue(Caravan.Departs(23.8f, 6.2f, false));
            Assert.IsFalse(Caravan.Departs(23.8f, 6.2f, true));
            Assert.IsTrue(Caravan.Departs(18.5f, 1f, true));
            Assert.IsTrue(Caravan.Departs(5.5f + 24f, 6.5f + 24f, false), "hours past 24 wrap");
            Assert.IsFalse(Caravan.Departs(float.NaN, 7f, false));
            Assert.IsFalse(Caravan.Departs(5f, float.PositiveInfinity, false));
        }

        [Test]
        public void TheLeadGathersPaceWalksEvenlyAndComesToAStandAtTheFarSide()
        {
            Assert.AreEqual(0f, Caravan.Lead(-1f), "waiting");
            Assert.AreEqual(0f, Caravan.Lead(0f));
            Assert.AreEqual(0f, Caravan.Lead(float.NaN));
            Assert.AreEqual(1f, Caravan.Lead(Caravan.CrossSeconds), 1e-5f);
            Assert.AreEqual(1f, Caravan.Lead(Caravan.CrossSeconds + 3f));
            Assert.AreEqual(0.5f, Caravan.Lead(Caravan.CrossSeconds * 0.5f), 1e-4f, "halfway at half time");
            var last = 0f;
            var lastStep = 0f;
            const int steps = 600;
            for (var i = 1; i <= steps; i++)
            {
                var t = i * Caravan.CrossSeconds / steps;
                var d = Caravan.Lead(t);
                Assert.GreaterOrEqual(d, last - 1e-6f, "never steps back");
                var step = d - last;
                if (t < Caravan.SetOffSeconds) Assert.GreaterOrEqual(step, lastStep - 1e-6f, "gathers pace from a stand");
                if (t > Caravan.CrossSeconds - Caravan.SetOffSeconds + 0.02f) Assert.LessOrEqual(step, lastStep + 1e-6f, "slows to a stand");
                Assert.Less(step, 2.5f / steps, "no jump");
                last = d;
                lastStep = step;
            }
        }

        [Test]
        public void TheCamelsKeepTheirPlacesInTheLineAndSetOffOneAfterAnother()
        {
            const float gap = 0.15f;
            // Waiting: the last camel at the town's edge, the lead gap times two ahead.
            Assert.AreEqual(2f * gap, Caravan.Along(-1f, 0, gap), 1e-6f);
            Assert.AreEqual(gap, Caravan.Along(-1f, 1, gap), 1e-6f);
            Assert.AreEqual(0f, Caravan.Along(-1f, 2, gap), 1e-6f);
            // Just set out: the lead has moved, the last not yet.
            var early = Caravan.StepDelay;
            Assert.Greater(Caravan.Along(early, 0, gap), 2f * gap);
            Assert.AreEqual(0f, Caravan.Along(early, 2, gap), 1e-6f);
            // At the far side, the lead at the end, the others in their places behind it.
            Assert.AreEqual(1f, Caravan.Along(Caravan.ArriveSeconds, 0, gap), 1e-5f);
            Assert.AreEqual(1f - 2f * gap, Caravan.Along(Caravan.ArriveSeconds, 2, gap), 1e-5f);
            for (var t = -0.5f; t < Caravan.ArriveSeconds + 1f; t += 0.05f)
            {
                var a = Caravan.Along(t, 0, gap);
                var b = Caravan.Along(t, 1, gap);
                var c = Caravan.Along(t, 2, gap);
                Assert.Greater(a - b, gap * 0.9f, $"the lead stays ahead at {t:F2} s");
                Assert.Greater(b - c, gap * 0.9f, $"no camel walks into the one in front at {t:F2} s");
                Assert.That(a, Is.InRange(0f, 1f + 1e-5f));
                Assert.That(c, Is.InRange(-1e-6f, 1f));
            }
            Assert.AreEqual(Caravan.Along(1f, 2, gap), Caravan.Along(1f, 9, gap), 1e-6f, "an index past the line is its last camel");
            Assert.Less(Caravan.Along(-1f, 0, 5f), 1f, "a gap too long for the route still leaves the lead on it");
        }

        [Test]
        public void AWalkingCamelRisesOnItsStepsAndAStandingOneDoesNot()
        {
            Assert.AreEqual(0f, Caravan.Step(-1f, 0), "waiting");
            Assert.AreEqual(0f, Caravan.Step(0.1f, 2), "the last camel hasn't set off yet");
            Assert.AreEqual(0f, Caravan.Step(Caravan.ArriveSeconds + 0.1f, 0), "at the far side");
            Assert.IsTrue(Caravan.Walking(Caravan.CrossSeconds * 0.5f, 1));
            Assert.IsFalse(Caravan.Walking(Caravan.CrossSeconds + 0.01f, 0));
            var most = 0f;
            for (var t = Caravan.SetOffSeconds; t < Caravan.CrossSeconds - Caravan.SetOffSeconds; t += 0.01f)
            {
                var s = Caravan.Step(t, 0);
                Assert.That(s, Is.InRange(0f, 1f));
                most = System.Math.Max(most, s);
            }
            Assert.Greater(most, 0.95f, "a full step while it walks at pace");
            Assert.Less(Caravan.Step(0.05f, 0), 0.1f, "barely a step as it sets off");
        }

        [Test]
        public void AtTheFarSideItFoldsAwayAndComesBackToTheTownsEdge()
        {
            Assert.AreEqual(1f, Caravan.Shown(-5f), "waiting, whole");
            Assert.AreEqual(1f, Caravan.Shown(Caravan.CrossSeconds * 0.5f), "crossing, whole");
            Assert.AreEqual(1f, Caravan.Shown(Caravan.ArriveSeconds), 1e-5f);
            Assert.AreEqual(0.5f, Caravan.Shown(Caravan.ArriveSeconds + Caravan.FoldSeconds * 0.5f), 1e-4f, "folding flat");
            Assert.AreEqual(0f, Caravan.Shown(Caravan.ArriveSeconds + Caravan.FoldSeconds + 1f), "away");
            Assert.IsFalse(Caravan.Back(Caravan.ArriveSeconds + Caravan.FoldSeconds + 1f));
            var back = Caravan.ArriveSeconds + Caravan.FoldSeconds + Caravan.AwaySeconds + 0.01f;
            Assert.IsTrue(Caravan.Back(back));
            Assert.Less(Caravan.Shown(back), 0.1f, "unfolding again");
            Assert.AreEqual(0f, Caravan.Along(back, 2, 0.1f), 1e-6f, "back in its place at the start");
            Assert.AreEqual(1f, Caravan.Shown(Caravan.CycleSeconds), "whole again, waiting for the next day");
            Assert.IsFalse(Caravan.Walking(back, 0));
        }

        [Test]
        public void ItsTrailHoldsAMomentAndFades()
        {
            Assert.AreEqual(0f, Caravan.TrailAlpha(-0.1f));
            Assert.AreEqual(0f, Caravan.TrailAlpha(float.NaN));
            Assert.AreEqual(Caravan.TrailInk, Caravan.TrailAlpha(0f));
            Assert.AreEqual(Caravan.TrailInk, Caravan.TrailAlpha(Caravan.TrailHold));
            Assert.AreEqual(Caravan.TrailInk * 0.5f, Caravan.TrailAlpha(Caravan.TrailHold + Caravan.TrailFade * 0.5f), 1e-4f);
            Assert.AreEqual(0f, Caravan.TrailAlpha(Caravan.TrailHold + Caravan.TrailFade));
            var last = Caravan.TrailInk;
            for (var t = 0f; t < Caravan.TrailHold + Caravan.TrailFade + 1f; t += 0.05f)
            {
                var a = Caravan.TrailAlpha(t);
                Assert.LessOrEqual(a, last + 1e-6f, "only fades");
                last = a;
            }
        }

        [Test]
        public void AShortShotSeesTheWholeCrossingAtABriskWalk()
        {
            // Round 13 (V4, 1:38.0): in a 2.4 s shot the caravan, at its own walk, moved a few percent of the frame.
            var pace = Caravan.PaceToCross(2.4f);
            Assert.AreEqual(2.5f, pace, 1e-5f);
            Assert.AreEqual(1f, Caravan.Lead(2.4f * pace), 1e-5f, "the lead stands at the far side as the shot ends");
            Assert.Less(Caravan.Lead(2.0f * pace), 1f, "and is still walking a moment before");
            Assert.Greater(Caravan.Lead((2.4f - Caravan.StepDelay * (Caravan.Beasts - 1) / pace) * pace - 1e-3f), 0.95f,
                           "the last camel is nearly across too");
            Assert.AreEqual(1f, Caravan.PaceToCross(60f), "never slower than its own walk");
            Assert.AreEqual(1f, Caravan.PaceToCross(0f));
            Assert.AreEqual(1f, Caravan.PaceToCross(-2f));
            Assert.AreEqual(1f, Caravan.PaceToCross(float.NaN));
            Assert.AreEqual(1f, Caravan.PaceToCross(float.PositiveInfinity));
        }

        [Test]
        public void FootprintsArePressedInNearlySolidInk()
        {
            // Round 13 (V4): half-ink prints in a sand colour didn't show on the night dunes.
            Assert.That(Caravan.TrailInk, Is.InRange(0.8f, 1f));
        }
    }
}
