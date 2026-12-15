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
            var entry = new ChronicleEntry { Day = Math.Max(1, day), Text = text, ByPlayer = byPlayer };
            _entries.Add(entry);
            if (_entries.Count > MaxEntries) _entries.RemoveAt(0);
            Added?.Invoke(entry);
            return true;
        }

        /// <summary>
        /// Lays every entry out into pages. Each page opens with a dated heading ("Day 3"), repeated when a day
        /// runs over onto a new page, so a page never starts with a stranger's sentence. Entries are set apart: a
        /// gap of white space before each new day's heading and between two entries of the same day (GapsBefore),
        /// and each gap is paid for out of the page's line budget, so spacing never pushes text off the page. An
        /// entry stays whole on one page: if it doesn't fit under what is already there, it starts the next page.
        /// Only an entry longer than a whole page is split, and then never so that one line is left alone on a page.
        /// </summary>
        public List<ChroniclePage> Paginate()
        {
            var pages = new List<ChroniclePage>();
            var page = new ChroniclePage();
            pages.Add(page);
            int? day = null;
            var room = Math.Max(2, LinesPerPage);

            foreach (var e in _entries)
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
