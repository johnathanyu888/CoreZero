// A shell of force running outward: clear in the middle, bright at its rim, a broken web of hexagons and crawling arcs across it,
// and (PC) the bay bent behind it. _Age runs 0 to 1. _Web 0 leaves the plain ripple.
Shader "CoreZero/Pulse"
{
    Properties { _Web ("Hexagons across", Float) = 9 _Bend ("How far it bends what is behind", Float) = 0.03 }
    SubShader
    {
        Tags { "Queue" = "Transparent+10" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Web, _Bend, _Age;
            CBUFFER_END
            float _Quest;
            float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float Noise(float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + 1.0), f.x), f.y), f.z);
            }
            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float3 local : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // An electric front is torn, not round.
                float torn = _Web > 0.0 ? 1.0 + 0.16 * (Noise(normalize(i.position.xyz) * 4.5 + _Time.y * 6.0) - 0.6) : 1.0;
                o.world = TransformObjectToWorld(i.position.xyz * torn);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.local = normalize(i.position.xyz);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 v = normalize(GetWorldSpaceViewDir(i.world)), n = normalize(i.normal);
                float facing = abs(dot(n, v)), life = saturate(1.0 - _Age);
                // Everything dies away before the silhouette: a shell must never read as a ball with an edge.
                float soft = smoothstep(0.05, 0.62, facing), rim = soft * pow(1.0 - facing, 2.0);
                if (_Web > 0.0) soft *= smoothstep(0.25, 0.7, Noise(i.local * 3.1 + _Time.y * 1.3) + 0.6 * facing); // and in tatters, not all round at once
                float light = rim * (_Web > 0.0 ? 0.06 : 0.22);
                if (_Web > 0.0)
                {
                    float3 q = i.local * _Web, drift = float3(0.0, _Time.y * 1.9, _Time.y * 1.1);
                    float warp = Noise(q * 2.3 - drift * 2.0);
                    float a = abs(Noise(q * 1.6 + warp * 1.5 + drift) - 0.5), b = abs(Noise(q * 3.7 - warp * 1.3 - drift * 1.7) - 0.5); // ridges: where noise crosses its middle
                    float fine = max(fwidth(a), 0.004), finer = max(fwidth(b), 0.006);
                    float gate = smoothstep(0.42, 0.72, Noise(q * 1.1 + floor(_Time.y * 22.0) * 3.7)); // only some of it strikes at any instant
                    float arcs = (smoothstep(0.012 + fine, 0.0, a) * 1.9 + smoothstep(0.014 + finer, 0.0, b) * 0.8 + 0.10 * exp(-a * 26.0)) * (0.16 + gate);
                    light += arcs * soft * (0.30 + 0.9 * (1.0 - facing));
                }
                light *= life * life;
                float3 colour = _Tint.rgb * light + light * light * 0.12;
                float cover = 0.0;
                #if defined(SHADER_API_DESKTOP)
                if (_Quest < 0.5 && _Bend > 0.0)
                {
                    float2 uv = i.position.xy / _ScaledScreenParams.xy;
                    float3 side = TransformWorldToViewDir(n);
                    float bend = _Bend * life * soft * (1.0 - facing) * 1.6;
                    cover = saturate(bend * 90.0);
                    colour += SampleSceneColor(uv - side.xy * bend) * cover;
                }
                #endif
                return half4(colour, cover);
            }
            ENDHLSL
        }
    }
}
