// Keeping one thing off another on screen: the smallest push that takes a circle (a hand, as the viewer sees it)
// off a rectangle (a speech slip or a card), never upward, where a slip's words usually go on; or, for words printed
// on a page under a hovering hand, the smallest push any way at all (up too: the hand lifts off the page's words).
// Engine-free and tested.
using System;

namespace Worldsmith.Core.Design
{
    public static class KeepClear
    {
        /// <summary>
        /// The push (dx, dy) that takes a circle at (x, y) of radius r clear of the rectangle [xMin, xMax] x [yMin, yMax],
        /// in the same units: sideways or down, whichever is shorter. False (and no push) when they don't overlap.
        /// </summary>
        public static bool PushOff(float x, float y, float r, float xMin, float yMin, float xMax, float yMax, out float dx, out float dy)
        {
            dx = dy = 0f;
            if (xMax < xMin || yMax < yMin || r < 0f) return false;
            var nx = Math.Max(xMin, Math.Min(xMax, x));
            var ny = Math.Max(yMin, Math.Min(yMax, y));
            var ox = x - nx;
            var oy = y - ny;
            if (ox * ox + oy * oy >= r * r) return false;
            var left = xMin - r - x;   // <= 0
            var right = xMax + r - x;  // >= 0
            var down = yMin - r - y;   // <= 0
            if (-left <= right) dx = left; else dx = right;
            if (-down < Math.Abs(dx)) { dx = 0f; dy = down; }
            return true;
        }

        /// <summary>
        /// Like <see cref="PushOff"/>, but the push may go any of the four ways (left, right, down or up), whichever is
        /// shortest; a tie keeps to the sideways push. For words lying on a page under a hand that hovers over it,
        /// where lifting the hand clear is as good as moving it aside.
        /// </summary>
        public static bool PushOffAnyWay(float x, float y, float r, float xMin, float yMin, float xMax, float yMax, out float dx, out float dy)
        {
            dx = dy = 0f;
            if (xMax < xMin || yMax < yMin || r < 0f) return false;
            var nx = Math.Max(xMin, Math.Min(xMax, x));
            var ny = Math.Max(yMin, Math.Min(yMax, y));
            var ox = x - nx;
            var oy = y - ny;
            if (ox * ox + oy * oy >= r * r) return false;
            var left = xMin - r - x;   // <= 0
            var right = xMax + r - x;  // >= 0
            var down = yMin - r - y;   // <= 0
            var up = yMax + r - y;     // >= 0
            dx = -left <= right ? left : right;
            var vertical = -down <= up ? down : up;
            if (Math.Abs(vertical) < Math.Abs(dx)) { dx = 0f; dy = vertical; }
            return true;
        }
    }
}
