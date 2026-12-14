using NUnit.Framework;
using Worldsmith.Core.Flow;

namespace Worldsmith.Tests
{
    public class ConfirmGateTests
    {
        [Test]
        public void TheFirstPressOnlyArms()
        {
            var g = new ConfirmGate();
            Assert.IsFalse(g.Press(10f));
            Assert.IsTrue(g.IsArmed(10.5f));
        }

        [Test]
        public void ASecondPressInsideTheWindowConfirmsAndDisarms()
        {
            var g = new ConfirmGate();
            g.Press(10f);
            Assert.IsTrue(g.Press(12.9f));
            Assert.IsFalse(g.IsArmed(13f), "a confirmed gate starts over");
            Assert.IsFalse(g.Press(13.5f), "a third press arms again");
        }

        [Test]
        public void ALatePressArmsAgainInstead()
        {
            var g = new ConfirmGate(3f);
            g.Press(10f);
            Assert.IsFalse(g.Press(13.5f));
            Assert.IsTrue(g.Press(15f), "the late press armed it");
        }

        [Test]
        public void SomethingElseDisarms()
        {
            var g = new ConfirmGate();
            g.Press(10f);
            g.Disarm();
            Assert.IsFalse(g.Press(10.5f));
        }

        [Test]
        public void BadTimesNeverConfirm()
        {
            var g = new ConfirmGate();
            g.Press(10f);
            Assert.IsFalse(g.Press(float.NaN));
            Assert.IsFalse(g.Press(float.PositiveInfinity));
            Assert.IsFalse(g.Press(9f), "time running backwards is not a confirmation");
        }
    }
}
