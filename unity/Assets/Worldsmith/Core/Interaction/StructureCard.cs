using System.Collections.Generic;
using System.Linq;

namespace Worldsmith.Core.Interaction
{
    /// <summary>The one card that appears over a building when you pinch it: its name, what it is, and who lives there.</summary>
    public static class StructureCard
    {
        public static string For(StructurePlan structure, IEnumerable<VillagerPlan> villagers)
        {
            if (structure == null) return null;
            var name = string.IsNullOrWhiteSpace(structure.name) ? structure.id : structure.name.Trim();
            var kind = string.IsNullOrWhiteSpace(structure.kind) ? null : structure.kind.Trim().ToLowerInvariant();
            var text = kind == null || name.ToLowerInvariant().Contains(kind) ? name : $"{name}, a {kind}";

            var residents = (villagers ?? Enumerable.Empty<VillagerPlan>())
                .Where(v => v != null && v.home == structure.id && !string.IsNullOrWhiteSpace(v.name))
                .Select(v => v.name.Trim())
                .ToList();
            if (residents.Count == 0) return text + ".";
            return $"{text}. Home to {JoinNames(residents)}.";
        }

        private static string JoinNames(IList<string> names)
        {
            if (names.Count == 1) return names[0];
            if (names.Count == 2) return $"{names[0]} and {names[1]}";
            return string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];
        }
    }
}
