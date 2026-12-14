// Onboarding: teaches each interaction once, in the book's voice, one hint at a time.
// A hint appears only after the player has been idle for a moment, disappears the instant they
// do the thing, and anything they discover on their own is never taught. No nagging, no panels.
using System;
using System.Collections.Generic;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Core.Flow
{
    public enum CoachStep { PickCard, Whisper, Rain, Look, TimeScrub, Done }

    public sealed class Coach
    {
        /// <summary>Seconds of no new action before the next hint appears.</summary>
        public const float IdleBeforeHint = 3.5f;
        /// <summary>Shown, ahead of any other hint, while the headset sees no hands (or controllers) at all.</summary>
        public const string HandsHint = "Hold your hands up in front of you.";

        public CoachStep Step { get; private set; } = CoachStep.PickCard;
        /// <summary>The hint on show, or null.</summary>
        public string Showing { get; private set; }
        public IReadOnlyCollection<CoachStep> Learned => _learned;

        public event Action<string> HintChanged;

        private readonly HashSet<CoachStep> _learned = new HashSet<CoachStep>();
        private float _idle;
        private bool _handsMissing;

        /// <summary>True while the hands hint has the slip.</summary>
        public bool HandsMissing => _handsMissing;

        /// <summary>
        /// The input layer reports that no hands have been seen for a while (true) or that they have
        /// appeared (false). The hands hint replaces whatever is showing until they do; then the usual
        /// lesson comes back after the usual idle pause.
        /// </summary>
        public void SetHandsMissing(bool missing)
        {
            if (_handsMissing == missing) return;
            _handsMissing = missing;
            _idle = 0f;
            Show(missing ? HandsHint : null);
        }

        public Coach(IEnumerable<CoachStep> alreadyLearned = null)
        {
            if (alreadyLearned != null) foreach (var s in alreadyLearned) _learned.Add(s);
            Step = NextStep();
        }

        public static string Text(CoachStep step)
        {
            switch (step)
            {
                case CoachStep.PickCard: return "Pinch a card to write a world into the book.";
                case CoachStep.Whisper: return "Pinch a villager to whisper to them.";
                case CoachStep.Rain: return "Hold your palm flat over the island to bring rain.";
                case CoachStep.Look: return "Look at a villager for a moment. They will notice you.";
                case CoachStep.TimeScrub: return "Pinch with both hands and pull apart to move time.";
                default: return null;
            }
        }

        /// <summary>Something the player just did. Learns the matching step, shown or not.</summary>
        public void Observe(IntentKind kind)
        {
            switch (kind)
            {
                case IntentKind.PickCard: Learn(CoachStep.PickCard); break;
                case IntentKind.Whisper: Learn(CoachStep.Whisper); break;
                case IntentKind.Rain: case IntentKind.Sun: Learn(CoachStep.Rain); break;
                case IntentKind.Watch: Learn(CoachStep.Look); break;
                case IntentKind.TimeScrub: Learn(CoachStep.TimeScrub); break;
            }
            _idle = 0f;
        }

        /// <summary>
        /// Advance the idle clock. <paramref name="canTeach"/> is false while something else has the
        /// player's attention (the creation moment, reading the chronicle) or the step cannot be done yet.
        /// </summary>
        public void Update(float dt, bool canTeach)
        {
            if (_handsMissing) { Show(HandsHint); return; }
            if (Step == CoachStep.Done) { Show(null); return; }
            if (!canTeach) { _idle = 0f; Show(null); return; }
            _idle += Math.Max(0f, Math.Min(dt, 0.1f));
            if (Showing == null && _idle >= IdleBeforeHint) Show(Text(Step));
        }

        /// <summary>Whether <see cref="Step"/> can be done in this app state (cards in the open book, the rest while living).</summary>
        public static bool Teachable(CoachStep step, ExperienceState state) =>
            step == CoachStep.PickCard ? state == ExperienceState.Open : state == ExperienceState.Living;

        private void Learn(CoachStep step)
        {
            if (!_learned.Add(step)) return;
            if (step != Step) return; // learned ahead of time: it will simply be skipped
            if (!_handsMissing) Show(null);
            Step = NextStep();
        }

        private CoachStep NextStep()
        {
            for (var s = CoachStep.PickCard; s < CoachStep.Done; s++)
                if (!_learned.Contains(s)) return s;
            return CoachStep.Done;
        }

        private void Show(string text)
        {
            if (text == Showing) return;
            Showing = text;
            HintChanged?.Invoke(text);
        }
    }
}
