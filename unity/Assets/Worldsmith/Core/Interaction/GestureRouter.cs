// Turns what the hands did, on what, into what the world should hear. The runtime hand tracker only
// reports raw gestures and the thing under the hand; this decides meaning, so it works the same with
// real hands, controllers or the emulator's simulated input, and it is unit-tested.
using System;

namespace Worldsmith.Core.Interaction
{
    public enum Gesture
    {
        /// <summary>Thumb and index together, then released, over a target.</summary>
        PinchTap,
        /// <summary>Pinch held for HoldSeconds over a target.</summary>
        PinchHold,
        /// <summary>Open palm held flat above the island: weather from the sky.</summary>
        PalmOver,
        /// <summary>Both hands pinch and pull apart (positive) or together (negative).</summary>
        TwoHandStretch,
        /// <summary>Flat hand swipes across the book edge.</summary>
        PageSwipe,
    }

    public enum TargetKind { None, Villager, Structure, Ground, Book, Quill, Card }

    /// <summary>
    /// What a gesture means. TouchBook is a pinch on the book itself, its cover, a page or a ribbon: what it does (open the
    /// book, open or close the chronicle, turn to a new page) depends on the target's Id and the experience's state.
    /// </summary>
    public enum IntentKind { None, Whisper, Inspect, Rain, Sun, TimeScrub, NewWorld, TouchBook, StartWriting, PlaceGift, PickCard, Watch }

    public struct HandTarget
    {
        public TargetKind Kind;
        /// <summary>Villager or structure id, or null.</summary>
        public string Id;
        /// <summary>Display name for the description sent to the villagers.</summary>
        public string Name;
        public Cell Cell;

        public static HandTarget Nothing => new HandTarget { Kind = TargetKind.None };
    }

    public struct PlayerIntent
    {
        public IntentKind Kind;
        public HandTarget Target;
        /// <summary>For TimeScrub: hours to move, positive is forward.</summary>
        public float Amount;
        /// <summary>What the villagers are told happened, or null if they shouldn't notice.</summary>
        public string WorldDescription;

        public bool IsNone => Kind == IntentKind.None;
    }

    public sealed class GestureRouter
    {
        public const float HoldSeconds = 0.6f;
        /// <summary>Hours of world time per metre of two-hand stretch.</summary>
        public const float HoursPerMetre = 24f;
        /// <summary>Weather needs a palm held this long, so a passing hand doesn't make it rain.</summary>
        public const float PalmSeconds = 1.2f;
        /// <summary>The same weather can't be called again within this many real seconds.</summary>
        public const float WeatherCooldown = 8f;
        /// <summary>
        /// Metres a pinch may drift and still count as a deliberate press. A slow pinch on a card, the atlas
        /// or the quill that stays put is a tap, not a hold that does nothing.
        /// </summary>
        public const float TapSlop = 0.03f;
        /// <summary>Metres of stretch a two-hand gesture must build up before it starts moving time.</summary>
        public const float StretchArm = 0.05f;
        /// <summary>A pause longer than this (seconds) between stretch reports ends the stretch; a slow pull still reports every 3 cm well within it.</summary>
        public const float StretchGap = 1f;
        /// <summary>Seconds after the last time scrub before a new stretch can start, so hands relaxing after a stretch never start another.</summary>
        public const float StretchCooldown = 1.5f;
        /// <summary>Seconds between page swipes, so one flick never turns two pages.</summary>
        public const float SwipeCooldown = 1f;

        private float _lastWeatherAt = float.NegativeInfinity;
        private float _lastStretchAt = float.NegativeInfinity;
        private float _lastScrubAt = float.NegativeInfinity;
        private float _stretchBuilt;
        private bool _stretchArmed;
        private float _lastSwipeAt = float.NegativeInfinity;

        /// <param name="gesture">What the hands did.</param>
        /// <param name="target">What was under the hand.</param>
        /// <param name="magnitude">Seconds held for PalmOver/PinchHold, metres for TwoHandStretch, unused otherwise.</param>
        /// <param name="now">Real time in seconds, for cooldowns.</param>
        /// <param name="palmUp">For PalmOver: palm facing up asks for sun, down for rain.</param>
        /// <param name="moved">For PinchHold: metres the hand drifted since the pinch began.</param>
        public PlayerIntent Route(Gesture gesture, HandTarget target, float magnitude, float now, bool palmUp = false, float moved = 0f)
        {
            switch (gesture)
            {
                case Gesture.PinchTap:
                    return Tap(target);

                case Gesture.PinchHold:
                    if (magnitude < HoldSeconds) return default;
                    // Cards, the atlas and the quill have no hold of their own: a slow, steady pinch on one is a tap.
                    if (target.Kind == TargetKind.Card || target.Kind == TargetKind.Book || target.Kind == TargetKind.Quill)
                        return Math.Abs(moved) <= TapSlop ? Tap(target) : default;
                    if (target.Kind == TargetKind.Ground)
                    {
                        var place = string.IsNullOrWhiteSpace(target.Name) ? "the village" : target.Name.Trim();
                        return Intent(IntentKind.PlaceGift, target, 0f, $"A giant hand left a gift in {place}");
                    }
                    if (target.Kind == TargetKind.Villager)
                        return Intent(IntentKind.Inspect, target, 0f, null);
                    return default;

                case Gesture.PalmOver:
                    if (magnitude < PalmSeconds || now - _lastWeatherAt < WeatherCooldown) return default;
                    if (target.Kind != TargetKind.Ground && target.Kind != TargetKind.Structure && target.Kind != TargetKind.Villager)
                        return default;
                    _lastWeatherAt = now;
                    var where = string.IsNullOrEmpty(target.Name) ? "the village" : target.Name;
                    return palmUp
                        ? Intent(IntentKind.Sun, target, 0f, $"The clouds parted over {where} and warm light poured down from a giant hand")
                        : Intent(IntentKind.Rain, target, 0f, $"A giant hand darkened the sky and rain poured over {where}");

                case Gesture.TwoHandStretch:
                    return Stretch(target, magnitude, now);

                case Gesture.PageSwipe:
                    if (target.Kind != TargetKind.Book || now - _lastSwipeAt < SwipeCooldown) return default;
                    _lastSwipeAt = now;
                    return Intent(IntentKind.NewWorld, target, 0f, null);

                default:
                    return default;
            }
        }

        /// <summary>A whisper becomes something one villager heard. Returns null if there is nothing to say.</summary>
        public static string DescribeWhisper(HandTarget villager, string words)
        {
            if (villager.Kind != TargetKind.Villager || string.IsNullOrWhiteSpace(words)) return null;
            var w = words.Trim();
            if (w.Length > 120) w = w.Substring(0, 120);
            var name = string.IsNullOrEmpty(villager.Name) ? villager.Id : villager.Name;
            return $"A voice from the sky whispered to {name}: \"{w}\"";
        }

        private static PlayerIntent Tap(HandTarget target)
        {
            switch (target.Kind)
            {
                case TargetKind.Villager:
                    return Intent(IntentKind.Whisper, target, 0f, null); // the whisper text comes from voice or a prompt card
                case TargetKind.Structure:
                    return Intent(IntentKind.Inspect, target, 0f, null);
                case TargetKind.Book:
                    return Intent(IntentKind.TouchBook, target, 0f, null);
                case TargetKind.Quill:
                    return Intent(IntentKind.StartWriting, target, 0f, null);
                case TargetKind.Card:
                    return Intent(IntentKind.PickCard, target, 0f, null); // Id carries the card's text
                default:
                    return default;
            }
        }

        /// <summary>
        /// Two hands pulling apart move time, but only on purpose: a stretch must build up StretchArm metres
        /// before the first scrub (what it built up is then used, so nothing is lost), a fresh stretch cannot
        /// start within StretchCooldown of the last scrub, and every report under 3 cm is jitter.
        /// </summary>
        private PlayerIntent Stretch(HandTarget target, float metres, float now)
        {
            if (float.IsNaN(metres) || float.IsInfinity(metres)) return default;
            if (now - _lastStretchAt > StretchGap) { _stretchBuilt = 0f; _stretchArmed = false; }
            _lastStretchAt = now;

            if (!_stretchArmed)
            {
                if (now - _lastScrubAt < StretchCooldown) return default;
                _stretchBuilt += metres;
                if (Math.Abs(_stretchBuilt) < StretchArm) return default;
                _stretchArmed = true;
                metres = _stretchBuilt;
            }
            if (Math.Abs(metres) < 0.03f) return default; // ignore jitter under 3 cm
            _lastScrubAt = now;
            return Intent(IntentKind.TimeScrub, target, metres * HoursPerMetre, null);
        }

        private static PlayerIntent Intent(IntentKind kind, HandTarget target, float amount, string description) =>
            new PlayerIntent { Kind = kind, Target = target, Amount = amount, WorldDescription = description };
    }
}
