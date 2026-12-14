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
        private static Material _paper, _seeThrough, _backFaces;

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
