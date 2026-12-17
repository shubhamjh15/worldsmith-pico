// Keeping something inside the top of the frame: the least a camera must tilt up (about its own right axis) so a point
// it sees sits a margin below the frame's top edge. Round 13's outpost push put the "Far Table" sign's words in the top
// 6% of the frame for 9 frames; the push now lifts just enough to keep the sign inside the safe area. Engine-free and tested.
using System;

namespace Worldsmith.Core.Design
{
    public static class SafeTop
    {
        /// <summary>
        /// Degrees to tilt the camera up so a point at (<paramref name="y"/> up, <paramref name="z"/> ahead) in the camera's
        /// own frame sits <paramref name="margin"/> of the frame's height below its top edge, with a vertical field of view of
        /// <paramref name="verticalFov"/> degrees. 0 when it already does, or the point is not ahead of the camera.
        /// Exact for a tilt about the camera's right axis, which turns the point in its own up and ahead plane.
        /// </summary>
        public static float LiftDegrees(float y, float z, float verticalFov, float margin)
        {
            if (z <= 0f || verticalFov <= 0f || verticalFov >= 180f) return 0f;
            // Viewport height 0.5 + 0.5 * (y / z) / tan(fov / 2) at most 1 - margin.
            var most = (1f - 2f * Clamp(margin, 0f, 0.5f)) * Math.Tan(verticalFov * 0.5 * Math.PI / 180.0);
            var over = Math.Atan2(y, z) - Math.Atan(most);
            return over > 0.0 ? (float)(over * 180.0 / Math.PI) : 0f;
        }

        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
