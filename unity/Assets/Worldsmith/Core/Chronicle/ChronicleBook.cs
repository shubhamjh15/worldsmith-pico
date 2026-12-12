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

        /// <summary>Lays every entry out into pages. A day heading never sits alone at the bottom of a page.</summary>
        public List<ChroniclePage> Paginate()
        {
            var pages = new List<ChroniclePage>();
            var page = new ChroniclePage();
            pages.Add(page);
            int? day = null;

            foreach (var e in _entries)
            {
                var block = new List<(string text, bool heading)>();
                if (day != e.Day)
                {
                    block.Add(($"Day {e.Day}", true));
                    day = e.Day;
                }
                foreach (var line in Wrap(e.Text, CharsPerLine)) block.Add((line, false));

                // Keep a heading with at least its first line.
                var needed = block[0].heading ? Math.Min(2, block.Count) : 1;
                if (page.Lines.Count > 0 && page.Lines.Count + needed > LinesPerPage)
                {
                    page = new ChroniclePage();
                    pages.Add(page);
                }
                foreach (var (text, heading) in block)
                {
                    if (page.Lines.Count >= LinesPerPage)
                    {
                        page = new ChroniclePage();
                        pages.Add(page);
                    }
                    if (heading) page.Headings.Add(page.Lines.Count);
                    else if (e.ByPlayer) page.AccentLines.Add(page.Lines.Count);
                    page.Lines.Add(text);
                }
            }
            return pages;
        }

        /// <summary>Greedy word wrap. Words longer than a line are hard-split.</summary>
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
            return lines;
        }
    }
}
