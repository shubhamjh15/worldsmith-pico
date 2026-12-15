// The safety net for a player (or a judge's emulator) with no hands and no controllers: looking at a seed card
// for a moment picks it, and if nothing at all happens on the first page for a while, the first Showcase world
// opens by itself, so the book is never left blank. Pure logic; the app feeds it what the headset sees.
using System;

namespace Worldsmith.Core.Flow
{
    /// <summary>What the fallback decided this frame.</summary>
    public struct NoInputStep
    {
        /// <summary>The card being looked at (dwell under way), or null.</summary>
        public string Dwelling;
        /// <summary>0..1: how far the look on <see cref="Dwelling"/> is toward picking it.</summary>
        public float Progress;
        /// <summary>Set on the one frame a look picks a card: its id.</summary>
        public string Picked;
        /// <summary>True on the one frame the first page gives up waiting and opens a world by itself.</summary>
        public bool AutoOpen;
        /// <summary>True while the look-to-pick is live (no hands or controllers, on a page of cards): show its hint.</summary>
        public bool LookPicks;
    }

    public sealed class NoInputFallback
    {
        /// <summary>Seconds a look must rest on one card to pick it.</summary>
        public const float DwellSeconds = 2f;
        /// <summary>Seconds of nothing on the first page before a world opens by itself.</summary>
        public const float IdleSeconds = 25f;

        public float Dwell { get; }
        public float Idle { get; }

        private string _target;
        private float _dwell;
        private float _idle;
        private bool _autoOpened;
        private bool _firstPageOver;

        /// <summary>Seconds of nothing so far on the first page.</summary>
        public float IdleFor => _idle;

        /// <summary>True once the first page has been left (a world was picked or opened); no world opens by itself after that.</summary>
        public bool FirstPageOver => _firstPageOver || _autoOpened;

        public NoInputFallback(float dwellSeconds = DwellSeconds, float idleSeconds = IdleSeconds)
        {
            Dwell = dwellSeconds > 0f ? dwellSeconds : DwellSeconds;
            Idle = idleSeconds > 0f ? idleSeconds : IdleSeconds;
        }

        /// <summary>The player did something (any intent): the first page's wait starts over and a look in progress ends.</summary>
        public void Acted()
        {
            _idle = 0f;
            _target = null;
            _dwell = 0f;
        }

        /// <summary>The first page is over (the book moved on from it): only look-to-pick remains, on later pages.</summary>
        public void LeftFirstPage() => _firstPageOver = true;

        /// <summary>
        /// One frame. <paramref name="inputTracked"/>: a hand or controller is tracked now (then neither fallback
        /// runs: the player has real input). <paramref name="onCards"/>: the book shows seed cards to pick from.
        /// <paramref name="lookedAt"/>: the card under the player's gaze, or null.
        /// </summary>
        public NoInputStep Step(float dt, bool inputTracked, bool onCards, string lookedAt)
        {
            var step = new NoInputStep();
            dt = Math.Max(0f, Math.Min(dt, 0.1f)); // a hitch never counts as a long look
            if (inputTracked || !onCards)
            {
                _target = null;
                _dwell = 0f;
                if (inputTracked) _idle = 0f;
                return step;
            }

            step.LookPicks = true;
            if (string.IsNullOrEmpty(lookedAt))
            {
                _target = null;
                _dwell = 0f;
            }
            else if (lookedAt != _target)
            {
                _target = lookedAt;
                _dwell = 0f;
            }
            else
            {
                _dwell += dt;
            }

            if (_target != null)
            {
                step.Dwelling = _target;
                step.Progress = Math.Min(1f, _dwell / Dwell);
                if (_dwell >= Dwell)
                {
                    step.Picked = _target;
                    _target = null;
                    _dwell = 0f;
                    _idle = 0f;
                    return step;
                }
            }

            if (!FirstPageOver)
            {
                _idle += dt;
                if (_idle >= Idle)
                {
                    _autoOpened = true;
                    step.AutoOpen = true;
                }
            }
            return step;
        }
    }
}
