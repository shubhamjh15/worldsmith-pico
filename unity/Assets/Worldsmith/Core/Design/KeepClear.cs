// Keeping one thing off another on screen: the smallest push that takes a circle (a hand, as the viewer sees it)
// off a rectangle (a speech slip or a card), never upward, where a slip's words usually go on. Engine-free and tested.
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
    }
}
