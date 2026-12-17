using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// The Folio paper material, built from the Worldsmith/Paper shader in Resources so it is always in
    /// the build. Every view tints it per object with a MaterialPropertyBlock (_BaseColor), so one
    /// material serves the whole world; the shader takes that tint per instance, so tinted pieces still batch.
    /// Falls back to URP Lit if the shader is unavailable.
    /// </summary>
    public static class FolioMaterials
    {
        private static Material _paper, _seeThrough, _backFaces, _scraps, _dots, _lights;

        public static Material Paper
        {
            get
            {
                if (_paper != null) return _paper;
                var shader = Shader.Find("Worldsmith/Paper") ?? Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) return null;
                _paper = new Material(shader) { name = "Folio Paper", enableInstancing = true };
                _paper.SetColor("_BaseColor", FolioPalette.Paper);
                if (_paper.HasProperty("_InkColor")) _paper.SetColor("_InkColor", FolioPalette.Ink);
                if (_paper.HasProperty("_GlowColor")) _paper.SetColor("_GlowColor", FolioPalette.Glow);
                return _paper;
            }
        }

        /// <summary>
        /// The paper in its see-through mode: alpha-blended, no depth write, in the Transparent queue (which
        /// the depth prepass skips). The tint's alpha is the opacity, set per renderer like any tint.
        /// Renderers using it must set shadowCastingMode Off: the shadow pass can't be switched off per material.
        /// </summary>
        public static Material SeeThrough
        {
            get
            {
                if (_seeThrough != null) return _seeThrough;
                var paper = Paper;
                if (paper == null) return null;
                var m = new Material(paper) { name = "Folio Paper (see-through)", enableInstancing = true };
                MakeSeeThrough(m);
                // A wash of ink on a page: no fold shading at its rim and a quieter grain.
                if (m.HasProperty("_EdgeDarken")) m.SetFloat("_EdgeDarken", 0f);
                if (m.HasProperty("_FibreStrength")) m.SetFloat("_FibreStrength", 0.02f);
                _seeThrough = m;
                return _seeThrough;
            }
        }

        /// <summary>
        /// Opaque paper that draws only back faces, flat and unshaded at its rim: the shell behind an
        /// OutlineShell. Shadows off on its renderers.
        /// </summary>
        public static Material BackFaces
        {
            get
            {
                if (_backFaces != null) return _backFaces;
                var paper = Paper;
                if (paper == null) return null;
                var m = new Material(paper) { name = "Folio Paper (outline)", enableInstancing = true };
                if (m.HasProperty("_Cull")) m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Front);
                if (m.HasProperty("_EdgeDarken")) m.SetFloat("_EdgeDarken", 0f);
                if (m.HasProperty("_FibreStrength")) m.SetFloat("_FibreStrength", 0f);
                if (m.HasProperty("_Translucency")) m.SetFloat("_Translucency", 0f);
                // Back faces point away from the light as often as toward it; no shade keeps the line even.
                if (m.HasProperty("_ShadeRatio")) m.SetColor("_ShadeRatio", Color.white);
                _backFaces = m;
                return _backFaces;
            }
        }

        /// <summary>
        /// Particles drawn as meshes (paper scraps, ink rings, ash): unlit, coloured per particle, alpha-blended,
        /// cooling to ink-blue at night. Null if no particle shader is in the build.
        /// </summary>
        public static Material ParticleScraps => _scraps != null ? _scraps : (_scraps = MakeParticle("Folio Scraps", round: false, nightTint: true));

        /// <summary>Billboard particles as soft round dots or, stretched, ink streaks (rain).</summary>
        public static Material ParticleDots => _dots != null ? _dots : (_dots = MakeParticle("Folio Dots", round: true, nightTint: true));

        /// <summary>Soft dots that keep their own colour at night: fireflies and sparks.</summary>
        public static Material ParticleLights => _lights != null ? _lights : (_lights = MakeParticle("Folio Lights", round: true, nightTint: false));

        private static Material MakeParticle(string name, bool round, bool nightTint)
        {
            var shader = Shader.Find("Worldsmith/PaperParticle");
            if (shader != null)
            {
                var m = new Material(shader) { name = name };
                m.SetFloat("_Round", round ? 1f : 0f);
                m.SetFloat("_NightTint", nightTint ? 1f : 0f);
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                return m;
            }
            // Our particle shader was stripped: URP's unlit particles take the vertex colour too.
            shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) return null;
            var u = new Material(shader) { name = name };
            if (u.HasProperty("_Surface")) u.SetFloat("_Surface", 1f);
            if (u.HasProperty("_Blend")) u.SetFloat("_Blend", 0f);
            if (u.HasProperty("_BaseColor")) u.SetColor("_BaseColor", Color.white);
            MakeSeeThrough(u);
            u.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            return u;
        }

        /// <summary>
        /// The render queue of the paper that carries a villager's words (the speech slip and the "!" tab): after every
        /// see-through thing (rain, ash, smoke washes, fireflies, all in the Transparent queue), so nothing see-through is
        /// ever drawn over it. Round 12's film striped "Talking about me again, Ilsa?" and "Listen. Rain on the roofs." with
        /// rain for 4 s: the slip's paper was opaque (queue 2000) and the rain, drawn after it, blended over the words. The
        /// paper keeps writing depth, so solid paper in front of a slip (a roof, the volcano, the ghost hand) still hides it.
        /// </summary>
        public const int WordsQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 100;

        /// <summary>
        /// The order in its sorting layer of a slip's paper; its words take the next. The pipeline sorts see-through
        /// things by layer and order before their queue, so the words come after their own paper and both after the rain
        /// (order 0) whichever of the two it sorts by first.
        /// </summary>
        public const int WordsOrder = 100;

        private static readonly System.Collections.Generic.Dictionary<Material, Material> _wordsPaper =
            new System.Collections.Generic.Dictionary<Material, Material>();
        private static readonly System.Collections.Generic.Dictionary<Material, Material> _wordsInk =
            new System.Collections.Generic.Dictionary<Material, Material>();

        /// <summary>
        /// Puts a piece of paper that carries words, and the words on it, above the weather (WordsQueue, WordsOrder): the
        /// paper takes a copy of its material in WordsQueue (still opaque, still writing depth), the words a copy of their
        /// font's material one queue later. One copy per material, shared by every slip. Call after the words' font is set.
        /// </summary>
        public static void AboveWeather(Renderer paper, TMPro.TextMeshPro words)
        {
            if (paper != null)
            {
                var m = WordsCopy(paper.sharedMaterial, WordsQueue, _wordsPaper, "words paper");
                if (m != null) paper.sharedMaterial = m;
                paper.sortingOrder = WordsOrder;
            }
            if (words != null)
            {
                var m = WordsCopy(words.fontSharedMaterial, WordsQueue + 1, _wordsInk, "words ink");
                if (m != null) words.fontSharedMaterial = m;
                words.sortingOrder = WordsOrder + 1;
            }
        }

        private static readonly System.Collections.Generic.Dictionary<Material, Material> _fadingPaper =
            new System.Collections.Generic.Dictionary<Material, Material>();

        /// <summary>
        /// The see-through twin of a slip's words paper (AboveWeather), in the same queue and order, for the last of its
        /// roll, when the paper fades out with its words gone (SlipRoll.Paper): alpha-blended from its tint's alpha, no
        /// depth write. One copy per material, shared by every slip.
        /// </summary>
        public static Material FadingWordsPaper(Material solid)
        {
            if (solid == null) return null;
            if (_fadingPaper.TryGetValue(solid, out var copy) && copy != null) return copy;
            copy = new Material(solid) { name = $"{solid.name} (fading)" };
            MakeSeeThrough(copy);
            copy.renderQueue = WordsQueue;
            _fadingPaper[solid] = copy;
            return copy;
        }

        private static Material WordsCopy(Material source, int queue, System.Collections.Generic.Dictionary<Material, Material> made, string what)
        {
            if (source == null) return null;
            if (source.renderQueue == queue) return source;
            if (made.TryGetValue(source, out var copy) && copy != null) return copy;
            copy = new Material(source) { name = $"{source.name} ({what})", renderQueue = queue };
            made[source] = copy;
            return copy;
        }

        private static readonly int RoomLightId = Shader.PropertyToID("_RoomLight");
        private static MaterialPropertyBlock _roomBlock;

        /// <summary>
        /// Lights a paper piece as the room, not the island (the shader's _RoomLight): it takes neither the island's
        /// night blue nor its dusk gold, like the page under it. For paper that carries words over the island, such as
        /// a villager's speech slip. Keeps whatever else the renderer's property block holds (its tint).
        /// </summary>
        public static void LitAsRoom(Renderer r)
        {
            if (r == null) return;
            if (_roomBlock == null) _roomBlock = new MaterialPropertyBlock();
            r.GetPropertyBlock(_roomBlock);
            _roomBlock.SetFloat(RoomLightId, 1f);
            r.SetPropertyBlock(_roomBlock);
        }

        /// <summary>Switches a paper material to its see-through mode (alpha blend, no depth write, Transparent queue).</summary>
        public static void MakeSeeThrough(Material m)
        {
            if (m == null) return;
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            // Coverage goes into alpha too, so over passthrough the wash still darkens the room behind it.
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
    }
}
