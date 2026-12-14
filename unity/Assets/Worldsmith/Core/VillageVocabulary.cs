// The closed sets of words a villager intent may use. Mirrors MOODS and ACTIONS in relay/src/schema.ts
// exactly (same words, same order): the relay replaces anything outside them, so the offline brain must
// never emit a mood or action the live village could not.
using System;

namespace Worldsmith.Core
{
    public static class VillageVocabulary
    {
        // Actions (relay/src/schema.ts ACTIONS).
        public const string Walk = "walk";
        public const string Build = "build";
        public const string Gather = "gather";
        public const string Talk = "talk";
        public const string Rest = "rest";
        public const string Celebrate = "celebrate";
        public const string Flee = "flee";
        public const string Pray = "pray";
        public const string Trade = "trade";

        // Moods (relay/src/schema.ts MOODS).
        public const string Joyful = "joyful";
        public const string Calm = "calm";
        public const string Curious = "curious";
        public const string Worried = "worried";
        public const string Afraid = "afraid";
        public const string Angry = "angry";
        public const string Proud = "proud";

        private static readonly string[] _actions = { Walk, Build, Gather, Talk, Rest, Celebrate, Flee, Pray, Trade };
        private static readonly string[] _moods = { Joyful, Calm, Curious, Worried, Afraid, Angry, Proud };

        public static string[] Actions => (string[])_actions.Clone();
        public static string[] Moods => (string[])_moods.Clone();

        public static bool IsAction(string action) => action != null && Array.IndexOf(_actions, action) >= 0;
        public static bool IsMood(string mood) => mood != null && Array.IndexOf(_moods, mood) >= 0;
    }
}
