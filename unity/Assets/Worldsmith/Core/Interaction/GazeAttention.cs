// Eye input: turns "what is the player looking at, this frame" into moments a villager can react to.
// A short look and they notice the giant (they stop and look up); a long one is a stare they remember.
// Brief glances away (saccades, blinks, tracking noise) are forgiven so attention does not flicker.
namespace Worldsmith.Core.Interaction
{
    public enum GazeMoment { None, Noticed, Stared, LookedAway }

    public readonly struct GazeEvent
    {
        public readonly string Id;
        public readonly GazeMoment Moment;
        public GazeEvent(string id, GazeMoment moment) { Id = id; Moment = moment; }
        public static readonly GazeEvent Nothing = new GazeEvent(null, GazeMoment.None);
    }

    public sealed class GazeAttention
    {
        /// <summary>Seconds of looking before a villager notices you.</summary>
        public const float NoticeAfter = 0.6f;
        /// <summary>Seconds of looking that count as a stare.</summary>
        public const float StareAfter = 4f;
        /// <summary>Seconds a glance away is forgiven before attention moves on.</summary>
        public const float Grace = 0.3f;

        /// <summary>Who the player is attending to, or null.</summary>
        public string Target { get; private set; }
        public float Dwell { get; private set; }
        public bool HasNoticed { get; private set; }

        /// <summary>
        /// How far a noticed look has come toward a stare: 0 when the villager notices, 1 at the stare, and 0
        /// while nothing is noticed. The ground ring under a watched villager fills by it.
        /// </summary>
        public float StareProgress
        {
            get
            {
                if (!HasNoticed) return 0f;
                var k = (Dwell - NoticeAfter) / (StareAfter - NoticeAfter);
                return k < 0f ? 0f : k > 1f ? 1f : k;
            }
        }

        private bool _stared;
        private float _away;

        /// <summary>
        /// Call every frame with the id under the player's gaze (null for nothing) and the frame time.
        /// Returns at most one moment per call; a target switch reports LookedAway first, and the new
        /// target's moments follow on later frames.
        /// </summary>
        public GazeEvent Update(string lookedAt, float dt)
        {
            if (dt < 0f) dt = 0f;
            if (dt > 0.1f) dt = 0.1f; // a hitch must not count as a long look

            if (Target != null && lookedAt == Target)
            {
                _away = 0f;
                Dwell += dt;
                if (!HasNoticed && Dwell >= NoticeAfter) { HasNoticed = true; return new GazeEvent(Target, GazeMoment.Noticed); }
                if (!_stared && Dwell >= StareAfter) { _stared = true; return new GazeEvent(Target, GazeMoment.Stared); }
                return GazeEvent.Nothing;
            }

            if (Target != null)
            {
                _away += dt;
                if (_away < Grace) return GazeEvent.Nothing;
                var left = Target;
                var wasNoticed = HasNoticed;
                Reset();
                if (wasNoticed) return new GazeEvent(left, GazeMoment.LookedAway);
            }

            // No current target: whatever is looked at becomes the target and starts collecting dwell.
            if (lookedAt == null) return GazeEvent.Nothing;
            Target = lookedAt;
            Dwell = dt;
            return GazeEvent.Nothing;
        }

        private void Reset()
        {
            Target = null;
            Dwell = 0f;
            HasNoticed = false;
            _stared = false;
            _away = 0f;
        }
    }
}
