using UnityEngine;
using Worldsmith.Core.Flow;
using Worldsmith.Input;

namespace Worldsmith.App
{
    /// <summary>
    /// Whenever no hand or controller has been seen for a few seconds, the coach asks for hands; the moment
    /// one appears it stops. Never during the creation moment, which has the stage, and never while the guided
    /// tour plays the book itself (no hands are needed then, and the hint would only talk over the tour). It also tells the coach
    /// whether the player holds controllers, so every hint names the right buttons.
    /// </summary>
    public sealed class HandsWatch
    {
        private float _missingFor;

        /// <summary>Call once a frame.</summary>
        public void Update(GestureInput gestures, Coach coach, ExperienceState state, float hintAfter, bool touring = false)
        {
            if (gestures == null || coach == null) return;
            if (touring)
            {
                _missingFor = 0f;
                coach.SetHandsMissing(false);
                return;
            }
            if (gestures.AnyHandsTracked)
            {
                _missingFor = 0f;
                coach.SetHandsMissing(false);
                // Only while something is tracked: losing everything says nothing about which the player holds.
                coach.UsingControllers = gestures.UsingControllers;
                return;
            }
            if (!UnityEngine.XR.XRSettings.isDeviceActive) return; // the editor's mouse needs no hands
            _missingFor += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            coach.SetHandsMissing(_missingFor >= hintAfter && state != ExperienceState.Creating);
        }
    }
}
