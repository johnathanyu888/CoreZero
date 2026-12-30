// Additive light for tracers, arcs, holograms and sparks.
Shader "CoreZero/Glow"
{
    Properties { [HDR] _BaseColor ("Colour", Color) = (1,1,1,1)
                 _Round ("Round particle falloff", Float) = 0 }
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
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = TransformObjectToHClip(input.position.xyz);
                o.color = input.color * _BaseColor;
                o.uv = input.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float soft = saturate(1.0 - length(i.uv - 0.5) * 2.0);
                i.color.a *= lerp(1.0, soft * soft * 1.6, _Round);
                return i.color;
            }
            ENDHLSL
        }
    }
}
