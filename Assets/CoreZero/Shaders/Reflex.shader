// A reflex sight's reticle: a ring and a dot that seem to hang far down the barrel. Drawn from the angle each eye looks through
// the glass at, so it stays on the line of fire wherever the head is, and is right for both eyes.
Shader "CoreZero/Reflex"
{
    Properties { [HDR] _Colour ("Light", Color) = (0.1, 2.2, 3, 1) }
    SubShader
    {
        Tags { "Queue" = "Transparent+1200" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Colour;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float2 uv : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world = TransformObjectToWorld(i.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.uv = i.uv * 2.0 - 1.0;
                return o;
            }

            float Stroke(float d, float half_) { float w = max(fwidth(d), 1e-5); return saturate((half_ - abs(d)) / w + 0.5); }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 look = normalize(i.world - GetCameraPositionWS());
                float3 along = normalize(TransformObjectToWorldDir(float3(0, 0, 1)));
                float3 right = normalize(TransformObjectToWorldDir(float3(1, 0, 0))), up = normalize(TransformObjectToWorldDir(float3(0, 1, 0)));
                float2 off = float2(dot(look, right), dot(look, up)); // radians off the barrel's line
                float r = length(off);
                float ticks = Stroke(min(abs(off.x), abs(off.y)), 0.0006) * step(0.018, r) * step(r, 0.026);
                float mark = Stroke(r - 0.018, 0.0009) + Stroke(r, 0.0016) + ticks;
                float rim = length(i.uv);
                float glass = smoothstep(1.0, 0.92, rim), edge = smoothstep(0.80, 0.97, rim) * glass;
                return half4(_Colour.rgb * (mark * glass * step(0.0, dot(look, along)) + edge * 0.10 + glass * 0.012), 1);
            }
            ENDHLSL
        }
    }
}
