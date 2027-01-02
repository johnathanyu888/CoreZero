// What is outside the windows, drawn as the sky: stars, and a ringed giant worked out per pixel (a true sphere and plane, so no
// facets at any size) with its night side, its air, the rings' shadow on it and its own on them.
Shader "CoreZero/Space"
{
    Properties
    {
        [NoScaleOffset] _Planet ("Planet", 2D) = "gray" {}
        [NoScaleOffset] _Rings ("Rings, from inner to outer edge", 2D) = "clear" {}
        [NoScaleOffset] _Stars ("Stars", 2D) = "black" {}
        _Where ("Direction to the planet, sine of its half width", Vector) = (-0.57, 0.24, 0.785, 0.45)
        _Axis ("Its axis", Vector) = (0.36, 0.84, -0.40, 0)
        _Sun ("Direction to the sun", Vector) = (0.78, 0.58, -0.24, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Planet); SAMPLER(sampler_Planet); TEXTURE2D(_Rings); SAMPLER(sampler_Rings); TEXTURE2D(_Stars); SAMPLER(sampler_Stars);
            CBUFFER_START(UnityPerMaterial)
                float4 _Where, _Axis, _Sun;
            CBUFFER_END
            float _Quest;

            struct Attributes { float4 position : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 way : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = TransformObjectToHClip(i.position.xyz);
                o.way = i.position.xyz;
                return o;
            }

            static const float Inner = 1.3, Outer = 2.45; // of the rings, in planet radii
            float4 Ring(float r)
            {
                float u = (r - Inner) / (Outer - Inner);
                float4 c = SAMPLE_TEXTURE2D_LOD(_Rings, sampler_Rings, float2(u, 0.5), 1.0);
                c.a *= step(0.0, u) * step(u, 1.0);
                return c;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.way), c = normalize(_Where.xyz), axis = normalize(_Axis.xyz), sun = normalize(_Sun.xyz);
                float radius = _Where.w;

                // Stars, the band of the galaxy tipped across the view, and a faint wash of cloud along it.
                float3 s = float3(d.x * 0.82 - d.y * 0.57, d.x * 0.57 + d.y * 0.82, d.z);
                float2 uv = float2(atan2(s.x, s.z) * 0.1591549 + 0.5, asin(clamp(s.y, -1.0, 1.0)) * 0.3183099 + 0.5);
                float3 star = SAMPLE_TEXTURE2D_LOD(_Stars, sampler_Stars, uv, 0.0).rgb;
                float3 colour = star * star * 9.0 + star * 0.9;
                float band = exp(-s.y * s.y * 7.0);
                colour += band * lerp(float3(0.010, 0.012, 0.030), float3(0.030, 0.012, 0.026), 0.5 + 0.5 * sin(s.x * 2.1 + s.z * 1.3));

                // The sun: a small hard disc in a wide glare.
                float to = saturate(dot(d, sun));
                colour += float3(1.0, 0.9, 0.74) * (smoothstep(0.99985, 0.99995, to) * 30.0 + pow(to, 900.0) * 1.6 + pow(to, 60.0) * 0.16);

                float b = dot(d, c), disc = b * b - (1.0 - radius * radius);
                float soft = fwidth(disc), cover = b > 0.0 ? saturate(disc / max(soft, 1e-5) + 0.5) : 0.0;
                float near = 1e9;
                float3 air = float3(1.0, 0.72, 0.42);
                if (cover > 0.0)
                {
                    near = b - sqrt(max(disc, 0.0));
                    float3 n = normalize(d * near - c);
                    float3 e1 = normalize(cross(axis, float3(0.0, 0.0, 1.0))), e2 = cross(axis, e1);
                    float facing = saturate(dot(n, -d));
                    float2 at = float2(atan2(dot(n, e2), dot(n, e1)) * 0.1591549 + _Time.y * 0.0006, asin(clamp(dot(n, axis), -1.0, 1.0)) * 0.3183099 + 0.5);
                    float3 ground = SAMPLE_TEXTURE2D_LOD(_Planet, sampler_Planet, at, 0.3 - log2(max(facing, 0.08))).rgb;
                    float light = dot(n, sun), day = smoothstep(-0.10, 0.75, light);
                    // The rings' shadow: from this point towards the sun, where does it cross their plane?
                    float up = dot(n, axis), over = -up / (abs(dot(sun, axis)) < 1e-3 ? 1e-3 : dot(sun, axis));
                    float shade = over > 0.0 ? 1.0 - 0.8 * Ring(length(n + sun * over)).a : 1.0;
                    float3 lit = ground * ground * 1.35 * day * shade;
                    lit = lerp(lit, lit * float3(1.25, 0.62, 0.35), smoothstep(0.35, 0.0, light) * 0.7); // red along the terminator
                    lit += ground * float3(0.006, 0.009, 0.018);                                        // and not quite black beyond it
                    float rim = pow(1.0 - facing, 3.5);
                    lit += air * rim * smoothstep(-0.25, 0.5, light) * 0.95 + float3(0.25, 0.45, 1.0) * pow(1.0 - facing, 7.0) * smoothstep(-0.3, 0.4, light) * 0.8;
                    colour = lerp(colour, lit, cover);
                }
                if (b > 0.0) // air beyond the limb
                {
                    float off = max(sqrt(saturate(1.0 - b * b)) - radius, 0.0) / radius;
                    float3 edge = normalize(d - c * b);
                    colour += (1.0 - cover) * (air * 0.5 * exp(-off * 26.0) + float3(0.3, 0.5, 1.0) * 0.16 * exp(-off * 7.0)) * smoothstep(-0.55, 0.55, dot(edge, sun) + 0.2);
                }
                float slope = dot(d, axis), plane = dot(c, axis) / (abs(slope) < 1e-5 ? 1e-5 : slope);
                if (plane > 0.0 && (plane < near || cover < 1.0))
                {
                    float3 p = (d * plane - c) / radius;
                    float4 ring = Ring(length(p));
                    float along = dot(p, sun);
                    float gone = along < 0.0 ? smoothstep(0.96, 1.03, length(p - sun * along)) : 1.0; // the planet's shadow on them
                    float front = plane < near ? 1.0 : 1.0 - cover;
                    colour = lerp(colour, ring.rgb * float3(1.15, 0.95, 0.74) * 0.62 * (0.05 + 0.95 * gone), ring.a * 0.88 * front);
                }

                float3 film = colour * 1.2; // as in Hull.shader: Quest has no pass after this one
                film = saturate(film * (2.51 * film + 0.03) / (film * (2.43 * film + 0.59) + 0.14));
                return half4(lerp(colour, film, _Quest), 1);
            }
            ENDHLSL
        }
    }
}
