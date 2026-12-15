using System;
using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// The comfort setting promised in docs/UI-CONCEPT.md (the reduced-motion equivalent): long sequences
    /// become short crossfades and nothing hops or overshoots. The island never moves relative to the room on
    /// its own either way. Kept across launches; the Comfort ribbon on the book switches it.
    /// </summary>
    public static class Comfort
    {
        /// <summary>How long the whole ink-to-island moment takes with comfort on.</summary>
        public const float CreationSeconds = 1.2f;

        private const string Key = "worldsmith.comfort";
        private static bool? _enabled;

        /// <summary>Raised with the new value whenever the setting changes.</summary>
        public static event Action<bool> Changed;

        public static bool Enabled
        {
            get
            {
                if (!_enabled.HasValue) _enabled = PlayerPrefs.GetInt(Key, 0) == 1;
                return _enabled.Value;
            }
            set
            {
                if (_enabled.HasValue && _enabled.Value == value) return;
                _enabled = value;
                PlayerPrefs.SetInt(Key, value ? 1 : 0);
                PlayerPrefs.Save();
                Changed?.Invoke(value);
            }
        }

        /// <summary>How much faster than real time a sequence of this length plays: 1 unless comfort shortens it.</summary>
        public static float Rate(float sequenceSeconds) =>
            Enabled && sequenceSeconds > CreationSeconds ? sequenceSeconds / CreationSeconds : 1f;
    }
}
