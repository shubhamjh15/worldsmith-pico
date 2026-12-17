using System;
using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>The outpost push lifts just enough to keep its sign inside the top of the frame (SafeTop).</summary>
    public class SafeTopTests
    {
        private const float Fov = 32f;

        private static float ViewportY(float y, float z) => 0.5f + 0.5f * y / z / (float)Math.Tan(Fov * 0.5 * Math.PI / 180.0);

        [Test]
        public void APointInsideTheMarginNeedsNoLift()
        {
            Assert.AreEqual(0f, SafeTop.LiftDegrees(0f, 1f, Fov, 0.06f));
            Assert.AreEqual(0f, SafeTop.LiftDegrees(-0.2f, 1f, Fov, 0.06f), "below the middle");
        }

        [Test]
        public void APointBehindTheCameraNeedsNoLift()
        {
            Assert.AreEqual(0f, SafeTop.LiftDegrees(0.5f, 0f, Fov, 0.06f));
            Assert.AreEqual(0f, SafeTop.LiftDegrees(0.5f, -1f, Fov, 0.06f));
        }

        [Test]
        public void TheLiftPutsTheSignsTopOnTheMargin()
        {
            // Round 13: the sign's top 13 px from the top of a 1080 px frame.
            var z = 1f;
            var top = 1f - 13f / 1080f;
            var y = (top - 0.5f) * 2f * z * (float)Math.Tan(Fov * 0.5 * Math.PI / 180.0);
            Assert.AreEqual(top, ViewportY(y, z), 1e-5);
            var lift = SafeTop.LiftDegrees(y, z, Fov, 0.06f);
            Assert.Greater(lift, 0f);
            Assert.Less(lift, 3f, "a little under the judges' 3 degrees");
            // Tilting the camera up by the lift turns the point down by as much in the camera's frame.
            var a = Math.Atan2(y, z) - lift * Math.PI / 180.0;
            Assert.AreEqual(0.94f, ViewportY((float)Math.Sin(a), (float)Math.Cos(a)), 1e-4);
        }

        [Test]
        public void AWiderMarginLiftsMore()
        {
            Assert.Greater(SafeTop.LiftDegrees(0.3f, 1f, Fov, 0.1f), SafeTop.LiftDegrees(0.3f, 1f, Fov, 0.05f));
            Assert.Greater(SafeTop.LiftDegrees(0.3f, 1f, Fov, 0f), 0f, "past the frame's edge itself");
        }
    }
}
