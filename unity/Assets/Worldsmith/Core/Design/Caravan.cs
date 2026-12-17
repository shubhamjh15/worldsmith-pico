// The dune town's caravan: a short line of folded paper camels, the first carrying a lit lantern, that waits at the town's
// edge of the dunes and sets out across them once a day, as the town wakes (at dawn for a day town, an hour into the dark
// for a night town such as Lanterns of the Long Dune), leaving a short trail of footprints in the sand that fades behind
// it. At the far side it folds down flat and is gone a while, then unfolds again at the town's edge to wait for the next
// day. Round 22's judges: "The extra worlds share one kit... a caravan that leaves at dawn" would count as the dune world's
// own. This is when and where each camel is; BiomeDressing builds and moves them. Engine-free and tested.
using System;

namespace Worldsmith.Core.Design
{
    public static class Caravan
    {
        /// <summary>Folded paper camels in the line; the first carries the lantern.</summary>
        public const int Beasts = 3;

        /// <summary>Seconds the lead camel takes from its place at the town's edge to the far side of the dunes.</summary>
        public const float CrossSeconds = 6f;

        /// <summary>Seconds a camel takes to gather its pace from a stand, and to come to a stand again at the far side.</summary>
        public const float SetOffSeconds = 1.2f;

        /// <summary>Seconds each camel sets off (and arrives) after the one in front of it, so the line stretches and closes up.</summary>
        public const float StepDelay = 0.3f;

        /// <summary>Seconds the caravan takes to fold down flat at the far side (and to unfold at the town's edge), and seconds it is gone.</summary>
        public const float FoldSeconds = 0.6f, AwaySeconds = 40f;

        /// <summary>A walking camel's steps a second: it rises on each one (Step).</summary>
        public const float StepsPerSecond = 2.2f;

        /// <summary>
        /// A footprint's ink while fresh (its see-through paper's alpha), seconds it stays so, and seconds it then fades over.
        /// Round 13 (V4): at half ink, in a sand colour, no one saw the prints on the night dunes; they are nearly solid ink now.
        /// </summary>
        public const float TrailInk = 0.85f, TrailHold = 2.5f, TrailFade = 3.5f;

        /// <summary>How long into the dark a night town's caravan sets out: the lanterns are lit by then.</summary>
        public const float HoursIntoTheDark = 1f;

        /// <summary>Seconds from setting out until the last camel stands at the far side.</summary>
        public const float ArriveSeconds = CrossSeconds + (Beasts - 1) * StepDelay;

        /// <summary>Seconds from setting out until the caravan stands again, unfolded, at the town's edge.</summary>
        public const float CycleSeconds = ArriveSeconds + FoldSeconds + AwaySeconds + FoldSeconds;

        /// <summary>The village hour the caravan sets out: dawn for a day town, an hour into the dark for a night town.</summary>
        public static float DepartHour(bool nocturnal) => nocturnal ? Daylight.Sunset + HoursIntoTheDark : Daylight.Sunrise;

        /// <summary>
        /// Whether the village clock passed the caravan's hour (DepartHour) going from <paramref name="before"/> to
        /// <paramref name="now"/> (hours, wrapping at midnight): true once, on the step that reaches it. A clock that stood
        /// still, or a reading that isn't a number, never does.
        /// </summary>
        public static bool Departs(float before, float now, bool nocturnal)
        {
            if (float.IsNaN(before) || float.IsNaN(now) || float.IsInfinity(before) || float.IsInfinity(now)) return false;
            var h = Wrap(DepartHour(nocturnal));
            before = Wrap(before);
            now = Wrap(now);
            if (before == now) return false;
            return before < now ? before < h && h <= now : h > before || h <= now;
        }

        /// <summary>
        /// The pace to send the caravan out at (BiomeDressing.SetOut) for its lead to come to a stand at the far side
        /// <paramref name="seconds"/> after setting out: CrossSeconds over that, never under 1 (it doesn't dawdle for a long
        /// shot); 1 for a time that isn't a positive number. A film's short shot sees the whole crossing at a brisk walk.
        /// </summary>
        public static float PaceToCross(float seconds)
        {
            if (float.IsNaN(seconds) || seconds <= 0f || float.IsInfinity(seconds)) return 1f;
            return Math.Max(1f, CrossSeconds / seconds);
        }

        /// <summary>
        /// How far the lead camel has come, 0 at the town's edge to 1 at the far side, <paramref name="age"/> seconds after
        /// setting out: it gathers pace over SetOffSeconds, walks on evenly and comes to a stand over the last SetOffSeconds
        /// of CrossSeconds. 0 before it sets out (a negative age) and for an age that isn't a number.
        /// </summary>
        public static float Lead(float age)
        {
            if (float.IsNaN(age) || age <= 0f) return 0f;
            const float t0 = SetOffSeconds, all = CrossSeconds;
            if (age >= all) return 1f;
            var v = 1f / (all - t0);
            if (age < t0) return v * age * age / (2f * t0);
            if (age <= all - t0) return v * (age - t0 * 0.5f);
            var left = all - age;
            return 1f - v * left * left / (2f * t0);
        }

        /// <summary>
        /// Where camel <paramref name="index"/> (0 the lead) is along the route, a share of it from the town's edge (0) to
        /// the far side (1), <paramref name="age"/> seconds after setting out, the camels standing <paramref name="gap"/> of
        /// the route apart at a stand: at the start the last camel stands at 0 and the lead <paramref name="gap"/> times
        /// (Beasts - 1) ahead of it; each sets off StepDelay after the one in front, and at the far side the lead stands at 1.
        /// Once the caravan has come back (Back) every camel is in its place at the start again.
        /// </summary>
        public static float Along(float age, int index, float gap)
        {
            index = Math.Max(0, Math.Min(Beasts - 1, index));
            if (float.IsNaN(gap) || gap < 0f) gap = 0f;
            gap = Math.Min(gap, 0.9f / (Beasts - 1));
            var line = gap * (Beasts - 1);
            var run = Back(age) ? 0f : Lead(age - index * StepDelay);
            return gap * (Beasts - 1 - index) + run * (1f - line);
        }

        /// <summary>Whether camel <paramref name="index"/> is walking (set out and not yet at the far side).</summary>
        public static bool Walking(float age, int index)
        {
            var a = age - Math.Max(0, Math.Min(Beasts - 1, index)) * StepDelay;
            return !float.IsNaN(a) && a > 0f && a < CrossSeconds && !Back(age);
        }

        /// <summary>
        /// How far a walking camel is lifted on its step, 0 to 1 (StepsPerSecond steps a second), eased in as it sets off
        /// and out as it comes to a stand; 0 while it stands.
        /// </summary>
        public static float Step(float age, int index)
        {
            if (!Walking(age, index)) return 0f;
            var a = age - Math.Max(0, Math.Min(Beasts - 1, index)) * StepDelay;
            var pace = Math.Min(1f, Math.Min(a, CrossSeconds - a) / SetOffSeconds);
            return Math.Abs((float)Math.Sin(Math.PI * a * StepsPerSecond)) * pace;
        }

        /// <summary>
        /// How unfolded the caravan stands, 1 whole to 0 folded flat: whole while it waits (before it sets out) and while it
        /// crosses, folding down over FoldSeconds once the last camel has arrived, gone for AwaySeconds, then unfolding
        /// again over FoldSeconds back at the town's edge (Back).
        /// </summary>
        public static float Shown(float age)
        {
            if (float.IsNaN(age) || age < ArriveSeconds || age >= CycleSeconds) return 1f;
            var t = age - ArriveSeconds;
            if (t < FoldSeconds) return 1f - Smooth(t / FoldSeconds);
            t -= FoldSeconds;
            if (t < AwaySeconds) return 0f;
            return Smooth((t - AwaySeconds) / FoldSeconds);
        }

        /// <summary>Whether the caravan has been away and come back to the town's edge (it unfolds there, then waits).</summary>
        public static bool Back(float age) => !float.IsNaN(age) && age >= ArriveSeconds + FoldSeconds + AwaySeconds;

        /// <summary>
        /// A footprint's ink <paramref name="age"/> seconds after it was pressed into the sand: TrailInk for TrailHold
        /// seconds, then fading to nothing over TrailFade. 0 before it is made and after it has gone.
        /// </summary>
        public static float TrailAlpha(float age)
        {
            if (float.IsNaN(age) || age < 0f) return 0f;
            if (age <= TrailHold) return TrailInk;
            var t = (age - TrailHold) / TrailFade;
            return t >= 1f ? 0f : TrailInk * (1f - Smooth(t));
        }

        private static float Wrap(float hour) => ((hour % 24f) + 24f) % 24f;

        private static float Smooth(float v)
        {
            v = v < 0f ? 0f : v > 1f ? 1f : v;
            return v * v * (3f - 2f * v);
        }
    }
}
