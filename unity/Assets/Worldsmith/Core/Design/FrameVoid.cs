// The void gate: no shot of the film may look into empty black. Round 21's judges saw a black void above the room: the
// bridge shot opened with 21% of the frame black (the floor past the desk under the dawn light, before the paper floor
// unrolled over it) and the outpost kept 7.6% near black in its top corners, where the eye looks past the set. The desk
// gate only watched the more worlds' corners. Now every frame of every shot is sampled, and the pixels in its top band or
// its corners whose brightest channel is at most VoidLevel are counted: more than MostShare of the frame fails the film.
// Only essentially black counts. Nothing the film shows on purpose is that dark: the darkest colour in the set is the ink
// (#1F1B24, whose brightest channel is 36), dimmed at night to about two thirds, and it draws thin lines, not a tenth of a
// frame; the night grade turns paper navy, not black, and the camera's clear colour is a warm brown. Engine-free and tested.
using System;

namespace Worldsmith.Core.Design
{
    public static class FrameVoid
    {
        /// <summary>The brightest a pixel's brightest channel may be (of 255) and still be void: about 6% of white.</summary>
        public const byte VoidLevel = 16;
        /// <summary>The top of the frame watched, as a share of its height.</summary>
        public const float TopBand = 0.35f;
        /// <summary>A corner: where the shares of the frame's width and height to it add up to less than this.</summary>
        public const float CornerReach = 0.3f;
        /// <summary>The most of the frame (all of it, not only the part watched) that may be void.</summary>
        public const float MostShare = 0.02f;

        /// <summary>Whether a pixel is void: essentially black, its brightest channel at most VoidLevel.</summary>
        public static bool IsVoid(byte r, byte g, byte b) => Math.Max(r, Math.Max(g, b)) <= VoidLevel;

        /// <summary>
        /// Whether a point of the frame is watched: in its top band or one of its four corners. <paramref name="x"/> and
        /// <paramref name="y"/> run from 0 to 1 across and up the frame. False for anything that isn't a number.
        /// </summary>
        public static bool Watched(float x, float y)
        {
            if (!Finite(x) || !Finite(y) || x < 0f || x > 1f || y < 0f || y > 1f) return false;
            if (y >= 1f - TopBand) return true;
            return Math.Min(x, 1f - x) + Math.Min(y, 1f - y) < CornerReach;
        }

        /// <summary>The share of the frame that is void, from the void samples and all the frame's samples; 0 with none.</summary>
        public static float Share(int voidSamples, int allSamples) =>
            allSamples > 0 ? Math.Max(0, Math.Min(voidSamples, allSamples)) / (float)allSamples : 0f;

        /// <summary>Whether a frame with this share of void fails the film.</summary>
        public static bool Fails(float share) => Finite(share) && share > MostShare;

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
