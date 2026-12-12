using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    public class MotionTests
    {
        [Test]
        public void EasingHitsEndpointsAndIsMonotonic()
        {
            foreach (var curve in new[] { CubicBezier.EaseOut, CubicBezier.EaseInOut })
            {
                Assert.AreEqual(0f, curve.Evaluate(0f), 1e-4f);
                Assert.AreEqual(1f, curve.Evaluate(1f), 1e-4f);
                float prev = 0f;
                for (int i = 1; i <= 100; i++)
                {
                    float v = curve.Evaluate(i / 100f);
                    Assert.GreaterOrEqual(v + 1e-4f, prev);
                    prev = v;
                }
            }
        }

        [Test]
        public void EaseOutIsFastEarly()
        {
            Assert.Greater(CubicBezier.EaseOut.Evaluate(0.25f), 0.6f);
            Assert.AreEqual(0.5f, CubicBezier.EaseInOut.Evaluate(0.5f), 0.02f);
        }

        [Test]
        public void DampIsFrameRateIndependent()
        {
            float a = 0f, b = 0f;
            for (int i = 0; i < 72; i++) a = Motion.Damp(a, 1f, 6f, 1f / 72f);
            for (int i = 0; i < 120; i++) b = Motion.Damp(b, 1f, 6f, 1f / 120f);
            Assert.AreEqual(a, b, 1e-3f);
        }

        [Test]
        public void DampCapsLargeDeltaTime()
        {
            float hitch = Motion.Damp(0f, 1f, 6f, 5f);
            float capped = Motion.Damp(0f, 1f, 6f, Motion.MaxDeltaTime);
            Assert.AreEqual(capped, hitch, 1e-6f);
        }

        [Test]
        public void PaperSpringOvershootsThenSettles()
        {
            var s = new Spring(0f, 1f, Spring.Paper);
            float peak = 0f;
            for (int i = 0; i < 300; i++) { s.Step(1f / 90f); if (s.Value > peak) peak = s.Value; }
            Assert.Greater(peak, 1.05f, "paper pop-ups should overshoot");
            Assert.IsTrue(s.IsSettled);
        }

        [Test]
        public void UiSpringBarelyOvershoots()
        {
            var s = new Spring(0f, 1f, Spring.Ui);
            float peak = 0f;
            for (int i = 0; i < 300; i++) { s.Step(1f / 90f); if (s.Value > peak) peak = s.Value; }
            Assert.Less(peak, 1.02f);
        }

        [Test]
        public void StaggerAndExitTimings()
        {
            Assert.AreEqual(0.27f, Motion.StaggerDelay(3, Motion.BuildingStagger), 1e-5f);
            Assert.AreEqual(0.33f, Motion.ExitDuration(Motion.PageTurn), 1e-5f);
        }
    }
}
