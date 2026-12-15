// Folio particles: paper scraps, ink rings, rain streaks, ash and fireflies. Unlit, coloured per particle
// (vertex colour times _BaseColor), alpha-blended with coverage left in the framebuffer's alpha like the
// see-through paper, so it reads over passthrough. _Round turns a billboard's square into a soft dot (from the
// particle UVs); mesh particles (scraps, rings) leave it at 0 and need no UVs. Everything but light cools toward
// ink-blue at night (_NightTint 1); fireflies keep their own colour (_NightTint 0).
// No textures, no lighting, no depth write: about as cheap as a particle can be on a mobile GPU.
Shader "Worldsmith/PaperParticle"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Round ("Soft round dot (billboards)", Float) = 0
        _NightTint ("Cool at night", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Round;
                half _NightTint;
            CBUFFER_END

            // Set by DayCycleView: 0 by day, 1 at night.
            float _WorldsmithNight;

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color * _BaseColor;
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 c = i.color;
                // A soft dot: full in the middle, gone at the edge of the quad.
                half2 d = (half2)(i.uv * 2.0 - 1.0);
                half dot01 = saturate((1.0h - dot(d, d)) * 2.0h);
                c.a *= lerp(1.0h, dot01, saturate(_Round));
                half night = (half)_WorldsmithNight * _NightTint;
                c.rgb *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.45h, 0.55h, 0.95h), night * 0.65h);
                return c;
            }
            ENDHLSL
        }
    }
}
