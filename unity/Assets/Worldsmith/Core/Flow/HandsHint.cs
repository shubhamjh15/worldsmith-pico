namespace Worldsmith.Core.Flow
{
    /// <summary>
    /// The rule behind the "hold your hands up" hint, kept apart from Unity so it can be tested. Once no hand or controller
    /// has been seen for <c>hintAfter</c> seconds on a headset, the hint shows; the moment one is seen it goes. It never
    /// shows during the creation moment, which has the stage, and never while the guided tour plays the book itself:
    /// the tour needs no hands, and in the PICO Emulator, which has no hands until its webcam sees some, the hint would
    /// otherwise sit over every frame of the tour. Without a headset (the editor's mouse) it leaves the hint alone.
    /// </summary>
    public sealed class HandsHint
    {
        /// <summary>The longest frame counted, so one long hitch (a load, a paused app) can't show the hint by itself.</summary>
        public const float LongestFrame = 0.1f;

        private float _missingFor;

        /// <summary>How long no hand or controller has been seen, as counted.</summary>
        public float MissingFor => _missingFor;

        /// <summary>
        /// One frame. Returns whether the hint should show, or null to leave it as it is (no headset, nothing seen).
        /// </summary>
        public bool? Step(float dt, bool handsSeen, bool onHeadset, bool touring, ExperienceState state, float hintAfter)
        {
            if (touring || handsSeen)
            {
                _missingFor = 0f;
                return false;
            }
            if (!onHeadset) return null;
            if (dt > 0f) _missingFor += dt < LongestFrame ? dt : LongestFrame;
            return _missingFor >= hintAfter && state != ExperienceState.Creating;
        }
    }
}
