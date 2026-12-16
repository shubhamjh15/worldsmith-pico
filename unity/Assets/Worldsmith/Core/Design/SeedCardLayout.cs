// Where the seed cards stand on the blank page: inside the right page only, so they never cover the left page's
// instructions or hang past the paper's edge, whatever the number of cards.
using System;

namespace Worldsmith.Core.Design
{
    /// <summary>
    /// Lays seed cards out on a page area as a grid of cards propped up on the paper, leaning back toward the
    /// player like place cards. The area is a rectangle in the page's own plane (x across, z away from the
    /// player), centred on the origin. Cards fill rows from the back of the page (the first card, read first,
    /// furthest away) toward the front, and each row leaves room for the "shadow" a card casts toward the back
    /// as the player sees it, so a card in front never hides the words on the card behind it. When the cards
    /// can't fit at full size they are all scaled down by the same amount, never laid past the area. When they fit
    /// with paper to spare, the rows spread out evenly over it (up to <c>spread</c> times their least pitch), so the
    /// cards stand evenly spaced down the page instead of bunched in its middle. Every card gets the same scale.
    /// </summary>
    public static class SeedCardLayout
    {
        /// <summary>One card's place: its centre (x across, y above the paper, z away from the player) and its scale (1 = full size).</summary>
        public readonly struct Slot
        {
            public readonly float X, Y, Z, Scale;
            public Slot(float x, float y, float z, float scale) { X = x; Y = y; Z = z; Scale = scale; }
        }

        /// <summary>The result of a layout: one slot per card, the columns used and the shared scale.</summary>
        public sealed class Result
        {
            public Slot[] Slots = Array.Empty<Slot>();
            public int Columns;
            public int Rows;
            public float Scale = 1f;
            /// <summary>Depth (along z) one card covers on the paper at full size, before scaling.</summary>
            public float FootDepth;
            /// <summary>Height one card stands above the paper at full size, before scaling.</summary>
            public float StandHeight;
            /// <summary>Row to row, centre to centre, as laid (scaled): the same between every two rows.</summary>
            public float Pitch;
            /// <summary>The least row pitch at full size that keeps a card clear of the one behind it, before scaling.</summary>
            public float LeastPitch;
        }

        /// <param name="count">Cards to lay out (0 gives no slots).</param>
        /// <param name="areaWidth">Width of the area the cards may cover (x).</param>
        /// <param name="areaDepth">Depth of the area the cards may cover (z).</param>
        /// <param name="cardWidth">A full-size card's width.</param>
        /// <param name="cardHeight">A full-size card's height (along its face, before it leans back).</param>
        /// <param name="leanDegrees">How far each card leans back from upright (0 upright, 90 flat on the paper).</param>
        /// <param name="sightDegrees">How far below level the player looks at the page; lower sights need deeper rows.</param>
        /// <param name="gap">Space between neighbouring cards, across and between rows.</param>
        /// <param name="spread">How far the row pitch may grow (a multiple of the least pitch) to fill spare depth; 1 keeps the rows packed.</param>
        public static Result Arrange(int count, float areaWidth, float areaDepth, float cardWidth, float cardHeight,
                                     float leanDegrees, float sightDegrees, float gap, float spread = 1f)
        {
            var result = new Result();
            if (count <= 0 || areaWidth <= 0f || areaDepth <= 0f || cardWidth <= 0f || cardHeight <= 0f) return result;
            var lean = Clamp(leanDegrees, 0f, 89f) * Deg;
            var sight = Clamp(sightDegrees, 5f, 89f) * Deg;
            gap = Math.Max(0f, gap);
            var foot = cardHeight * (float)Math.Sin(lean);
            var stand = cardHeight * (float)Math.Cos(lean);
            var hidden = stand / (float)Math.Tan(sight); // ground behind a card's top edge that it hides from the player
            var pitch = foot + hidden + gap;             // row to row, centre to centre

            // The column count that lets the cards be biggest; fewer columns unless one more makes the cards a good deal
            // bigger (ColumnGain): one column reads as a list, and a lone card centred under a row of two reads as a mistake.
            var bestScale = -1f;
            var bestColumns = 1;
            for (var c = 1; c <= count; c++)
            {
                var rows = (count + c - 1) / c;
                var width = c * cardWidth + (c - 1) * gap;
                var depth = foot + (rows - 1) * pitch;
                var scale = Math.Min(1f, Math.Min(areaWidth / width, areaDepth / depth));
                if (bestScale < 0f || scale > bestScale * ColumnGain) { bestScale = scale; bestColumns = c; }
            }

            var columns = bestColumns;
            var rowCount = (count + columns - 1) / columns;
            var k = bestScale;
            result.Columns = columns;
            result.Rows = rowCount;
            result.Scale = k;
            result.FootDepth = foot;
            result.StandHeight = stand;
            result.LeastPitch = pitch;
            result.Slots = new Slot[count];

            // Spare depth at full size spreads the rows evenly, never past the area and never closer than the least pitch.
            var rowPitch = pitch;
            if (rowCount > 1 && k >= 1f && spread > 1f)
                rowPitch = Math.Max(pitch, Math.Min(pitch * spread, (areaDepth - foot) / (rowCount - 1)));
            result.Pitch = rowPitch * k;

            var totalDepth = (foot + (rowCount - 1) * rowPitch) * k;
            var backRow = totalDepth * 0.5f - foot * k * 0.5f; // the first row's centre, furthest from the player
            var y = stand * k * 0.5f;
            for (var i = 0; i < count; i++)
            {
                var row = i / columns;
                var inRow = Math.Min(columns, count - row * columns); // the last row may be short: it is centred
                var col = i - row * columns;
                var x = (col - (inRow - 1) * 0.5f) * (cardWidth + gap) * k;
                var z = backRow - row * rowPitch * k;
                result.Slots[i] = new Slot(x, y, z, k);
            }
            return result;
        }

        /// <summary>How much bigger (a factor) one more column must make the cards before the layout takes it.</summary>
        public const float ColumnGain = 1.1f;

        private const float Deg = (float)(Math.PI / 180.0);

        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
