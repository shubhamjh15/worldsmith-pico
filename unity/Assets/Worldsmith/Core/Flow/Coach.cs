// Onboarding: teaches each interaction once, in the book's voice, one hint at a time.
// A hint appears only after the player has been idle for a moment, disappears the instant they
// do the thing, and anything they discover on their own is never taught. No nagging, no panels.
using System;
using System.Collections.Generic;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Core.Flow
{
    /// <summary>
    /// The lessons, in teaching order. Stored by name (never by number), so new steps can be added anywhere.
    /// Chronicle is only taught once the village has written about the player; it then goes first.
    /// </summary>
    public enum CoachStep { PickCard, Whisper, Rain, Sun, Look, TimeScrub, Chronicle, NewPage, Done }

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
        private bool _usingControllers;

        /// <summary>True while the hands hint has the slip.</summary>
        public bool HandsMissing => _handsMissing;

        /// <summary>True once the village has formed its first belief about the player, so the chronicle has something to read.</summary>
        public bool BeliefSeen { get; private set; }

        /// <summary>
        /// The player is using controllers rather than hands: every hint names triggers and buttons instead of
        /// pinches and palms. A hint on show switches wording at once.
        /// </summary>
        public bool UsingControllers
        {
            get => _usingControllers;
            set
            {
                if (_usingControllers == value) return;
                _usingControllers = value;
                if (Showing != null && !_handsMissing && Step != CoachStep.Done) Show(Text(Step, value));
            }
        }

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

        /// <summary>The hint for a step, worded for hands.</summary>
        public static string Text(CoachStep step) => Text(step, false);

        /// <summary>The hint for a step, worded for hands or for controllers.</summary>
        public static string Text(CoachStep step, bool controllers)
        {
            if (controllers)
            {
                switch (step)
                {
                    case CoachStep.PickCard: return "Pull the trigger on a card.";
                    case CoachStep.Whisper: return "Pull the trigger on a villager to whisper to them.";
                    case CoachStep.Rain: return "Hold grip over the island for rain, grip and A or X for sun.";
                    case CoachStep.Sun: return "Hold grip and A or X over the island for sun.";
                    case CoachStep.TimeScrub: return "Pull both triggers and spread your arms to move time.";
                    case CoachStep.Chronicle: return "They wrote about you. Pull the trigger on the Chronicle ribbon to read it.";
                    case CoachStep.NewPage: return "Press B or Y twice for a new page.";
                }
            }
            switch (step)
            {
                case CoachStep.PickCard: return "Pinch a card to write a world into the book.";
                case CoachStep.Whisper: return "Pinch a villager to whisper to them.";
                case CoachStep.Rain: return "Hold a flat hand, palm down, over the island for rain.";
                case CoachStep.Sun: return "Palm up over the island calls the sun.";
                case CoachStep.Look: return "Look at a villager for a moment. They will notice you.";
                case CoachStep.TimeScrub: return "Pinch with both hands and pull apart to move time.";
                case CoachStep.Chronicle: return "They wrote about you. Pinch the Chronicle ribbon to read it.";
                case CoachStep.NewPage: return "Pinch the New page ribbon twice to start a new page.";
                default: return null;
            }
        }

        /// <summary>
        /// Something the player just did. Learns the matching step, shown or not. OpenChronicle and NewWorld
        /// count only when the caller means them (the chronicle really opened, a new page really turned).
        /// </summary>
        public void Observe(IntentKind kind)
        {
            switch (kind)
            {
                case IntentKind.PickCard: Learn(CoachStep.PickCard); break;
                case IntentKind.Whisper: Learn(CoachStep.Whisper); break;
                case IntentKind.Rain: Learn(CoachStep.Rain); break;
                case IntentKind.Sun: Learn(CoachStep.Sun); break;
                case IntentKind.Watch: Learn(CoachStep.Look); break;
                case IntentKind.TimeScrub: Learn(CoachStep.TimeScrub); break;
                case IntentKind.OpenChronicle: Learn(CoachStep.Chronicle); break;
                case IntentKind.NewWorld: Learn(CoachStep.NewPage); break;
            }
            _idle = 0f;
        }

        /// <summary>The player did the thing a step teaches.</summary>
        public void Observe(CoachStep step)
        {
            if (step != CoachStep.Done) Learn(step);
            _idle = 0f;
        }

        /// <summary>
        /// The village formed a belief about the player and wrote it down. The Chronicle lesson becomes due and,
        /// unless already learned, is taught next: it is about what just happened.
        /// </summary>
        public void NoteBelief()
        {
            if (BeliefSeen) return;
            BeliefSeen = true;
            var next = NextStep();
            if (next == Step) return;
            Step = next;
            _idle = 0f;
            if (!_handsMissing) Show(null);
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
            if (Showing == null && _idle >= IdleBeforeHint) Show(Text(Step, _usingControllers));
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
            if (BeliefSeen && !_learned.Contains(CoachStep.Chronicle)) return CoachStep.Chronicle;
            for (var s = CoachStep.PickCard; s < CoachStep.Done; s++)
            {
                if (s == CoachStep.Chronicle) continue; // only once there is something to read (above)
                if (!_learned.Contains(s)) return s;
            }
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
