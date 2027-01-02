// A splinter of ice: you see through it, its cut faces flash, its edges hold the light. Drawn as light over a slight darkening.
Shader "CoreZero/Ice"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Damage; // here: how far it has faded
            CBUFFER_END
            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float3 local : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world = TransformObjectToWorld(i.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.local = i.position.xyz;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 v = normalize(GetWorldSpaceViewDir(i.world)), n = normalize(i.normal), l = GetMainLight().direction;
                float rim = pow(1.0 - saturate(dot(n, v)), 2.2);
                float flash = pow(saturate(dot(reflect(-v, n), l)), 24.0) * 3.0 + pow(saturate(dot(reflect(-v, n), normalize(float3(-0.3, 0.9, 0.3)))), 12.0) * 0.8;
                float vein = 0.5 + 0.5 * sin(i.local.z * 21.0 + i.local.x * 34.0 + sin(i.local.y * 27.0) * 2.0);
                float3 body = lerp(float3(0.03, 0.16, 0.26), float3(0.20, 0.55, 0.75), vein * vein * 0.6);
                float stay = 1.0 - _Damage;
                return half4((body * 0.55 + float3(0.45, 0.85, 1.0) * rim * 1.3 + flash) * stay, (0.38 + 0.4 * rim) * stay);
            }
            ENDHLSL
        }
    }
}
