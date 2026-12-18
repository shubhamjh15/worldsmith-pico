using UnityEngine;
using Worldsmith.Core.Flow;
using Worldsmith.Input;

namespace Worldsmith.App
{
    /// <summary>
    /// Feeds the coach's hands hint from what the headset tracks, by the rule in <see cref="HandsHint"/>: the hint shows
    /// once no hand or controller has been seen for a few seconds, and never during the creation moment or the guided
    /// tour. It also tells the coach whether the player holds controllers, so every hint names the right buttons.
    /// </summary>
    public sealed class HandsWatch
    {
        private readonly HandsHint _hint = new HandsHint();

        /// <summary>Call once a frame.</summary>
        public void Update(GestureInput gestures, Coach coach, ExperienceState state, float hintAfter, bool touring = false)
        {
            if (gestures == null || coach == null) return;
            var seen = gestures.AnyHandsTracked;
            // Only while something is tracked: losing everything says nothing about which the player holds.
            if (seen && !touring) coach.UsingControllers = gestures.UsingControllers;
            var show = _hint.Step(Time.unscaledDeltaTime, seen, UnityEngine.XR.XRSettings.isDeviceActive, touring, state, hintAfter);
            if (show.HasValue) coach.SetHandsMissing(show.Value);
        }
    }
}
