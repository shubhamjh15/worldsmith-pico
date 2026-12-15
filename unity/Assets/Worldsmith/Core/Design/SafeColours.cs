// Colours that carry meaning (the three whisper intents, the ribbon bookmarks) must stay apart for players
// with colour-vision deficiencies, so they are picked from the Okabe-Ito set and checked here: each pair is
// compared after simulating protanopia, deuteranopia and tritanopia (Machado et al. 2009, severity 1).
// Meaning never rides on colour alone: every intent also has its own icon, and every ribbon its own label
// and tail shape.
using System;

namespace Worldsmith.Core.Design
{
    public enum ColourVision { Typical, Protanopia, Deuteranopia, Tritanopia }

    public static class SafeColours
    {
        /// <summary>Whisper intent "help": Okabe-Ito blue.</summary>
        public const string Help = "#0072B2";
        /// <summary>Whisper intent "mischief": Okabe-Ito vermilion.</summary>
        public const string Mischief = "#D55E00";
        /// <summary>Whisper intent "wonder": a gold dark enough to read as a stripe on paper.</summary>
        public const string Wonder = "#E6C229";

        /// <summary>The "New page" ribbon: vermilion dyed toward ink.</summary>
        public const string RibbonNewPage = "#A43A28";
        /// <summary>The "Chronicle" ribbon: ink blue (it was green, which deuteranopes can't tell from the red one).</summary>
        public const string RibbonChronicle = "#1F5C8C";
        /// <summary>The "Comfort" ribbon: ochre.</summary>
        public const string RibbonComfort = "#D6A23A";

        /// <summary>
        /// The rainbow's paper strips, outermost first, in the order every rainbow has (red, orange, yellow, green,
        /// blue, violet), so it reads as a rainbow to everyone. Lightness steps up to the yellow and back down to the
        /// violet, which keeps neighbouring strips apart where hue alone would merge them (orange and yellow for
        /// deuteranopes, green and blue for tritanopes, blue and violet for protanopes).
        /// </summary>
        public static readonly string[] Rainbow = { "#D2553A", "#E8963A", "#EFD45A", "#2F8F62", "#5AA6DC", "#6A4A97" };

        /// <summary>The whisper colours in intent order (help, mischief, wonder).</summary>
        public static readonly string[] Whisper = { Help, Mischief, Wonder };

        /// <summary>The ribbon colours, in the order they lie on the book.</summary>
        public static readonly string[] Ribbons = { RibbonNewPage, RibbonChronicle, RibbonComfort };

        /// <summary>"#RRGGBB" to sRGB components in 0..1. Throws on anything else.</summary>
        public static (float r, float g, float b) Parse(string hex)
        {
            if (hex == null || hex.Length != 7 || hex[0] != '#') throw new FormatException($"Not a #RRGGBB colour: {hex}");
            var v = Convert.ToInt32(hex.Substring(1), 16);
            return (((v >> 16) & 0xFF) / 255f, ((v >> 8) & 0xFF) / 255f, (v & 0xFF) / 255f);
        }

        /// <summary>How an sRGB colour looks with the given colour vision (sRGB in, sRGB out).</summary>
        public static (float r, float g, float b) Simulate((float r, float g, float b) c, ColourVision vision)
        {
            if (vision == ColourVision.Typical) return c;
            var m = Matrix(vision);
            float r = Linear(c.r), g = Linear(c.g), b = Linear(c.b);
            return (Gamma(m[0] * r + m[1] * g + m[2] * b),
                    Gamma(m[3] * r + m[4] * g + m[5] * b),
                    Gamma(m[6] * r + m[7] * g + m[8] * b));
        }

        /// <summary>CIE76 colour difference between two sRGB colours (about 2.3 is just noticeable; 20+ is plainly different).</summary>
        public static float DeltaE((float r, float g, float b) a, (float r, float g, float b) b)
        {
            var x = Lab(a);
            var y = Lab(b);
            float dl = x.l - y.l, da = x.a - y.a, db = x.b - y.b;
            return (float)Math.Sqrt(dl * dl + da * da + db * db);
        }

        /// <summary>The smallest difference between any two of the colours, over typical vision and all three deficiencies.</summary>
        public static float WorstDifference(params string[] hexes)
        {
            var worst = float.MaxValue;
            foreach (ColourVision v in Enum.GetValues(typeof(ColourVision)))
                for (var i = 0; i < hexes.Length; i++)
                    for (var j = i + 1; j < hexes.Length; j++)
                    {
                        var d = DeltaE(Simulate(Parse(hexes[i]), v), Simulate(Parse(hexes[j]), v));
                        if (d < worst) worst = d;
                    }
            return worst;
        }

        private static float[] Matrix(ColourVision v)
        {
            switch (v)
            {
                case ColourVision.Protanopia:
                    return new[] { 0.152286f, 1.052583f, -0.204868f, 0.114503f, 0.786281f, 0.099216f, -0.003882f, -0.048116f, 1.051998f };
                case ColourVision.Deuteranopia:
                    return new[] { 0.367322f, 0.860646f, -0.227968f, 0.280085f, 0.672501f, 0.047413f, -0.011820f, 0.042940f, 0.968881f };
                default:
                    return new[] { 1.255528f, -0.076749f, -0.178779f, -0.078411f, 0.930809f, 0.147602f, 0.004733f, 0.691367f, 0.303900f };
            }
        }

        private static float Linear(float c) => c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4f);

        private static float Gamma(float c)
        {
            c = c < 0f ? 0f : c > 1f ? 1f : c;
            return c <= 0.0031308f ? 12.92f * c : 1.055f * (float)Math.Pow(c, 1f / 2.4f) - 0.055f;
        }

        private static (float l, float a, float b) Lab((float r, float g, float b) c)
        {
            float r = Linear(c.r), g = Linear(c.g), b = Linear(c.b);
            var x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
            var y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            var z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
            float fx = F(x), fy = F(y), fz = F(z);
            return (116f * fy - 16f, 500f * (fx - fy), 200f * (fy - fz));
        }

        private static float F(float t) => t > 0.008856f ? (float)Math.Pow(t, 1.0 / 3.0) : 7.787f * t + 16f / 116f;
    }
}
