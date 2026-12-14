// The whole app as one small state machine: the closed book, the open book waiting for a seed,
// the director thinking, the creation sequence, the living world, and the chronicle pages.
// UI and audio subscribe to Changed; nothing else decides where the player is.
using System;

namespace Worldsmith.Core.Flow
{
    public enum ExperienceState { Closed, Open, Thinking, Creating, Living, Reading }

    public sealed class ExperienceFlow
    {
        public ExperienceState State { get; private set; } = ExperienceState.Closed;
        public string Seed { get; private set; }
        public WorldSpec World { get; private set; }
        public string LastError { get; private set; }

        /// <summary>(from, to) after every successful transition.</summary>
        public event Action<ExperienceState, ExperienceState> Changed;

        public bool OpenBook() => Go(ExperienceState.Closed, ExperienceState.Open);

        /// <summary>Player wrote a sentence or tapped a seed card. Returns false with LastError if the seed is unusable.</summary>
        public bool SubmitSeed(string raw)
        {
            if (State != ExperienceState.Open) return Fail("The book isn't open to a blank page.");
            if (!SeedText.TryNormalize(raw, out var seed, out var error)) return Fail(error);
            Seed = seed;
            return Go(ExperienceState.Open, ExperienceState.Thinking);
        }

        /// <summary>The director (or Showcase) produced a world; start the ink-to-island sequence.</summary>
        public bool WorldArrived(WorldSpec world)
        {
            if (world == null) return Fail("No world came back.");
            if (State != ExperienceState.Thinking) return Fail("Not waiting for a world.");
            World = world;
            return Go(ExperienceState.Thinking, ExperienceState.Creating);
        }

        /// <summary>
        /// The director failed, or the creation moment never finished (the app's watchdog). Back to the blank
        /// page so the player can try again or pick a card.
        /// </summary>
        public bool WorldFailed(string message)
        {
            if (State != ExperienceState.Thinking && State != ExperienceState.Creating) return false;
            LastError = string.IsNullOrWhiteSpace(message) ? "The ink ran dry. Try again." : message;
            Seed = null;
            World = null;
            return Go(State, ExperienceState.Open, keepError: true);
        }

        public bool CreationFinished() => Go(ExperienceState.Creating, ExperienceState.Living);

        public bool OpenChronicle() => Go(ExperienceState.Living, ExperienceState.Reading);

        public bool CloseChronicle() => Go(ExperienceState.Reading, ExperienceState.Living);

        /// <summary>Turn the page: the current world is set aside and a blank page waits for a new seed.</summary>
        public bool NewWorld()
        {
            if (State != ExperienceState.Living && State != ExperienceState.Reading) return Fail("Nothing to set aside yet.");
            World = null;
            Seed = null;
            var from = State;
            State = ExperienceState.Open;
            LastError = null;
            Changed?.Invoke(from, State);
            return true;
        }

        private bool Go(ExperienceState from, ExperienceState to, bool keepError = false)
        {
            if (State != from) return Fail($"Can't go to {to} from {State}.");
            State = to;
            if (!keepError) LastError = null;
            Changed?.Invoke(from, to);
            return true;
        }

        private bool Fail(string message)
        {
            LastError = message;
            return false;
        }
    }

    public static class SeedText
    {
        public const int MinLength = 8;
        public const int MaxLength = 140;

        /// <summary>Trims, collapses whitespace and checks length. Same limits as the relay.</summary>
        public static bool TryNormalize(string raw, out string seed, out string error)
        {
            seed = null;
            error = null;
            if (raw == null) { error = "Write a sentence first."; return false; }
            var sb = new System.Text.StringBuilder(raw.Length);
            var space = false;
            foreach (var ch in raw.Trim())
            {
                if (char.IsControl(ch) && ch != ' ') { if (!space) { sb.Append(' '); space = true; } continue; }
                if (char.IsWhiteSpace(ch)) { if (!space) { sb.Append(' '); space = true; } continue; }
                sb.Append(ch);
                space = false;
            }
            var s = sb.ToString().Trim();
            if (s.Length < MinLength) { error = "A few more words, so the world has something to grow from."; return false; }
            if (s.Length > MaxLength) { error = $"Keep it to one sentence, under {MaxLength} letters."; return false; }
            seed = s;
            return true;
        }
    }
}
