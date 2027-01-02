// The suit's cloth on the forearm: dark ballistic weave, lit simply, that thins to nothing past the elbow, so no arm ever ends.
Shader "CoreZero/Sleeve"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _Dark;
            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float2 uv : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world = TransformObjectToWorld(i.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.uv = i.uv;
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normal) * (front ? 1.0 : -1.0), v = normalize(GetWorldSpaceViewDir(i.world));
                float2 thread = i.uv * float2(150.0, 220.0);
                float fine = saturate(1.0 - max(fwidth(thread.x), fwidth(thread.y)) * 1.5); // no shimmer once it is too small to see
                float weave = lerp(0.5, 0.5 + 0.5 * sin(thread.x * 6.2832) * sin(thread.y * 6.2832), fine);
                float3 cloth = float3(0.030, 0.034, 0.040) * (0.7 + 0.6 * weave);
                float3 light = float3(0.62, 0.8, 1.0) * (0.45 + 0.95 * saturate(n.y * 0.8 + 0.3)) + float3(1.0, 0.6, 0.32) * 0.8 * saturate(dot(n, normalize(float3(-0.57, 0.24, 0.785))));
                float rim = pow(1.0 - saturate(dot(n, v)), 3.0);
                float3 colour = (cloth * light * 1.6 + rim * 0.035 * light) * (1.0 - 0.7 * _Dark);
                return half4(colour, 1.0 - smoothstep(0.82, 1.0, i.uv.y));
            }
            ENDHLSL
        }
    }
}
