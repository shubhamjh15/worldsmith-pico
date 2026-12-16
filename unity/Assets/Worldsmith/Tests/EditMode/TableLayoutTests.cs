using System;
using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>Seed cards on the page and villagers on the island: nothing laid out may cover or pass through anything else.</summary>
    public class TableLayoutTests
    {
        // The atlas's right page, less its margins and the band the hint slip lies over, and a card of round 8's seed-card
        // shape (the layout's rules hold for any card; see BookView, CardView).
        private const float AreaW = 0.32f, AreaD = 0.32f, CardW = 0.18f, CardH = 0.09f;
        // Today's seed card (CardView.Size): wider, so a sentence takes fewer, larger lines.
        private const float SeedW = 0.24f;
        private const float Lean = 72f, Sight = 25f, Gap = 0.01f, Spread = 1.5f;

        [Test]
        public void SeedCardsStayInsideTheAreaAtEveryCount()
        {
            for (var n = 1; n <= 8; n++)
            {
                var r = SeedCardLayout.Arrange(n, AreaW, AreaD, CardW, CardH, Lean, Sight, Gap);
                Assert.AreEqual(n, r.Slots.Length, $"{n} cards");
                Assert.Greater(r.Scale, 0.3f, $"{n} cards stay readable");
                Assert.LessOrEqual(r.Scale, 1f);
                foreach (var s in r.Slots)
                {
                    var halfW = CardW * s.Scale * 0.5f;
                    var halfD = r.FootDepth * s.Scale * 0.5f;
                    Assert.LessOrEqual(Math.Abs(s.X) + halfW, AreaW * 0.5f + 1e-5f, $"{n} cards: a card hangs past the side");
                    Assert.LessOrEqual(Math.Abs(s.Z) + halfD, AreaD * 0.5f + 1e-5f, $"{n} cards: a card hangs past the top or bottom");
                    Assert.Greater(s.Y, 0f, "cards stand on the paper");
                }
            }
        }

        [Test]
        public void ThreeSeedCardsKeepTheirFullSizeInOneColumn()
        {
            var r = SeedCardLayout.Arrange(3, AreaW, AreaD, CardW, CardH, Lean, Sight, Gap);
            Assert.AreEqual(1, r.Columns);
            Assert.AreEqual(3, r.Rows);
            Assert.Greater(r.Scale, 0.75f, "three cards stay large enough to read across the table");
            Assert.Greater(r.Slots[0].Z, r.Slots[1].Z, "the first card is furthest back, read first");
            Assert.Greater(r.Slots[1].Z, r.Slots[2].Z);
        }

        [Test]
        public void NoSeedCardHidesTheOneBehindIt()
        {
            for (var n = 1; n <= 8; n++)
            {
                var r = SeedCardLayout.Arrange(n, AreaW, AreaD, CardW, CardH, Lean, Sight, Gap, Spread);
                var hidden = r.StandHeight / (float)Math.Tan(Sight * Math.PI / 180.0);
                for (var i = 0; i < n; i++)
                    for (var j = 0; j < n; j++)
                    {
                        if (i == j) continue;
                        var a = r.Slots[i];
                        var b = r.Slots[j];
                        var apartX = Math.Abs(a.X - b.X) >= CardW * a.Scale - 1e-5f;
                        if (apartX) continue;
                        // b behind a: a's footprint plus the ground its top hides must end before b's footprint starts.
                        if (b.Z <= a.Z) continue;
                        var aBack = a.Z + (r.FootDepth * 0.5f + hidden) * a.Scale;
                        var bFront = b.Z - r.FootDepth * 0.5f * b.Scale;
                        Assert.LessOrEqual(aBack, bFront + 1e-5f, $"{n} cards: card {i} hides card {j}");
                    }
            }
        }

        [Test]
        public void ManyCardsTakeASecondColumnRatherThanShrinkToNothing()
        {
            var one = SeedCardLayout.Arrange(6, AreaW, AreaD, CardW, CardH, Lean, Sight, Gap, Spread);
            Assert.AreEqual(2, one.Columns, "six cards in one column would be too small to read");
            Assert.AreEqual(3, one.Rows);
            Assert.Greater(one.Scale, 0.75f);
        }

        [Test]
        public void SpareDepthSpreadsTheRowsEvenly()
        {
            var packed = SeedCardLayout.Arrange(2, AreaW, AreaD, CardW, CardH, Lean, Sight, Gap);
            var spread = SeedCardLayout.Arrange(2, AreaW, AreaD, CardW, CardH, Lean, Sight, Gap, Spread);
            Assert.AreEqual(1f, spread.Scale, "two cards fit at full size");
            Assert.Greater(spread.Pitch, packed.Pitch + 0.01f, "spare paper goes between the rows, not round them");
            Assert.LessOrEqual(spread.Pitch, spread.LeastPitch * Spread + 1e-5f, "never further apart than the spread allows");
            var back = spread.Slots[0].Z + spread.FootDepth * 0.5f;
            var front = spread.Slots[1].Z - spread.FootDepth * 0.5f;
            Assert.LessOrEqual(back, AreaD * 0.5f + 1e-5f);
            Assert.GreaterOrEqual(front, -AreaD * 0.5f - 1e-5f);
        }

        [Test]
        public void EveryCardHasTheSameSizeAndRowsAreEvenlySpaced()
        {
            for (var n = 1; n <= 8; n++)
            {
                var r = SeedCardLayout.Arrange(n, AreaW, AreaD, CardW, CardH, Lean, Sight, Gap, Spread);
                var rows = new List<float>();
                foreach (var s in r.Slots)
                {
                    Assert.AreEqual(r.Scale, s.Scale, 1e-6f, $"{n} cards: one card is bigger than the rest");
                    if (!rows.Exists(z => Math.Abs(z - s.Z) < 1e-5f)) rows.Add(s.Z);
                    var halfW = CardW * s.Scale * 0.5f;
                    var halfD = r.FootDepth * s.Scale * 0.5f;
                    Assert.LessOrEqual(Math.Abs(s.X) + halfW, AreaW * 0.5f + 1e-5f, $"{n} cards: a card hangs past the side");
                    Assert.LessOrEqual(Math.Abs(s.Z) + halfD, AreaD * 0.5f + 1e-5f, $"{n} cards: a card hangs past the top or bottom");
                }
                Assert.AreEqual(r.Rows, rows.Count);
                for (var i = 1; i < rows.Count; i++)
                {
                    Assert.AreEqual(r.Pitch, rows[i - 1] - rows[i], 1e-5f, $"{n} cards: rows {i - 1} and {i} are not evenly spaced");
                    Assert.GreaterOrEqual(rows[i - 1] - rows[i], r.LeastPitch * r.Scale - 1e-5f, $"{n} cards: rows {i - 1} and {i} are too close");
                }
            }
        }

        [Test]
        public void ThreeWideSeedCardsStandInOneColumnAtAReadableSize()
        {
            // The film's hook: three seed cards. The wide card must not cost them size: one column, as tall on the page as
            // round 8's narrower cards, and a good deal wider, so the same sentence sets in bigger type.
            var wide = SeedCardLayout.Arrange(3, AreaW, AreaD, SeedW, CardH, Lean, Sight, Gap, Spread);
            var old = SeedCardLayout.Arrange(3, AreaW, AreaD, CardW, CardH, Lean, Sight, Gap, Spread);
            Assert.AreEqual(1, wide.Columns);
            Assert.AreEqual(3, wide.Rows);
            Assert.AreEqual(old.Scale, wide.Scale, 1e-5f, "the page's depth, not its width, sets their size");
            Assert.Greater(wide.Scale, 0.75f);
            Assert.GreaterOrEqual(SeedW * wide.Scale, 0.19f, "at least 19 cm wide on the page");
            Assert.GreaterOrEqual(SeedW * wide.Scale / (CardW * old.Scale), 1.3f);
            var hidden = wide.StandHeight / (float)Math.Tan(Sight * Math.PI / 180.0);
            for (var i = 0; i < 3; i++)
            {
                var s = wide.Slots[i];
                Assert.AreEqual(0f, s.X, 1e-5f, "one column, centred on the page");
                Assert.LessOrEqual(SeedW * s.Scale * 0.5f, AreaW * 0.5f + 1e-5f, "inside the page's sides");
                Assert.LessOrEqual(Math.Abs(s.Z) + wide.FootDepth * s.Scale * 0.5f, AreaD * 0.5f + 1e-5f, "inside its top and bottom");
                if (i == 0) continue;
                // The card in front (i) never hides the one behind it (i - 1).
                var frontBack = s.Z + (wide.FootDepth * 0.5f + hidden) * s.Scale;
                var behindFront = wide.Slots[i - 1].Z - wide.FootDepth * 0.5f * wide.Slots[i - 1].Scale;
                Assert.LessOrEqual(frontBack, behindFront + 1e-5f, $"card {i} hides card {i - 1}");
            }
        }

        [Test]
        public void WideSeedCardsStayInsideAndApartAtEveryCount()
        {
            for (var n = 1; n <= 8; n++)
            {
                var r = SeedCardLayout.Arrange(n, AreaW, AreaD, SeedW, CardH, Lean, Sight, Gap, Spread);
                Assert.AreEqual(n, r.Slots.Length);
                Assert.Greater(r.Scale, 0.3f, $"{n} cards stay readable");
                for (var i = 0; i < n; i++)
                {
                    var a = r.Slots[i];
                    Assert.LessOrEqual(Math.Abs(a.X) + SeedW * a.Scale * 0.5f, AreaW * 0.5f + 1e-5f, $"{n} cards: a card hangs past the side");
                    Assert.LessOrEqual(Math.Abs(a.Z) + r.FootDepth * a.Scale * 0.5f, AreaD * 0.5f + 1e-5f, $"{n} cards: a card hangs past the top or bottom");
                    for (var j = i + 1; j < n; j++)
                    {
                        var b = r.Slots[j];
                        var apartX = Math.Abs(a.X - b.X) >= SeedW * a.Scale - 1e-5f;
                        var apartZ = Math.Abs(a.Z - b.Z) >= r.FootDepth * a.Scale - 1e-5f;
                        Assert.IsTrue(apartX || apartZ, $"{n} cards: cards {i} and {j} overlap");
                    }
                }
            }
        }

        [Test]
        public void NoSeedCardsForNoSeeds()
        {
            Assert.AreEqual(0, SeedCardLayout.Arrange(0, AreaW, AreaD, CardW, CardH, Lean, Sight, Gap).Slots.Length);
        }

        [Test]
        public void SharedCellSlotsKeepEveryPairApart()
        {
            const float spacing = 0.017f;
            for (var n = 1; n <= 6; n++)
            {
                var xs = new float[n];
                var zs = new float[n];
                for (var i = 0; i < n; i++) Crowding.Slot(i, n, spacing, out xs[i], out zs[i]);
                for (var i = 0; i < n; i++)
                    for (var j = i + 1; j < n; j++)
                    {
                        var d = Math.Sqrt((xs[i] - xs[j]) * (xs[i] - xs[j]) + (zs[i] - zs[j]) * (zs[i] - zs[j]));
                        Assert.GreaterOrEqual(d, spacing - 1e-5f, $"{n} in a cell: {i} and {j} overlap");
                    }
            }
            Crowding.Slot(0, 1, spacing, out var x, out var z);
            Assert.AreEqual(0f, x);
            Assert.AreEqual(0f, z, "alone, a villager stands in the middle of the cell");
        }

        [Test]
        public void TwoVillagersOnOneSpotStepApart()
        {
            const float min = 0.017f;
            Crowding.Separate(0.1f, 0.1f, 0.1f, 0.1f, min, 0.5f, -1, out var ax, out var az);
            Crowding.Separate(0.1f, 0.1f, 0.1f, 0.1f, min, 0.5f, 1, out var bx, out var bz);
            var gap = Math.Abs((0.1f + ax) - (0.1f + bx));
            Assert.AreEqual(min, gap, 1e-5f, "each takes half the step, in opposite directions");
            Assert.AreEqual(0f, az);
            Assert.AreEqual(0f, bz);
        }

        [Test]
        public void AWatchedVillagerHoldsStillWhileTheOtherStepsAside()
        {
            const float min = 0.017f;
            // The watched one (share 0) doesn't move; the other takes the whole step.
            Crowding.Separate(0f, 0f, 0.005f, 0f, min, 0f, 0, out var wx, out var wz);
            Assert.AreEqual(0f, wx);
            Assert.AreEqual(0f, wz);
            Crowding.Separate(0.005f, 0f, 0f, 0f, min, 1f, 0, out var ox, out _);
            Assert.AreEqual(min, 0.005f + ox, 1e-6f);
        }

        [Test]
        public void VillagersFarApartAreLeftAlone()
        {
            Crowding.Separate(0f, 0f, 0.05f, 0f, 0.017f, 0.5f, 0, out var x, out var z);
            Assert.AreEqual(0f, x);
            Assert.AreEqual(0f, z);
        }

        [Test]
        public void PushOutClearsEveryBuildingEvenBetweenNeighbours()
        {
            const float cell = 0.02f, body = 0.0065f;
            // Three houses in a row, a cell apart, and a tree: a body dropped anywhere near them ends up clear.
            var prints = new List<Footprint>
            {
                new Footprint(0f, 0f, cell * 0.5f, cell * 0.5f),
                new Footprint(cell, 0f, cell * 0.5f, cell * 0.5f),
                new Footprint(2f * cell, 0f, cell * 0.5f, cell * 0.5f),
                Footprint.Circle(cell, -2f * cell, cell * 0.3f),
            };
            for (var x = -0.02f; x <= 0.06f; x += 0.0025f)
                for (var z = -0.06f; z <= 0.02f; z += 0.0025f)
                {
                    float px = x, pz = z;
                    Crowding.PushOut(ref px, ref pz, body, prints);
                    Assert.IsTrue(Crowding.Clear(px, pz, body, prints), $"a body dropped at ({x:F4}, {z:F4}) ends inside at ({px:F4}, {pz:F4})");
                }
        }

        [Test]
        public void PushOutLeavesAClearBodyWhereItIs()
        {
            var prints = new List<Footprint> { new Footprint(0f, 0f, 0.01f, 0.01f) };
            float x = 0f, z = -0.02f;
            Crowding.PushOut(ref x, ref z, 0.0065f, prints);
            Assert.AreEqual(0f, x);
            Assert.AreEqual(-0.02f, z, "a villager at the door is not moved");
        }

        [Test]
        public void PushOutOfDeadCentreLeavesByTheFront()
        {
            var prints = new List<Footprint> { new Footprint(0f, 0f, 0.01f, 0.01f) };
            float x = 0f, z = 0f;
            Crowding.PushOut(ref x, ref z, 0.005f, prints);
            Assert.Less(z, -0.0149f, "out the door side, toward the player");
            Assert.AreEqual(0f, x);
            var tree = new List<Footprint> { Footprint.Circle(0f, 0f, 0.006f) };
            x = 0f; z = 0f;
            Crowding.PushOut(ref x, ref z, 0.005f, tree);
            Assert.Less(z, -0.0109f);
        }

        [Test]
        public void WhisperFanSitsInTheComfortableBand()
        {
            // A seated player looks down at a villager 40 degrees below eye level; the fan floats in the band above them.
            var half = ViewBand.HalfAngle(0.058f, 0.45f);
            var pitch = ViewBand.Pitch(40f, half, 3f);
            Assert.GreaterOrEqual(pitch, ViewBand.Top);
            Assert.LessOrEqual(pitch, ViewBand.Bottom);
            Assert.Less(pitch + half, 40f, "the fan's lower edge is above the villager");
            // A villager seen nearly level: the fan still never goes above the band's top.
            Assert.AreEqual(ViewBand.Top, ViewBand.Pitch(12f, half, 3f), 1e-4f);
        }

        [Test]
        public void WhisperFanClearsASpeechSlipButNeverRisesAboveEyeLevel()
        {
            var half = ViewBand.HalfAngle(0.058f, 0.45f);
            var pitch = ViewBand.Pitch(40f, half, 3f, ceilingPitch: 18f);
            Assert.LessOrEqual(pitch + half, 18f - 3f + 1e-4f, "the fan stays above the slip");
            Assert.GreaterOrEqual(ViewBand.Pitch(40f, half, 3f, ceilingPitch: 2f) - half, -1e-4f, "never above eye level");
        }

        [Test]
        public void WhisperFanFloatsNearerThanTheVillagerAndWithinReach()
        {
            foreach (var d in new[] { 0.2f, 0.35f, 0.5f, 0.6f, 0.9f, 1.5f })
            {
                var at = ViewBand.Distance(d);
                Assert.Less(at, d, $"nearer than a villager {d} m away");
                Assert.LessOrEqual(at, ViewBand.FurthestReach);
            }
            Assert.AreEqual(0.48f, ViewBand.Distance(0.6f), 1e-4f);
        }
        [Test]
        public void HeadsThatShareMoreThanASliverOfTheirBoxesCrowd()
        {
            // Two heads 1 unit wide side by side, then closing in: a tenth of the smaller box is fine, a fifth crowds.
            Assert.AreEqual(0f, Crowding.OverlapShare(0f, 0f, 1f, 1f, 1.5f, 0f, 2.5f, 1f));
            Assert.AreEqual(0.1f, Crowding.OverlapShare(0f, 0f, 1f, 1f, 0.9f, 0f, 1.9f, 1f), 1e-5f);
            Assert.IsFalse(Crowding.HeadsCrowd(0f, 0f, 1f, 1f, 0.9f, 0f, 1.9f, 1f));
            Assert.IsTrue(Crowding.HeadsCrowd(0f, 0f, 1f, 1f, 0.8f, 0f, 1.8f, 1f));
            // A small far head behind a near one: measured against the small one, so it counts as hidden in the crowd.
            Assert.AreEqual(1f, Crowding.OverlapShare(0f, 0f, 2f, 2f, 0.5f, 0.5f, 1f, 1f), 1e-6f);
            // Corners given either way round; nothing that isn't a number, and nothing of no size.
            Assert.AreEqual(0.1f, Crowding.OverlapShare(1f, 1f, 0f, 0f, 1.9f, 1f, 0.9f, 0f), 1e-5f);
            Assert.AreEqual(0f, Crowding.OverlapShare(float.NaN, 0f, 1f, 1f, 0f, 0f, 1f, 1f));
            Assert.AreEqual(0f, Crowding.OverlapShare(0f, 0f, 0f, 1f, 0f, 0f, 1f, 1f));
        }
    }
}
