// Arena and hardware surface: key light, ambient, baked cavity AO (vertex colour) and an analytic
// sphere light for the reactor at the world origin, so every bevel picks up the live core colour.
Shader "CoreZero/Hull"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float4 _CoreColor; // set globally from reactor health
            float4 _FxPos[4], _FxColor[4]; // short-lived lights from shots and explosions (w = reach)

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float4 color : COLOR; // linear base colour, ambient occlusion in alpha
                float2 surface : TEXCOORD0; float4 emission : TEXCOORD1; // metallic/roughness, emission + reactor flag
                UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1;
                float4 color : TEXCOORD2; float2 surface : TEXCOORD3; float4 emission : TEXCOORD4;
                float3 local : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.local = input.position.xyz;
                o.world = TransformObjectToWorld(input.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(input.normal);
                o.color = input.color;
                o.surface = input.surface;
                o.emission = input.emission;
                return o;
            }

            float Specular(float3 n, float3 v, float3 l, float roughness)
            {
                float3 h = normalize(l + v);
                float a = roughness * roughness, a2 = a * a;
                float d = saturate(dot(n, h)) * saturate(dot(n, h)) * (a2 - 1.0) + 1.0;
                return min(a2 / (d * d * 4.0 + 1e-4), 12.0) * saturate(dot(n, l));
            }

            // The station is split like the reference arenas: warm on the start side, cool opposite.
            float3 Zone(float z) { return lerp(float3(0.62, 0.34, 0.17), float3(0.2, 0.38, 0.74), smoothstep(-10.0, 10.0, z)); }

            float Hash(float3 p) { p = frac(p * 0.3183 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float Noise(float3 p)
            {
                float3 c = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(c), Hash(c + float3(1,0,0)), f.x), lerp(Hash(c + float3(0,1,0)), Hash(c + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(Hash(c + float3(0,0,1)), Hash(c + float3(1,0,1)), f.x), lerp(Hash(c + float3(0,1,1)), Hash(c + 1.0), f.x), f.y), f.z);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normal);
                float3 v = normalize(GetWorldSpaceViewDir(i.world));
                float metallic = i.surface.x, roughness = i.surface.y;
                // Wear and grain in object space (so it rides moving rings), only where it is close enough to see.
                float near = saturate(1.5 - distance(_WorldSpaceCameraPos, i.world) / 3.0);
                if (near > 0.0)
                {
                    float grain = Noise(i.local * 55.0) * 0.4 + Noise(i.local * float3(9.0, 9.0, 9.0)) * 0.6 - 0.5;
                    roughness = saturate(roughness + grain * 0.35 * near);
                    i.color.rgb *= 1.0 + grain * 0.3 * near;
                }
                float3 diffuse = i.color.rgb * (1.0 - metallic * 0.7);
                float3 f0 = lerp(0.04, i.color.rgb, metallic);

                Light key = GetMainLight();
                float3 zone = Zone(i.world.z);
                float3 colour = diffuse * (zone * (0.75 + 0.45 * n.y) + 0.12 + key.color * saturate(dot(n, key.direction)) * 0.8);
                colour += f0 * key.color * Specular(n, v, key.direction, roughness);

                // Reactor core: a 4 m sphere light. Wrap diffuse, widened specular, soft falloff.
                float dist = length(i.world);
                float3 l = -i.world / max(dist, 0.001);
                float falloff = 1.0 / (1.0 + dist * dist * 0.006);
                float wrap = saturate((dot(n, l) + 0.35) / 1.35);
                float wide = saturate(roughness + 4.0 / max(2.0 * dist, 4.0) * 0.35);
                colour += (diffuse * wrap * 1.6 + f0 * Specular(n, v, l, wide)) * _CoreColor.rgb * falloff;

                float fresnel = pow(1.0 - saturate(dot(n, v)), 4.0);

                // Analytic reflection: the two-tone station, its strip lights and the core.
                float3 r = reflect(-v, n);
                float sharp = 1.0 - roughness;
                float strips = smoothstep(0.86, 0.97, abs(sin(r.y * 7.0))) * sharp;
                float3 env = Zone(r.z * 20.0) * (0.35 + 0.35 * r.y + strips * 1.4) + _CoreColor.rgb * pow(saturate(dot(r, l)), 2.0 + 40.0 * sharp) * 1.5;
                colour += lerp(f0, 1.0, fresnel) * env * (0.15 + sharp * sharp);
                colour += zone * fresnel * 0.3; // rim light picks silhouettes out of the dark

                for (int k = 0; k < 4; k++)
                {
                    float3 to = _FxPos[k].xyz - i.world;
                    float reach = max(_FxPos[k].w, 0.01), d = length(to);
                    float fade = saturate(1.0 - d / reach);
                    float3 dir = to / max(d, 0.001);
                    colour += (diffuse + f0 * Specular(n, v, dir, max(roughness, 0.35)) * 0.2 + 0.03) * saturate(dot(n, dir) * 0.7 + 0.3) * _FxColor[k].rgb * fade * fade;
                }
                colour *= lerp(0.3, 1.0, i.color.a);

                // The wall itself is flooded with its end's colour, as sampled from the Echo Arena shots:
                // maroon at the warm end, navy at the cool one, brighter round each bay.
                float shell = smoothstep(24.5, 26.5, dist);
                if (shell > 0.0)
                {
                    float3 flood = lerp(float3(1.15, 0.17, 0.2), float3(0.1, 0.34, 0.85), smoothstep(-9.0, 9.0, i.world.z));
                    float3 toPole = i.world - float3(0.0, 0.0, i.world.z < 0.0 ? -28.0 : 28.0);
                    float pool = exp(-dot(toPole, toPole) / 450.0);
                    float3 wall = i.color.rgb * flood * (0.36 + 0.62 * Noise(i.world * 0.16)) * (1.0 + 2.6 * pool) * (0.85 + 0.3 * n.y);
                    // Dot-grid engraving, only near enough that it cannot shimmer in the headset.
                    float3 an = abs(n);
                    float2 grid = (an.x > an.y && an.x > an.z ? i.world.zy : an.y > an.z ? i.world.xz : i.world.xy) / 0.42;
                    float spot = length(frac(grid) - 0.5), soft = max(fwidth(spot), 0.02);
                    wall *= 1.0 - 0.45 * (1.0 - smoothstep(0.24 - soft, 0.24 + soft, spot)) * saturate(1.6 - distance(_WorldSpaceCameraPos, i.world) / 12.0);
                    // Triangle lattice pressed into the plates, and halftone dot patches like the printed panels there.
                    float tri = min(min(abs(frac(grid.y * 0.135) - 0.5), abs(frac(dot(grid, float2(0.866, 0.5)) * 0.135) - 0.5)),
                                    abs(frac(dot(grid, float2(-0.866, 0.5)) * 0.135) - 0.5));
                    float thin = max(fwidth(tri), 0.004);
                    wall *= 1.0 - 0.35 * (1.0 - smoothstep(0.008 - thin, 0.008 + thin, tri));
                    float halftone = length(frac(grid * 0.42) - 0.5), blur = fwidth(grid.x * 0.42) + fwidth(grid.y * 0.42);
                    float printed = smoothstep(0.52, 0.62, Noise(i.world * 0.11 + 7.0)) * saturate(1.0 - blur * 3.0);
                    wall *= 1.0 + 0.5 * printed * (1.0 - smoothstep(0.2 - blur, 0.2 + blur, halftone));
                    wall *= lerp(0.45, 1.0, i.color.a);
                    colour = lerp(colour, wall, shell);
                }

                // Cheap radial scatter: looking past the core picks up a faint haze of its colour.
                float along = max(dot(-_WorldSpaceCameraPos, -v), 0.0);
                float miss = length(_WorldSpaceCameraPos - v * min(along, distance(_WorldSpaceCameraPos, i.world)));
                colour += _CoreColor.rgb * 0.015 * (1.0 - shell) * saturate(1.0 - miss / 12.0);
                return half4(colour + lerp(i.emission.rgb, _CoreColor.rgb * 2.2, i.emission.a), 1);
            }
            ENDHLSL
        }
    }
}
