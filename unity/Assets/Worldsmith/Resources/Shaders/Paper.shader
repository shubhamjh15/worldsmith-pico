// Folio paper: everything in Worldsmith is made of it. Warm paper with fibre grain, a soft two-band
// light (folded paper has crisp light and shade, not plastic gradients), edges that darken where
// the paper turns away, and light that glows through thin paper when it is lit from behind (night
// lanterns). URP, single-pass instanced stereo for PICO.
// Every piece of the world is tinted per renderer (a MaterialPropertyBlock), which the SRP Batcher can't
// take. So the tint and the lantern glow are per-instance properties instead: pieces that share a mesh
// draw together through GPU instancing, and a village of a few hundred paper cubes costs a handful of
// draw calls per eye rather than one each.
Shader "Worldsmith/Paper"
{
    Properties
    {
        _BaseColor ("Paper", Color) = (0.949, 0.922, 0.867, 1)
        _ShadeColor ("Shade", Color) = (0.851, 0.804, 0.706, 1)
        _InkColor ("Ink (edges)", Color) = (0.122, 0.106, 0.141, 1)
        _FibreScale ("Fibre scale (per metre)", Float) = 420
        _FibreStrength ("Fibre strength", Range(0, 0.2)) = 0.06
        _BandSoftness ("Light band softness", Range(0.01, 0.5)) = 0.12
        _EdgeDarken ("Edge darkening", Range(0, 1)) = 0.35
        _Translucency ("Light through paper", Range(0, 1)) = 0.35
        _GlowColor ("Lantern glow", Color) = (1, 0.784, 0.439, 1)
        _Glow ("Glow", Range(0, 2)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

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
                return o;
            }

            // Cheap value noise; two octaves stretched along one axis read as paper fibres.
            float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float Noise(float3 x)
            {
                float3 i = floor(x); float3 f = frac(x); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1,0,0)), f.x), lerp(Hash(i + float3(0,1,0)), Hash(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0,0,1)), Hash(i + float3(1,0,1)), f.x), lerp(Hash(i + float3(0,1,1)), Hash(i + float3(1,1,1)), f.x), f.y), f.z);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                half3 baseColor = UNITY_ACCESS_INSTANCED_PROP(PaperPerInstance, _BaseColor).rgb;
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
                paper += SampleSH(n) * baseColor * 0.35h;

                // Fibres: fine grain stretched along the world x axis, so every sheet has texture.
                float3 fp = i.positionWS * _FibreScale;
                half fibre = Noise(fp * float3(0.25, 1.0, 1.0)) * 0.65 + Noise(fp * 2.3) * 0.35;
                paper *= 1.0h - _FibreStrength + fibre * _FibreStrength * 2.0h;

                // Edges darken where the sheet turns away from the eye, like printed ink at a fold.
                half rim = pow(1.0h - saturate(dot(n, viewDir)), 3.0h);
                paper = lerp(paper, _InkColor.rgb, rim * _EdgeDarken);

                // Light from behind shows through thin paper; lanterns glow from within at night.
                half back = saturate(-ndl) * _Translucency;
                paper += baseColor * light.color * back * 0.5h + _GlowColor.rgb * (glow * _WorldsmithNight);

                half4 col = half4(paper, 1.0h);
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
