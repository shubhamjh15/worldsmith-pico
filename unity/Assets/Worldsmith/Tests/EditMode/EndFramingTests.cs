using System;
using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>
    /// The film's last image as one designed shot (round 30, V2: no level framing found, the fallback ended on the name 3.0%
    /// high, leaning 3.3 degrees, the island cut and the inkwell in the frame): square on to the words from in front of the
    /// page, the name level and low, the island whole above it, the inkwell out, reached from the close on one S-curve.
    /// </summary>
    public class EndFramingTests
    {
        // The book as the film has it, in metres: x across, y up off the desk, z up the page (left-handed like Unity). The
        // name ("Lanterns of the Long Dune", 0.17 m long, its line 0.016 m) in the left page's footer; the island, 0.32 m
        // across, in the middle of the right page, its landmark rising 0.13 m; the ink pot left of the left page.
        private static readonly EndFraming.Page Page = new EndFraming.Page(new Point3D(1, 0, 0), new Point3D(0, 0, 1), new Point3D(0, 1, 0));
        private static readonly EndFraming.Lens Lens = new EndFraming.Lens(32, 16.0 / 9.0, 0.01);
        private const double NameW = 0.17, NameL = 0.016;
        private static readonly Point3D NameMid = new Point3D(-0.243, 0.021, -0.18);

        private static EndFraming.Setup Book(bool inkwell = true, double potX = -0.405)
        {
            var corners = new[]
            {
                NameMid + new Point3D(-NameW / 2, 0, -NameL / 2), NameMid + new Point3D(NameW / 2, 0, -NameL / 2),
                NameMid + new Point3D(-NameW / 2, 0, NameL / 2), NameMid + new Point3D(NameW / 2, 0, NameL / 2),
            };
            var island = new List<Point3D>();
            for (var i = 0; i < 16; i++)
            {
                var a = i * Math.PI / 8;
                island.Add(new Point3D(0.18 + 0.16 * Math.Cos(a), 0.021, 0.16 * Math.Sin(a)));
                island.Add(new Point3D(0.18 + 0.14 * Math.Cos(a), 0.05, 0.14 * Math.Sin(a)));
            }
            foreach (var sx in new[] { -1, 1 })
            foreach (var sz in new[] { -1, 1 })
            foreach (var y in new[] { 0.05, 0.13 })
                island.Add(new Point3D(0.2 + 0.02 * sx, y, 0.02 * sz));
            var pot = new List<Point3D>();
            foreach (var sx in new[] { -1, 1 })
            foreach (var sz in new[] { -1, 1 })
            foreach (var y in new[] { 0.0, 0.05 })
                pot.Add(new Point3D(potX + 0.023 * sx, y, 0.069 + 0.023 * sz));
            return new EndFraming.Setup
            {
                Page = Page, Lens = Lens, NameCorners = corners,
                LineFoot = NameMid + new Point3D(0, 0, -NameL / 2), LineTop = NameMid + new Point3D(0, 0, NameL / 2),
                Island = island, KeepOut = inkwell ? pot : null,
                From = new EndFraming.Framing(62, 0.22, 0.5, 0.5),
            };
        }

        [Test]
        public void EveryFramingLooksSquareOnToTheWordsSoTheyReadLevel()
        {
            foreach (var pitch in new[] { 20.0, 45.0, 62.0, 80.0, 88.0 })
            foreach (var (x, y) in new[] { (0.5, 0.5), (0.2, 0.15), (0.8, 0.35) })
            {
                var pose = EndFraming.PoseOf(new EndFraming.Framing(pitch, 0.6, x, y), NameMid, Page, Lens);
                Assert.AreEqual(1.0, pose.Right.X, 1e-9, "its right is the baseline");
                Assert.Less(Point3D.Dot(pose.Forward, Page.Face), 0, "it looks down onto the page");
                Assert.Greater(Point3D.Dot(pose.Position - NameMid, Page.Face), 0, "from above it");
                Assert.Less(Point3D.Dot(pose.Forward, Page.WordsUp), 1.0, "and toward the page's top");
                Assert.Greater(Point3D.Dot(pose.Forward, Page.WordsUp), 0, "from in front of it");
                var tilt = EndFraming.Tilt(pose, Lens, NameMid + new Point3D(-NameW / 2, 0, 0), NameMid + new Point3D(NameW / 2, 0, 0));
                Assert.AreEqual(0, tilt, 1e-6, $"level at {pitch} degrees");
                Assert.IsTrue(EndFraming.Viewport(pose, Lens, NameMid, out var vx, out var vy));
                Assert.AreEqual(x, vx, 1e-9);
                Assert.AreEqual(y, vy, 1e-9, "the words where the framing puts them");
            }
        }

        [Test]
        public void AFramingIsReadBackFromItsCamera()
        {
            var f = new EndFraming.Framing(57, 0.7, 0.3, 0.2);
            var pose = EndFraming.PoseOf(f, NameMid, Page, Lens);
            Assert.IsTrue(EndFraming.FramingOf(pose.Position, pose.Forward, NameMid, Page, Lens, out var back));
            Assert.AreEqual(57, back.Pitch, 1e-6);
            Assert.AreEqual(0.7, back.Depth, 1e-6);
            Assert.AreEqual(0.3, back.X, 1e-6);
            Assert.AreEqual(0.2, back.Y, 1e-6);
            Assert.IsFalse(EndFraming.FramingOf(pose.Position, -pose.Forward, NameMid, Page, Lens, out _), "looking away from the page");
        }

        [Test]
        public void TheMoveIsOneSCurveWithNoHitch()
        {
            Assert.AreEqual(0, EndFraming.SCurve(0), 1e-12);
            Assert.AreEqual(1, EndFraming.SCurve(1), 1e-12);
            Assert.AreEqual(0.5, EndFraming.SCurve(0.5), 1e-12);
            Assert.AreEqual(0, EndFraming.SCurve(-1), 1e-12);
            Assert.AreEqual(1, EndFraming.SCurve(2), 1e-12);
            var last = 0.0;
            for (var i = 1; i <= 100; i++)
            {
                var v = EndFraming.SCurve(i / 100.0);
                Assert.Greater(v - last, 0, "always moving on");
                last = v;
            }
            Assert.Less(EndFraming.SCurve(0.01), 1e-5, "starts from rest");
            Assert.Greater(EndFraming.SCurve(0.99), 1 - 1e-5, "stops at rest");
            // It speeds up to the middle and slows after it, once: never slows and speeds up again.
            var steps = new List<double>();
            for (var i = 0; i < 50; i++) steps.Add(EndFraming.SCurve((i + 1) / 50.0) - EndFraming.SCurve(i / 50.0));
            var peak = steps.IndexOf(Max(steps));
            for (var i = 1; i <= peak; i++) Assert.GreaterOrEqual(steps[i], steps[i - 1] - 1e-12);
            for (var i = peak + 1; i < steps.Count; i++) Assert.LessOrEqual(steps[i], steps[i - 1] + 1e-12);
        }

        private static double Max(List<double> xs)
        {
            var m = double.MinValue;
            foreach (var x in xs) m = Math.Max(m, x);
            return m;
        }

        [Test]
        public void TheWayBetweenTwoFramingsEndsOnThemAndDrawsBackInProportion()
        {
            var a = new EndFraming.Framing(62, 0.2, 0.5, 0.5);
            var b = new EndFraming.Framing(74, 0.8, 0.2, 0.12);
            var s0 = EndFraming.Between(a, b, 0);
            var s1 = EndFraming.Between(a, b, 1);
            Assert.AreEqual(62, s0.Pitch, 1e-9);
            Assert.AreEqual(0.2, s0.Depth, 1e-9);
            Assert.AreEqual(74, s1.Pitch, 1e-9);
            Assert.AreEqual(0.8, s1.Depth, 1e-9);
            Assert.AreEqual(0.2, s1.X, 1e-9);
            Assert.AreEqual(0.12, s1.Y, 1e-9);
            var half = EndFraming.Between(a, b, 0.5);
            Assert.AreEqual(0.4, half.Depth, 1e-9, "halfway in proportion: twice as far, then twice again");
            Assert.AreEqual(68, half.Pitch, 1e-9);
            Assert.AreEqual(0.35, half.X, 1e-9, "the words straight across the frame");
        }

        [Test]
        public void TheBookHasALevelEndingWithTheNameBigEnoughAndTheIslandWholeAboveIt()
        {
            var s = Book();
            var r = EndFraming.Solve(s);
            Assert.IsTrue(r.Found, r.ToString());
            var pose = EndFraming.PoseOf(r.Framing, NameMid, Page, Lens);
            // Measured again, as DemoCapture measures the film.
            var tall = EndFraming.Tall(pose, Lens, s.LineFoot, s.LineTop);
            Assert.GreaterOrEqual(tall, 0.035, "round 30 ended on 3.0%");
            Assert.AreEqual(tall, r.Tall, 1e-9);
            Assert.AreEqual(0, EndFraming.Tilt(pose, Lens, NameMid + new Point3D(-NameW / 2, 0, 0), NameMid + new Point3D(NameW / 2, 0, 0)), 1e-6);
            Assert.IsTrue(EndFraming.Box(pose, Lens, s.NameCorners, out var name));
            Assert.IsTrue(name.Inside(s.NameSafe));
            Assert.LessOrEqual(name.MidY, s.NameMiddleHighest, "the name low, in the lower third");
            Assert.IsTrue(EndFraming.Box(pose, Lens, s.Island, out var island));
            Assert.IsTrue(island.Inside(0.03), "the island whole, 3% inside every edge");
            Assert.Greater(island.MidY, name.YMax, "above the name");
            Assert.AreEqual(r.KeptOut, EndFraming.Out(pose, Lens, s.KeepOut));
            Assert.AreEqual(r.KeepOutShown, EndFraming.Shown(pose, Lens, s.KeepOut), 1e-9);
            Assert.IsTrue(EndFraming.WholeOnTheWay(s, s.From.Value, r.Framing), "the name whole all the way from the close");
            StringAssert.Contains("degrees down on the page", r.ToString());
        }

        [Test]
        public void TheNameIsWholeAndLevelOnEveryFrameOfTheMove()
        {
            var s = Book();
            var r = EndFraming.Solve(s);
            Assert.IsTrue(r.Found);
            for (var i = 0; i <= 36; i++)
            {
                var pose = EndFraming.PoseOf(EndFraming.Between(s.From.Value, r.Framing, EndFraming.SCurve(i / 36.0)), NameMid, Page, Lens);
                Assert.AreEqual(0, EndFraming.Tilt(pose, Lens, NameMid + new Point3D(-NameW / 2, 0, 0), NameMid + new Point3D(NameW / 2, 0, 0)), 1e-6);
                Assert.IsTrue(EndFraming.Box(pose, Lens, s.NameCorners, out var name) && name.Inside(0.03), $"frame {i}");
            }
        }

        [Test]
        public void TheInkwellIsLeftOutWhereAFramingCanLeaveItOut()
        {
            var s = Book(potX: -0.47);
            var r = EndFraming.Solve(s);
            Assert.IsTrue(r.Found, r.ToString());
            Assert.IsTrue(r.KeptOut, r.ToString());
            Assert.IsTrue(EndFraming.Out(EndFraming.PoseOf(r.Framing, NameMid, Page, Lens), Lens, s.KeepOut));
            StringAssert.Contains("the inkwell out of the frame", r.ToString());
            // Where none can, as little of it as can be.
            var near = EndFraming.Solve(Book());
            Assert.IsTrue(near.Found);
            if (!near.KeptOut) Assert.Less(near.KeepOutShown, 0.6, near.ToString());
        }

        [Test]
        public void AnInkwellNoFramingCanLeaveOutIsLetInRatherThanLoseTheEnding()
        {
            var s = Book();
            // Ink pot right on the name: no framing that holds the name leaves it out.
            var pot = new List<Point3D> { NameMid + new Point3D(0, 0.01, 0), NameMid + new Point3D(0.01, 0.02, 0.01) };
            s.KeepOut = pot;
            var r = EndFraming.Solve(s);
            Assert.IsTrue(r.Found, r.ToString());
            Assert.IsFalse(r.KeptOut);
            StringAssert.Contains("no framing kept it out", r.ToString());
        }

        [Test]
        public void AnIslandTooFarFromItsNameHasNoEndingAndSaysWhy()
        {
            var s = Book(inkwell: false);
            var far = new List<Point3D>();
            foreach (var p in s.Island) far.Add(p + new Point3D(2.5, 0, 0));
            s.Island = far;
            var r = EndFraming.Solve(s);
            Assert.IsFalse(r.Found);
            Assert.Greater(r.Tried, 1000);
            Assert.Greater(r.IslandMisses, 0);
            StringAssert.Contains("framings tried", r.ToString());
            Assert.IsFalse(EndFraming.Solve(new EndFraming.Setup()).Found, "nothing to frame");
        }

        [Test]
        public void ATinyNameCanNotBeMadeBigEnoughWithTheIslandWhole()
        {
            var s = Book();
            var shrink = 0.25;
            var c = s.NameCorners;
            for (var i = 0; i < c.Length; i++) c[i] = NameMid + (c[i] - NameMid) * shrink;
            s.LineFoot = NameMid + (s.LineFoot - NameMid) * shrink;
            s.LineTop = NameMid + (s.LineTop - NameMid) * shrink;
            Assert.IsFalse(EndFraming.Solve(s).Found, "a 4 mm line 3.5% of the frame high leaves no room for the island");
        }

        [Test]
        public void PointsBehindTheCameraAreNotCountedOutOfTheFrame()
        {
            var pose = EndFraming.PoseOf(new EndFraming.Framing(60, 0.5, 0.5, 0.5), NameMid, Page, Lens);
            var behind = new List<Point3D> { pose.Position - pose.Forward * 0.2 };
            Assert.IsFalse(EndFraming.Out(pose, Lens, behind));
            Assert.AreEqual(1, EndFraming.Shown(pose, Lens, behind));
            Assert.AreEqual(0, EndFraming.Tall(pose, Lens, behind[0], NameMid));
            Assert.AreEqual(90, EndFraming.Tilt(pose, Lens, behind[0], NameMid));
        }
    }
}
