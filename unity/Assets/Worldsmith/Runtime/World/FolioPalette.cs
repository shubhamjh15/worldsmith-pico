using System.Collections.Generic;
using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>Colour roles from docs/UI-CONCEPT.md. One source of truth for every view.</summary>
    public static class FolioPalette
    {
        public static readonly Color Paper = Hex("#F2EBDD");
        public static readonly Color PaperShade = Hex("#D9CDB4");
        public static readonly Color Ink = Hex("#1F1B24");
        public static readonly Color InkDim = Hex("#5C5466");
        public static readonly Color Accent = Hex("#E0472B");
        public static readonly Color Night = Hex("#18202E");
        public static readonly Color Glow = Hex("#FFC870");
        public static readonly Color Ok = Hex("#4F7A4A");
        public static readonly Color Danger = Hex("#B3261E");
        /// <summary>Rain on paper: a soft grey-blue wash, mostly see-through.</summary>
        public static readonly Color Rain = new Color(0x6F / 255f, 0x86 / 255f, 0xA6 / 255f, 0.55f);

        // Colours that carry meaning are colour-blind safe (see Core SafeColours) and never carry it alone:
        // each whisper intent also has an icon, each ribbon a label and a tail shape of its own.
        public static readonly Color Help = Hex(Worldsmith.Core.Design.SafeColours.Help);
        public static readonly Color Mischief = Hex(Worldsmith.Core.Design.SafeColours.Mischief);
        public static readonly Color Wonder = Hex(Worldsmith.Core.Design.SafeColours.Wonder);
        public static readonly Color RibbonNewPage = Hex(Worldsmith.Core.Design.SafeColours.RibbonNewPage);
        public static readonly Color RibbonChronicle = Hex(Worldsmith.Core.Design.SafeColours.RibbonChronicle);
        public static readonly Color RibbonComfort = Hex(Worldsmith.Core.Design.SafeColours.RibbonComfort);

        /// <summary>The colour of a whisper intent's stripe.</summary>
        public static Color Whisper(Worldsmith.Core.Interaction.WhisperIntent intent) =>
            intent == Worldsmith.Core.Interaction.WhisperIntent.Help ? Help
            : intent == Worldsmith.Core.Interaction.WhisperIntent.Mischief ? Mischief : Wonder;

        /// <summary>Washes are the mid-light entries of a palette: no ink, no bare paper.</summary>
        public const float WashMinLuma = 0.35f;
        public const float WashMaxLuma = 0.9f;

        public static Color Hex(string hex, Color fallback = default)
        {
            return ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;
        }

        /// <summary>A world's own palette entry, or paper when the AI gave something unusable.</summary>
        public static Color FromWorld(IList<string> palette, int index)
        {
            if (palette == null || palette.Count == 0) return Paper;
            return Hex(palette[Mathf.Abs(index) % palette.Count], Paper);
        }

        /// <summary>Perceived lightness (Rec. 709 weights on the sRGB values), 0 for black to 1 for white.</summary>
        public static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// <summary>
        /// The soft washes of a palette: entries whose lightness lies between WashMinLuma and WashMaxLuma, in
        /// palette order, so ink and bare paper never colour a roof or a hillside. Never empty: a palette
        /// with no usable wash falls back to Folio's own warm washes.
        /// </summary>
        public static List<Color> Wash(IReadOnlyList<Color> palette)
        {
            var wash = new List<Color>();
            if (palette != null)
                for (var i = 0; i < palette.Count; i++)
                {
                    var c = palette[i];
                    var l = Luma(c);
                    if (l >= WashMinLuma && l <= WashMaxLuma) { c.a = 1f; wash.Add(c); }
                }
            if (wash.Count == 0)
            {
                wash.Add(Glow);
                wash.Add(Color.Lerp(Ok, Paper, 0.3f));
                wash.Add(Color.Lerp(Accent, Paper, 0.25f));
            }
            return wash;
        }

        /// <summary>The washes of a world's hex palette (see the Color overload). Unreadable entries are skipped.</summary>
        public static List<Color> Wash(IList<string> palette) => Wash(Parse(palette));

        /// <summary>A villager's paper colour: the palette's washes in turn, with a little ink so figures stand out.</summary>
        public static Color VillagerTint(IReadOnlyList<Color> palette, int index)
        {
            var wash = Wash(palette);
            return Color.Lerp(wash[Mathf.Abs(index) % wash.Count], Ink, 0.15f);
        }

        /// <summary>VillagerTint for a world's hex palette, e.g. FolioPalette.VillagerTint(world.palette, i).</summary>
        public static Color VillagerTint(IList<string> palette, int index) => VillagerTint(Parse(palette), index);

        /// <summary>The readable colours of a hex palette, in order.</summary>
        public static List<Color> Parse(IList<string> palette)
        {
            var colours = new List<Color>();
            if (palette == null) return colours;
            for (var i = 0; i < palette.Count; i++)
                if (!string.IsNullOrEmpty(palette[i]) && ColorUtility.TryParseHtmlString(palette[i], out var c)) colours.Add(c);
            return colours;
        }
    }
}
