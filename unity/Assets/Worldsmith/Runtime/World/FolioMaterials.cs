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
        private static Material _paper;

        public static Material Paper
        {
            get
            {
                if (_paper != null) return _paper;
                var shader = Shader.Find("Worldsmith/Paper") ?? Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) return null;
                _paper = new Material(shader) { name = "Folio Paper", enableInstancing = true };
                _paper.SetColor("_BaseColor", FolioPalette.Paper);
                if (_paper.HasProperty("_ShadeColor")) _paper.SetColor("_ShadeColor", FolioPalette.PaperShade);
                if (_paper.HasProperty("_InkColor")) _paper.SetColor("_InkColor", FolioPalette.Ink);
                if (_paper.HasProperty("_GlowColor")) _paper.SetColor("_GlowColor", FolioPalette.Glow);
                return _paper;
            }
        }
    }
}
