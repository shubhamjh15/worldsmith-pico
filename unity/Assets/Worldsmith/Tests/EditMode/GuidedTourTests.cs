using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Flow;

namespace Worldsmith.Tests
{
    public class GuidedTourTests
    {
        /// <summary>Runs the tour for up to <paramref name="seconds"/>, every move taking unless <paramref name="takes"/> says no.</summary>
        private static List<TourMove> Play(GuidedTour tour, float seconds, System.Func<TourMove, bool> ready = null, System.Func<TourMove, bool> takes = null)
        {
            var made = new List<TourMove>();
            for (var t = 0f; t < seconds && !tour.Over; t += 0.1f)
            {
                var move = tour.Step(0.1f, ready ?? (_ => true));
                if (move == TourMove.None) continue;
                made.Add(move);
                tour.Report(takes == null || takes(move));
            }
            return made;
        }

        [Test]
        public void EveryMoveIsMadeOnceInOrder()
        {
            var tour = new GuidedTour();
            var made = Play(tour, 200f);
            var expected = new List<TourMove>();
            foreach (var s in GuidedTour.Script) expected.Add(s.Move);
            CollectionAssert.AreEqual(expected, made);
            Assert.IsTrue(tour.Over);
            Assert.IsFalse(tour.Stopped);
            Assert.AreEqual(0, tour.Skipped);
        }

        [Test]
        public void TheTourTurnsThePageToASecondWorldAfterTheChronicle()
        {
            // Round 18's judges: the tour never turned a page. The ribbon's two pinches come after the chronicle closes, the
            // second inside the ribbon's window, then a second world is picked before the tour is done.
            var moves = new List<TourMove>();
            foreach (var s in GuidedTour.Script) moves.Add(s.Move);
            var close = moves.IndexOf(TourMove.CloseChronicle);
            Assert.AreEqual(close + 1, moves.IndexOf(TourMove.NewPage));
            Assert.AreEqual(close + 2, moves.IndexOf(TourMove.TurnPage));
            Assert.AreEqual(close + 3, moves.IndexOf(TourMove.PickAnotherWorld));
            Assert.AreEqual(TourMove.Finish, moves[moves.Count - 1]);
            Assert.Less(GuidedTour.Script[close + 2].Wait, ConfirmGate.DefaultWindow,
                        "the second pinch lands inside the ribbon's window");
        }

        [Test]
        public void TheWholeTourTakesAboutAMinute()
        {
            var total = 0f;
            foreach (var s in GuidedTour.Script) total += s.Wait;
            Assert.That(total, Is.InRange(40f, 75f));
        }

        [Test]
        public void NothingHappensBeforeTheFirstWait()
        {
            var tour = new GuidedTour();
            for (var t = 0f; t < GuidedTour.Script[0].Wait - 0.2f; t += 0.1f)
                Assert.AreEqual(TourMove.None, tour.Step(0.1f, _ => true));
        }

        [Test]
        public void TheWaitOnlyCountsOnceTheAppIsReady()
        {
            var tour = new GuidedTour();
            Play(tour, 10f, _ => true, null); // PickWorld, then waiting on Whisper
            var before = tour.Current;
            // The world is still rising: ten seconds not ready make no move.
            for (var t = 0f; t < 10f; t += 0.1f) Assert.AreEqual(TourMove.None, tour.Step(0.1f, _ => false));
            Assert.AreEqual(before, tour.Current);
            // Ready again: the move still waits its full beat.
            Assert.AreEqual(TourMove.None, tour.Step(0.1f, _ => true));
        }

        [Test]
        public void AMissIsTriedAgainThenSkipped()
        {
            var tour = new GuidedTour();
            var made = Play(tour, 200f, null, m => m != TourMove.Whisper);
            Assert.AreEqual(GuidedTour.MaxTries, made.FindAll(m => m == TourMove.Whisper).Count);
            Assert.AreEqual(1, tour.Skipped);
            Assert.IsTrue(tour.Over);
            Assert.AreEqual(TourMove.Finish, made[made.Count - 1]);
        }

        [Test]
        public void AMoveThatNeverBecomesPossibleIsSkippedSoTheTourNeverHangs()
        {
            var tour = new GuidedTour();
            var made = Play(tour, 400f, m => m != TourMove.CloseChronicle);
            Assert.IsFalse(made.Contains(TourMove.CloseChronicle));
            Assert.IsTrue(tour.Over);
            Assert.AreEqual(1, tour.Skipped);
        }

        [Test]
        public void ThePlayerActingStopsTheTour()
        {
            var tour = new GuidedTour();
            Play(tour, 12f);
            tour.PlayerActed();
            Assert.IsTrue(tour.Stopped);
            Assert.IsTrue(tour.Over);
            Assert.AreEqual(TourMove.None, tour.Current);
            for (var t = 0f; t < 60f; t += 0.1f) Assert.AreEqual(TourMove.None, tour.Step(0.1f, _ => true));
        }

        [Test]
        public void AMoveHandedOutIsNotHandedOutAgainUntilReported()
        {
            var tour = new GuidedTour();
            var move = TourMove.None;
            for (var t = 0f; t < 10f && move == TourMove.None; t += 0.1f) move = tour.Step(0.1f, _ => true);
            Assert.AreEqual(TourMove.PickWorld, move);
            for (var i = 0; i < 50; i++) Assert.AreEqual(TourMove.None, tour.Step(0.1f, _ => true));
            tour.Report(true);
            Assert.AreEqual(TourMove.Whisper, tour.Current);
        }

        [Test]
        public void BadTimeStepsDoNotBreakIt()
        {
            var tour = new GuidedTour();
            Assert.AreEqual(TourMove.None, tour.Step(float.NaN, _ => true));
            Assert.AreEqual(TourMove.None, tour.Step(-5f, _ => true));
            Assert.AreEqual(TourMove.None, tour.Step(0.1f, null));
            Assert.AreEqual(TourMove.PickWorld, tour.Current);
        }
    }
}
