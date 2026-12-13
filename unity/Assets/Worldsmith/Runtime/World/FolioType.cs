using TMPro;
using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// The two typefaces from docs/UI-CONCEPT.md, bundled as OFL font files in Resources/Fonts and
    /// turned into dynamic TextMeshPro SDF assets on first use, so no editor step is needed:
    /// Fraunces for the voice of the book (titles, the chronicle, speech) and Hanken Grotesk for
    /// small labels. Falls back to TextMeshPro's default font if a file is missing.
    /// </summary>
    public static class FolioType
    {
        private static TMP_FontAsset _display, _label;

        public static TMP_FontAsset Display => _display != null ? _display : (_display = Load("Fonts/Fraunces"));
        public static TMP_FontAsset Label => _label != null ? _label : (_label = Load("Fonts/HankenGrotesk"));

        /// <summary>Set the book's voice on a text: Fraunces, ink colour, slightly tight tracking.</summary>
        public static TextMeshPro Voice(this TextMeshPro t)
        {
            if (t == null) return null;
            if (Display != null) t.font = Display;
            t.characterSpacing = -2f;
            return t;
        }

        /// <summary>Small uppercase labels with open tracking, used sparingly.</summary>
        public static TextMeshPro SmallCaps(this TextMeshPro t)
        {
            if (t == null) return null;
            if (Label != null) t.font = Label;
            t.fontStyle |= FontStyles.UpperCase;
            t.characterSpacing = 8f;
            return t;
        }

        private static TMP_FontAsset Load(string path)
        {
            var font = Resources.Load<Font>(path);
            if (font == null)
            {
                Debug.LogWarning($"[Worldsmith] Font {path} is missing; using the default font.");
                return null;
            }
            try
            {
                // Dynamic atlas: glyphs are rendered as they are first needed, so the full character set of
                // any AI-written chronicle still renders.
                var asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024,
                                                          AtlasPopulationMode.Dynamic, enableMultiAtlasSupport: true);
                if (asset != null) asset.name = font.name;
                return asset;
            }
            catch (System.Exception e)
            {
                // A font problem must never take the book down: fall back to the default font.
                Debug.LogWarning($"[Worldsmith] Could not build font {path}: {e.Message}");
                return null;
            }
        }
    }
}
