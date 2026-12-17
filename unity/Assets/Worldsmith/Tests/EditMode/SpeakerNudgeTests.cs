using System;
using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>Turning the faith close so the rimmed speaker is seen whole (SpeakerNudge; round 16, V6).</summary>
    public class SpeakerNudgeTests
    {
        /// <summary>A speaker hidden half way straight across, by a villager who stands in front over yaws -6 to +10.</summary>
        private static float HalfHiddenNearStraight(float yaw) => yaw > -6f && yaw < 10f ? 0.5f : 0f;

        [Test]
        public void TheCloseTurnsToTheNearestYawWhereTheSpeakerIsClear()
        {
            Assert.AreEqual(-8f, SpeakerNudge.Choose(HalfHiddenNearStraight, _ => true), 1e-4f, "-8 is nearer than +12");
            Assert.AreEqual(12f, SpeakerNudge.Choose(HalfHiddenNearStraight, y => y > 0f), 1e-4f, "only where the slip still fits");
            Assert.AreEqual(0f, SpeakerNudge.Choose(_ => 0.05f, _ => true), "already clear: no turn");
            Assert.AreEqual(-8f, SpeakerNudge.Choose(HalfHiddenNearStraight, _ => true, -8f), "clear where it is: it stays");
            Assert.AreEqual(12f, SpeakerNudge.Choose(HalfHiddenNearStraight, _ => true, 6f), "from +6, +12 is the nearer clear side");
        }

        [Test]
        public void ItNeverTurnsFurtherThanItsMostAndTakesOnlyARealGain()
        {
            var tried = new List<float>();
            SpeakerNudge.Choose(y => { tried.Add(y); return 1f; }, _ => true);
            foreach (var y in tried) Assert.LessOrEqual(Math.Abs(y), SpeakerNudge.MostDegrees + 1e-4f);
            Assert.Contains(SpeakerNudge.MostDegrees, tried);
            Assert.Contains(-SpeakerNudge.MostDegrees, tried);
            // Hidden everywhere: it stays where it was.
            Assert.AreEqual(0f, SpeakerNudge.Choose(_ => 0.9f, _ => true));
            // A small gain isn't worth a turn; a real one is, to the least hidden.
            Assert.AreEqual(0f, SpeakerNudge.Choose(y => y == 0f ? 0.5f : 0.42f, _ => true));
            Assert.AreEqual(16f, SpeakerNudge.Choose(y => y == 16f ? 0.2f : 0.5f, _ => true));
            // A share that isn't a number is no clear side.
            Assert.AreEqual(0f, SpeakerNudge.Choose(y => y == 4f ? float.NaN : 0.5f, _ => true));
            Assert.AreEqual(0f, SpeakerNudge.Choose(null, _ => true));
            // Where the slip fits nowhere it goes back to the close's own yaw.
            Assert.AreEqual(0f, SpeakerNudge.Choose(_ => 0.5f, _ => false, 8f));
        }

        [Test]
        public void ABodyIsHiddenByWhatStandsInFrontOfItWeightedByItsPieces()
        {
            var body = new SlipSide.Box(0f, 0f, 1f, 2f);
            var hat = new SlipSide.Box(0.25f, 2f, 0.75f, 2.5f);
            var pieces = new List<(SlipSide.Box, float)> { (body, 1f), (hat, 1f) };
            Assert.AreEqual(0f, SpeakerNudge.Hidden(pieces, new List<SlipSide.Occluder>()));
            // Someone nearer covers the body's left half: about half the body, none of the hat.
            var nearer = new List<SlipSide.Occluder> { new SlipSide.Occluder(new SlipSide.Box(-1f, -1f, 0.5f, 2.2f), 0.5f) };
            var hidden = SpeakerNudge.Hidden(pieces, nearer);
            Assert.That(hidden, Is.InRange(0.4f, 0.6f));
            Assert.Less(hidden, SlipSide.Hidden(body, 1f, nearer) + 1e-4f, "the hat in plain sight takes its share off");
            // The same one standing behind is no cover.
            var behind = new List<SlipSide.Occluder> { new SlipSide.Occluder(new SlipSide.Box(-1f, -1f, 0.5f, 2.2f), 2f) };
            Assert.AreEqual(0f, SpeakerNudge.Hidden(pieces, behind));
            Assert.AreEqual(0f, SpeakerNudge.Hidden(null, nearer));
        }

        /// <summary>Round 17: Tobin, 18% hidden at every turn within reach; seen over the one in front from higher up.</summary>
        private static float HiddenUnlessRaised(float yaw, float rise) => rise >= 0.3f ? (Math.Abs(yaw) <= 4f ? 0.05f : 0.3f) : 0.18f;

        [Test]
        public void WhereNoTurnClearsTheSpeakerTheCloseRisesTheLeastThatDoes()
        {
            var (yaw, rise) = SpeakerNudge.ChooseRaised(HiddenUnlessRaised, (_, __) => true);
            Assert.AreEqual(0.3f, rise, 1e-4f, "the lowest rise that clears");
            Assert.AreEqual(0f, yaw, 1e-4f, "the nearest clear turn at that rise");
            // A turn that clears at the close's own height comes before any rise.
            (yaw, rise) = SpeakerNudge.ChooseRaised((y, r) => HalfHiddenNearStraight(y), (_, __) => true);
            Assert.AreEqual(0f, rise);
            Assert.AreEqual(-8f, yaw, 1e-4f);
            // A rise where the slip leaves the frame is no answer.
            (yaw, rise) = SpeakerNudge.ChooseRaised(HiddenUnlessRaised, (_, r) => r < 0.4f);
            Assert.AreEqual(0.3f, rise, 1e-4f);
            (yaw, rise) = SpeakerNudge.ChooseRaised(HiddenUnlessRaised, (_, r) => r < 0.2f);
            Assert.AreEqual((0f, 0f), (yaw, rise), "nothing clears and nothing is a real gain: it stays");
            // Already clear: it stays where it is, turned and raised.
            Assert.AreEqual((4f, 0.15f), SpeakerNudge.ChooseRaised((_, __) => 0.02f, (_, __) => true, 4f, 0.15f));
            // Nothing clears anywhere, but one pair is a real gain: taken.
            (yaw, rise) = SpeakerNudge.ChooseRaised((y, r) => r >= 0.45f && y == 8f ? 0.2f : 0.6f, (_, __) => true);
            Assert.AreEqual((8f, 0.45f), (yaw, rise));
            Assert.Greater(SpeakerNudge.FailMost, SpeakerNudge.ClearMost);
        }
    }
}
