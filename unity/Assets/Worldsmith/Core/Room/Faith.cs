// What the village comes to believe about the giant (the player). Every deed done with the hands
// is counted; repeated deeds become tenets written into the chronicle, and the village's stance
// toward the giant drifts with them. Attach a Faith to VillageSimulation.Faith and TickRequestJson sends
// Summary() (stance and tenets) as the tick request's optional "faith" field, so the village mind has the
// villagers talk about you the way their own history says they should.
// A deed becomes a tenet the third time the giant does it, or at once when it works a wonder the whole village saw
// (Wonder): sun that stands a rainbow over the rain, rain that breaks a drought. A wonder is tied to the village turn it
// was seen in (Turn), and only that turn's deed is written for it. So a habit takes a while to be written,
// but a single astonishing deed is written the day it happens, and a short session can see a shrine rise.
// When a deed becomes a tenet, Faith raises TenetRaised (the deed, the words, where it happened and the day), so the
// world can mark it: IslandBuilder raises a small paper shrine for it on the island (see Shrine).
using System;
using System.Collections.Generic;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Core.Room
{
    public enum Stance { Wary, Curious, Devoted }

    /// <summary>A deed the village has made a tenet of: what the giant did, the words written, and where and when.</summary>
    public sealed class Tenet
    {
        public IntentKind Deed;
        /// <summary>The tenet as written ("the giant's lowered hand brought rain to the Ash Terraces.").</summary>
        public string Text;
        /// <summary>The note the tenet names (a place, or what came of the deed), or null.</summary>
        public string Note;
        public int Day;
        /// <summary>Which tenet this is, from 0, in the order they were raised.</summary>
        public int Index;
    }

    public sealed class Faith
    {
        /// <summary>A deed becomes a tenet the third time the giant does it (or at once, as a Wonder).</summary>
        public const int TenetAfter = 3;

        public IReadOnlyList<string> Tenets => _tenets;

        /// <summary>Every tenet raised so far, with its deed, note and day, oldest first.</summary>
        public IReadOnlyList<Tenet> Raised => _raised;

        /// <summary>A deed has just become a tenet (once per deed: the TenetAfter-th time it is done, or its first wonder).</summary>
        public event Action<Tenet> TenetRaised;
        public int Devotion { get; private set; }

        public Stance Stance =>
            Devotion >= 6 ? Stance.Devoted : Devotion >= 2 ? Stance.Curious : Stance.Wary;

        private readonly Dictionary<IntentKind, int> _counts = new Dictionary<IntentKind, int>();
        private readonly Dictionary<IntentKind, string> _notes = new Dictionary<IntentKind, string>();
        private readonly List<string> _tenets = new List<string>();
        private readonly List<Tenet> _raised = new List<Tenet>();
        private readonly Dictionary<IntentKind, int> _wonders = new Dictionary<IntentKind, int>(); // deed -> the turn it was seen
        private readonly HashSet<IntentKind> _written = new HashSet<IntentKind>();

        /// <summary>
        /// The village turn now (VillageSimulation keeps it in step with its own Turn). A wonder belongs to the turn it
        /// was seen in: only a deed recorded in that same turn is the one that worked it, so a wonder left waiting (its
        /// deed never recorded) is never pinned on a later deed of the same kind.
        /// </summary>
        public int Turn { get; set; }

        public int Count(IntentKind deed) => _counts.TryGetValue(deed, out var n) ? n : 0;

        /// <summary>
        /// Notes where a deed happened or what came of it ("the Ash Terraces", "Ilsa climbed the Ember Watch"), so the
        /// tenet it becomes names the place and the deed. VillageSimulation notes the giant's deeds as it hears them;
        /// the newest note wins.
        /// </summary>
        public void Note(IntentKind deed, string what)
        {
            if (string.IsNullOrWhiteSpace(what)) return;
            _notes[deed] = VillageText.Clean(what);
        }

        /// <summary>
        /// The next time <paramref name="deed"/> is recorded it worked a wonder the whole village saw (the sun stood a
        /// rainbow over the rain; the rain broke a drought), noted as <paramref name="what"/>: it becomes a tenet at once,
        /// however few times it has been done. VillageSimulation marks wonders as it sees them happen.
        /// </summary>
        public void Wonder(IntentKind deed, string what)
        {
            if (!Weight(deed, out _)) return;
            Note(deed, what);
            _wonders[deed] = Turn;
        }

        /// <summary>True while a wonder seen this turn waits for its deed to be recorded.</summary>
        public bool WonderPending(IntentKind deed) => _wonders.TryGetValue(deed, out var turn) && turn == Turn;

        /// <summary>The newest note for a deed, or null.</summary>
        public string NoteFor(IntentKind deed) => _notes.TryGetValue(deed, out var n) ? n : null;

        /// <summary>
        /// Record a deed done by the player's hands. Returns a chronicle line ("Day 3. It is written: ...")
        /// when this deed just became a tenet (its TenetAfter-th time, or a wonder), or null. A deed is written once.
        /// Deeds that are not acts of the giant (opening the book, picking a card) are ignored.
        /// </summary>
        public string Record(IntentKind deed, int day)
        {
            if (!Weight(deed, out var weight)) return null;
            // A wonder counts only for the deed recorded in the turn it was seen; a stale one is dropped.
            var wonder = _wonders.TryGetValue(deed, out var seen) && seen == Turn;
            _wonders.Remove(deed);
            Devotion = Math.Max(-10, Math.Min(20, Devotion + weight + (wonder ? 1 : 0)));
            var n = Count(deed) + 1;
            _counts[deed] = n;
            if (_written.Contains(deed) || (n < TenetAfter && !wonder)) return null;
            _written.Add(deed);
            var note = NoteFor(deed);
            var tenet = TenetFor(deed, note);
            _tenets.Add(tenet);
            var raised = new Tenet { Deed = deed, Text = tenet, Note = note, Day = day, Index = _raised.Count };
            _raised.Add(raised);
            TenetRaised?.Invoke(raised);
            return $"Day {day}. It is written: {tenet}";
        }

        /// <summary>One line for the village mind's prompt, e.g. "The village is devoted to the giant. They hold that: ...".</summary>
        public string Summary()
        {
            var stance = Stance == Stance.Devoted ? "devoted to" : Stance == Stance.Curious ? "curious about" : "wary of";
            return _tenets.Count == 0
                ? $"The village is {stance} the giant."
                : $"The village is {stance} the giant. They hold that: {string.Join(" ", _tenets)}";
        }

        private static bool Weight(IntentKind deed, out int weight)
        {
            switch (deed)
            {
                case IntentKind.Rain: weight = 1; return true;
                case IntentKind.Sun: weight = 1; return true;
                case IntentKind.PlaceGift: weight = 2; return true;
                case IntentKind.Whisper: weight = 1; return true;
                case IntentKind.TimeScrub: weight = -1; return true; // time torn forward unsettles them
                case IntentKind.Watch: weight = 1; return true;      // a long look from the giant
                default: weight = 0; return false;
            }
        }

        private static string TenetFor(IntentKind deed, string note)
        {
            if (note != null)
            {
                switch (deed)
                {
                    case IntentKind.Rain: return $"the giant's lowered hand brought rain to {note}.";
                    case IntentKind.Sun: return $"the giant's open palm parted the clouds over {note}.";
                    case IntentKind.PlaceGift: return $"gifts fall where the giant pinches the earth, as one fell by {note}.";
                    case IntentKind.Whisper: return $"the giant speaks to those who listen, and {note}.";
                    case IntentKind.Watch: return $"the giant's eye rests on those who work well, as it rested on {note}.";
                }
            }
            switch (deed)
            {
                case IntentKind.Rain: return "the giant's lowered hand brings rain.";
                case IntentKind.Sun: return "the giant's open palm parts the clouds.";
                case IntentKind.PlaceGift: return "gifts fall where the giant pinches the earth.";
                case IntentKind.Whisper: return "the giant speaks to those who listen.";
                case IntentKind.TimeScrub: return "when the giant pulls the sky apart, days are lost.";
                case IntentKind.Watch: return "the giant's eye rests on those who work well.";
                default: return "the giant is.";
            }
        }
    }
}
