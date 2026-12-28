using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;

namespace Worldsmith.Tests
{
    /// <summary>
    /// The island's pathfinder (GridPathfinder): villagers walk the 16 by 16 grid one cell at a time, around every
    /// building but the one they are visiting. These pin what the village's walks rely on: each step is to a
    /// neighbouring cell, a walk is as short as the grid allows, and a walk that cannot be made comes back empty rather
    /// than through a wall.
    /// </summary>
    public class GridPathfinderTests
    {
        private static void AssertWalkable(GridPathfinder p, Cell start, Cell goal, List<Cell> path)
        {
            Assert.IsNotEmpty(path, $"no path from {start} to {goal}");
            Assert.AreEqual(goal, path[path.Count - 1], "the path ends on its goal");
            var at = start;
            foreach (var c in path)
            {
                Assert.IsTrue(c.InBounds, $"{c} is off the island");
                Assert.AreEqual(1, at.Manhattan(c), $"{at} to {c} is not one step");
                Assert.IsFalse(p.IsBlocked(c) && !c.Equals(goal), $"the path walks through the building at {c}");
                at = c;
            }
        }

        [Test]
        public void OnAnOpenIslandAWalkIsAsShortAsTheGridAllows()
        {
            var p = new GridPathfinder();
            var pairs = new[]
            {
                (new Cell(0, 0), new Cell(15, 15)), (new Cell(3, 12), new Cell(12, 3)),
                (new Cell(7, 7), new Cell(7, 8)), (new Cell(15, 0), new Cell(0, 9)),
            };
            foreach (var (start, goal) in pairs)
            {
                var path = p.FindPath(start, goal);
                AssertWalkable(p, start, goal, path);
                Assert.AreEqual(start.Manhattan(goal), path.Count, $"{start} to {goal} takes a detour on an open island");
            }
        }

        [Test]
        public void TheStartIsLeftOutAndTheGoalKept()
        {
            var p = new GridPathfinder();
            var path = p.FindPath(new Cell(2, 2), new Cell(4, 2));
            CollectionAssert.AreEqual(new[] { new Cell(3, 2), new Cell(4, 2) }, path);
        }

        [Test]
        public void AWalkGoesAroundAWallByTheShortestWay()
        {
            // A wall down column 5 from y = 0 to y = 14 leaves one gap, at (5, 15). From (0, 0) to (10, 0) the
            // shortest walk goes up to row 15, through the gap and back down: 15 + 10 + 15 = 40 steps.
            var p = new GridPathfinder();
            for (int y = 0; y < 15; y++) p.SetBlocked(new Cell(5, y), true);
            var path = p.FindPath(new Cell(0, 0), new Cell(10, 0));
            AssertWalkable(p, new Cell(0, 0), new Cell(10, 0), path);
            Assert.AreEqual(40, path.Count);
            Assert.Contains(new Cell(5, 15), path);
        }

        [Test]
        public void AVillagerStepsIntoTheBuildingItVisitsButNoOther()
        {
            var p = new GridPathfinder();
            var visited = new Cell(8, 8);
            var passed = new Cell(6, 8);
            p.SetBlocked(visited, true);
            p.SetBlocked(passed, true);
            var path = p.FindPath(new Cell(4, 8), visited);
            AssertWalkable(p, new Cell(4, 8), visited, path);
            Assert.IsFalse(path.Contains(passed), "the walk goes through a building it isn't visiting");
            Assert.AreEqual(6, path.Count, "going round the one building in the way costs two steps");
        }

        [Test]
        public void AGoalWalledInComesBackEmpty()
        {
            var p = new GridPathfinder();
            var goal = new Cell(10, 10);
            foreach (var c in new[] { new Cell(11, 10), new Cell(9, 10), new Cell(10, 11), new Cell(10, 9) }) p.SetBlocked(c, true);
            CollectionAssert.IsEmpty(p.FindPath(new Cell(0, 0), goal));
        }

        [Test]
        public void AStartWalledInComesBackEmpty()
        {
            var p = new GridPathfinder();
            var start = new Cell(0, 0);
            p.SetBlocked(new Cell(1, 0), true);
            p.SetBlocked(new Cell(0, 1), true);
            CollectionAssert.IsEmpty(p.FindPath(start, new Cell(15, 15)));
        }

        [Test]
        public void AVillagerCanWalkOutOfABuildingItStandsIn()
        {
            var p = new GridPathfinder();
            var start = new Cell(3, 3);
            p.SetBlocked(start, true);
            var path = p.FindPath(start, new Cell(6, 3));
            AssertWalkable(p, start, new Cell(6, 3), path);
            Assert.AreEqual(3, path.Count);
        }

        [Test]
        public void NoWalkToWhereItStandsOrOffTheIsland()
        {
            var p = new GridPathfinder();
            CollectionAssert.IsEmpty(p.FindPath(new Cell(5, 5), new Cell(5, 5)));
            CollectionAssert.IsEmpty(p.FindPath(new Cell(5, 5), new Cell(16, 5)));
            CollectionAssert.IsEmpty(p.FindPath(new Cell(-1, 5), new Cell(5, 5)));
        }

        [Test]
        public void OffTheIslandCountsAsBlockedAndCannotBeBlockedOrCleared()
        {
            var p = new GridPathfinder();
            Assert.IsTrue(p.IsBlocked(new Cell(-1, 0)));
            Assert.IsTrue(p.IsBlocked(new Cell(0, WorldLimits.Grid)));
            Assert.DoesNotThrow(() => p.SetBlocked(new Cell(WorldLimits.Grid, 0), false));
            Assert.IsTrue(p.IsBlocked(new Cell(WorldLimits.Grid, 0)));
        }

        [Test]
        public void ClearingABuildingOpensItsCellAgain()
        {
            var p = new GridPathfinder();
            for (int y = 0; y < WorldLimits.Grid; y++) p.SetBlocked(new Cell(5, y), true);
            CollectionAssert.IsEmpty(p.FindPath(new Cell(0, 0), new Cell(10, 0)), "a full wall still lets a walk through");
            p.SetBlocked(new Cell(5, 0), false);
            var path = p.FindPath(new Cell(0, 0), new Cell(10, 0));
            AssertWalkable(p, new Cell(0, 0), new Cell(10, 0), path);
            Assert.AreEqual(10, path.Count);
        }

        [Test]
        public void TheSameWalkIsFoundEveryTime()
        {
            var p = new GridPathfinder();
            p.SetBlocked(new Cell(4, 4), true);
            p.SetBlocked(new Cell(4, 5), true);
            var first = p.FindPath(new Cell(1, 4), new Cell(9, 5));
            for (int i = 0; i < 5; i++) CollectionAssert.AreEqual(first, p.FindPath(new Cell(1, 4), new Cell(9, 5)));
        }
    }
}
