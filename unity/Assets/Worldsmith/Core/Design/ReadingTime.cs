// How long a villager's line must be on screen before a cut may take it away: ReadingTime.PerWord a word, and never less
// than ReadingTime.Least. Round 12's film put "Rest, Kesh. The Date Grove will keep." up for 0.9 s and then cut to the
// push in, which took it down: seven words need about 2.3 s. The film holds a shot for a line that has appeared and fails
// a line a cut takes down sooner (DemoCapture). Engine-free and tested.
using System;

namespace Worldsmith.Core.Design
{
    public static class ReadingTime
    {
        /// <summary>Seconds of reading a word needs on screen.</summary>
        public const float PerWord = 0.33f;

        /// <summary>The least time any line needs, however short: a glance to find it and a moment to read it.</summary>
        public const float Least = 1.5f;

        /// <summary>
        /// The words in a line: runs of anything but spaces that hold at least one letter or digit, with rich-text tags
        /// (&lt;i&gt;, &lt;color=...&gt;) left out. A dash or an ellipsis between spaces is not a word.
        /// </summary>
        public static int Words(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var words = 0;
            var inWord = false;
            var counted = false;
            var inTag = false;
            foreach (var c in text)
            {
                if (inTag) { if (c == '>') inTag = false; continue; }
                if (c == '<') { inTag = true; continue; }
                if (char.IsWhiteSpace(c))
                {
                    inWord = false;
                    continue;
                }
                if (!inWord) { inWord = true; counted = false; }
                if (!counted && char.IsLetterOrDigit(c)) { words++; counted = true; }
            }
            return words;
        }

        /// <summary>Seconds the line needs whole on screen: PerWord a word, at least Least; 0 for a line with no words.</summary>
        public static float Seconds(string text)
        {
            var words = Words(text);
            return words == 0 ? 0f : Math.Max(Least, PerWord * words);
        }

        /// <summary>Seconds as whole frames at <paramref name="fps"/>, rounded up (a hair of slack for float error).</summary>
        public static int Frames(string text, int fps) => (int)Math.Ceiling(Seconds(text) * fps - 1e-3);
    }
}
