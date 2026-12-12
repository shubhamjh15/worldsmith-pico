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

        public static Color Hex(string hex, Color fallback = default)
        {
            return ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;
        }

        /// <summary>A world's own palette entry, or paper when the AI gave something unusable.</summary>
        public static Color FromWorld(System.Collections.Generic.IList<string> palette, int index)
        {
            if (palette == null || palette.Count == 0) return Paper;
            return Hex(palette[Mathf.Abs(index) % palette.Count], Paper);
        }
    }
}
