// The film's last image as one designed shot: the last world's name, printed under its island along the right page's
// front edge (the left page's footer until round 20), level and low in the frame on its lower third, and its lit island whole above and beside it, seen from in front of the page. Round 30's
// film searched for that framing outward from the close on the name, found nothing (1470 framings), and fell back to a
// draw back that left the name 3.0% of the frame high, leaning 3.3 degrees, the island cut by the frame's top and right
// for half the move and the inkwell cut at the left. Here the framing is solved from the other end: every camera that
// looks square on to the words (its right along their baseline, so the name reads level by construction) from in front
// of the page, at any pitch from a low look across the page to nearly straight down, placed so the name stands at a
// chosen height and place in the frame; of those that hold the island whole above it, the gentlest kept no steeper than
// 60 degrees (round 17's end looked 80 down and the island read as a floor plan), the inkwell out of the frame or whole in
// it, the one with the name biggest, then the island's area, the name nearest the lower third line. The move to it from the close is one
// S-curve through framings of the same kind (aim, pitch and distance eased together), so it stays level and has no hitch.
// A pinhole camera like Unity's (vertical field of view, aspect); DemoCapture measures the result again with its own.
// Engine-free and tested.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Design
{
    /// <summary>A point or direction in the world, for engine-free camera geometry.</summary>
    public readonly struct Point3D
    {
        public readonly double X, Y, Z;

        public Point3D(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Point3D operator +(Point3D a, Point3D b) => new Point3D(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Point3D operator -(Point3D a, Point3D b) => new Point3D(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Point3D operator -(Point3D a) => new Point3D(-a.X, -a.Y, -a.Z);
        public static Point3D operator *(Point3D a, double k) => new Point3D(a.X * k, a.Y * k, a.Z * k);
        public static Point3D operator *(double k, Point3D a) => a * k;
        public static double Dot(Point3D a, Point3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        /// <summary>The cross product, as Unity's Vector3.Cross computes it (so Cross(up, forward) is a camera's right).</summary>
        public static Point3D Cross(Point3D a, Point3D b) => new Point3D(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        public double Length => Math.Sqrt(Dot(this, this));
        public Point3D Normalized => Length > 1e-12 ? this * (1.0 / Length) : this;
        public static Point3D Lerp(Point3D a, Point3D b, double t) => a + (b - a) * t;
    }

    /// <summary>A rectangle in the viewport (0..1 across and up the frame).</summary>
    public readonly struct ViewBox
    {
        public readonly double XMin, YMin, XMax, YMax;

        public ViewBox(double xMin, double yMin, double xMax, double yMax)
        {
            XMin = xMin;
            YMin = yMin;
            XMax = xMax;
            YMax = yMax;
        }

        public double Width => XMax - XMin;
        public double Height => YMax - YMin;
        public double MidX => (XMin + XMax) * 0.5;
        public double MidY => (YMin + YMax) * 0.5;

        /// <summary>Whether the box stands <paramref name="margin"/> inside every edge of the frame.</summary>
        public bool Inside(double margin) => XMin >= margin && XMax <= 1 - margin && YMin >= margin && YMax <= 1 - margin;

        /// <summary>Whether any of the box is in the frame.</summary>
        public bool Touches() => XMax > 0 && XMin < 1 && YMax > 0 && YMin < 1;

        /// <summary>The area this box and another share.</summary>
        public double Overlap(ViewBox o)
        {
            var w = Math.Min(XMax, o.XMax) - Math.Max(XMin, o.XMin);
            var h = Math.Min(YMax, o.YMax) - Math.Max(YMin, o.YMin);
            return w > 0 && h > 0 ? w * h : 0;
        }
    }

    public static class EndFraming
    {
        /// <summary>
        /// A camera that looks square on to the words from in front of the page, told by where it puts them: looking
        /// <see cref="Pitch"/> degrees down off the page toward its top, the words' middle <see cref="Depth"/> ahead of it
        /// along its line of sight and at (<see cref="X"/>, <see cref="Y"/>) in the frame (0..1 across and up). Its right is
        /// the words' baseline, so they read level from every such framing.
        /// </summary>
        public readonly struct Framing
        {
            public readonly double Pitch, Depth, X, Y;

            public Framing(double pitch, double depth, double x, double y)
            {
                Pitch = pitch;
                Depth = depth;
                X = x;
                Y = y;
            }
        }

        /// <summary>A camera's place and its axes (right, up, forward), as Unity's transform has them.</summary>
        public readonly struct Pose
        {
            public readonly Point3D Position, Right, Up, Forward;

            public Pose(Point3D position, Point3D right, Point3D up, Point3D forward)
            {
                Position = position;
                Right = right;
                Up = up;
                Forward = forward;
            }
        }

        /// <summary>The page's axes at the words: the baseline's right, the words' up (toward the page's top) and the page's face.</summary>
        public readonly struct Page
        {
            public readonly Point3D Right, WordsUp, Face;

            public Page(Point3D right, Point3D wordsUp, Point3D face)
            {
                Right = right.Normalized;
                WordsUp = wordsUp.Normalized;
                Face = face.Normalized;
            }
        }

        /// <summary>The camera's lens: vertical field of view (degrees), width over height, near clip.</summary>
        public readonly struct Lens
        {
            public readonly double VerticalFov, Aspect, Near;

            public Lens(double verticalFov, double aspect, double near)
            {
                VerticalFov = verticalFov;
                Aspect = aspect;
                Near = near;
            }

            public double TanV => Math.Tan(VerticalFov * 0.5 * Math.PI / 180.0);
        }

        /// <summary>
        /// The camera of a framing of the words whose middle is <paramref name="words"/>: looking up the page and down onto
        /// it, the words' up its up, their baseline its right, placed so the words' middle stands where the framing says.
        /// </summary>
        public static Pose PoseOf(Framing f, Point3D words, Page page, Lens lens)
        {
            var a = f.Pitch * Math.PI / 180.0;
            var forward = (page.WordsUp * Math.Cos(a) - page.Face * Math.Sin(a)).Normalized;
            var up = (page.WordsUp * Math.Sin(a) + page.Face * Math.Cos(a)).Normalized;
            var right = Point3D.Cross(up, forward);
            var tanV = lens.TanV;
            var at = words - forward * f.Depth - right * ((f.X - 0.5) * 2 * tanV * lens.Aspect * f.Depth) - up * ((f.Y - 0.5) * 2 * tanV * f.Depth);
            return new Pose(at, right, up, forward);
        }

        /// <summary>
        /// The framing a camera already stands in, when it looks square on to the words (its line of sight across their
        /// baseline, down onto the page): false when it looks along or away from the page, or the words' middle is behind it.
        /// </summary>
        public static bool FramingOf(Point3D position, Point3D forward, Point3D words, Page page, Lens lens, out Framing framing)
        {
            framing = default;
            var f = forward.Normalized;
            var down = -Point3D.Dot(f, page.Face);
            if (down <= 1e-6) return false;
            var pitch = Math.Atan2(down, Point3D.Dot(f, page.WordsUp)) * 180.0 / Math.PI;
            var pose = PoseOf(new Framing(pitch, 1, 0.5, 0.5), words, page, lens);
            pose = new Pose(position, pose.Right, pose.Up, pose.Forward);
            var depth = Point3D.Dot(words - position, pose.Forward);
            if (depth <= lens.Near || !Viewport(pose, lens, words, out var x, out var y)) return false;
            framing = new Framing(pitch, depth, x, y);
            return true;
        }

        /// <summary>
        /// A world point in the viewport as the pose sees it: x across and y up (0..1 in the frame) and its depth along the
        /// line of sight; false when it is at or behind the near clip.
        /// </summary>
        public static bool Viewport(Pose p, Lens lens, Point3D w, out double x, out double y)
        {
            var d = w - p.Position;
            var z = Point3D.Dot(d, p.Forward);
            x = y = 0;
            if (z <= lens.Near) return false;
            var tanV = lens.TanV;
            x = 0.5 + 0.5 * Point3D.Dot(d, p.Right) / (z * tanV * lens.Aspect);
            y = 0.5 + 0.5 * Point3D.Dot(d, p.Up) / (z * tanV);
            return true;
        }

        /// <summary>The box of some world points in the viewport; false when any is behind the camera.</summary>
        public static bool Box(Pose p, Lens lens, IReadOnlyList<Point3D> points, out ViewBox box)
        {
            box = default;
            if (points == null || points.Count == 0) return false;
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            foreach (var w in points)
            {
                if (!Viewport(p, lens, w, out var x, out var y)) return false;
                x0 = Math.Min(x0, x); x1 = Math.Max(x1, x);
                y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
            }
            box = new ViewBox(x0, y0, x1, y1);
            return true;
        }

        /// <summary>
        /// A line's height on screen as a share of the frame's height (its foot to its top, both corrected for the frame's
        /// aspect), as DemoCapture's LineTall measures the name; 0 when either end is behind the camera.
        /// </summary>
        public static double Tall(Pose p, Lens lens, Point3D foot, Point3D top)
        {
            if (!Viewport(p, lens, foot, out var x0, out var y0) || !Viewport(p, lens, top, out var x1, out var y1)) return 0;
            var dx = (x1 - x0) * lens.Aspect;
            var dy = y1 - y0;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// How far a line runs off level on screen, degrees (its two ends' rise over their run, the run corrected for the
        /// frame's aspect), as DemoCapture's BaselineTilt measures it; 90 when either end is behind the camera.
        /// </summary>
        public static double Tilt(Pose p, Lens lens, Point3D left, Point3D right)
        {
            if (!Viewport(p, lens, left, out var x0, out var y0) || !Viewport(p, lens, right, out var x1, out var y1)) return 90;
            return Math.Atan2(y1 - y0, Math.Abs(x1 - x0) * lens.Aspect) * 180.0 / Math.PI;
        }

        /// <summary>
        /// The S-curve the move is eased on (smootherstep): no speed at either end and no jerk where it starts or stops,
        /// rising once from 0 to 1 so the move never slows and speeds up again.
        /// </summary>
        public static double SCurve(double t)
        {
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            return t * t * t * (t * (t * 6 - 15) + 10);
        }

        /// <summary>
        /// The framing <paramref name="s"/> of the way from one framing to another: the pitch and the words' place in the
        /// frame straight between them, their depth in proportion (so the drawing back reads at one pace however far it
        /// goes). The words move in a straight line across the frame and shrink as they go, so where they stand whole at
        /// both ends they stand whole all the way; and every framing on the way looks square on to them, so they stay level.
        /// </summary>
        public static Framing Between(Framing from, Framing to, double s)
        {
            var d0 = Math.Max(1e-6, from.Depth);
            var d1 = Math.Max(1e-6, to.Depth);
            return new Framing(from.Pitch + (to.Pitch - from.Pitch) * s, d0 * Math.Pow(d1 / d0, s),
                               from.X + (to.X - from.X) * s, from.Y + (to.Y - from.Y) * s);
        }

        /// <summary>What the end is framed round, and how.</summary>
        public sealed class Setup
        {
            public Page Page;
            public Lens Lens;
            /// <summary>The name's glyph box, four corners on the page.</summary>
            public Point3D[] NameCorners;
            /// <summary>The name's line: the foot and top of its glyphs through their middle (as LineTall measures it).</summary>
            public Point3D LineFoot, LineTop;
            /// <summary>The island's box points (its coasts and landmark).</summary>
            public IReadOnlyList<Point3D> Island;
            /// <summary>Points to keep out of the frame where possible (the inkwell's box).</summary>
            public IReadOnlyList<Point3D> KeepOut;
            /// <summary>Where the move starts (the close on the name), to check the name stays whole on the way; or null.</summary>
            public Framing? From;

            /// <summary>The margin the name keeps from every edge.</summary>
            public double NameSafe = 0.065;
            /// <summary>The highest the name's middle may stand: in the frame's lower part, about its lower third.</summary>
            public double NameMiddleHighest = 0.4;
            /// <summary>The third line the name is placed nearest.</summary>
            public double ThirdLine = 1.0 / 3.0;
            /// <summary>How far inside every edge the island's box stands.</summary>
            public double IslandInset = 0.03;
            /// <summary>The least the name's line may stand, a share of the frame's height, and the most it is wanted.</summary>
            public double TallLeast = 0.035, TallGoal = 0.045;
            /// <summary>The most of the name's box the island's may cover.</summary>
            public double OverName = 0.1;
            /// <summary>
            /// The pitches tried, degrees down off the page: from a low look across it to steeply down, short of straight down,
            /// where the island flattens to a map (its houses seen by their roofs).
            /// </summary>
            public double PitchFrom = 26, PitchTo = 80, PitchStep = 2;
            /// <summary>
            /// The steepest look kept where any framing at or under it holds (round 17's judges: at 80 degrees the island
            /// reads as a floor plan, its houses seen only by their roofs). Steeper framings are only a fallback.
            /// </summary>
            public double PitchMost = 60;
            /// <summary>How much of the inkwell's box may show and still count as whole in the frame (not cut by an edge).</summary>
            public double WholeShown = 0.97;
            /// <summary>Steps across and up the frame the name's middle is placed at.</summary>
            public double PlaceStep = 0.02;
            /// <summary>Points along the move at which the name is checked whole on the way.</summary>
            public int WayChecks = 16;
        }

        /// <summary>The framing found, what it shows, and what the search tried.</summary>
        public struct Result
        {
            public bool Found;
            public Framing Framing;
            public double Tall, IslandHigh, Pitch;
            public ViewBox Name, IslandBox;
            /// <summary>Whether the points to keep out are out of the frame, and how much of their box shows when not.</summary>
            public bool KeptOut;
            public double KeepOutShown;
            /// <summary>Whether the framing is steeper than Setup.PitchMost (no gentler one held).</summary>
            public bool Steep;
            /// <summary>How many framings that held both were at or under Setup.PitchMost.</summary>
            public int Gentle;
            public int Tried, NameMisses, IslandMisses, KeepOutMisses, WayMisses, Passed;

            public override string ToString() =>
                Found
                    ? $"looking {Pitch:F0} degrees down on the page from in front of it, the name's line {Tall:P1} of the frame high with its middle {Name.MidY:F2} up the frame, " +
                      $"the island's box {IslandHigh:P0} of it high above it, {Inkwell()}; " +
                      $"{Tried} framings tried, {Passed} held both, {Gentle} of them no steeper than the most kept{(Steep ? " (so this one is steeper)" : "")}"
                    : $"{Tried} framings tried: {NameMisses} lost the name or its place low in the frame or its size, {IslandMisses} the island, " +
                      $"{KeepOutMisses} only the inkwell, {WayMisses} the name on the way there";

            /// <summary>The inkwell as the framing shows it: out, whole in the frame, or cut by an edge.</summary>
            private string Inkwell(double whole = 0.97) =>
                KeptOut ? "the inkwell out of the frame"
                : KeepOutShown >= whole ? "the inkwell whole in the frame"
                : $"{KeepOutShown:P0} of the inkwell in the frame, cut by an edge (no framing kept it out or whole)";
        }

        private struct Candidate
        {
            public Framing Framing;
            public double Score, Tall, IslandHigh, Shown;
            public ViewBox Name, Island;
            public bool KeptOut;
        }

        /// <summary>
        /// The end's framing: of every camera square on to the words from in front of the page (each pitch from
        /// Setup.PitchFrom to PitchTo, the name's middle placed across and up the frame's lower part, drawn back so its line
        /// stands from TallGoal down to TallLeast high), those where the name stands whole NameSafe inside the edges with
        /// its middle no higher than NameMiddleHighest, the island's box whole IslandInset inside the frame, its middle above
        /// the name's top and over at most OverName of it, and (where any such does) the inkwell out of the frame; and the
        /// name whole and NameSafe inside on the way from Setup.From. The best: the name biggest (to TallGoal), then the
        /// island biggest, the name nearest the third line and the two balanced about the frame's middle.
        /// </summary>
        public static Result Solve(Setup s)
        {
            var r = new Result();
            if (s == null || s.NameCorners == null || s.NameCorners.Length == 0 || s.Island == null || s.Island.Count == 0) return r;
            var nameMid = Words(s);
            var lineWorld = (s.LineTop - s.LineFoot).Length;
            if (lineWorld <= 1e-9) return r;
            var tanV = s.Lens.TanV;
            var keepOut = s.KeepOut != null && s.KeepOut.Count > 0;
            var found = new List<Candidate>();
            var goals = new List<double>();
            for (var g = s.TallGoal; g >= s.TallLeast - 1e-9; g -= 0.0025) goals.Add(g);
            if (goals.Count == 0 || goals[goals.Count - 1] > s.TallLeast + 1e-9) goals.Add(s.TallLeast);
            for (var pitch = s.PitchFrom; pitch <= s.PitchTo + 1e-9; pitch += s.PitchStep)
            {
                for (var sy = s.NameSafe + 0.01; sy <= s.NameMiddleHighest + 1e-9; sy += s.PlaceStep)
                for (var sx = s.NameSafe + 0.05; sx <= 1 - s.NameSafe - 0.05 + 1e-9; sx += s.PlaceStep)
                foreach (var goal in goals)
                {
                    r.Tried++;
                    // The name's middle at (sx, sy), drawn back until its line stands goal high (measured, three times).
                    var depth = lineWorld / (goal * 2 * tanV);
                    Pose pose = default;
                    var tall = 0.0;
                    for (var k = 0; k < 4; k++)
                    {
                        pose = PoseOf(new Framing(pitch, depth, sx, sy), nameMid, s.Page, s.Lens);
                        tall = Tall(pose, s.Lens, s.LineFoot, s.LineTop);
                        if (tall <= 0) break;
                        if (k < 3) depth *= tall / goal;
                    }
                    if (tall < s.TallLeast * 1.005 || tall < goal * 0.97
                        || !Box(pose, s.Lens, s.NameCorners, out var name) || !name.Inside(s.NameSafe) || name.MidY > s.NameMiddleHighest)
                    {
                        r.NameMisses++;
                        continue;
                    }
                    if (!Box(pose, s.Lens, s.Island, out var island) || !island.Inside(s.IslandInset + 0.002)
                        || island.MidY < name.YMax || island.Overlap(name) > s.OverName * name.Width * name.Height)
                    {
                        r.IslandMisses++;
                        continue;
                    }
                    var shown = keepOut ? Shown(pose, s.Lens, s.KeepOut) : 0;
                    var kept = shown <= 0;
                    var framing = new Framing(pitch, depth, sx, sy);
                    // The island's size by its area on screen, not its box's height (which grows as the look steepens toward a plan).
                    var score = 2 * Math.Min(tall, s.TallGoal) / s.TallGoal + Math.Sqrt(island.Width * island.Height)
                                - 0.5 * Math.Abs(name.MidY - s.ThirdLine)
                                - 0.25 * Math.Abs((Math.Min(name.XMin, island.XMin) + Math.Max(name.XMax, island.XMax)) * 0.5 - 0.5);
                    found.Add(new Candidate { Framing = framing, Score = score, Tall = tall, IslandHigh = island.Height, Name = name, Island = island, KeptOut = kept, Shown = shown });
                }
            }
            r.Passed = found.Count;
            foreach (var c in found) if (c.Framing.Pitch <= s.PitchMost + 1e-9) r.Gentle++;
            // The order of preference: a framing no steeper than PitchMost before a steeper one; then the inkwell out of
            // the frame or whole in it before one an edge cuts (round 17's end had 65% of the pot at the left edge), the
            // least of it cut first; then the score.
            double Cut(Candidate c) => c.KeptOut || c.Shown >= s.WholeShown ? 0 : Math.Min(c.Shown, 1 - c.Shown);
            found.Sort((a, b) =>
            {
                var sa = a.Framing.Pitch > s.PitchMost + 1e-9;
                var sb = b.Framing.Pitch > s.PitchMost + 1e-9;
                if (sa != sb) return sa ? 1 : -1;
                var ca = Cut(a) > 0;
                var cb = Cut(b) > 0;
                if (ca != cb) return ca ? 1 : -1;
                return (b.Score - 2 * Cut(b)).CompareTo(a.Score - 2 * Cut(a));
            });
            foreach (var c in found)
            {
                if (s.From.HasValue && !WholeOnTheWay(s, s.From.Value, c.Framing)) { r.WayMisses++; continue; }
                r.Found = true;
                r.Framing = c.Framing;
                r.Tall = c.Tall;
                r.IslandHigh = c.IslandHigh;
                r.Pitch = c.Framing.Pitch;
                r.Steep = c.Framing.Pitch > s.PitchMost + 1e-9;
                r.Name = c.Name;
                r.IslandBox = c.Island;
                r.KeptOut = c.KeptOut;
                r.KeepOutShown = c.Shown;
                break;
            }
            foreach (var c in found) if (Cut(c) > 0) r.KeepOutMisses++;
            return r;
        }

        /// <summary>Whether no part of the points' box is in the frame (none of them behind the camera).</summary>
        public static bool Out(Pose p, Lens lens, IReadOnlyList<Point3D> points) => Shown(p, lens, points) <= 0;

        /// <summary>
        /// How much of the points' box on screen is in the frame, 0 (none) to 1 (all of it); 1 when any point is behind
        /// the camera (it can't be told out).
        /// </summary>
        public static double Shown(Pose p, Lens lens, IReadOnlyList<Point3D> points)
        {
            if (!Box(p, lens, points, out var box)) return 1;
            var area = box.Width * box.Height;
            if (!box.Touches()) return 0;
            if (area <= 1e-12) return 1;
            return Math.Min(1, box.Overlap(new ViewBox(0, 0, 1, 1)) / area);
        }

        /// <summary>The words' middle the framings are told by: halfway up the name's line.</summary>
        public static Point3D Words(Setup s) => Point3D.Lerp(s.LineFoot, s.LineTop, 0.5);

        /// <summary>Whether the name stands whole, Setup.NameSafe inside the frame, all the way along the S-curve.</summary>
        public static bool WholeOnTheWay(Setup s, Framing from, Framing to)
        {
            var mid = Words(s);
            for (var k = 1; k < s.WayChecks; k++)
            {
                var pose = PoseOf(Between(from, to, SCurve(k / (double)s.WayChecks)), mid, s.Page, s.Lens);
                if (!Box(pose, s.Lens, s.NameCorners, out var name) || !name.Inside(s.NameSafe)) return false;
            }
            return true;
        }
    }
}
