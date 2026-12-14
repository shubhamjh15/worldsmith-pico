using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Flow;

namespace Worldsmith.Tests
{
    public class ExperienceFlowTests
    {
        [Test]
        public void HappyPathFromClosedBookToLivingWorld()
        {
            var f = new ExperienceFlow();
            var seen = new List<ExperienceState>();
            f.Changed += (_, to) => seen.Add(to);
            Assert.IsTrue(f.OpenBook());
            Assert.IsTrue(f.SubmitSeed("  a   village of   kite makers "));
            Assert.AreEqual("a village of kite makers", f.Seed);
            Assert.IsTrue(f.WorldArrived(new WorldSpec()));
            Assert.IsTrue(f.CreationFinished());
            Assert.IsTrue(f.OpenChronicle());
            Assert.IsTrue(f.CloseChronicle());
            CollectionAssert.AreEqual(new[]
            {
                ExperienceState.Open, ExperienceState.Thinking, ExperienceState.Creating,
                ExperienceState.Living, ExperienceState.Reading, ExperienceState.Living,
            }, seen);
        }

        [Test]
        public void BadSeedStaysOnTheBlankPageWithAReason()
        {
            var f = new ExperienceFlow();
            f.OpenBook();
            Assert.IsFalse(f.SubmitSeed("hi"));
            Assert.AreEqual(ExperienceState.Open, f.State);
            StringAssert.Contains("more words", f.LastError);
        }

        [Test]
        public void DirectorFailureGoesBackToTheBlankPage()
        {
            var f = new ExperienceFlow();
            f.OpenBook();
            f.SubmitSeed("a city on the back of a whale");
            Assert.IsTrue(f.WorldFailed(null));
            Assert.AreEqual(ExperienceState.Open, f.State);
            Assert.IsNotNull(f.LastError);
            Assert.IsNull(f.Seed);
        }

        [Test]
        public void ACreationThatNeverFinishesGoesBackToTheBlankPage()
        {
            var f = new ExperienceFlow();
            f.OpenBook();
            f.SubmitSeed("a lighthouse that grows apples");
            f.WorldArrived(new WorldSpec { title = "Orchard Light" });
            Assert.AreEqual(ExperienceState.Creating, f.State);
            Assert.IsTrue(f.WorldFailed("This world wouldn't open."));
            Assert.AreEqual(ExperienceState.Open, f.State);
            Assert.IsNull(f.World);
            Assert.AreEqual("This world wouldn't open.", f.LastError);
            Assert.IsFalse(f.CreationFinished(), "a late finish is refused");
        }

        [Test]
        public void ALivingWorldCannotFail()
        {
            var f = new ExperienceFlow();
            f.OpenBook();
            f.SubmitSeed("a lighthouse that grows apples");
            f.WorldArrived(new WorldSpec());
            f.CreationFinished();
            Assert.IsFalse(f.WorldFailed("late"));
            Assert.AreEqual(ExperienceState.Living, f.State);
        }

        [Test]
        public void OutOfOrderCallsAreRefusedNotApplied()
        {
            var f = new ExperienceFlow();
            Assert.IsFalse(f.WorldArrived(new WorldSpec()));
            Assert.IsFalse(f.CreationFinished());
            Assert.IsFalse(f.NewWorld());
            Assert.AreEqual(ExperienceState.Closed, f.State);
        }

        [Test]
        public void TurningThePageClearsTheOldWorld()
        {
            var f = new ExperienceFlow();
            f.OpenBook();
            f.SubmitSeed("glass reef under a green moon");
            f.WorldArrived(new WorldSpec { title = "Reef" });
            f.CreationFinished();
            Assert.IsTrue(f.NewWorld());
            Assert.AreEqual(ExperienceState.Open, f.State);
            Assert.IsNull(f.World);
        }

        [TestCase("a\tvolcano\nisland", true, "a volcano island")]
        [TestCase("short", false, null)]
        [TestCase(null, false, null)]
        public void SeedNormalization(string raw, bool ok, string expected)
        {
            Assert.AreEqual(ok, SeedText.TryNormalize(raw, out var seed, out _));
            Assert.AreEqual(expected, seed);
        }

        [Test]
        public void SeedOverTheLimitIsRefused()
        {
            Assert.IsFalse(SeedText.TryNormalize(new string('a', SeedText.MaxLength + 1), out _, out var error));
            StringAssert.Contains("140", error);
            Assert.IsTrue(SeedText.TryNormalize(new string('a', SeedText.MaxLength), out _, out _));
        }
    }
}
