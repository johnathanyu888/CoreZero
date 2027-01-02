// The reactor's column, marched through as a volume: a white-gold thread, and round it a sheath of plasma in the live reactor
// colour that winds upwards. The containment arcs outside it are drawn by DefenseView.
Shader "CoreZero/Plasma"
{
    Properties { _Half ("Half height", Float) = 1.7 }
    SubShader
    {
        Tags { "Queue" = "Transparent-10" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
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
                float _Half;
            CBUFFER_END
            float4 _CoreColor; // set globally from reactor health
            float _CorePulse, _Quest;

            struct Attributes { float4 position : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 local : TEXCOORD0; float3 eye : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.local = i.position.xyz;
                o.eye = TransformWorldToObject(GetCameraPositionWS());
                o.position = TransformObjectToHClip(i.position.xyz);
                return o;
            }

            float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float Noise(float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + 1.0), f.x), f.y), f.z);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 way = normalize(i.local - i.eye), p = i.local;
                // Only through the inner cylinder that holds any plasma, so that few steps are enough.
                float across = max(dot(way.xz, way.xz), 1e-4), b = dot(p.xz, way.xz), inside = b * b - across * (dot(p.xz, p.xz) - 0.95);
                if (inside <= 0.0) return 0;
                float enter = max((-b - sqrt(inside)) / across, 0.0), leave = (-b + sqrt(inside)) / across;
                leave = min(leave, (_Half * sign(way.y) - p.y) / (abs(way.y) < 1e-4 ? 1e-4 : way.y));
                int steps = _Quest > 0.5 ? 9 : 16;
                float stride = max(leave - enter, 0.0) / steps;
                // A random start hides the steps, but less of it on Quest: grain differs between the eyes.
                p += way * (enter + stride * lerp(0.5, frac(sin(dot(i.position.xy, float2(12.9898, 78.233))) * 43758.5), _Quest > 0.5 ? 0.15 : 0.8));
                float thread = 0.0, sheath = 0.0;
                [loop] for (int k = 0; k < steps; k++)
                {
                    float h = p.y / _Half;
                    float2 q = p.xz / (0.72 + 0.42 * h * h); // pinched at the waist by the magnets
                    float r = length(q);
                    q += 0.05 * float2(sin(p.y * 5.0 - _Time.y * 8.0), cos(p.y * 4.3 - _Time.y * 7.0)) * (1.0 - h * h); // it wavers
                    thread += exp(-dot(q, q) * 95.0);
                    float s, co;
                    sincos(p.y * 1.9 - _Time.y * 1.7, s, co);
                    float2 wound = float2(q.x * co - q.y * s, q.x * s + q.y * co);
                    float body = Noise(float3(wound * 2.6, p.y * 1.1 - _Time.y * 2.1)) * 0.65 + Noise(float3(wound * 6.0, p.y * 2.6 - _Time.y * 3.4)) * 0.35;
                    float shell = (r - 0.52) / 0.24;
                    float vein = smoothstep(0.44, 0.74, body);
                    sheath += (vein * vein * 1.6 + 0.06) * exp(-shell * shell);
                    p += way * stride;
                }
                float ends = smoothstep(1.0, 0.88, abs(i.local.y) / _Half);
                float3 gold = lerp(_CoreColor.rgb, float3(1.0, 0.86, 0.58), 0.75);
                float3 light = gold * thread * stride * 9.0 + (_CoreColor.rgb * 7.5 + gold * 1.2 * min(sheath * stride, 1.0)) * sheath * stride;
                return half4(light * ends * _CorePulse, 1);
            }
            ENDHLSL
        }
    }
}
