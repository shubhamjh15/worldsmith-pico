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
    /// can't fit at full size they are all scaled down by the same amount, never laid past the area.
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
        }

        /// <param name="count">Cards to lay out (0 gives no slots).</param>
        /// <param name="areaWidth">Width of the area the cards may cover (x).</param>
        /// <param name="areaDepth">Depth of the area the cards may cover (z).</param>
        /// <param name="cardWidth">A full-size card's width.</param>
        /// <param name="cardHeight">A full-size card's height (along its face, before it leans back).</param>
        /// <param name="leanDegrees">How far each card leans back from upright (0 upright, 90 flat on the paper).</param>
        /// <param name="sightDegrees">How far below level the player looks at the page; lower sights need deeper rows.</param>
        /// <param name="gap">Space between neighbouring cards, across and between rows.</param>
        public static Result Arrange(int count, float areaWidth, float areaDepth, float cardWidth, float cardHeight,
                                     float leanDegrees, float sightDegrees, float gap)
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

            // The column count that lets the cards be biggest; fewer columns on a tie (one column reads as a list).
            var bestScale = -1f;
            var bestColumns = 1;
            for (var c = 1; c <= count; c++)
            {
                var rows = (count + c - 1) / c;
                var width = c * cardWidth + (c - 1) * gap;
                var depth = foot + (rows - 1) * pitch;
                var scale = Math.Min(1f, Math.Min(areaWidth / width, areaDepth / depth));
                if (scale > bestScale + 1e-4f) { bestScale = scale; bestColumns = c; }
            }

            var columns = bestColumns;
            var rowCount = (count + columns - 1) / columns;
            var k = bestScale;
            result.Columns = columns;
            result.Rows = rowCount;
            result.Scale = k;
            result.FootDepth = foot;
            result.StandHeight = stand;
            result.Slots = new Slot[count];

            var totalDepth = (foot + (rowCount - 1) * pitch) * k;
            var backRow = totalDepth * 0.5f - foot * k * 0.5f; // the first row's centre, furthest from the player
            var y = stand * k * 0.5f;
            for (var i = 0; i < count; i++)
            {
                var row = i / columns;
                var inRow = Math.Min(columns, count - row * columns); // the last row may be short: it is centred
                var col = i - row * columns;
                var x = (col - (inRow - 1) * 0.5f) * (cardWidth + gap) * k;
                var z = backRow - row * pitch * k;
                result.Slots[i] = new Slot(x, y, z, k);
            }
            return result;
        }

        private const float Deg = (float)(Math.PI / 180.0);

        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
