// A laser as light rather than ribbon: white-hot thread, a sheath of plasma that streams along it, wide soft halo. Drawn on camera-facing
// lines (uv.y runs across), added to the scene so it never hides what is behind it.
Shader "CoreZero/Beam"
{
    Properties { _Hot ("Core strength", Float) = 7 _Halo ("Halo strength", Float) = 1.1 _Core ("Core share of width", Range(0, 1)) = 0.1 }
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
                float _Hot, _Halo, _Core;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float Noise(float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + 1.0), f.x), f.y), f.z);
            }

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world = TransformObjectToWorld(i.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.color = i.color; o.uv = i.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float off = abs(i.uv.y - 0.5) * 2.0;
                // Never thinner than a pixel, so far beams do not sparkle.
                float thread = max(_Core, fwidth(i.uv.y) * 2.0);
                float core = exp(-off * off / (thread * thread)) * _Core / thread;
                float stream = Noise(i.world * 2.3 + float3(0.0, 0.0, _Time.y * 19.0)) * 0.6 + Noise(i.world * 6.1 - _Time.y * 13.0) * 0.4;
                float halo = pow(saturate(1.0 - off), 3.0) * (0.55 + 0.9 * stream);
                core *= 0.8 + 0.4 * stream;
                float3 hot = lerp(i.color.rgb, 1.0, 0.7 * _Core / thread); // far away only its colour is left
                return half4((hot * core * _Hot + i.color.rgb * halo * _Halo) * i.color.a, 1);
            }
            ENDHLSL
        }
    }
}
