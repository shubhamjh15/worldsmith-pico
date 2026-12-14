using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core.Flow;

namespace Worldsmith.App
{
    /// <summary>
    /// Which lessons the player already knows, kept in PlayerPrefs across launches when remembering is on.
    /// Off (the default for judging), every launch is coached from the start and old progress is dropped.
    /// </summary>
    public sealed class CoachingMemory
    {
        public const string Key = "worldsmith.coach.learned";

        public bool Remember { get; }

        public CoachingMemory(bool remember)
        {
            Remember = remember;
        }

        /// <summary>The lessons learned on earlier launches, or null (and any saved progress forgotten) when not remembering.</summary>
        public List<CoachStep> Load()
        {
            if (!Remember) { Forget(); return null; }
            var learned = new List<CoachStep>();
            var saved = PlayerPrefs.GetString(Key, "");
            foreach (var part in saved.Split(','))
                if (System.Enum.TryParse(part, out CoachStep step)) learned.Add(step);
            return learned;
        }

        /// <summary>Saves what the coach has learned, when remembering.</summary>
        public void Save(IEnumerable<CoachStep> learned)
        {
            if (!Remember || learned == null) return;
            try
            {
                PlayerPrefs.SetString(Key, string.Join(",", learned));
                PlayerPrefs.Save();
            }
            catch (System.Exception e) { Debug.LogWarning($"[Worldsmith] Could not save onboarding progress: {e.Message}"); }
        }

        /// <summary>Drops progress an earlier build saved, so a fresh launch really starts fresh.</summary>
        public static void Forget()
        {
            try { if (PlayerPrefs.HasKey(Key)) { PlayerPrefs.DeleteKey(Key); PlayerPrefs.Save(); } }
            catch (System.Exception e) { Debug.LogWarning($"[Worldsmith] Could not reset onboarding progress: {e.Message}"); }
        }
    }
}
