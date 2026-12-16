// The chronicle is the book's left-hand pages: one entry per notable moment, grouped by day,
// word-wrapped into fixed-size pages so TextMeshPro never has to overflow. Pure C# so the
// paging is tested and the same text lays out the same way every time.
using System;
using System.Collections.Generic;
using System.Text;

namespace Worldsmith.Core.Chronicle
{
    public sealed class ChronicleEntry
    {
        public int Day;
        public string Text;
        /// <summary>True for lines caused by the player, drawn in the vermilion accent ink.</summary>
        public bool ByPlayer;
    }

    public sealed class ChroniclePage
    {
        public readonly List<string> Lines = new List<string>();
        /// <summary>Indexes into Lines that start a new day heading ("Day 3").</summary>
        public readonly List<int> Headings = new List<int>();
        /// <summary>Indexes into Lines written in the accent ink.</summary>
        public readonly List<int> AccentLines = new List<int>();
        /// <summary>Indexes into Lines where an entry begins (its first line on this page).</summary>
        public readonly List<int> EntryStarts = new List<int>();
        /// <summary>
        /// Indexes into Lines that have a gap of white space above them: a day heading that isn't the page's first
        /// line, and an entry that follows another entry of the same day. Each gap counts as a line of the budget.
        /// </summary>
        public readonly List<int> GapsBefore = new List<int>();

        /// <summary>Lines plus gaps: what the page's line budget (ChronicleBook.LinesPerPage) is spent on.</summary>
        public int Used => Lines.Count + GapsBefore.Count;
    }

    public sealed class ChronicleBook
    {
        public const int MaxEntries = 200;

        public int CharsPerLine { get; }
        public int LinesPerPage { get; }
        public IReadOnlyList<ChronicleEntry> Entries => _entries;

        /// <summary>Raised with each new entry, so the book can ink it in live.</summary>
        public event Action<ChronicleEntry> Added;

        private readonly List<ChronicleEntry> _entries = new List<ChronicleEntry>();

        public ChronicleBook(int charsPerLine = 34, int linesPerPage = 14)
        {
            if (charsPerLine < 8) throw new ArgumentOutOfRangeException(nameof(charsPerLine));
            if (linesPerPage < 3) throw new ArgumentOutOfRangeException(nameof(linesPerPage));
            CharsPerLine = charsPerLine;
            LinesPerPage = linesPerPage;
        }

        /// <summary>Adds a line. Blank text and an exact repeat of the previous entry are ignored.</summary>
        public bool Add(int day, string text, bool byPlayer = false)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            text = text.Trim();
            // Simulation lines arrive as "Day N. text"; the book prints its own day headings.
            var prefix = $"Day {day}. ";
            if (text.StartsWith(prefix, StringComparison.Ordinal)) text = text.Substring(prefix.Length).Trim();
            if (text.Length == 0) return false;
            if (_entries.Count > 0)
            {
                var last = _entries[_entries.Count - 1];
                if (last.Day == day && last.Text == text) return false;
            }
            // A tenet is the village writing down one of the giant's deeds: it goes in the player's red ink too.
            var entry = new ChronicleEntry { Day = Math.Max(1, day), Text = text, ByPlayer = byPlayer || IsTenet(text) };
            _entries.Add(entry);
            if (_entries.Count > MaxEntries) _entries.RemoveAt(0);
            Added?.Invoke(entry);
            return true;
        }

        /// <summary>True for a line the village wrote as a tenet about the giant ("It is written: ...").</summary>
        public static bool IsTenet(string text) =>
            !string.IsNullOrEmpty(text) && text.IndexOf("It is written", StringComparison.Ordinal) >= 0;

        /// <summary>
        /// Lays every entry out into pages. Each page opens with a dated heading ("Day 3"), repeated when a day
        /// runs over onto a new page, so a page never starts with a stranger's sentence. Entries are set apart: a
        /// gap of white space before each new day's heading and between two entries of the same day (GapsBefore),
        /// and each gap is paid for out of the page's line budget, so spacing never pushes text off the page. An
        /// entry stays whole on one page: if it doesn't fit under what is already there, it starts the next page.
        /// Only an entry longer than a whole page is split, and then never so that one line is left alone on a page.
        /// Pages are filled from the newest entry back, so the last page (where the chronicle opens) holds as many of
        /// the latest entries as fit, never a lone line at the end of a long book; the first page takes what is left.
        /// </summary>
        public List<ChroniclePage> Paginate() => Paginate(0);

        /// <summary>
        /// As <see cref="Paginate()"/>, but the last page (where the chronicle opens) holds at least the newest
        /// <paramref name="newestOnLastPage"/> entries, and the giant's own newest deed too when it is one of the
        /// PlayerDeedReach entries just before them, so the reader sees the latest of the story with their part in it.
        /// To make room that page may run over the line budget by up to <see cref="LastPageStretch"/> (the book shrinks
        /// its text to fit); entries that still don't fit go to the page before, newest kept first. 0 lays the book out
        /// as Paginate().
        /// </summary>
        public List<ChroniclePage> Paginate(int newestOnLastPage)
        {
            var room = Math.Max(2, LinesPerPage);
            var want = WantedOnLastPage(Math.Max(0, newestOnLastPage));
            var stretch = want > 0 ? Math.Max(room, (int)(room * LastPageStretch)) : room;
            var groups = new List<List<ChronicleEntry>>();
            var group = new List<ChronicleEntry>();
            var newest = true;
            var lastRoom = room;
            for (var i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (Wrap(e.Text, CharsPerLine).Count == 0) continue;
                group.Insert(0, e);
                var limit = newest && group.Count <= want ? stretch : room;
                if (group.Count > 1 && Cost(group) > limit)
                {
                    group.RemoveAt(0);
                    if (newest) lastRoom = Math.Max(room, Math.Min(stretch, Cost(group)));
                    newest = false;
                    groups.Insert(0, group);
                    group = new List<ChronicleEntry> { e };
                }
            }
            if (group.Count > 0)
            {
                if (newest) lastRoom = Math.Max(room, Math.Min(stretch, Cost(group)));
                groups.Insert(0, group);
            }

            if (want > 0 && groups.Count > 1) BringTenetToLastPage(groups, room, stretch, ref lastRoom);

            var pages = new List<ChroniclePage>();
            for (var g = 0; g < groups.Count; g++) pages.AddRange(Layout(groups[g], g == groups.Count - 1 ? lastRoom : room));
            if (pages.Count == 0) pages.Add(new ChroniclePage());
            return pages;
        }

        /// <summary>
        /// The newest tenet ("It is written: ..."), in red, goes on the page the chronicle opens on even when it is older
        /// than the entries there: it is put first on that page, and the oldest of that page's other entries go back to
        /// the page before (the newest stay) until the page fits its stretched budget again.
        /// </summary>
        private void BringTenetToLastPage(List<List<ChronicleEntry>> groups, int room, int stretch, ref int lastRoom)
        {
            ChronicleEntry tenet = null;
            for (var i = _entries.Count - 1; i >= 0 && tenet == null; i--)
                if (IsTenet(_entries[i].Text) && Wrap(_entries[i].Text, CharsPerLine).Count > 0) tenet = _entries[i];
            var last = groups[groups.Count - 1];
            if (tenet == null || last.Contains(tenet)) return;
            for (var g = 0; g < groups.Count - 1; g++)
            {
                if (!groups[g].Remove(tenet)) continue;
                if (groups[g].Count == 0) groups.RemoveAt(g);
                break;
            }
            last.Insert(0, tenet);
            while (last.Count > 2 && Cost(last) > stretch)
            {
                var older = last[1];
                last.RemoveAt(1);
                if (groups.Count < 2) groups.Insert(0, new List<ChronicleEntry>());
                groups[groups.Count - 2].Add(older); // newer than all of that page, so it goes last there
            }
            lastRoom = Math.Max(room, Math.Min(stretch, Cost(last)));
        }

        /// <summary>
        /// How far the last page may run over its line budget to keep the newest entries together. BookView lets the
        /// chronicle's text shrink to LastPageScale of its size for it, which holds this many more lines: enough for the
        /// tenet and the two newest entries of the film's chronicle (6, 3 and 3 lines with their headings, on a 9-line page).
        /// </summary>
        public const float LastPageStretch = 1.9f;
        /// <summary>The smallest the book's text may shrink to on a stretched last page (1 / LastPageStretch).</summary>
        public const float LastPageScale = 1f / LastPageStretch;

        /// <summary>How far before the newest entries the giant's own latest deed is still brought onto the last page.</summary>
        public const int PlayerDeedReach = 2;

        /// <summary>
        /// The newest <paramref name="want"/> entries, reaching back up to PlayerDeedReach more for the giant's own
        /// latest deed (if the page can hold them all; otherwise the newest win).
        /// </summary>
        private int WantedOnLastPage(int want)
        {
            if (want <= 0) return 0;
            var seen = 0;
            for (var i = _entries.Count - 1; i >= 0; i--)
            {
                if (Wrap(_entries[i].Text, CharsPerLine).Count == 0) continue;
                seen++;
                if (_entries[i].ByPlayer) return Math.Max(want, seen);
                if (seen >= want + PlayerDeedReach) break;
            }
            return want;
        }

        /// <summary>Lines, headings and gaps the entries take laid out together on one fresh page.</summary>
        private int Cost(List<ChronicleEntry> entries)
        {
            var used = 0;
            int? day = null;
            for (var k = 0; k < entries.Count; k++)
            {
                var e = entries[k];
                var heading = k == 0 || day != e.Day;
                used += Wrap(e.Text, CharsPerLine).Count + (heading ? 1 : 0) + (k > 0 ? 1 : 0);
                day = e.Day;
            }
            return used;
        }

        /// <summary>Lays entries out in order from a fresh page, turning pages as they fill.</summary>
        private List<ChroniclePage> Layout(List<ChronicleEntry> entries, int room)
        {
            var pages = new List<ChroniclePage>();
            var page = new ChroniclePage();
            pages.Add(page);
            int? day = null;

            foreach (var e in entries)
            {
                var lines = Wrap(e.Text, CharsPerLine);
                if (lines.Count == 0) continue;
                var heading = day != e.Day || page.Lines.Count == 0;
                var gap = page.Lines.Count > 0 ? 1 : 0; // before the heading, or between two entries of the day
                var needed = lines.Count + (heading ? 1 : 0) + gap;
                if (page.Lines.Count > 0 && page.Used + needed > room)
                {
                    page = new ChroniclePage();
                    pages.Add(page);
                    heading = true;
                }
                if (page.Lines.Count > 0) page.GapsBefore.Add(page.Lines.Count);
                if (heading) AddHeading(page, e.Day);
                day = e.Day;

                for (var i = 0; i < lines.Count; i++)
                {
                    var left = lines.Count - i;
                    // A page is full; or it would take just one more line and leave the entry's last line alone
                    // overleaf: turn the page early, so at least two lines go over together.
                    var full = page.Used >= room;
                    var orphan = left == 2 && page.Used == room - 1 && page.Lines.Count > 2;
                    if (full || orphan)
                    {
                        page = new ChroniclePage();
                        pages.Add(page);
                        AddHeading(page, e.Day);
                    }
                    if (i == 0) page.EntryStarts.Add(page.Lines.Count);
                    if (e.ByPlayer) page.AccentLines.Add(page.Lines.Count);
                    page.Lines.Add(lines[i]);
                }
            }
            return pages;
        }

        private static void AddHeading(ChroniclePage page, int day)
        {
            page.Headings.Add(page.Lines.Count);
            page.Lines.Add($"Day {day}");
        }

        /// <summary>
        /// Greedy word wrap. Words longer than a line are hard-split. An entry never ends on one word alone (a widow):
        /// when it would, the line before gives up its last word, as long as both still fit and that line keeps at
        /// least two words.
        /// </summary>
        public static List<string> Wrap(string text, int width)
        {
            var lines = new List<string>();
            var line = new StringBuilder();
            foreach (var raw in text.Split(new[] { ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = raw;
                while (word.Length > width)
                {
                    if (line.Length > 0) { lines.Add(line.ToString()); line.Clear(); }
                    lines.Add(word.Substring(0, width));
                    word = word.Substring(width);
                }
                if (line.Length == 0) line.Append(word);
                else if (line.Length + 1 + word.Length <= width) line.Append(' ').Append(word);
                else { lines.Add(line.ToString()); line.Clear(); line.Append(word); }
            }
            if (line.Length > 0) lines.Add(line.ToString());
            AvoidWidow(lines, width);
            return lines;
        }

        private static void AvoidWidow(List<string> lines, int width)
        {
            if (lines.Count < 2) return;
            var last = lines[lines.Count - 1];
            var before = lines[lines.Count - 2];
            if (last.IndexOf(' ') >= 0) return;
            var cut = before.LastIndexOf(' ');
            if (cut <= 0 || before.IndexOf(' ') == cut) return; // the line before would be left with one word
            var moved = before.Substring(cut + 1);
            if (moved.Length + 1 + last.Length > width) return;
            lines[lines.Count - 2] = before.Substring(0, cut);
            lines[lines.Count - 1] = moved + " " + last;
        }
    }
}
