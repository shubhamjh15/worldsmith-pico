using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Interaction;
using Worldsmith.Core.Room;

namespace Worldsmith.Tests
{
    public class RoomMapTests
    {
        private static RoomSurface S(string id, SurfaceKind kind, float x, float y, float z, float hx, float hz) =>
            new RoomSurface(id, kind, new Vec3(x, y, z), hx, hz);

        [Test]
        public void LevelSurfacesWithinBridgeRangeGetABridge()
        {
            var a = S("a", SurfaceKind.Table, 0f, 0.75f, 0f, 0.5f, 0.5f);
            var b = S("b", SurfaceKind.Table, 1.3f, 0.73f, 0f, 0.3f, 0.3f); // edge gap 0.5 m
            Assert.AreEqual(LinkKind.Bridge, Links.Between(a, b));
        }

        [Test]
        public void LevelSurfacesTooFarApartAreNotLinked()
        {
            var a = S("a", SurfaceKind.Table, 0f, 0.75f, 0f, 0.5f, 0.5f);
            var b = S("b", SurfaceKind.Table, 2f, 0.75f, 0f, 0.3f, 0.3f); // edge gap 1.2 m
            Assert.AreEqual(LinkKind.None, Links.Between(a, b));
        }

        [Test]
        public void TableToFloorBelowIsARopeAndFloorToTableIsTooHighToClimb()
        {
            var table = S("table", SurfaceKind.Table, 0f, 0.75f, 0f, 0.6f, 0.4f);
            var floor = S("floor", SurfaceKind.Floor, 0f, 0f, 0f, 2.5f, 2.5f);
            Assert.AreEqual(LinkKind.Rope, Links.Between(table, floor));
            Assert.AreEqual(LinkKind.None, Links.Between(floor, table), "0.75 m is taller than the longest ladder");
        }

        [Test]
        public void ShortClimbUpIsALadder()
        {
            var stool = S("stool", SurfaceKind.Seat, 0f, 0.45f, 0f, 0.2f, 0.2f);
            var table = S("table", SurfaceKind.Table, 0.5f, 0.75f, 0f, 0.2f, 0.2f); // gap 0.1, rise 0.3
            Assert.AreEqual(LinkKind.Ladder, Links.Between(stool, table));
        }

        [Test]
        public void GapIsZeroWhenOneSurfaceIsBelowTheOther()
        {
            var table = S("table", SurfaceKind.Table, 0f, 0.75f, 0f, 0.6f, 0.4f);
            var floor = S("floor", SurfaceKind.Floor, 0f, 0f, 0f, 2.5f, 2.5f);
            Assert.AreEqual(0f, table.GapTo(floor), 1e-5f);
        }

        [Test]
        public void TinySurfacesAreNotHabitable()
        {
            Assert.IsFalse(S("cup", SurfaceKind.Other, 0f, 0.8f, 0f, 0.03f, 0.03f).IsHabitable);
            Assert.IsTrue(S("stool", SurfaceKind.Seat, 0f, 0.45f, 0f, 0.18f, 0.18f).IsHabitable);
        }

        [Test]
        public void PicoLabelsMapToKinds()
        {
            Assert.AreEqual(SurfaceKind.Table, RoomSurface.KindFromLabel("Table"));
            Assert.AreEqual(SurfaceKind.Floor, RoomSurface.KindFromLabel("Floor"));
            Assert.AreEqual(SurfaceKind.Seat, RoomSurface.KindFromLabel("Sofa"));
            Assert.AreEqual(SurfaceKind.Other, RoomSurface.KindFromLabel(null));
        }

        [Test]
        public void DuplicateSurfacesFromRepeatedCapturesAreIgnored()
        {
            var room = new RoomMap(new[]
            {
                S("t", SurfaceKind.Table, 0f, 0.75f, 0f, 0.5f, 0.5f),
                S("t", SurfaceKind.Table, 9f, 9f, 9f, 0.5f, 0.5f),
            }, "t", isRealRoom: true);
            Assert.AreEqual(1, room.Surfaces.Count);
            Assert.AreEqual(0f, room.Home.Center.x);
        }

        [Test]
        public void UnknownHomeIsRejected()
        {
            Assert.Throws<System.ArgumentException>(() =>
                new RoomMap(new[] { S("t", SurfaceKind.Table, 0f, 0.75f, 0f, 0.5f, 0.5f) }, "missing", true));
        }

        [Test]
        public void FrontierTakesTheEasiestCrossingFirst()
        {
            var room = RoomMap.VirtualFallback();
            var claimed = new HashSet<string> { "table" };
            Assert.IsTrue(room.TryNextFrontier(claimed, out var from, out var to, out var link));
            Assert.AreEqual("table", from.Id);
            Assert.AreEqual(RoomMap.FoldEast, to.Id);
            Assert.AreEqual(LinkKind.Bridge, link);
        }

        [Test]
        public void FrontierIsEmptyWhenEverythingIsClaimed()
        {
            var room = RoomMap.VirtualFallback();
            var claimed = new HashSet<string> { "table", RoomMap.FoldEast, RoomMap.FoldWest, "floor" };
            Assert.IsFalse(room.TryNextFrontier(claimed, out _, out _, out _));
        }

        [Test]
        public void VirtualFallbackSaysItIsNotARealRoom()
        {
            Assert.IsFalse(RoomMap.VirtualFallback().IsRealRoom);
        }

        [Test]
        public void VirtualFallbackIsBuiltAroundTheBookAndUsesTheRealFloor()
        {
            var room = RoomMap.VirtualFallback(new Vec3(2f, 0.7f, -1f));
            Assert.AreEqual(new Vec3(2f, 0.7f, -1f), room.Home.Center);
            Assert.AreEqual(0f, room.Find("floor").Top, "floor-level tracking puts the real floor at y = 0");
            Assert.AreEqual(2.5f, room.Find(RoomMap.FoldEast).Center.x, 1e-5f);
            Assert.AreEqual(0.45f, room.Find(RoomMap.FoldWest).Top, 1e-5f);
        }
    }

    public class PaperRoomTests
    {
        [Test]
        public void PanelsRunEdgeToEdgeAndNoneIsTooWide()
        {
            foreach (var length in new[] { 0.3f, 0.7f, 1f, 6f, 6.05f })
            {
                var middles = PaperRoom.PanelMiddles(length, out var width);
                Assert.Greater(middles.Length, 0, $"a {length} m wall has panels");
                Assert.LessOrEqual(width, PaperRoom.PanelWidth + 1e-5f, $"a {length} m wall's panels");
                Assert.AreEqual(-0.5f * length, middles[0] - 0.5f * width, 1e-5f, "the first panel starts at the wall's end");
                Assert.AreEqual(0.5f * length, middles[middles.Length - 1] + 0.5f * width, 1e-5f, "the last panel ends at the other");
                for (var i = 1; i < middles.Length; i++)
                    Assert.AreEqual(width, middles[i] - middles[i - 1], 1e-5f, "panels meet without a gap or an overlap");
            }
        }

        [Test]
        public void AWallOfNoLengthHasNoPanels()
        {
            Assert.AreEqual(0, PaperRoom.PanelMiddles(0f, out var w).Length);
            Assert.AreEqual(0f, w);
            Assert.AreEqual(0, PaperRoom.PanelMiddles(float.NaN, out _).Length);
        }

        [Test]
        public void FourWallsCloseTheRoomAndFaceIntoIt()
        {
            var walls = PaperRoom.Walls();
            Assert.AreEqual(4, walls.Length);
            foreach (var w in walls)
            {
                // Facing in: a step from the wall along its facing goes toward the book, under it at the room's middle.
                var before = w.X * w.X + w.Z * w.Z;
                var after = (w.X + w.InX) * (w.X + w.InX) + (w.Z + w.InZ) * (w.Z + w.InZ);
                Assert.Less(after, before);
                // Long enough to reach the two walls beside it, so no corner is open.
                var across = System.Math.Abs(w.InX) > 0.5f ? PaperRoom.HalfDepth : PaperRoom.HalfWidth;
                Assert.AreEqual(2f * across, w.Length, 1e-5f);
            }
        }

        [Test]
        public void TheWallsStandClearOfEveryFallbackTableAndTheCeilingClearOfTheBook()
        {
            var book = new Vec3(0f, 0.8f, 0f);
            var room = RoomMap.VirtualFallback(book);
            foreach (var s in room.Surfaces)
            {
                if (s.Kind == SurfaceKind.Floor) continue;
                foreach (var gx in new[] { -1f, 1f })
                    foreach (var gz in new[] { -1f, 1f })
                        Assert.IsTrue(PaperRoom.Inside(s.Center.x - book.x + gx * s.HalfX, s.Center.z - book.z + gz * s.HalfZ, 1f),
                                      $"{s.Id}'s corner is a metre or more inside the walls");
            }
            Assert.GreaterOrEqual(PaperRoom.CeilingOver(book.y), book.y + PaperRoom.Headroom);
            Assert.AreEqual(PaperRoom.Ceiling, PaperRoom.CeilingOver(book.y), 1e-5f, "an ordinary desk keeps the usual ceiling");
            Assert.AreEqual(1.9f + PaperRoom.Headroom, PaperRoom.CeilingOver(1.9f), 1e-5f, "a book on a tall stand raises it");
        }

        [Test]
        public void TheBandsLeaveTheWallsMostlyPanels()
        {
            Assert.Less(PaperRoom.Skirting + PaperRoom.CeilingBand, 0.25f * PaperRoom.Ceiling);
        }
    }

    public class ExpansionPlannerTests
    {
        private static List<Expansion> RunUntilDone(ExpansionPlanner p, int lastDay)
        {
            for (var day = 1; day <= lastDay; day++)
            {
                // Like the director: keep calling until nothing changes for this day.
                while (p.Update(day).Any) { }
            }
            return new List<Expansion>(p.Expansions);
        }

        [Test]
        public void NothingHappensOnTheFirstDay()
        {
            var p = new ExpansionPlanner(RoomMap.VirtualFallback());
            Assert.IsFalse(p.Update(1).Any);
            Assert.IsTrue(p.IsClaimed("table"));
        }

        [Test]
        public void FirstExpeditionStartsOnDayTwoAndFoundsAnOutpostAfterBuilding()
        {
            var p = new ExpansionPlanner(RoomMap.VirtualFallback());
            var start = p.Update(2);
            Assert.IsNotNull(start.Started);
            Assert.AreEqual(RoomMap.FoldEast, start.Started.ToId);
            Assert.AreEqual(LinkKind.Bridge, start.Started.Link);
            Assert.IsFalse(p.IsClaimed(RoomMap.FoldEast), "not claimed until the bridge is built");

            var done = p.Update(3);
            Assert.AreSame(start.Started, done.Completed);
            Assert.IsTrue(p.IsClaimed(RoomMap.FoldEast));
            Assert.IsNull(done.Started, "the village rests a day before the next expedition");
        }

        [Test]
        public void TheWholeFallbackRoomIsSettledInTheSameOrderEveryTime()
        {
            var first = RunUntilDone(new ExpansionPlanner(RoomMap.VirtualFallback()), 20);
            var second = RunUntilDone(new ExpansionPlanner(RoomMap.VirtualFallback()), 20);
            var order = first.ConvertAll(e => e.ToId);
            CollectionAssert.AreEqual(new[] { RoomMap.FoldEast, RoomMap.FoldWest, "floor" }, order);
            CollectionAssert.AreEqual(order, second.ConvertAll(e => e.ToId));
        }

        [Test]
        public void TheFloorIsReachedByRopeFromTheLowerFoldNotTheTable()
        {
            var all = RunUntilDone(new ExpansionPlanner(RoomMap.VirtualFallback()), 20);
            var floor = all.Find(e => e.ToId == "floor");
            Assert.AreEqual(RoomMap.FoldWest, floor.FromId, "the lower fold is the shorter drop");
            Assert.AreEqual(LinkKind.Rope, floor.Link);
        }

        [Test]
        public void ATimeJumpStillBuildsEachOutpostInOrder()
        {
            var p = new ExpansionPlanner(RoomMap.VirtualFallback());
            while (p.Update(30).Any) { }
            Assert.AreEqual(3, p.Expansions.Count);
            for (var i = 1; i < p.Expansions.Count; i++)
            {
                Assert.Greater(p.Expansions[i].StartDay, p.Expansions[i - 1].DoneDay - 1);
            }
            Assert.IsTrue(p.IsComplete);
        }

        [Test]
        public void OutpostsGetNamesThatFitTheGround()
        {
            var all = RunUntilDone(new ExpansionPlanner(RoomMap.VirtualFallback()), 20);
            Assert.AreEqual("Far Table", all[0].OutpostName);
            Assert.AreEqual("the Outlands", all[1].OutpostName);
            Assert.AreEqual("the Lowlands", all[2].OutpostName);
        }

        [Test]
        public void RepeatedKindsGetDistinctNames()
        {
            var surfaces = new List<RoomSurface> { new RoomSurface("home", SurfaceKind.Table, new Vec3(0f, 0.75f, 0f), 0.3f, 0.3f) };
            for (var i = 1; i <= 3; i++)
                surfaces.Add(new RoomSurface("t" + i, SurfaceKind.Table, new Vec3(0.75f * i, 0.75f, 0f), 0.3f, 0.3f));
            var all = RunUntilDone(new ExpansionPlanner(new RoomMap(surfaces, "home", true)), 30);
            CollectionAssert.AreEqual(new[] { "Far Table", "the Second Plateau", "Far Table II" }, all.ConvertAll(e => e.OutpostName));
        }

        [Test]
        public void ChronicleLinesReadNaturally()
        {
            var e = new Expansion("stool", "floor", SurfaceKind.Floor, LinkKind.Rope, "the Lowlands", 6, 7);
            Assert.AreEqual("Day 6. The village began a rope down to the floor of the world.", ExpansionPlanner.StartedLine(e, 6));
            Assert.AreEqual("Day 7. The rope held. They named the new ground the Lowlands.", ExpansionPlanner.FoundedLine(e, 7));
        }
    }

    public class FaithTests
    {
        [Test]
        public void ADeedBecomesATenetTheThirdTime()
        {
            var f = new Faith();
            Assert.IsNull(f.Record(IntentKind.Rain, 1));
            Assert.IsNull(f.Record(IntentKind.Rain, 1));
            Assert.AreEqual("Day 2. It is written: the giant's lowered hand brings rain.", f.Record(IntentKind.Rain, 2));
            Assert.IsNull(f.Record(IntentKind.Rain, 3), "a tenet is written once");
            Assert.AreEqual(1, f.Tenets.Count);
        }

        [Test]
        public void NonDeedsAreIgnored()
        {
            var f = new Faith();
            Assert.IsNull(f.Record(IntentKind.OpenChronicle, 1));
            Assert.AreEqual(0, f.Devotion);
            Assert.AreEqual(0, f.Count(IntentKind.OpenChronicle));
        }

        [Test]
        public void GiftsWinDevotionAndTornTimeCostsIt()
        {
            var f = new Faith();
            Assert.AreEqual(Stance.Wary, f.Stance);
            f.Record(IntentKind.PlaceGift, 1);
            Assert.AreEqual(Stance.Curious, f.Stance);
            f.Record(IntentKind.PlaceGift, 1);
            f.Record(IntentKind.PlaceGift, 1);
            Assert.AreEqual(Stance.Devoted, f.Stance);
            for (var i = 0; i < 5; i++) f.Record(IntentKind.TimeScrub, 2);
            Assert.AreEqual(Stance.Wary, f.Stance);
        }

        [Test]
        public void SummaryCarriesStanceAndTenets()
        {
            var f = new Faith();
            Assert.AreEqual("The village is wary of the giant.", f.Summary());
            for (var i = 0; i < 3; i++) f.Record(IntentKind.Sun, 1);
            StringAssert.StartsWith("The village is curious about the giant. They hold that: the giant's open palm", f.Summary());
        }

        [Test]
        public void AWonderIsWrittenTheFirstTime()
        {
            var f = new Faith();
            Tenet raised = null;
            f.TenetRaised += t => raised = t;
            f.Wonder(IntentKind.Sun, "the Ash Terraces and raised a rainbow");
            Assert.IsTrue(f.WonderPending(IntentKind.Sun));
            var line = f.Record(IntentKind.Sun, 1);
            Assert.IsNotNull(line);
            StringAssert.Contains("rainbow", line);
            StringAssert.Contains("Ash Terraces", line);
            Assert.AreEqual(IntentKind.Sun, raised?.Deed);
            Assert.IsFalse(f.WonderPending(IntentKind.Sun));
            // Written once, wonder or not.
            f.Wonder(IntentKind.Sun, "the Ash Terraces and raised a rainbow");
            Assert.IsNull(f.Record(IntentKind.Sun, 2));
            Assert.IsNull(f.Record(IntentKind.Sun, 2));
            Assert.AreEqual(1, f.Tenets.Count);
            // Other deeds still need their three times, and a wonder can't be made of a non-deed.
            f.Wonder(IntentKind.OpenChronicle, "the book");
            Assert.IsFalse(f.WonderPending(IntentKind.OpenChronicle));
            Assert.IsNull(f.Record(IntentKind.Rain, 2));
        }

        [Test]
        public void AWonderBelongsToTheTurnItWasSeenIn()
        {
            var f = new Faith { Turn = 4 };
            f.Wonder(IntentKind.Rain, "the Ash Terraces, and broke the drought");
            Assert.IsTrue(f.WonderPending(IntentKind.Rain));
            // Its rain was never recorded; a turn passes, and a later, ordinary rain is not written for it.
            f.Turn = 5;
            Assert.IsFalse(f.WonderPending(IntentKind.Rain));
            Assert.IsNull(f.Record(IntentKind.Rain, 2));
            Assert.AreEqual(0, f.Tenets.Count);
            // The stale wonder is gone even if the turn number came round again.
            f.Turn = 4;
            Assert.IsNull(f.Record(IntentKind.Rain, 2));
            // Seen and recorded in the same turn, it is written at once.
            f.Turn = 6;
            f.Wonder(IntentKind.Sun, "the Ash Terraces and raised a rainbow");
            Assert.IsNotNull(f.Record(IntentKind.Sun, 3));
            Assert.AreEqual(1, f.Tenets.Count);
        }
    }
}
