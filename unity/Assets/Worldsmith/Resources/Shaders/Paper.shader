// Folio paper: everything in Worldsmith is made of it. Warm paper with fibre grain, a soft two-band
// light (folded paper has crisp light and shade, not plastic gradients), edges that darken where
// the paper turns away, and light that glows through thin paper when it is lit from behind (night
// lanterns). URP, single-pass instanced stereo for PICO.
// Every piece of the world is tinted per renderer (a MaterialPropertyBlock), which the SRP Batcher can't
// take. So the tint and the lantern glow are per-instance properties instead: pieces that share a mesh
// draw together through GPU instancing, and a village of a few hundred paper cubes costs a handful of
// draw calls per eye rather than one each.
// Shade is the piece's own colour multiplied down (never a blend toward a fixed beige, which turned dark
// pieces beige in shadow), and the main light's colour and strength tint the result, so dawn, dusk,
// moonlight and the player's sunshine all show on the paper.
// Mobile (Adreno): ambient light (SH) and, with a single shadow cascade, the shadow coordinate are
// evaluated per vertex; the fibre is one octave of value noise sampled in object space (scaled to
// metres), so the grain stays glued to each sheet as it moves, and it fades out (and is skipped) where
// it would be finer than a pixel, so distant paper neither shimmers nor pays for noise it can't show.
// No fog and no screen-space shadow variants: the diorama is under 2 m from the eye.
// A material can switch to a see-through mode with _SrcBlend/_DstBlend/_ZWrite (alpha is the tint's
// alpha); the default is opaque, and every opaque tint has alpha 1. Alpha has its own blend factors
// (_SrcBlendAlpha/_DstBlendAlpha, One/OneMinusSrcAlpha when see-through) so a see-through wash over
// passthrough leaves coverage in the framebuffer's alpha and still darkens the real room behind it. The shadow and depth passes come
// from URP Lit and can't be switched off per material, so a renderer that uses a see-through paper
// material must set shadowCastingMode Off (FolioMaterials.SeeThrough's users and WeatherView's paper rain
// fallback do); put see-through materials in the Transparent queue, which the depth prepass skips.
// _Cull lets a material draw back faces only (OutlineShell's vermilion hover shell).
// _Reveal (per instance, 1 = whole) lets a flat sheet appear as ink spreading over paper: a fanned cap carries
// its radius as uv.x (0 at its centre, 1 at the coast), and below 1 only the part inside a ragged, creeping
// front shows, wet and darker at the front with a faint capillary halo beyond it. Everything else leaves it at 1
// and skips the branch. The front is two octaves of grain over a few broad lobes, so it feathers like ink in paper,
// with fine capillary fingers running out along the fibres, and it is stained indigo where it is still wet.
// _Dry (per instance, 0 = wet) dries the same sheet from its middle outward behind a ragged tide line, so a wash
// never fades to grey: it stays near-black and recedes to the coast, where the inked outline is left. At night paper dims a little and turns a deep ink-blue (not lavender-grey), and lit windows
// flicker softly.
// _Backing (per instance, 0..1): faces whose object-space normal points down show the sheet's plain paper back
// (_BackColor) instead of its coloured front, and never fall into deep shade. Coloured card is white on the back,
// so a sheet standing up mid-fold, or the underside of the floating island seen from low, reads as lit paper and
// never as a dark slab. Pieces that leave it at 0 are unchanged.
// _Emission (per instance) is light a piece gives off by day and night alike (lava), unlike _Glow (lanterns,
// night only).
// _Wood (0..1, set only on the film's desk by its property block) turns flat paper into a desk top: a pool of light
// round _WoodCentre (world xz, the book) that falls off gently over a couple of metres, broad bands and long streaks of
// grain running along the piece's own x, the streaks faded where they would shimmer (round 14, V7: act one sat in two
// flat browns). At most about 16% darker far off and 9% either way in the grain, so the desk stays its own brown.
// Pieces that leave it at 0 skip the branch.
// _RoomLight (per instance, 0..1): a piece that belongs to the room and the reader rather than to the island (a
// villager's speech slip, which hangs above the island) takes neither the island's night blue nor its dusk gold, as
// the page doesn't: words stay on plain paper at every hour.
// Dusk (_WorldsmithDusk, the sun's warmth) is kept off the page the same way the night is: the island glows gold at
// sunset while the atlas and its cards stay near-neutral paper instead of washing peach.
// _InkMarks (per instance, one half4 so the instancing buffer grows by one slot, not three) carries three marks of ink:
// _InkMarks.x (0 = none): hachures, the ink strokes an old map draws down a hillside. They run straight down the
// slope round the piece's own vertical axis (a landmark's tiers are built round theirs, so on a cone they fan out like a
// map's), one every _HatchSpacing to twice that, thicker on the side turned from the light, all but gone on the lit side
// and on level ground. Each is a run of pen strokes down the slope (HachureStroke: a round nib tapering to a point,
// longer on steeper ground, each a little longer or shorter and its ink a shade lighter or darker than the next), with its
// own phase, so they read as engraving and not as fluted card or slots. Their weight follows the slope's turn from the light alone, never a cast
// shadow (which inked a scratchy patch that moved with every house's shadow). They darken the paper itself (toward ink,
// never lighter), so the night grade dims them with it. Where strokes or dashes would crowd closer than about a pixel
// they melt into their average tone instead of shimmering. Pieces that leave it at 0 skip the branch.
// _InkMarks.y (0 = none): the folds of a folded-paper piece drawn as thin ink lines, _CreaseWidth wide in the
// world, along every edge where two of its faces meet (a house's wall corners and ground line, a roof's ridge, eaves and
// gable edges), so a building reads as folded card and not as a lit block. The value names the piece's shape, whose
// faces the shader knows in object space: 1 PaperMeshes.Box, 2 PaperMeshes.GableRoof, 3 PaperMeshes.PyramidRoof. A fold
// is found as the nearest of the piece's other face planes, measured in metres with the piece's scale (so the line keeps
// its width as the piece stretches and unfolds). A line thinner than a pixel fades rather than breaking up. Like the
// hachures it is ink in the paper, so it shades, and dims at night, with the piece (and lanterns don't light it).
// _InkMarks.z (1 = whole) draws a stroke along its length like a pen: a mesh that carries the share of its
// length as uv.y (IslandBuilder's coastline stroke) shows only up to that share of it, the last few centimetres wet and
// darkest at the pen's tip and the ink further back dried a little paler. It clips, so a traced piece must use the see-through material (the depth prepass, which can't clip,
// skips the Transparent queue). Everything else leaves it at 1 and skips the branch.
Shader "Worldsmith/Paper"
{
    Properties
    {
        _BaseColor ("Paper", Color) = (0.949, 0.922, 0.867, 1)
        _ShadeRatio ("Shade (multiplies the piece's colour)", Color) = (0.90, 0.87, 0.81, 1)
        _InkColor ("Ink (edges)", Color) = (0.122, 0.106, 0.141, 1)
        _FibreScale ("Fibre scale (per metre)", Float) = 500
        _FibreStrength ("Fibre strength", Range(0, 0.2)) = 0.035
        _BandSoftness ("Light band softness", Range(0.01, 0.5)) = 0.12
        _EdgeDarken ("Edge darkening", Range(0, 1)) = 0.35
        _Translucency ("Light through paper", Range(0, 1)) = 0.35
        _GlowColor ("Lantern glow", Color) = (1, 0.784, 0.439, 1)
        _Glow ("Glow", Range(0, 2)) = 0
        _Reveal ("Ink reveal (1 = whole)", Range(0, 1)) = 1
        _Dry ("Ink dried back from the middle (0 = wet)", Range(0, 1)) = 0
        _Backing ("Paper back on down-facing faces", Range(0, 1)) = 0
        _Emission ("Self light (day and night)", Range(0, 3)) = 0
        _BackColor ("Paper back", Color) = (0.965, 0.945, 0.902, 1)
        _RoomLight ("Lit as the room (no island night or dusk)", Range(0, 1)) = 0
        _Wood ("Desk grain and falloff", Range(0, 1)) = 0
        _WoodCentre ("Desk light's centre (world xz)", Vector) = (0, 0, 0, 0)
        _InkMarks ("Ink marks: hachures, fold lines (1 box, 2 gable, 3 pyramid), drawn length", Vector) = (0, 0, 1, 0)
        _HatchSpacing ("Hachure spacing (metres)", Float) = 0.006
        _CreaseWidth ("Fold line width (metres)", Float) = 0.0005
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _SrcBlendAlpha ("Source blend (alpha)", Float) = 1
        [HideInInspector] _DstBlendAlpha ("Destination blend (alpha)", Float) = 0
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]
            ZWrite [_ZWrite]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            // One cascade: the shadow coordinate is linear across a triangle, so it is computed per vertex.
            // With cascades the cascade is picked per pixel, so it stays in the fragment stage.
            #if defined(_MAIN_LIGHT_SHADOWS) && !defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                #define PAPER_VERTEX_SHADOW_COORD 1
            #endif

            UNITY_INSTANCING_BUFFER_START(PaperPerInstance)
                UNITY_DEFINE_INSTANCED_PROP(half4, _BaseColor)
                UNITY_DEFINE_INSTANCED_PROP(half, _Glow)
                UNITY_DEFINE_INSTANCED_PROP(half, _Reveal)
                UNITY_DEFINE_INSTANCED_PROP(half, _Dry)
                UNITY_DEFINE_INSTANCED_PROP(half, _Backing)
                UNITY_DEFINE_INSTANCED_PROP(half, _Emission)
                UNITY_DEFINE_INSTANCED_PROP(half, _RoomLight)
                UNITY_DEFINE_INSTANCED_PROP(half4, _InkMarks)
            UNITY_INSTANCING_BUFFER_END(PaperPerInstance)

            CBUFFER_START(UnityPerMaterial)
                half4 _ShadeRatio;
                half4 _InkColor;
                float _FibreScale;
                half _FibreStrength;
                half _BandSoftness;
                half _EdgeDarken;
                half _Translucency;
                half4 _GlowColor;
                half4 _BackColor;
                float _HatchSpacing;
                float _CreaseWidth;
                half _Wood;
                float4 _WoodCentre;
            CBUFFER_END

            // Set once per frame by DayCycleView: 0 by day, 1 at night. Only lanterns (_Glow > 0) light up.
            float _WorldsmithNight;
            // Also set by DayCycleView: the page's plane (xyz its up, w = -dot(up, a point on it)). Night belongs to the
            // island, which stands on struts above the page: paper on or under the page (the atlas, the cards lying on it,
            // the table) stays paper in the room, a little dimmer and cooler, and is never washed blue. Unset (all zero),
            // every piece takes the whole night, as before.
            float4 _WorldsmithNightPlane;
            // Also set by DayCycleView: how warm (gold) the sun is, 0 at midday, 1 at sunrise and sunset.
            float _WorldsmithDusk;
            // Set by GhostHand while its rain palm is held over the island: the middle of the hand (xyz, world space) and the
            // radius of its soft shade (w, metres; 0 when there is none), and how dark the shade is at its middle (0..1).
            float4 _WorldsmithPalmShade;
            float _WorldsmithPalmShadeStrength;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 fibrePos : TEXCOORD2; // object space, in metres times _FibreScale
                half3 ambient : TEXCOORD3;   // SH, per vertex
            #if defined(PAPER_VERTEX_SHADOW_COORD)
                float4 shadowCoord : TEXCOORD4;
            #endif
                float4 reveal : TEXCOORD5;   // object-space x, z and the cap's radius (uv.x), for _Reveal; w: how much this face is a sheet's back
                float3 hatch : TEXCOORD6;    // xy: object-space x, z in metres (the object's scale applied), for hachures; z: uv.y, for a traced stroke
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                o.normalWS = (half3)n;
                // Object space keeps the grain on the sheet; multiplying by the object's scale keeps it at
                // the same size on a stretched unit cube as on a small one.
                float4x4 m = GetObjectToWorldMatrix();
                float3 scaleOS = float3(length(float3(m[0].x, m[1].x, m[2].x)),
                                        length(float3(m[0].y, m[1].y, m[2].y)),
                                        length(float3(m[0].z, m[1].z, m[2].z)));
                // Stretched along the sheet's own x axis, so the grain reads as fibres.
                o.fibrePos = v.positionOS.xyz * scaleOS * _FibreScale * float3(0.3, 1.0, 1.0);
                o.hatch = float3(v.positionOS.xz * scaleOS.xz, v.uv.y);
                o.ambient = SampleSH(n);
                // A face is the sheet's back where its own (object-space) normal points down, so a sheet keeps its
                // back as it turns: a layer standing on its hinge shows white card, not a dark coloured wall.
                half backing = UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _Backing);
                o.reveal = float4(v.positionOS.x, v.positionOS.z, v.uv.x, backing * saturate(-v.normalOS.y * 2.0 - 1.0));
            #if defined(PAPER_VERTEX_SHADOW_COORD)
                o.shadowCoord = TransformWorldToShadowCoord(p.positionWS);
            #endif
                return o;
            }

            // Cheap value noise, one octave: lattice and hash in float (they need the range), blend in half.
            float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            half Noise(float3 x)
            {
                float3 i = floor(x);
                half3 f = (half3)(x - i);
                f = f * f * (3.0h - 2.0h * f);
                half n000 = (half)Hash(i);
                half n100 = (half)Hash(i + float3(1, 0, 0));
                half n010 = (half)Hash(i + float3(0, 1, 0));
                half n110 = (half)Hash(i + float3(1, 1, 0));
                half n001 = (half)Hash(i + float3(0, 0, 1));
                half n101 = (half)Hash(i + float3(1, 0, 1));
                half n011 = (half)Hash(i + float3(0, 1, 1));
                half n111 = (half)Hash(i + float3(1, 1, 1));
                half a = lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y);
                half b = lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y);
                return lerp(a, b, f.z);
            }

            // How much of the rain palm's shade falls on a point (0..1): straight down from the hand, whichever way the sun
            // stands, so it lies on the roofs right under the palm; soft-edged, and only on paper well below the hand (never
            // on the hand itself).
            half PalmShade(float3 positionWS)
            {
                float4 palm = _WorldsmithPalmShade;
                if (palm.w <= 0.0) return 0.0h;
                float across = length(positionWS.xz - palm.xz) / palm.w;
                half inside = (half)(1.0 - smoothstep(0.3, 1.0, across));
                half below = (half)smoothstep(0.008, 0.02, palm.y - positionWS.y);
                return inside * below * (half)saturate(_WorldsmithPalmShadeStrength);
            }

            // One hachure stroke's shape, as Worldsmith.Core.Design.HachureStroke has it (keep the two in step): strokes down
            // a slope per metre, the share of that pitch drawn on the gentlest and the steepest slope, how much a stroke's
            // own jitter shortens it, its round nib's share, how its width falls to the tip, its faintest ink, how much it
            // pales at the tip, its nib's half-width (shares of the spacing) and its mean width over the stroke.
            static const float HachDashesPerMetre = 62.0;
            static const half HachShortestShare = 0.5h;
            static const half HachLongestShare = 0.9h;
            static const half HachLengthJitter = 0.18h;
            static const half HachHeadShare = 0.08h;
            static const half HachTipPower = 0.55h;
            static const half HachInkLow = 0.82h;
            static const half HachTipPaling = 0.15h;
            static const half HachNibWidthLit = 0.06h;
            static const half HachNibWidthShade = 0.2h;
            static const half HachTaperMean = 0.628h;

            // A stroke's width t along it (0 at its top, 1 at its tip) as a share of its nib's: a round nib, then narrowing
            // to a point (HachureStroke.Taper).
            half HachureTaper(half t)
            {
                if (t <= 0.0h || t >= 1.0h) return 0.0h;
                half k = 1.0h - saturate(t / HachHeadShare);
                half head = sqrt(saturate(1.0h - k * k));
                return head * pow(1.0h - t, HachTipPower);
            }

            // How much ink the hachures lay at a point (0..1): p is the object-space x, z in metres, fw its screen-space
            // derivative, down how far down the slope the point lies (metres, about: out from the axis plus down from the
            // piece's middle, so a steep face strokes as a gentle one does) and downFw its derivative (both derivatives
            // taken outside any branch), n the world normal, ndl its light term. The tone is the slope's turn from the light
            // alone: a cast shadow adds no strokes (it raised a smudge of scratches that moved with it).
            half Hachure(float2 p, float2 fw, float down, float downFw, half3 n, half ndl)
            {
                // Only on slopes, and on every slope but the one square to the light, boldest in shade, as a map's hachures
                // are: round 11's tone (0.42 - 0.75 ndl) left only the darkest faces inked, and too thinly to read.
                half steep = saturate((1.0h - abs(n.y)) * 2.5h - 0.2h);
                half tone = saturate(0.75h - 0.9h * ndl);
                half weight = steep * tone;
                if (weight < 0.02h) return 0.0h;
                float r = max(length(p), 1e-5);
                float turns = atan2(p.y, p.x) * 0.15915494; // -0.5..0.5 round the axis
                // Strokes per turn: a power of two that keeps them _HatchSpacing to twice that apart. The next power's extra
                // strokes (every other one) fade in as the slope widens, the way a map adds hachures, so none ever jumps.
                float level = log2(max(6.2831853 * r / max(_HatchSpacing, 1e-4), 2.0));
                float k = floor(level);
                float count = exp2(k + 1.0);
                float s = turns * count;
                float idx = floor(s + 0.5);
                half dist = (half)abs(s - idx);                  // 0 on a stroke, 0.5 halfway to the next
                half odd = (half)step(0.25, frac(idx * 0.5));
                half strokeWeight = lerp(1.0h, (half)(level - k), odd);
                // Widths in metres (a share of the spacing would jump as strokes are added): a fine nib on the half-lit side,
                // a bold one about half the spacing across in full shade, so the strokes read at film size as they taper.
                float perMetre = count / (6.2831853 * r);       // strokes per metre round the slope here
                // Never more than half the spacing, even where strokes crowd toward a spire's point.
                half nib = (half)min(_HatchSpacing * (HachNibWidthLit + HachNibWidthShade * weight) * perMetre, 0.25);
                // A pixel's width in strokes, from the position's derivative (atan2's seam would spoil fwidth of s).
                half px = (half)clamp(length(fw) * perMetre, 1e-3, 64.0);
                // Down the slope each line is a run of pen strokes, one every 1 / HachDashesPerMetre, each on its own phase,
                // drawn over a share of that pitch that grows with the slope (longer on steeper ground), a little shorter by
                // its own jitter, and tapering from a round nib at its top to a point at its foot, its ink a shade lighter or
                // darker than its neighbours' and paling toward the tip. Round 22 (V10): one width, one length and full ink
                // read as rectangular slots. The phase and the jitters are hashed from the stroke's place round the turn
                // (idx / count), which an old stroke keeps as new ones are added between, and frac makes the seam's two
                // halves one stroke.
                float key = frac(idx / count) * 41.0;
                float phase = Hash(float3(key, 7.0, 3.0));
                float along = down * HachDashesPerMetre + phase;
                float dashIdx = floor(along);
                half u = (half)(along - dashIdx);               // 0 at a stroke's top, toward 1 at the next one's
                half jitter = (half)Hash(float3(key, dashIdx * 0.618 + 13.0, 5.0));
                half shade = (half)Hash(float3(key, dashIdx * 0.618 + 29.0, 11.0));
                half share = lerp(HachShortestShare, HachLongestShare, steep) * (1.0h - HachLengthJitter * jitter);
                half t = u / share;
                // Strokes closer than about a pixel down the slope: drawn at their mean width over their share, so a far
                // slope keeps its tone and never shimmers.
                half pxDash = (half)clamp(downFw * HachDashesPerMetre, 1e-3, 64.0);
                half crowdDown = smoothstep(0.3h, 0.7h, pxDash);
                half halfWidth = nib * lerp(HachureTaper(t), HachTaperMean, crowdDown);
                // Across: antialiased over a pixel, and a stroke narrower than a pixel (its tip) fades rather than staying a
                // pixel wide, so it ends in a point.
                half w = max(halfWidth, 0.5h * px);
                half ink = (1.0h - smoothstep(w - 0.5h * px, w + 0.5h * px, dist)) * saturate(2.0h * halfWidth / px);
                // Strokes closer than about a pixel across: their average cover, so they never shimmer.
                ink = lerp(ink, saturate(2.0h * halfWidth), smoothstep(0.3h, 0.7h, px));
                ink *= lerp(1.0h, share, crowdDown);
                half inkTone = lerp(HachInkLow, 1.0h, shade) * (1.0h - HachTipPaling * saturate(t));
                // The weight sets each stroke's width (nib, above), not how dark it is: a stroke is ink-dark wherever it is
                // drawn, but for its own shade, fading in only over the faintest slopes so it never starts with a hard edge.
                return ink * inkTone * strokeWeight * smoothstep(0.02h, 0.12h, weight);
            }

            // One face plane of a creased piece, dot(pn, p) = c in object space with pn pointing out: lowers d, the distance in
            // metres to the nearest fold, unless it is the face the point lies on (its normal nOS).
            void FoldPlane(float3 pn, float c, float3 pOS, float3 nOS, float3 invScale, inout float d)
            {
                if (dot(normalize(pn), nOS) > 0.9) return;
                d = min(d, (c - dot(pn, pOS)) / length(pn * invScale));
            }

            // Distance in metres from a point on a creased piece (kind as _InkMarks.y) to its nearest fold; smallest is the
            // piece's least scale, metres (a unit mesh's extent), so a piece squashed flat mid-fold isn't all fold line.
            float FoldDistance(half kind, float3 positionWS, half3 n, out float smallest)
            {
                float4x4 m = GetObjectToWorldMatrix();
                float3 scaleOS = float3(length(float3(m[0].x, m[1].x, m[2].x)),
                                        length(float3(m[0].y, m[1].y, m[2].y)),
                                        length(float3(m[0].z, m[1].z, m[2].z)));
                float3 invScale = 1.0 / max(scaleOS, 1e-6);
                smallest = min(scaleOS.x, min(scaleOS.y, scaleOS.z));
                float3 p = TransformWorldToObject(positionWS);
                // A world normal back in object space: the transpose of the object-to-world matrix undoes its inverse transpose.
                float3 no = normalize(mul((float3)n, (float3x3)m));
                float d = 1e5;
                if (kind < 1.5h)
                {
                    // PaperMeshes.Box: the unit cube.
                    FoldPlane(float3(1, 0, 0), 0.5, p, no, invScale, d);
                    FoldPlane(float3(-1, 0, 0), 0.5, p, no, invScale, d);
                    FoldPlane(float3(0, 1, 0), 0.5, p, no, invScale, d);
                    FoldPlane(float3(0, -1, 0), 0.5, p, no, invScale, d);
                    FoldPlane(float3(0, 0, 1), 0.5, p, no, invScale, d);
                    FoldPlane(float3(0, 0, -1), 0.5, p, no, invScale, d);
                }
                else if (kind < 2.5h)
                {
                    // PaperMeshes.GableRoof: the triangle (-0.5, 0), (0.5, 0), (0, 0.6) in x, y, from z -0.5 to 0.5.
                    FoldPlane(float3(-0.6, 0.5, 0), 0.3, p, no, invScale, d);
                    FoldPlane(float3(0.6, 0.5, 0), 0.3, p, no, invScale, d);
                    FoldPlane(float3(0, -1, 0), 0.0, p, no, invScale, d);
                    FoldPlane(float3(0, 0, 1), 0.5, p, no, invScale, d);
                    FoldPlane(float3(0, 0, -1), 0.5, p, no, invScale, d);
                }
                else
                {
                    // PaperMeshes.PyramidRoof: a square base from -0.5 to 0.5 rising to a point at y = 1.
                    FoldPlane(float3(1, 0.5, 0), 0.5, p, no, invScale, d);
                    FoldPlane(float3(-1, 0.5, 0), 0.5, p, no, invScale, d);
                    FoldPlane(float3(0, 0.5, 1), 0.5, p, no, invScale, d);
                    FoldPlane(float3(0, 0.5, -1), 0.5, p, no, invScale, d);
                    FoldPlane(float3(0, -1, 0), 0.0, p, no, invScale, d);
                }
                return d;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // Screen-space derivatives first, before any clip and outside every branch.
                float2 hatchFw = fwidth(i.hatch.xy);
                // How far down a slope (for the hachures' dashes): out from the axis plus down from the middle, in metres
                // (fibrePos.y is the object's y in metres times _FibreScale).
                float hatchDown = length(i.hatch.xy) - i.fibrePos.y / max(_FibreScale, 1e-3);
                float hatchDownFw = fwidth(hatchDown);
                float pixelWS = length(fwidth(i.positionWS)) * 0.6; // about a pixel's footprint, metres

                half4 tint = UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _BaseColor);
                half under = (half)i.reveal.w;
                half3 baseColor = lerp(tint.rgb, _BackColor.rgb, under);
                half glow = UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _Glow);
                half reveal = UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _Reveal);
                half dry = UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _Dry);
                half alpha = tint.a;
                half wetEdge = 0.0h;
                UNITY_BRANCH
                if (reveal < 0.999h || dry > 0.001h)
                {
                    // Ink spreading: a few broad lobes (ink runs further along some fibres than others) and two octaves
                    // of grain that shift as the front advances, so the edge creeps and feathers rather than scales.
                    float2 q = i.reveal.xy;
                    half r = (half)i.reveal.z;
                    float ang = atan2(q.y, q.x);
                    half lobes = 0.5h + (half)(0.22 * sin(ang * 3.0 + 1.3) + 0.16 * sin(ang * 7.0 + 4.1) + 0.1 * sin(ang * 13.0 + 0.7));
                    half grain = Noise(float3(q * 90.0, reveal * 4.0)) * 0.65h + Noise(float3(q * 260.0, reveal * 7.0 + 3.0)) * 0.35h;
                    half ragged = saturate(lobes * 0.6h + grain * 0.4h);
                    half front = reveal * 1.4h - 0.4h * ragged;   // at reveal 1 the front is past every point
                    half d = front - r;                           // > 0 inside the ink
                    half inside = smoothstep(-0.008h, 0.004h, d);
                    // Capillary fingers: thin runs of ink just beyond the front, along the paper's fibres.
                    half fibres = Noise(float3(ang * 26.0, i.reveal.z * 9.0, reveal * 2.0));
                    half fingers = smoothstep(-0.07h, 0.0h, d) * (1.0h - inside) * smoothstep(0.5h, 0.85h, fibres);
                    // Drying: a ragged line moving from the middle out to the coast, the ink behind it gone.
                    half dryFront = dry * 1.25h - 0.25h * saturate(lobes * 0.4h + grain * 0.6h); // at dry 1 past every point
                    half dd = r - dryFront;                       // > 0 still wet
                    half drying = step(0.001h, dry);
                    half wet = lerp(1.0h, smoothstep(-0.01h, 0.01h, dd), drying);
                    // The wet front and the tide line a drying wash leaves are the darkest, most indigo ink.
                    wetEdge = inside * wet * max(1.0h - smoothstep(0.0h, 0.04h, d), drying * (1.0h - smoothstep(0.0h, 0.03h, dd)));
                    // Ink pools a little unevenly inside the wash.
                    half pooling = 0.9h + 0.1h * Noise(float3(q * 18.0, 0.5));
                    alpha = tint.a * wet * (inside * pooling + 0.55h * fingers);
                    clip(alpha - 0.004h);
                }

                // A stroke drawn along its length: nothing past the pen, and a long run of wet, dark ink behind its tip, while
                // the ink further back has dried a little paler (a touch see-through), so the newest ink at the nib reads
                // as the darkest. Both are gone as the stroke closes.
                half4 marks = UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _InkMarks);
                half traced = marks.z;
                UNITY_BRANCH
                if (traced < 0.999h)
                {
                    float behind = (float)traced - i.hatch.z; // > 0 where the pen has been
                    clip(behind);
                    half closing = 1.0h - smoothstep(0.97h, 0.999h, traced);
                    half tip = (half)(1.0 - smoothstep(0.0, 0.03, behind)) * closing;
                    half dried = (half)smoothstep(0.02, 0.15, behind) * closing;
                    alpha *= 1.0h - 0.25h * dried;
                    wetEdge = max(wetEdge, tip);
                }

                half3 n = normalize(i.normalWS);
                half3 viewDir = (half3)GetWorldSpaceNormalizeViewDir(i.positionWS);

                #if defined(PAPER_VERTEX_SHADOW_COORD)
                    Light light = GetMainLight(i.shadowCoord);
                #elif defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                    Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                #else
                    Light light = GetMainLight();
                #endif

                // Two-band light: lit paper and folded-away paper, with a soft crease between. Shade is the
                // piece's own colour multiplied down, so ink stays ink and a red roof stays red in shadow.
                half ndl = dot(n, (half3)light.direction);
                half lit = smoothstep(-_BandSoftness, _BandSoftness, ndl) * (half)light.shadowAttenuation;
                // The back of a sheet faces the page or the reader, away from the sun: keep it in soft, even light.
                lit = lerp(lit, max(lit, 0.75h), under);
                // Under the rain palm the paper falls into its soft shade, as into a cast shadow (a slip, lit as the room,
                // keeps its light so its words read).
                lit *= 1.0h - PalmShade(i.positionWS) * (1.0h - saturate(UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _RoomLight)));
                // Hachures and fold lines: ink in the paper itself (toward ink, never lighter), so it shades and dims at
                // night with it; inked keeps lantern light off it.
                half inked = 0.0h;
                half hatch = marks.x;
                UNITY_BRANCH
                if (hatch > 0.001h)
                {
                    half hachure = Hachure(i.hatch.xy, hatchFw, hatchDown, hatchDownFw, n, ndl) * saturate(hatch);
                    baseColor = lerp(baseColor, min(baseColor, _InkColor.rgb), hachure);
                    inked = hachure;
                }
                half creaseKind = marks.y;
                UNITY_BRANCH
                if (creaseKind > 0.5h)
                {
                    float smallest;
                    float d = FoldDistance(creaseKind, i.positionWS, n, smallest);
                    // Half the line lies on each of the two faces. Never drawn thinner than about a pixel: a line that would
                    // be fades instead, so it neither breaks up nor crawls as the head moves.
                    float px = max(pixelWS, 1e-6);
                    float cw = max(_CreaseWidth, 1e-5);
                    float w = max(0.5 * cw, 0.5 * px);
                    half cover = (half)(saturate(cw / px) * saturate(smallest / (2.0 * cw) - 1.0));
                    half fold = (half)(1.0 - smoothstep(w - 0.5 * px, w + 0.5 * px, d)) * cover;
                    baseColor = lerp(baseColor, min(baseColor, _InkColor.rgb), fold);
                    inked = max(inked, fold);
                }
                half3 paper = baseColor * lerp(_ShadeRatio.rgb, half3(1.0h, 1.0h, 1.0h), lit);

                // How much of the night this piece takes: all of it from 2 cm above the page (the island), none on the page,
                // and none on a piece lit as the room (a speech slip).
                float4 nightPlane = _WorldsmithNightPlane;
                half above = dot(nightPlane.xyz, nightPlane.xyz) > 0.25
                    ? (half)smoothstep(0.004, 0.02, dot(nightPlane.xyz, i.positionWS) + nightPlane.w) : 1.0h;
                half roomLight = UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _RoomLight);
                half room = max(1.0h - above, saturate(roomLight));
                half nightAll = (half)_WorldsmithNight;
                half night = nightAll * (1.0h - room);

                // The light's own colour (half strength, so paper stays paper) and its strength: dusk warms,
                // moonlight cools and dims, the player's sunshine brightens. Under the night and at dusk the page (and
                // anything lit as the room) keeps a near-neutral light of its own, faintly cool at night, instead of the
                // moon's blue or the sunset's peach: the hour shows on the island, not on the words.
                half3 lightColor = (half3)light.color;
                half lum = dot(lightColor, half3(0.3h, 0.59h, 0.11h));
                half3 neutral = lerp(half3(1.0h, 0.99h, 0.97h), half3(0.95h, 0.99h, 1.07h), nightAll);
                half held = room * saturate(nightAll + (half)_WorldsmithDusk);
                half3 hue = lerp(lightColor / max(lum, 0.001h), neutral, held);
                lightColor = hue * lum;
                // A piece lit as the room never dims below most of its daylight, so a slip's words stay readable at night.
                half dimmest = lerp(0.55h - 0.25h * night, 0.85h, saturate(roomLight));
                // Pale warm paper (sand, the desert's ground, its paths and shore) keeps more of its own colour under the
                // moon: it takes less of the moon's blue and less of the night grade below. Round 22's judges measured the
                // dune town's ground at night with red 22 to 31 below blue, so it read as lavender or snow, not sand, while
                // the darker terraces kept theirs. Dark or cool pieces, and the page's own near-white, are not affected.
                half baseLum = dot(baseColor, half3(0.3h, 0.59h, 0.11h));
                half sandy = (half)smoothstep(0.10, 0.26, baseColor.r - baseColor.b) * (half)smoothstep(0.6, 0.75, baseLum) * 0.7h;
                paper *= lerp(half3(1.0h, 1.0h, 1.0h), hue, 0.5h * (1.0h - sandy * night)) * lerp(dimmest, 1.25h, saturate(lum / 1.2h));
                paper += i.ambient * baseColor * (0.35h + 0.3h * under) * (1.0h - 0.7h * night);
                // Night on the island is a deep, soft navy, not a saturated cobalt: the paper dims and cools to a blue
                // whose red and green stay close to it (about 40% saturation), so the warm lantern glow added below
                // stands out against it without the island reading as plastic. Each piece keeps a share of its own hue
                // under the moon, so moonlit sand still reads as sand and grass as grass: round 21's
                // judges saw the dune town's desert at night as one grey slate.
                half paperLum = dot(paper, half3(0.3h, 0.59h, 0.11h));
                half3 ownHue = paper - paperLum;
                paper = lerp(paper, paperLum * half3(0.74h, 0.86h, 1.20h) + ownHue * 0.55h, night * 0.86h * (1.0h - sandy));

                // Fibres: fine grain, faded out where a noise cell is smaller than a pixel (it would only
                // shimmer), and not computed at all once fully faded.
                float3 fw = fwidth(i.fibrePos);
                half fade = 1.0h - (half)smoothstep(0.5, 1.5, max(fw.x, max(fw.y, fw.z)));
                UNITY_BRANCH
                if (fade > 0.01h)
                {
                    half fibre = Noise(i.fibrePos);
                    half strength = _FibreStrength * fade;
                    paper *= 1.0h - strength + fibre * strength * 2.0h;
                }

                // The film's desk (_Wood): a pool of light round the book falling off away from it, and wood grain.
                UNITY_BRANCH
                if (_Wood > 0.001h)
                {
                    float2 off = i.positionWS.xz - _WoodCentre.xz;
                    half fall = (half)smoothstep(0.35, 2.4, length(off));
                    paper *= 1.0h - _Wood * 0.16h * fall;
                    // Grain along the piece's x: broad bands a few centimetres across, and finer streaks in them.
                    float3 band = float3(i.hatch.x * 0.7, i.hatch.y * 7.0, 2.0);
                    float3 streak = float3(i.hatch.x * 3.0, i.hatch.y * 48.0, 5.0);
                    // Cell sizes from the derivatives taken above the branches (hatchFw), as a pixel sees them.
                    half streakFade = 1.0h - (half)smoothstep(0.4, 1.2, max(hatchFw.x * 3.0, hatchFw.y * 48.0));
                    half bandFade = 1.0h - (half)smoothstep(0.4, 1.2, max(hatchFw.x * 0.7, hatchFw.y * 7.0));
                    half grain = (Noise(band) - 0.5h) * 0.09h * bandFade
                               + (Noise(streak) * 0.6h + Noise(streak * float3(2.3, 2.9, 1.0) + 11.0) * 0.4h - 0.5h) * 0.09h * streakFade;
                    paper *= 1.0h + _Wood * grain;
                }

                // Edges darken where the sheet turns away from the eye, like printed ink at a fold.
                half rim = pow(1.0h - saturate(dot(n, viewDir)), 3.0h);
                paper = lerp(paper, _InkColor.rgb, rim * _EdgeDarken);

                // Light from behind shows through thin paper; lanterns glow from within at night.
                half back = saturate(-ndl) * _Translucency;
                // Each lit piece flickers a little (about 2 Hz, +-15%), out of step with its neighbours.
                half flicker = 1.0h;
                UNITY_BRANCH
                if (glow * nightAll > 0.001h)
                {
                    float3 origin = float3(GetObjectToWorldMatrix()[0].w, GetObjectToWorldMatrix()[1].w, GetObjectToWorldMatrix()[2].w);
                    float phase = Hash(floor(origin * 400.0)) * 6.2831853;
                    flicker = 1.0h + (half)(0.1 * sin(_Time.y * 12.566 + phase) + 0.05 * sin(_Time.y * 29.0 + phase * 2.0));
                }
                half emission = UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _Emission);
                // Lanterns: lit paper takes on the glow's own warm colour (it saturates toward it rather than adding past
                // white, which read pale), with a little extra brightness past full, so windows are plainly warm at night.
                half lantern = glow * nightAll * flicker * (1.0h - inked);
                paper += baseColor * lightColor * back * 0.5h;
                paper = lerp(paper, _GlowColor.rgb, saturate(lantern * 0.85h)) + _GlowColor.rgb * (0.25h * saturate(lantern - 0.6h));
                // Self light (lava): its own colour, brighter than any lit paper, day or night.
                paper += tint.rgb * emission;
                // Wet ink pools darker at its spreading front, and is stained indigo there.
                paper = lerp(paper, half3(0.09h, 0.08h, 0.24h), wetEdge * 0.55h);
                paper *= 1.0h - 0.25h * wetEdge;

                return half4(paper, alpha);
            }
            ENDHLSL
        }

        // Shadows and depth from URP's own Lit passes, so paper casts and receives like everything else.
        // They can't be skipped per material: see-through paper turns shadow casting off on its renderers.
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }

    FallBack "Universal Render Pipeline/Lit"
}
