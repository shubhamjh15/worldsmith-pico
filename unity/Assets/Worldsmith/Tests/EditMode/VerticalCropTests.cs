using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Design;
using Span = Worldsmith.Core.Design.VerticalCrop.Span;

namespace Worldsmith.Tests
{
    public class VerticalCropTests
    {
        // A 9:16 window of a 16:9 frame: 0.316 of its width.
        private const float Share = 9f / 16f * 9f / 16f;
        private const float Margin = 0.015f;
        private static readonly List<Span> NoOthers = new List<Span>();

        [Test]
        public void ASpanWiderThanTheWindowDoesNotFit()
        {
            Assert.IsFalse(VerticalCrop.Fits(new Span(0.2f, 0.8f), Share, Margin));
            Assert.IsFalse(VerticalCrop.TryCentre(new Span(0.2f, 0.8f), Share, Margin, NoOthers, out _));
            Assert.IsFalse(VerticalCrop.Fits(Span.None, Share, Margin), "nothing to keep is no crop");
            Assert.IsTrue(VerticalCrop.Fits(new Span(0.4f, 0.6f), Share, Margin));
        }

        [Test]
        public void ItCentresOnWhatItKeeps()
        {
            Assert.IsTrue(VerticalCrop.TryCentre(new Span(0.6f, 0.7f), Share, Margin, NoOthers, out var c));
            Assert.AreEqual(0.65f, c, 1e-5);
        }

        [Test]
        public void ItStaysInsideTheFrame()
        {
            // A slip and its speaker hard by the left edge (the gaze close): the window rests on the edge.
            Assert.IsTrue(VerticalCrop.TryCentre(new Span(0.01f, 0.2f), Share, Margin, NoOthers, out var c));
            Assert.AreEqual(Share / 2f, c, 1e-5);
            Assert.IsTrue(VerticalCrop.TryCentre(new Span(0.9f, 1.2f), Share, Margin, NoOthers, out c));
            Assert.AreEqual(1f - Share / 2f, c, 1e-5);
        }

        [Test]
        public void AtTheFramesEdgeTheMarginIsNotNeeded()
        {
            // Kept span touching the frame's edge, exactly a window wide: it fits, the frame's edge being its own margin.
            Assert.IsTrue(VerticalCrop.Fits(new Span(0f, Share - Margin), Share, Margin));
            Assert.IsFalse(VerticalCrop.Fits(new Span(0.1f, 0.1f + Share - Margin), Share, Margin));
        }

        [Test]
        public void ItSlidesToKeepOtherWordsWhole()
        {
            // The slip at 0.40..0.55 leaves the window 0.16 of room; a page word at 0.30..0.36 would be cut by a window
            // centred on the slip (left edge 0.317), so it slides left to take the word whole.
            var others = new List<Span> { new Span(0.30f, 0.36f) };
            Assert.AreEqual(1, VerticalCrop.Cuts(0.475f, Share / 2f, others));
            Assert.IsTrue(VerticalCrop.TryCentre(new Span(0.40f, 0.55f), Share, Margin, others, out var c));
            Assert.AreEqual(0, VerticalCrop.Cuts(c, Share / 2f, others));
            Assert.AreEqual(0.30f + Share / 2f, c, 1e-4, "the shorter slide: its left edge laid on the word's");
            Assert.GreaterOrEqual(c + Share / 2f, 0.55f + Margin - 1e-5f);
            Assert.LessOrEqual(c - Share / 2f, 0.40f - Margin + 1e-5f);
        }

        [Test]
        public void ItFindsTheBestPlaceAScanWould()
        {
            // Against a fine scan of every place the window may go: the fewest words cut, then the nearest the middle.
            var cases = new[]
            {
                (new Span(0.42f, 0.56f), new List<Span> { new Span(0.25f, 0.34f), new Span(0.60f, 0.70f) }),
                (new Span(0.42f, 0.56f), new List<Span> { new Span(0.20f, 0.30f), new Span(0.31f, 0.40f), new Span(0.63f, 0.80f) }),
                (new Span(0.05f, 0.20f), new List<Span> { new Span(0.30f, 0.33f), new Span(0.34f, 0.37f) }),
                (new Span(0.70f, 0.80f), new List<Span> { new Span(0.50f, 0.60f), new Span(0.61f, 0.69f), new Span(0.95f, 1.10f) }),
            };
            const float half = Share / 2f;
            foreach (var (keep, others) in cases)
            {
                Assert.IsTrue(VerticalCrop.TryCentre(keep, Share, Margin, others, out var c));
                var lo = System.Math.Max(half, keep.Max + Margin - half);
                var hi = System.Math.Min(1f - half, keep.Min - Margin + half);
                int bestCuts = int.MaxValue;
                var bestSlide = float.MaxValue;
                for (var x = lo; x <= hi + 1e-6f; x += 1e-4f)
                {
                    var cuts = VerticalCrop.Cuts(x, half, others);
                    var slide = System.Math.Abs(x - keep.Middle);
                    if (cuts < bestCuts || (cuts == bestCuts && slide < bestSlide)) { bestCuts = cuts; bestSlide = slide; }
                }
                Assert.AreEqual(bestCuts, VerticalCrop.Cuts(c, half, others), $"keeping {keep.Min}..{keep.Max}");
                Assert.AreEqual(bestSlide, System.Math.Abs(c - keep.Middle), 2e-4, $"keeping {keep.Min}..{keep.Max}");
                Assert.GreaterOrEqual(c, lo - 1e-5f);
                Assert.LessOrEqual(c, hi + 1e-5f);
            }
        }

        [Test]
        public void ItNeverGivesUpWhatItKeepsForAWord()
        {
            // A word straddling every place the window may go is cut; the kept span is held all the same.
            var others = new List<Span> { new Span(0.1f, 0.9f) };
            Assert.IsTrue(VerticalCrop.TryCentre(new Span(0.45f, 0.55f), Share, Margin, others, out var c));
            Assert.LessOrEqual(c - Share / 2f, 0.45f - Margin + 1e-5f);
            Assert.GreaterOrEqual(c + Share / 2f, 0.55f + Margin - 1e-5f);
        }

        [Test]
        public void ItMeasuresHowMuchOfASpanAWindowKeeps()
        {
            // The island at 0.57..0.97 of a book wide, a square window (0.5625) round the page's words ending at 0.61:
            // only 0.04 of its 0.40 inside.
            const float square = 9f / 16f;
            var island = new Span(0.57f, 0.97f);
            Assert.AreEqual(0.1f, VerticalCrop.Kept(island, 0.61f - square / 2f, square / 2f), 1e-4);
            Assert.AreEqual(1f, VerticalCrop.Kept(island, 0.77f, Share / 2f + 0.05f), 1e-5, "a window round it keeps it all");
            Assert.AreEqual(0f, VerticalCrop.Kept(island, 0.2f, Share / 2f), 1e-5, "a window clear of it keeps none");
            Assert.AreEqual(1f, VerticalCrop.Kept(Span.None, 0.2f, Share / 2f), "nothing to keep is all kept");
            // Only its part in the frame counts: half of it past the right edge, the window keeping the rest.
            Assert.AreEqual(1f, VerticalCrop.Kept(new Span(0.8f, 1.2f), 1f - Share / 2f, Share / 2f), 1e-5);
        }

        [Test]
        public void SpansWidenAndClipToTheFrame()
        {
            var s = Span.None.With(new Span(0.3f, 0.4f)).With(new Span(-0.2f, 0.35f)).With(Span.None);
            Assert.AreEqual(-0.2f, s.Min, 1e-6);
            Assert.AreEqual(0.4f, s.Max, 1e-6);
            Assert.AreEqual(0f, s.InFrame().Min, 1e-6);
            Assert.IsTrue(Span.None.Empty);
            Assert.AreEqual(0f, Span.None.Width);
        }
        [Test]
        public void ABookWideIsCroppedRoundItsIslandThePageProseLetGoWhole()
        {
            // The end page: its sentence 0.33..0.53 and name 0.18..0.34 on the left page, the island 0.57..0.89 on the
            // right. No 9:16 window holds them all; one round the island leaves both words out whole.
            var others = new List<Span> { new Span(0.33f, 0.53f), new Span(0.18f, 0.34f) };
            var held = new List<Span> { new Span(0.58f, 0.88f), new Span(0.57f, 0.89f) };
            Assert.IsTrue(VerticalCrop.TryHold(Span.None, held, 0.92f, Share, Margin, others, out var c));
            Assert.AreEqual(0, VerticalCrop.Cuts(c, Share / 2f, others));
            foreach (var h in held) Assert.GreaterOrEqual(VerticalCrop.Kept(h, c, Share / 2f), 0.92f);
            Assert.AreEqual(0.73f, c, 0.01f, "centred on the island");
        }

        [Test]
        public void ItLetsAWordGoWholeOrKeepsItWholeButNeverCutsIt()
        {
            // The stretch: its sentence 0.30..0.43 with the island 0.50..0.81 beside it. The square window round the
            // island cut it to "ge / opes"; a 9:16 one round the island leaves it out whole.
            const float square = 9f / 16f;
            var sentence = new List<Span> { new Span(0.30f, 0.43f) };
            var island = new List<Span> { new Span(0.50f, 0.81f) };
            Assert.IsTrue(VerticalCrop.TryHold(Span.None, island, 0.92f, Share, Margin, sentence, out var c));
            Assert.AreEqual(0, VerticalCrop.Cuts(c, Share / 2f, sentence));
            // Where the only windows that keep the island would cut a word, there is no crop at all.
            var across = new List<Span> { new Span(0.40f, 0.60f) };
            Assert.IsFalse(VerticalCrop.TryHold(Span.None, new List<Span> { new Span(0.55f, 0.85f) }, 0.92f, Share, Margin, across, out _));
            Assert.IsTrue(VerticalCrop.TryHold(Span.None, new List<Span> { new Span(0.55f, 0.85f) }, 0.92f, square, Margin, across, out c),
                          "a square window takes the word whole");
            Assert.AreEqual(0, VerticalCrop.Cuts(c, square / 2f, across));
        }

        [Test]
        public void ItHoldsTheWorldsOwnWordsWholeAndTheIslandInEveryFrame()
        {
            // The dune's wide: a slip at 0.70..0.84 must stay whole; the island moves from 0.60..0.88 to 0.56..0.86.
            var slip = new Span(0.70f, 0.84f);
            var held = new List<Span> { new Span(0.60f, 0.88f), new Span(0.56f, 0.86f) };
            Assert.IsTrue(VerticalCrop.TryHold(slip, held, 0.92f, Share, Margin, new List<Span> { slip }, out var c));
            Assert.LessOrEqual(c - Share / 2f, 0.70f + 1e-4f);
            Assert.GreaterOrEqual(c + Share / 2f, 0.84f - 1e-4f);
            foreach (var h in held) Assert.GreaterOrEqual(VerticalCrop.Kept(h, c, Share / 2f), 0.92f - 1e-4f);
            // A slip far from the island: no window holds both.
            Assert.IsFalse(VerticalCrop.TryHold(new Span(0.10f, 0.25f), held, 0.92f, Share, Margin, NoOthers, out _));
            // An island wider than the window by more than the share it may lose.
            Assert.IsFalse(VerticalCrop.TryHold(Span.None, new List<Span> { new Span(0.40f, 0.80f) }, 0.92f, Share, Margin, NoOthers, out _));
            Assert.IsFalse(VerticalCrop.TryHold(Span.None, new List<Span>(), 0.92f, Share, Margin, NoOthers, out _), "no island, no crop round it");
        }
    
        private static VerticalCrop.Glyph G(char c, int line, float x0, float x1) => new VerticalCrop.Glyph(c, line, new Span(x0, x1));

        [Test]
        public void ATextSplitsIntoItsWordsBySpacesAndLines()
        {
            // "Ab cd" over "ef": three words; the space and a line's end each end one.
            var glyphs = new List<VerticalCrop.Glyph>
            {
                G('A', 0, 0.10f, 0.12f), G('b', 0, 0.12f, 0.14f), G(' ', 0, 0.14f, 0.15f), G('c', 0, 0.15f, 0.17f), G('d', 0, 0.17f, 0.19f),
                G('e', 1, 0.10f, 0.12f), G('f', 1, 0.12f, 0.13f),
            };
            var words = new List<Span>();
            VerticalCrop.Words(glyphs, words);
            Assert.AreEqual(3, words.Count);
            Assert.AreEqual(0.10f, words[0].Min, 1e-6); Assert.AreEqual(0.14f, words[0].Max, 1e-6);
            Assert.AreEqual(0.15f, words[1].Min, 1e-6); Assert.AreEqual(0.19f, words[1].Max, 1e-6);
            Assert.AreEqual(0.10f, words[2].Min, 1e-6); Assert.AreEqual(0.13f, words[2].Max, 1e-6);
            // Nothing in, nothing out; spaces alone make no word.
            words.Clear();
            VerticalCrop.Words(new List<VerticalCrop.Glyph> { G(' ', 0, 0.1f, 0.2f), G('\n', 0, 0.2f, 0.2f) }, words);
            Assert.AreEqual(0, words.Count);
            VerticalCrop.Words(null, words);
            Assert.AreEqual(0, words.Count);
        }

        [Test]
        public void APagesProseLetGoWordByWordFreesACropRoundTheIsland()
        {
            // Round 25's living wide: the sentence (0.33..0.55) stands over the island's left side (0.50..0.80), so every
            // window that keeps 92% of the island cuts it as a block. Word by word ("A fishing village / built on the slopes"),
            // a window can stand in the gap between two words, every word kept whole or left out whole.
            var island = new List<Span> { new Span(0.50f, 0.80f) };
            var block = new List<Span> { new Span(0.33f, 0.55f) };
            Assert.IsFalse(VerticalCrop.TryHold(Span.None, island, 0.92f, Share, Margin, block, out _));
            var words = new List<Span>
            {
                new Span(0.33f, 0.35f), new Span(0.36f, 0.44f), new Span(0.45f, 0.48f),
                new Span(0.33f, 0.38f), new Span(0.39f, 0.41f), new Span(0.42f, 0.47f), new Span(0.49f, 0.55f),
            };
            Assert.IsTrue(VerticalCrop.TryHold(Span.None, island, 0.92f, Share, Margin, words, out var c));
            Assert.AreEqual(0, VerticalCrop.Cuts(c, Share / 2f, words), "no word cut");
            Assert.GreaterOrEqual(VerticalCrop.Kept(island[0], c, Share / 2f), 0.92f - 1e-4f);
            // Where every gap between words falls inside another line's word, there is still no crop.
            var dense = new List<Span> { new Span(0.33f, 0.47f), new Span(0.44f, 0.55f) };
            Assert.IsFalse(VerticalCrop.TryHold(Span.None, island, 0.92f, Share, Margin, dense, out _));
        }

        [Test]
        public void ASubjectIsWholeOnlyWhenTheWindowHoldsAllOfIt()
        {
            // The chronicle's day entries at 0.10..0.40: a 4:5 window round them holds them; one round the island lets them go.
            var entries = new Span(0.10f, 0.40f);
            Assert.IsTrue(VerticalCrop.Whole(entries, 0.26f, 0.225f));
            Assert.IsFalse(VerticalCrop.Whole(entries, 0.72f, 0.225f), "a crop round the island drops them");
            Assert.IsFalse(VerticalCrop.Whole(entries, 0.40f, 0.158f), "cut at the window's edge is not whole");
            // Only the part in the frame counts, and nothing to hold is held.
            Assert.IsTrue(VerticalCrop.Whole(new Span(-0.2f, 0.1f), 0.158f, 0.158f));
            Assert.IsTrue(VerticalCrop.Whole(Span.None, 0.9f, 0.1f));
        }

        [Test]
        public void AWindowFollowsASubjectAcrossTheFrame()
        {
            // The end's name drawn back from the middle to the left, shrinking: a square window follows it every frame.
            const float square = 9f / 16f;
            var keep = new List<Span> { new Span(0.26f, 0.74f), Span.None, new Span(0.18f, 0.55f), new Span(0.10f, 0.36f) };
            var centres = new float[keep.Count];
            Assert.IsTrue(VerticalCrop.TryFollow(keep, null, square, Margin, centres));
            for (var i = 0; i < keep.Count; i++)
                Assert.IsTrue(VerticalCrop.Whole(keep[i], centres[i], square / 2f), $"frame {i}");
            Assert.AreEqual(centres[0], centres[1], 1e-6, "a frame with nothing to keep holds where the one before left it");
            Assert.Greater(centres[0], centres[3], "the window moves with the name");
            // A 9:16 window can't hold the name at its widest.
            Assert.IsFalse(VerticalCrop.TryFollow(keep, null, Share, Margin, centres));
            Assert.IsTrue(VerticalCrop.TryFollow(keep.GetRange(3, 1), null, Share, Margin, centres));
            // A word that every window holding the name would cut in half: no follow.
            var others = new List<IReadOnlyList<Span>> { new List<Span> { new Span(0.30f, 0.50f) } };
            Assert.IsFalse(VerticalCrop.TryFollow(new List<Span> { new Span(0.36f, 0.62f) }, others, Share, Margin, centres));
            Assert.IsFalse(VerticalCrop.TryFollow(new List<Span> { Span.None }, null, Share, Margin, centres), "nothing to follow");
        }

        [Test]
        public void ATextsHeightInTheVerticalDependsOnItsCrop()
        {
            const float aspect = 16f / 9f;
            Assert.AreEqual(0.04f, VerticalCrop.TallInVertical(0.04f, Share, aspect), 1e-5, "9:16 keeps it as tall");
            Assert.AreEqual(0.04f * 9f / 16f, VerticalCrop.TallInVertical(0.04f, 9f / 16f, aspect), 1e-5, "square");
            Assert.AreEqual(0.04f * 0.703125f, VerticalCrop.TallInVertical(0.04f, 0.45f, aspect), 1e-5, "4:5");
            // Round 25's letterboxed last shot: a name 2.4% of the film's height stood under 0.8% of the phone's.
            Assert.AreEqual(0.024f * 81f / 256f, VerticalCrop.TallInVertical(0.024f, 1f, aspect), 1e-5);
            Assert.AreEqual(0f, VerticalCrop.TallInVertical(0.04f, 0f, aspect));
        }

        [Test]
        public void ABuildingIsShownCutWhenAWindowOrTheFrameTakesPartOfIt()
        {
            var houses = new List<Span> { new Span(0.30f, 0.40f), new Span(-0.05f, 0.08f) };
            Assert.AreEqual(0, VerticalCrop.ShownCut(0.65f, 0.2f, houses), "both out of a window from 0.45 to 0.85");
            Assert.AreEqual(1, VerticalCrop.ShownCut(0.55f, 0.2f, houses), "the first cut by a window from 0.35");
            Assert.AreEqual(0, VerticalCrop.ShownCut(0.4f, 0.15f, new List<Span> { houses[0] }), "held whole");
            // One the film's own frame cuts at its left: any window that reaches the frame's left edge shows it cut.
            Assert.AreEqual(1, VerticalCrop.ShownCut(0.2f, 0.2f, new List<Span> { houses[1] }));
            Assert.AreEqual(0, VerticalCrop.ShownCut(0.3f, 0.2f, new List<Span> { houses[1] }), "a window from 0.1 leaves it out");
            Assert.AreEqual(0, VerticalCrop.ShownCut(0.5f, 0.2f, null));
        }

        [Test]
        public void ACropIsNudgedOffTheHousesItCutsWhereItStillHoldsWhatItMust()
        {
            // Round 30's bridge: a 4:5 window round a slip and speaker (0.10 to 0.38), the island's houses at its edges.
            const float portrait = 0.45f;
            var keep = new Span(0.10f, 0.38f);
            var houses = new List<Span> { new Span(-0.04f, 0.06f), new Span(0.44f, 0.52f) };
            Assert.AreEqual(2, VerticalCrop.ShownCut(0.225f + 0.02f, portrait / 2f, houses));
            Assert.IsTrue(VerticalCrop.Nudge(0.245f, portrait, keep, 0.01f, null, 0f, null, houses, out var better));
            Assert.LessOrEqual(VerticalCrop.ShownCut(better, portrait / 2f, houses), 1);
            Assert.IsTrue(VerticalCrop.Whole(keep, better, portrait / 2f), "the slip and speaker still whole");
            // A word in the way of every better place: no nudge.
            var word = new List<Span> { new Span(0.05f, 0.45f) };
            Assert.IsFalse(VerticalCrop.Nudge(0.245f, portrait, keep, 0.01f, null, 0f, word, new List<Span> { houses[1] }, out _));
            // Nothing cut: nothing to do.
            Assert.IsFalse(VerticalCrop.Nudge(0.5f, portrait, new Span(0.4f, 0.6f), 0.01f, null, 0f, null, new List<Span> { new Span(0.45f, 0.5f) }, out var same));
            Assert.AreEqual(0.5f, same);
            // The island still kept as much as it must be.
            var held = new List<Span> { new Span(0.30f, 0.70f) };
            Assert.IsTrue(VerticalCrop.Nudge(0.5f, portrait, new Span(0.45f, 0.55f), 0.01f, held, 0.5f, null, new List<Span> { new Span(0.25f, 0.29f), new Span(0.70f, 0.74f) }, out var kept));
            Assert.GreaterOrEqual(VerticalCrop.Kept(held[0], kept, portrait / 2f), 0.5f - 1e-4f);
        }
    }
}
