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

    public enum IntentKind { None, Whisper, Inspect, Rain, Sun, TimeScrub, NewWorld, OpenChronicle, StartWriting, PlaceGift, PickCard, Watch }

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

        private float _lastWeatherAt = float.NegativeInfinity;

        /// <param name="gesture">What the hands did.</param>
        /// <param name="target">What was under the hand.</param>
        /// <param name="magnitude">Seconds held for PalmOver/PinchHold, metres for TwoHandStretch, unused otherwise.</param>
        /// <param name="now">Real time in seconds, for cooldowns.</param>
        /// <param name="palmUp">For PalmOver: palm facing up asks for sun, down for rain.</param>
        public PlayerIntent Route(Gesture gesture, HandTarget target, float magnitude, float now, bool palmUp = false)
        {
            switch (gesture)
            {
                case Gesture.PinchTap:
                    switch (target.Kind)
                    {
                        case TargetKind.Villager:
                            return Intent(IntentKind.Whisper, target, 0f, null); // the whisper text comes from voice or a prompt card
                        case TargetKind.Structure:
                            return Intent(IntentKind.Inspect, target, 0f, null);
                        case TargetKind.Book:
                            return Intent(IntentKind.OpenChronicle, target, 0f, null);
                        case TargetKind.Quill:
                            return Intent(IntentKind.StartWriting, target, 0f, null);
                        case TargetKind.Card:
                            return Intent(IntentKind.PickCard, target, 0f, null); // Id carries the card's text
                        default:
                            return default;
                    }

                case Gesture.PinchHold:
                    if (magnitude < HoldSeconds) return default;
                    if (target.Kind == TargetKind.Ground)
                        return Intent(IntentKind.PlaceGift, target, 0f,
                            $"A giant hand left a gift at {target.Cell}");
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
                    if (Math.Abs(magnitude) < 0.03f) return default; // ignore jitter under 3 cm
                    return Intent(IntentKind.TimeScrub, target, magnitude * HoursPerMetre, null);

                case Gesture.PageSwipe:
                    return target.Kind == TargetKind.Book ? Intent(IntentKind.NewWorld, target, 0f, null) : default;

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

        private static PlayerIntent Intent(IntentKind kind, HandTarget target, float amount, string description) =>
            new PlayerIntent { Kind = kind, Target = target, Amount = amount, WorldDescription = description };
    }
}
