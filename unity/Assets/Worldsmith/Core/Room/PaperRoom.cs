// The walls and ceiling of the virtual room an unscanned book sits in (RoomMap.VirtualFallback has its surfaces: the
// book's patch of table, the paper tables the village raises and the floor). Round 21's film looked past the desk into
// nothing: the bridge shot opened on 21% of the frame black and the outpost kept 7.6% near black in its top corners, the
// room's floor and the empty dark beyond it under the dawn light. The fallback room now has four walls of card panels,
// a skirting board at their foot, a band of card under the ceiling and the ceiling itself, round the book at a
// walking distance, so a shot that looks up past the desk sees a room. Laid out here in the room's own frame, centred
// under the book (x across, z away from the reader, y up from the floor); the film draws it (DemoCapture). Engine-free
// and tested.
using System;

namespace Worldsmith.Core.Room
{
    public static class PaperRoom
    {
        /// <summary>Metres from the book to each side wall (the room is twice this across).</summary>
        public const float HalfWidth = 3.0f;
        /// <summary>Metres from the book to the back wall and to the wall behind the reader.</summary>
        public const float HalfDepth = 3.0f;
        /// <summary>The ceiling's height above the floor, metres.</summary>
        public const float Ceiling = 2.6f;
        /// <summary>The least room over the book's page up to the ceiling, metres (a standing reader's head and more).</summary>
        public const float Headroom = 1.2f;
        /// <summary>The widest a wall's card panel may be, metres; each wall is split into equal panels no wider.</summary>
        public const float PanelWidth = 0.7f;
        /// <summary>The skirting board along each wall's foot, metres high.</summary>
        public const float Skirting = 0.12f;
        /// <summary>The band of card along each wall's top, under the ceiling, metres high.</summary>
        public const float CeilingBand = 0.16f;

        /// <summary>One wall: the middle of its inner face at the floor, its length, and the way it faces (into the room).</summary>
        public readonly struct Wall
        {
            public readonly float X, Z, Length, InX, InZ;
            public Wall(float x, float z, float length, float inX, float inZ)
            {
                X = x; Z = z; Length = length; InX = inX; InZ = inZ;
            }
        }

        /// <summary>The four walls round the book: the back wall (far from the reader), the right, the reader's side, the left.</summary>
        public static Wall[] Walls() => new[]
        {
            new Wall(0f, HalfDepth, 2f * HalfWidth, 0f, -1f),
            new Wall(HalfWidth, 0f, 2f * HalfDepth, -1f, 0f),
            new Wall(0f, -HalfDepth, 2f * HalfWidth, 0f, 1f),
            new Wall(-HalfWidth, 0f, 2f * HalfDepth, 1f, 0f),
        };

        /// <summary>The ceiling's height for a book whose page is <paramref name="bookTop"/> high: Ceiling, or higher over a tall stand.</summary>
        public static float CeilingOver(float bookTop) => Math.Max(Ceiling, (float.IsNaN(bookTop) ? 0f : bookTop) + Headroom);

        /// <summary>
        /// The middles of a wall's panels, along it from its middle, for a wall <paramref name="length"/> long: as few equal
        /// panels as keep each at most PanelWidth wide, edge to edge from one end to the other; <paramref name="width"/> is
        /// each one's width. None for a wall of no length.
        /// </summary>
        public static float[] PanelMiddles(float length, out float width)
        {
            width = 0f;
            if (!(length > 0f) || float.IsInfinity(length)) return Array.Empty<float>();
            var count = Math.Max(1, (int)Math.Ceiling(length / PanelWidth - 1e-4f));
            width = length / count;
            var middles = new float[count];
            for (var i = 0; i < count; i++) middles[i] = -0.5f * length + width * (i + 0.5f);
            return middles;
        }

        /// <summary>Whether a point (in the room's frame round the book) is inside the walls, at least <paramref name="margin"/> in.</summary>
        public static bool Inside(float x, float z, float margin = 0f) =>
            Math.Abs(x) <= HalfWidth - margin && Math.Abs(z) <= HalfDepth - margin;
    }
}
