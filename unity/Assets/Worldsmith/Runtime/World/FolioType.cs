using TMPro;
using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// The two typefaces from docs/UI-CONCEPT.md, bundled as OFL font files in Resources/Fonts and
    /// turned into dynamic TextMeshPro SDF assets on first use, so no editor step is needed:
    /// Fraunces for the voice of the book (titles, the chronicle, speech) and Hanken Grotesk for
    /// small labels. Falls back to TextMeshPro's default font if a file is missing.
    /// Each font's atlas is prewarmed with printable ASCII and the book's punctuation when it is built, so
    /// the first chronicle line or caption never stalls a frame rendering glyphs; call Prewarm at boot to
    /// build both fonts before the first frame is shown.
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

        /// <summary>
        /// Makes a text fit its box: TextMeshPro sizes it down (from its current size to <paramref name="minScale"/>
        /// of it) until every word is inside, wrapped or not, so nothing runs off a card, tag or slip or ends in an
        /// ellipsis while it can still fit. Call after the size and wrapping are set.
        /// </summary>
        public static TextMeshPro FitInside(this TextMeshPro t, float minScale = 0.7f)
        {
            if (t == null) return null;
            var size = t.enableAutoSizing ? t.fontSizeMax : t.fontSize;
            t.fontSizeMax = size;
            t.fontSizeMin = size * Mathf.Clamp(minScale, 0.3f, 1f);
            t.enableAutoSizing = true;
            return t;
        }

        /// <summary>The glyphs every page uses: printable ASCII and the typographer's punctuation.</summary>
        public static readonly string PrewarmCharacters = BuildPrewarm();

        private static bool _prewarmed;

        /// <summary>Builds both fonts and fills their atlases with PrewarmCharacters. Safe to call more than once.</summary>
        public static void Prewarm()
        {
            if (_prewarmed) return;
            _prewarmed = true;
            // Reading the properties builds the assets, which prewarms them (see Load).
            var display = Display;
            var label = Label;
            if (display == null && label == null) Debug.Log("[Worldsmith] No Folio fonts to prewarm; using the default font.");
        }

        private static string BuildPrewarm()
        {
            var sb = new System.Text.StringBuilder(128);
            for (var c = 32; c <= 126; c++) sb.Append((char)c);
            sb.Append("\u2018\u2019\u201C\u201D\u2026\u00B7\u2014\u2013");
            return sb.ToString();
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
                if (asset != null)
                {
                    asset.name = font.name;
                    // Render the common glyphs now, at load, rather than one by one mid-scene.
                    asset.TryAddCharacters(PrewarmCharacters);
                }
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
