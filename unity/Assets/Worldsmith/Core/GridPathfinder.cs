// A* on the island grid. Structures block their own cell except for the villager's
// destination, so villagers walk around buildings and step into the one they are visiting.
using System.Collections.Generic;

namespace Worldsmith.Core
{
    public sealed class GridPathfinder
    {
        private readonly bool[,] _blocked = new bool[WorldLimits.Grid, WorldLimits.Grid];

        public void SetBlocked(Cell c, bool blocked)
        {
            if (c.InBounds) _blocked[c.x, c.y] = blocked;
        }

        public bool IsBlocked(Cell c) => !c.InBounds || _blocked[c.x, c.y];

        /// <summary>Returns the path from start (exclusive) to goal (inclusive), or an empty list.</summary>
        public List<Cell> FindPath(Cell start, Cell goal)
        {
            var result = new List<Cell>();
            if (!start.InBounds || !goal.InBounds || start.Equals(goal)) return result;

            var open = new List<Cell> { start };
            var came = new Dictionary<Cell, Cell>();
            var g = new Dictionary<Cell, int> { [start] = 0 };
            var closed = new HashSet<Cell>();

            while (open.Count > 0)
            {
                // Grid is 16x16, so a linear scan beats a heap here and stays allocation-light.
                int best = 0;
                for (int i = 1; i < open.Count; i++)
                {
                    int fi = g[open[i]] + open[i].Manhattan(goal);
                    int fb = g[open[best]] + open[best].Manhattan(goal);
                    if (fi < fb) best = i;
                }
                var current = open[best];
                open.RemoveAt(best);
                if (current.Equals(goal))
                {
                    while (!current.Equals(start))
                    {
                        result.Add(current);
                        current = came[current];
                    }
                    result.Reverse();
                    return result;
                }
                closed.Add(current);

                foreach (var n in Neighbours(current))
                {
                    if (closed.Contains(n)) continue;
                    if (IsBlocked(n) && !n.Equals(goal)) continue;
                    int tentative = g[current] + 1;
                    if (g.TryGetValue(n, out var existing) && tentative >= existing) continue;
                    came[n] = current;
                    g[n] = tentative;
                    if (!open.Contains(n)) open.Add(n);
                }
            }
            return result;
        }

        private static IEnumerable<Cell> Neighbours(Cell c)
        {
            yield return new Cell(c.x + 1, c.y);
            yield return new Cell(c.x - 1, c.y);
            yield return new Cell(c.x, c.y + 1);
            yield return new Cell(c.x, c.y - 1);
        }
    }
}
