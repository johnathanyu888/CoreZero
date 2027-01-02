// One layer of the energy blade: brightest where the surface faces you, gone at its outline, so a capsule reads as
// a volume of light. The core and the shell are the same shader with different colours and falloff.
Shader "CoreZero/Blade"
{
    Properties { [HDR] _BaseColor ("Light", Color) = (1,1,1,1) _Falloff ("Falloff", Float) = 2 }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One One
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Falloff;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world = TransformObjectToWorld(i.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(i.normal);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float facing = saturate(dot(normalize(i.normal), normalize(GetWorldSpaceViewDir(i.world))));
                float flicker = 0.95 + 0.05 * sin(_Time.y * 53.0);
                return half4(_BaseColor.rgb * pow(facing, _Falloff) * flicker, 1);
            }
            ENDHLSL
        }
    }
}
