// How far a speech slip moves on screen from one frame to the next while its words are whole. Round 12's film hung the
// faith answer ("It's on our side. Why else a rainbow?") above the volcano, over its smoke puffs, and 0.8 s into the read
// it snapped about 40% of the frame's width to the right in one frame (1:09.2): the slip had picked its spot again while
// it was up, and nothing checked a slip's motion. The film now fails a whole slip that moves more than MostShare of the
// frame's width in one frame. The step is measured in the frame as it is now, from where the slip stood last frame to
// where it stands now, so a camera move (both points seen from the same camera) is not counted against the slip. Engine-
// free and tested.
using System;

namespace Worldsmith.Core.Design
{
    public static class SlipMotion
    {
        /// <summary>The most a whole slip's middle may move in one frame, as a share of the frame's width.</summary>
        public const float MostShare = 0.03f;

        /// <summary>
        /// How far a point moved in the frame, as a share of the frame's width, from (<paramref name="x0"/>,
        /// <paramref name="y0"/>) to (<paramref name="x1"/>, <paramref name="y1"/>), each 0 to 1 across and up the frame;
        /// <paramref name="aspect"/> is the frame's width over its height (a share of the height is that much less of the
        /// width). 0 for anything that isn't a number.
        /// </summary>
        public static float Step(float x0, float y0, float x1, float y1, float aspect)
        {
            if (!Finite(x0) || !Finite(y0) || !Finite(x1) || !Finite(y1) || !Finite(aspect) || !(aspect > 0f)) return 0f;
            var dx = x1 - x0;
            var dy = (y1 - y0) / aspect;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Whether a step of this share of the frame's width is a jump that fails the film.</summary>
        public static bool Jumps(float share) => Finite(share) && share > MostShare;

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
