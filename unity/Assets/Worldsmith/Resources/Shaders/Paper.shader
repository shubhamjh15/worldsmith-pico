// Folio paper: everything in Worldsmith is made of it. Warm paper with fibre grain, a soft two-band
// light (folded paper has crisp light and shade, not plastic gradients), edges that darken where
// the paper turns away, and light that glows through thin paper when it is lit from behind (night
// lanterns). URP, single-pass instanced stereo for PICO.
// Every piece of the world is tinted per renderer (a MaterialPropertyBlock), which the SRP Batcher can't
// take. So the tint and the lantern glow are per-instance properties instead: pieces that share a mesh
// draw together through GPU instancing, and a village of a few hundred paper cubes costs a handful of
// draw calls per eye rather than one each.
// Mobile (Adreno): ambient light (SH) is evaluated per vertex, and the fibre is one octave of value
// noise sampled in object space (scaled to metres), so the grain stays glued to each sheet as it moves.
// A material can switch to a see-through mode with _SrcBlend/_DstBlend/_ZWrite (alpha is the tint's
// alpha); the default is opaque, and every opaque tint has alpha 1.
Shader "Worldsmith/Paper"
{
    Properties
    {
        _BaseColor ("Paper", Color) = (0.949, 0.922, 0.867, 1)
        _ShadeColor ("Shade", Color) = (0.851, 0.804, 0.706, 1)
        _InkColor ("Ink (edges)", Color) = (0.122, 0.106, 0.141, 1)
        _FibreScale ("Fibre scale (per metre)", Float) = 180
        _FibreStrength ("Fibre strength", Range(0, 0.2)) = 0.06
        _BandSoftness ("Light band softness", Range(0.01, 0.5)) = 0.12
        _EdgeDarken ("Edge darkening", Range(0, 1)) = 0.35
        _Translucency ("Light through paper", Range(0, 1)) = 0.35
        _GlowColor ("Lantern glow", Color) = (1, 0.784, 0.439, 1)
        _Glow ("Glow", Range(0, 2)) = 0
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            UNITY_INSTANCING_BUFFER_START(PaperPerInstance)
                UNITY_DEFINE_INSTANCED_PROP(half4, _BaseColor)
                UNITY_DEFINE_INSTANCED_PROP(half, _Glow)
            UNITY_INSTANCING_BUFFER_END(PaperPerInstance)

            CBUFFER_START(UnityPerMaterial)
                half4 _ShadeColor;
                half4 _InkColor;
                float _FibreScale;
                half _FibreStrength;
                half _BandSoftness;
                half _EdgeDarken;
                half _Translucency;
                half4 _GlowColor;
            CBUFFER_END

            // Set once per frame by DayCycleView: 0 by day, 1 at night. Only lanterns (_Glow > 0) light up.
            float _WorldsmithNight;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
                float3 fibrePos : TEXCOORD3; // object space, in metres times _FibreScale
                half3 ambient : TEXCOORD4;   // SH, per vertex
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
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                // Object space keeps the grain on the sheet; multiplying by the object's scale keeps it at
                // the same size on a stretched unit cube as on a small one.
                float4x4 m = GetObjectToWorldMatrix();
                float3 scaleOS = float3(length(float3(m[0].x, m[1].x, m[2].x)),
                                        length(float3(m[0].y, m[1].y, m[2].y)),
                                        length(float3(m[0].z, m[1].z, m[2].z)));
                o.fibrePos = v.positionOS.xyz * scaleOS * _FibreScale;
                o.ambient = SampleSH(normalize(o.normalWS));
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

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                half4 tint = UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _BaseColor);
                half3 baseColor = tint.rgb;
                half glow = UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _Glow);

                float3 n = normalize(i.normalWS);
                float3 viewDir = GetWorldSpaceNormalizeViewDir(i.positionWS);

                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE) || defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                #else
                    Light light = GetMainLight();
                #endif

                // Two-band light: lit paper and folded-away paper, with a soft crease between.
                half ndl = dot(n, light.direction);
                half lit = smoothstep(-_BandSoftness, _BandSoftness, ndl) * light.shadowAttenuation;
                half3 paper = lerp(_ShadeColor.rgb, baseColor, lit);
                paper *= lerp(0.55h, 1.0h, saturate(light.color.r * 0.3 + light.color.g * 0.59 + light.color.b * 0.11));
                paper += i.ambient * baseColor * 0.35h;

                // Fibres: fine grain stretched along the sheet's own x axis, so every sheet has texture.
                half fibre = Noise(i.fibrePos * float3(0.3, 1.0, 1.0));
                paper *= 1.0h - _FibreStrength + fibre * _FibreStrength * 2.0h;

                // Edges darken where the sheet turns away from the eye, like printed ink at a fold.
                half rim = pow(1.0h - saturate(dot(n, viewDir)), 3.0h);
                paper = lerp(paper, _InkColor.rgb, rim * _EdgeDarken);

                // Light from behind shows through thin paper; lanterns glow from within at night.
                half back = saturate(-ndl) * _Translucency;
                paper += baseColor * light.color * back * 0.5h + _GlowColor.rgb * (glow * _WorldsmithNight);

                half4 col = half4(paper, tint.a);
                col.rgb = MixFog(col.rgb, i.fogFactor);
                return col;
            }
            ENDHLSL
        }

        // Shadows and depth from URP's own Lit passes, so paper casts and receives like everything else.
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }

    FallBack "Universal Render Pipeline/Lit"
}
