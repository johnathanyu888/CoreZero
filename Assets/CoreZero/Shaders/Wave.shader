// The blade's wave: a crescent sheet of plasma. uv.x runs from horn to horn, uv.y from the cutting edge (0) back to where it frays (1).
Shader "CoreZero/Wave"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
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
                float4 _Tint;
                float _Damage;
            CBUFFER_END
            struct Attributes { float4 position : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = TransformObjectToHClip(i.position.xyz);
                o.uv = i.uv;
                return o;
            }
            float Hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1.0), f.x), f.y);
            }
            half4 frag(Varyings i) : SV_Target
            {
                float ends = saturate(1.0 - pow(abs(i.uv.x * 2.0 - 1.0), 4.0));
                float fine = max(fwidth(i.uv.y), 0.002);
                float flow = Noise(float2(i.uv.x * 90.0, i.uv.y * 1.6 - _Time.y * 9.0)) * 0.6 + Noise(float2(i.uv.x * 210.0, i.uv.y * 2.4 - _Time.y * 15.0)) * 0.4; // drawn out along the cut
                float razor = exp(-pow(i.uv.y / max(0.020, fine * 1.5), 2.0)), halo = exp(-i.uv.y * 16.0);
                float tail = pow(saturate(1.0 - i.uv.y), 3.2) * lerp(0.25, 1.0, smoothstep(0.3, 0.8, flow));
                float3 colour = float3(1.0, 1.0, 1.0) * razor * 16.0 + float3(0.10, 0.75, 1.6) * halo * 4.5 + float3(0.01, 0.34, 1.0) * tail * 3.2;
                return half4(colour * ends * (1.0 - _Damage), 1);
            }
            ENDHLSL
        }
    }
}
