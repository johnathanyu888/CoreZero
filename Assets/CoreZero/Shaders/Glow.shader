// Additive light for tracers, arcs, holograms and sparks.
Shader "CoreZero/Glow"
{
    Properties { [HDR] _BaseColor ("Colour", Color) = (1,1,1,1)
                 _Round ("Round particle falloff", Float) = 0
                 _MainTex ("Shape", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Round;
                float4 _Tint; // recolours it, as in Hull.shader
                float _Highlight;
            CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float _Quest;

            struct Attributes { float4 position : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = TransformObjectToHClip(input.position.xyz);
                o.color = input.color * _BaseColor;
                if (_Tint.a > 0.0) o.color.rgb = _Tint.rgb * 1.6;
                o.color.rgb *= 1.0 + 1.5 * _Highlight;
                o.uv = input.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float soft = saturate(1.0 - length(i.uv - 0.5) * 2.0);
                i.color.a *= lerp(1.0, soft * soft * 1.6, _Round);
                i.color.g *= lerp(1.0, 0.7 / (0.7 + i.color.b), saturate(1.0 - 4.0 * i.color.r / max(i.color.b, 1e-3)) * (1.0 - _Quest)); // as in Hull: keeps cyan from going mint under ACES
                i.color.rgb *= SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb;
                return i.color;
            }
            ENDHLSL
        }
    }
}
