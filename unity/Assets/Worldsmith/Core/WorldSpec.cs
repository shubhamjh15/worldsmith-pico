// Mirrors relay/src/schema.ts. Plain C# with no UnityEngine dependency so it is unit-testable
// and the simulation can run headless. Field names match the JSON from the relay (camelCase).
using System;
using System.Collections.Generic;

namespace Worldsmith.Core
{
    public static class WorldLimits
    {
        public const int Grid = 16;
    }

    [Serializable]
    public struct Cell : IEquatable<Cell>
    {
        public int x;
        public int y;

        public Cell(int x, int y) { this.x = x; this.y = y; }

        public bool InBounds => x >= 0 && y >= 0 && x < WorldLimits.Grid && y < WorldLimits.Grid;
        public int Manhattan(Cell o) => Math.Abs(x - o.x) + Math.Abs(y - o.y);
        public bool Equals(Cell o) => x == o.x && y == o.y;
        public override bool Equals(object obj) => obj is Cell c && Equals(c);
        public override int GetHashCode() => (x * 397) ^ y;
        public override string ToString() => $"{x},{y}";

        /// <summary>Parses "cell:x,y". Returns false for anything else.</summary>
        public static bool TryParseTarget(string target, out Cell cell)
        {
            cell = default;
            if (string.IsNullOrEmpty(target) || !target.StartsWith("cell:", StringComparison.Ordinal)) return false;
            var parts = target.Substring(5).Split(',');
            if (parts.Length != 2) return false;
            if (!int.TryParse(parts[0], out var px) || !int.TryParse(parts[1], out var py)) return false;
            cell = new Cell(px, py);
            return cell.InBounds;
        }
    }

    [Serializable]
    public class StructurePlan
    {
        public string id;
        public string kind;
        public string name;
        public Cell cell;
        public string heroPrompt;
    }

    [Serializable]
    public class VillagerPlan
    {
        public string id;
        public string name;
        public string role;
        public string personality;
        public string goal;
        public string home;
    }

    [Serializable]
    public class WorldEvent
    {
        public int day;
        public string kind;
        public string description;
        /// <summary>Optional: nobody speaks aloud while this event runs (e.g. a festival of silence).</summary>
        public bool silent;
    }

    [Serializable]
    public class WorldSpec
    {
        public string title;
        public string seed;
        public string biome;
        public List<string> palette = new List<string>();
        public List<StructurePlan> structures = new List<StructurePlan>();
        public List<VillagerPlan> villagers = new List<VillagerPlan>();
        public List<WorldEvent> events = new List<WorldEvent>();
        public string openingLine;
        /// <summary>Optional: the village sleeps by day and lives by night. See WorldBehaviour for keyword rules.</summary>
        public bool nocturnal;

        public StructurePlan FindStructure(string id) => structures.Find(s => s.id == id);
        public VillagerPlan FindVillager(string id) => villagers.Find(v => v.id == id);
    }

    [Serializable]
    public class VillagerIntent
    {
        public string villagerId;
        public string action;
        public string target;
        public string mood;
        public string thought;
        public string say;
        /// <summary>
        /// Which written line the offline brain used ("work.goal.3"), so the same villager does not reuse it for a
        /// while. Never sent or read as JSON; null for intents from the live village mind.
        /// </summary>
        [NonSerialized] public string template;
    }

    [Serializable]
    public class TickResponse
    {
        public List<VillagerIntent> intents = new List<VillagerIntent>();
        public string chronicle;
    }
}
