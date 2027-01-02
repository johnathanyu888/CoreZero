// Light held in a surface: the nanoshield's field (soft hexagons, glowing edge, slow pulse), the reactor's glass, and the
// shafts under the ceiling lights. Added to the scene; object space, so it needs no texture coordinates.
Shader "CoreZero/Barrier"
{
    Properties
    {
        [HDR] _Colour ("Light", Color) = (0.05, 0.75, 1.4, 1)
        _Fill ("Even glow", Float) = 0.04
        _Fresnel ("Glow at the outline", Float) = 0.8
        _Hex ("Hexagons per metre, 0 = none", Float) = 0
        _Edge ("Half size of the glowing edge, 0 = none", Float) = 0
        _Shaft ("Length of a light shaft, 0 = a pane", Float) = 0
        _Dome ("1 = a visor curved round a drone", Float) = 0
    }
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
                float4 _Colour, _Tint; // _Tint and _Damage as in Hull.shader
                float _Fill, _Fresnel, _Hex, _Edge, _Shaft, _Damage, _Dome;
            CBUFFER_END
            float _Dark;

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float3 local : TEXCOORD2; float flat : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.local = i.position.xyz;
                o.world = TransformObjectToWorld(i.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.flat = step(0.7, abs(i.normal.z));
                return o;
            }

            // Distance from a cell's middle to its border, 0 to 1.
            float Hexagon(float2 p)
            {
                const float2 s = float2(1.0, 1.7320508);
                float2 a = p - s * floor(p / s + 0.5), b = p - s * (floor((p - 0.5 * s) / s + 0.5) + 0.5);
                float2 c = abs(dot(a, a) < dot(b, b) ? a : b);
                return max(c.x, dot(c, s * 0.5)) * 2.0;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float facing = abs(dot(normalize(i.normal), normalize(GetWorldSpaceViewDir(i.world))));
                float3 tone = _Tint.a > 0.0 ? _Tint.rgb : _Colour.rgb;
                float light;
                if (_Shaft > 0.0)
                {
                    float down = saturate(-i.local.y / _Shaft);
                    light = pow(facing, 2.5) * (1.0 - down) * (1.0 - down) * smoothstep(0.0, 0.04, down) * (1.0 - _Dark);
                }
                else if (_Dome > 0.0)
                {
                    // A drone's own shield: a visor of hexagons curved round it, clear in the middle and bright where it turns away from you.
                    float2 on = float2(atan2(i.local.x, i.local.z), asin(clamp(i.local.y, -1.0, 1.0))), q = abs(on) / float2(0.96, 0.54);
                    float out_ = max(max(q.x, q.y), (q.x + q.y) * 0.68);
                    float border = Hexagon(on * _Hex), fine = max(fwidth(border), 0.02), wave = 0.35 + 0.65 * pow(0.5 + 0.5 * sin(out_ * 6.0 - _Time.y * 3.5), 2.0);
                    light = _Fill + _Fresnel * pow(1.0 - facing, 2.0) + 0.40 * smoothstep(0.90 - fine, 0.985, border) * wave * (0.15 + 0.85 * out_ * out_);
                    light += 0.55 * exp(-pow((out_ - 0.965) / 0.014, 2.0)) + 0.14 * pow(out_, 6.0);
                    light *= 1.0 - smoothstep(0.985, 1.0, out_);
                    light *= 1.0 - 0.75 * _Damage * step(0.55, frac(sin(floor(_Time.y * 13.0)) * 43758.5));
                }
                else
                {
                    light = _Fill + _Fresnel * pow(1.0 - facing, 3.0);
                    if (_Hex > 0.0)
                    {
                        float border = Hexagon(i.local.xy * _Hex), soft = max(fwidth(border), 0.02);
                        float across = length(i.local.xy);
                        float wave = 0.35 + 0.65 * pow(0.5 + 0.5 * sin(across * 2.2 - _Time.y * 1.8), 3.0);
                        light += i.flat * (0.30 * smoothstep(0.93 - soft, 0.985, border) + 0.05 * smoothstep(0.35, 1.0, border)) * wave;
                    }
                    if (_Edge > 0.0)
                    {
                        // A rounded outline with no frame: the light gathers just inside it and dies away across it.
                        float2 q = abs(i.local.xy) / _Edge;
                        float edge = pow(pow(q.x, 5.0) + pow(q.y, 5.0), 0.2);
                        light += (0.75 * smoothstep(0.80, 0.955, edge) + 0.10 * pow(saturate(edge), 3.0)) * (0.85 + 0.15 * sin(_Time.y * 2.4));
                        float thrown = length(i.local.xy - float2(0.0, -_Edge)); // from the projector at its foot
                        light += 0.55 * exp(-thrown * 2.4) * (0.8 + 0.2 * sin(thrown * 14.0 - _Time.y * 9.0));
                        light *= 1.0 - smoothstep(0.93, 1.03, edge);
                    }
                    light *= 1.0 - 0.75 * _Damage * step(0.55, frac(sin(floor(_Time.y * 13.0)) * 43758.5)); // a failing field gutters
                }
                return half4(tone * light * lerp(0.35, 1.0, saturate(1.0 - length(GetWorldSpaceViewDir(i.world)) * 0.018)), 1);
            }
            ENDHLSL
        }
    }
}
