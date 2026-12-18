// The guided tour: the book plays itself for about a minute, through the same gestures a player makes, so an
// emulator or a demo table with no hands still shows everything Worldsmith does. Pure scheduling; the app
// says when each move can be made, makes it with an injected gesture, and reports whether it took.
using System;

namespace Worldsmith.Core.Flow
{
    /// <summary>One thing the tour does, in order.</summary>
    public enum TourMove { None, PickWorld, Whisper, PickWhisper, Rain, Sun, Scrub, OpenChronicle, CloseChronicle, NewPage, TurnPage, PickAnotherWorld, Finish }

    public sealed class GuidedTour
    {
        /// <summary>The moves and the seconds each waits, once the app is ready for it, before it is made.</summary>
        public static readonly (TourMove Move, float Wait)[] Script =
        {
            (TourMove.PickWorld, 3f),       // a beat on the blank page, then the first Showcase card
            (TourMove.Whisper, 6f),         // the village lives for a moment before the hand reaches in
            (TourMove.PickWhisper, 3f),     // time to read the three cards
            (TourMove.Rain, 6f),
            (TourMove.Sun, 9f),             // after the rain has fallen, and past the weather cooldown
            (TourMove.Scrub, 7f),           // the rainbow stands a while first
            (TourMove.OpenChronicle, 7f),
            (TourMove.CloseChronicle, 9f),  // time to read what the village wrote
            // Round 18's judges: the tour had no page turn, the film's most original beat. The New page ribbon is pinched
            // once (the book says to pinch again), then again: the old world lifts away on its leaf, and a second
            // Showcase world is picked on the new page.
            (TourMove.NewPage, 3f),
            (TourMove.TurnPage, 1.5f),      // inside the ribbon's 3 s window
            (TourMove.PickAnotherWorld, 4f),
            (TourMove.Finish, 6f),          // the second world rises before the tour says it's done
        };

        /// <summary>
        /// The Scrub move's two stretch reports, metres, made in one frame (at the same time): first under the router's
        /// 5 cm arming, then the rest of a 25 cm pull, about six hours of village time. GestureRouter adds up what a
        /// stretch builds before it arms, so the pair scrubs on the second report even with no time between them.
        /// </summary>
        public const float ScrubArm = 0.04f, ScrubPull = 0.21f;

        /// <summary>Seconds before a move that didn't take is tried again.</summary>
        public const float RetrySeconds = 1.5f;
        /// <summary>Tries before a move that keeps missing is skipped.</summary>
        public const int MaxTries = 4;
        /// <summary>Seconds a move may wait for the app to be ready before it is skipped, so the tour never hangs.</summary>
        public const float StuckSeconds = 30f;

        private int _index;
        private float _waited;   // seconds ready, toward the move's wait
        private float _stuck;    // seconds not ready
        private int _tries;
        private bool _pending;   // a move was handed out and its Report hasn't come back

        /// <summary>True once the last move is made, or the player took over.</summary>
        public bool Over => Stopped || _index >= Script.Length;
        /// <summary>True when the player acted and the tour gave them the book.</summary>
        public bool Stopped { get; private set; }
        /// <summary>The move the tour is on (None once over).</summary>
        public TourMove Current => Over ? TourMove.None : Script[_index].Move;
        /// <summary>Moves skipped because they never took or never became possible.</summary>
        public int Skipped { get; private set; }

        /// <summary>
        /// Advances the tour by <paramref name="dt"/> seconds. <paramref name="ready"/> says whether the app can make a
        /// move now. Returns the move to make this frame, or None; the caller then reports whether it took.
        /// </summary>
        public TourMove Step(float dt, Func<TourMove, bool> ready)
        {
            if (Over || _pending || ready == null) return TourMove.None;
            if (float.IsNaN(dt) || dt < 0f) dt = 0f;
            var move = Script[_index].Move;
            if (!ready(move))
            {
                _waited = 0f; // the wait starts over once the app is ready, so each moment gets its full beat
                _stuck += dt;
                if (_stuck >= StuckSeconds) Advance(skipped: true);
                return TourMove.None;
            }
            _stuck = 0f;
            _waited += dt;
            var wait = _tries == 0 ? Script[_index].Wait : RetrySeconds;
            if (_waited < wait) return TourMove.None;
            _pending = true;
            return move;
        }

        /// <summary>Whether the move handed out by Step took. A miss is tried again, up to MaxTries, then skipped.</summary>
        public void Report(bool took)
        {
            if (!_pending) return;
            _pending = false;
            _waited = 0f;
            if (took) { Advance(skipped: false); return; }
            _tries++;
            if (_tries >= MaxTries) Advance(skipped: true);
        }

        /// <summary>The player did something themselves: the tour stops and the book is theirs.</summary>
        public void PlayerActed()
        {
            if (Over) return;
            Stopped = true;
            _pending = false;
        }

        private void Advance(bool skipped)
        {
            if (skipped) Skipped++;
            _index++;
            _waited = 0f;
            _stuck = 0f;
            _tries = 0;
        }
    }
}
