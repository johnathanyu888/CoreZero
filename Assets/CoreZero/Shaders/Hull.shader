// Arena and hardware surface: GGX PBR with triplanar noise-generated detail maps (the meshes have no
// UVs), a baked reflection of the station, baked cavity AO (vertex colour), an analytic sphere light
// for the reactor at the world origin and short-lived lights from shots.
Shader "CoreZero/Hull"
{
    Properties
    {
        [NoScaleOffset] _Maps ("Surface maps", 2DArray) = "" {}
        [NoScaleOffset] _Env ("Station reflection", Cube) = "black" {}
        _EnvStrength ("Reflection", Float) = 1
        _Wall ("Arena wall", Float) = 0
    }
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

            TEXTURE2D_ARRAY(_Maps); SAMPLER(sampler_Maps);
            TEXTURECUBE(_Env); SAMPLER(sampler_Env);
            CBUFFER_START(UnityPerMaterial)
                float _EnvStrength;
                float4 _Tint; // per unit: recolours the lit parts (tower core, enemy trait)
                float _Damage; // per unit, 0 to 1: scorched, cracked and dimmed in place of a health bar
                float _Wall;
            CBUFFER_END
            float _Alarm;

            float4 _CoreColor; // set globally from reactor health
            float4 _FxPos[8], _FxColor[8]; // short-lived lights from shots and explosions (w = reach)

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float4 color : COLOR; // linear base colour, ambient occlusion in alpha
                float3 surface : TEXCOORD0; float4 emission : TEXCOORD1; // metallic/roughness/map layer, emission + reactor flag
                UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1;
                float4 color : TEXCOORD2; float3 surface : TEXCOORD3; float4 emission : TEXCOORD4;
                float3 local : TEXCOORD5; float3 localNormal : TEXCOORD6;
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
                o.localNormal = input.normal;
                o.color = input.color;
                o.surface = input.surface;
                o.emission = input.emission;
                if (_Tint.a > 0.0) o.emission.rgb = _Tint.rgb * max(input.emission.r, max(input.emission.g, input.emission.b));
                return o;
            }

            // Cook-Torrance: GGX distribution, Smith joint visibility, Schlick Fresnel.
            float3 Specular(float3 n, float3 v, float3 l, float3 f0, float roughness)
            {
                float3 h = normalize(l + v);
                float nl = saturate(dot(n, l)), nv = max(dot(n, v), 1e-3), nh = saturate(dot(n, h)), vh = saturate(dot(v, h));
                float a = max(roughness * roughness, 0.03), a2 = a * a;
                float d = nh * nh * (a2 - 1.0) + 1.0;
                float visibility = 0.5 / (nl * sqrt(nv * nv * (1.0 - a2) + a2) + nv * sqrt(nl * nl * (1.0 - a2) + a2) + 1e-4);
                float3 fresnel = f0 + (1.0 - f0) * pow(1.0 - vh, 5.0);
                return min(a2 / (d * d) * visibility * fresnel, 12.0) * nl;
            }

            // One cool grey light everywhere, after the Lone Echo interiors: the station has no sides.
            static const float3 Zone = float3(0.32, 0.39, 0.43);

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
                // Detail maps, triplanar in object space so they ride moving rings.
                float layer = i.surface.z;
                float scale = layer < 0.5 ? 0.8 : layer < 1.5 ? 1.5 : layer < 2.5 ? 2.0 : 4.0;
                float3 objectNormal = normalize(i.localNormal);
                float3 weight = pow(abs(objectNormal), 4.0);
                weight /= weight.x + weight.y + weight.z;
                // The hull is 25 m away: bigger features and deeper relief there, or the mips flatten them.
                float far = _Wall; // arena walls: seen from far off
                scale *= 1.0 - 0.6 * far;
                float3 p = i.local * scale;
                float3 px = ddx(p), py = ddy(p);
                #define MAP(uv, c) SAMPLE_TEXTURE2D_ARRAY_GRAD(_Maps, sampler_Maps, uv, layer, px.c, py.c)
                float2 ux = p.zy, uy = p.xz, uz = p.xy;
                // Parallax: close up, shift each projection along the view ray by the height under it.
                float closeness = saturate(2.0 - distance(_WorldSpaceCameraPos, i.world) / 2.0);
                if (closeness > 0.0)
                {
                    float3 look = normalize(mul((float3x3)unity_WorldToObject, v));
                    float depth = 0.04 * closeness;
                    ux += look.zy / max(abs(look.x), 0.4) * (MAP(ux, zy).b - 0.5) * depth;
                    uy += look.xz / max(abs(look.y), 0.4) * (MAP(uy, xz).b - 0.5) * depth;
                    uz += look.xy / max(abs(look.z), 0.4) * (MAP(uz, xy).b - 0.5) * depth;
                }
                float4 tx = MAP(ux, zy), ty = MAP(uy, xz), tz = MAP(uz, xy);
                float3 slope = weight.x * float3(0.0, tx.g * 2.0 - 1.0, tx.r * 2.0 - 1.0)
                             + weight.y * float3(ty.r * 2.0 - 1.0, 0.0, ty.g * 2.0 - 1.0)
                             + weight.z * float3(tz.r * 2.0 - 1.0, tz.g * 2.0 - 1.0, 0.0);
                n = normalize(n + (1.0 + 0.6 * far) * TransformObjectToWorldDir(slope, false) / max(length(unity_ObjectToWorld._m00_m10_m20), 1e-3));
                float heightHere = weight.x * tx.b + weight.y * ty.b + weight.z * tz.b;
                float wear = weight.x * tx.a + weight.y * ty.a + weight.z * tz.a - 0.5;
                roughness = clamp(roughness + wear * 0.35, 0.12, 1.0);
                i.color.rgb *= (1.0 + wear * 0.35) * lerp(0.7, 1.05, saturate(heightHere * 1.6));
                float3 diffuse = i.color.rgb * (1.0 - metallic * 0.7);
                float3 f0 = lerp(0.04, i.color.rgb, metallic);

                Light key = GetMainLight();
                float3 zone = Zone;
                float3 colour = diffuse * (zone * (0.75 + 0.45 * n.y) + 0.12 + key.color * saturate(dot(n, key.direction)) * 0.8);
                colour += key.color * Specular(n, v, key.direction, f0, roughness);

                // Reactor core: a 4 m sphere light. Wrap diffuse, widened specular, soft falloff.
                float dist = length(i.world);
                float3 l = -i.world / max(dist, 0.001);
                float falloff = 1.0 / (1.0 + dist * dist * 0.006);
                float wrap = saturate((dot(n, l) + 0.35) / 1.35);
                float wide = saturate(roughness + 4.0 / max(2.0 * dist, 4.0) * 0.35);
                float reactorPulse = 1.0 + 0.14 * (Noise(float3(_Time.y * 2.3, 0.5, 0.5)) - 0.5);
                colour += (diffuse * wrap * 1.6 + Specular(n, v, l, f0, wide)) * _CoreColor.rgb * falloff * reactorPulse;

                float fresnel = pow(1.0 - saturate(dot(n, v)), 4.0);

                // Reflections: the baked station (projected onto the arena box, sharper on smoother metal)
                // plus the live core, which follows the alarm colour.
                float3 r = reflect(-v, n);
                float sharp = 1.0 - roughness;
                static const float3 Middle = float3(0.0, 0.0, 24.0), Half = float3(12.0, 9.0, 30.0); // Layout.cs
                float3 exits = (Half * (step(0.0, r) * 2.0 - 1.0) - (i.world - Middle)) / (r + 1e-5);
                float3 hit = i.world - Middle + r * min(exits.x, min(exits.y, exits.z));
                float3 env = SAMPLE_TEXTURECUBE_LOD(_Env, sampler_Env, hit, roughness * 6.0).rgb * _EnvStrength;
                env += _CoreColor.rgb * pow(saturate(dot(r, l)), 2.0 + 40.0 * sharp) * 1.5;
                colour += lerp(f0, max(f0, sharp), fresnel) * env * (0.35 + sharp);
                colour += diffuse * SAMPLE_TEXTURECUBE_LOD(_Env, sampler_Env, n, 6.0).rgb * _EnvStrength * 0.6; // lamp bounce
                colour += zone * fresnel * 0.3; // rim light picks silhouettes out of the dark

                // Walls are lit from the middle of the arena, not by the key light, so every direction reads alike.
                float shell = far;
                if (shell > 0.0)
                {
                    // A lamp every 12 m down the middle line, each flickering on its own noise.
                    float station = clamp(round(i.world.z / 12.0), 0.0, 4.0);
                    float3 lamp = float3(0.0, 0.0, station * 12.0);
                    float3 toLamp = lamp - i.world;
                    float flicker = 0.9 + 0.2 * Noise(float3(_Time.y * 5.0, station * 11.0, 0.5));
                    float pool = exp(-dot(toLamp, toLamp) / 260.0) * flicker;
                    float3 toward = normalize(toLamp);
                    float facing = saturate(dot(n, toward));
                    float3 wall = diffuse * (zone * (0.25 + 0.75 * facing * facing) + 0.02 + _CoreColor.rgb * wrap * 0.2) * (0.6 + 1.4 * pool);
                    wall += lerp(f0, 1.0, fresnel) * env * sharp * sharp * 1.5;
                    wall += (diffuse * 0.4 * facing + Specular(n, v, toward, f0, max(roughness, 0.45))) * zone * pool * 1.5;
                    // Alarm beacon: a red bar of light sweeping the walls.
                    float2 beam = float2(cos(_Time.y * 2.4), sin(_Time.y * 2.4));
                    wall += diffuse * float3(3.0, 0.15, 0.2) * _Alarm * pow(saturate(dot(normalize(i.world.xz + 1e-4), beam)), 12.0);
                    // Fine square grain like the panelling there; only near enough that it cannot shimmer.
                    float3 an = abs(n);
                    float2 grid = (an.x > an.y && an.x > an.z ? i.world.zy : an.y > an.z ? i.world.xz : i.world.xy) / 0.3;
                    float2 cell = abs(frac(grid) - 0.5);
                    wall *= 1.0 - 0.25 * smoothstep(0.4, 0.48, max(cell.x, cell.y)) * saturate(1.5 - distance(_WorldSpaceCameraPos, i.world) / 8.0);
                    colour = lerp(colour, wall, shell);
                }

                for (int k = 0; k < 8; k++)
                {
                    float3 to = _FxPos[k].xyz - i.world;
                    float reach = max(_FxPos[k].w, 0.01), d = length(to);
                    float fade = saturate(1.0 - d / reach);
                    float3 dir = to / max(d, 0.001);
                    colour += ((diffuse + 0.03) * saturate(dot(n, dir) * 0.7 + 0.3) + Specular(n, v, dir, f0, max(roughness, 0.25)) * 0.5) * _FxColor[k].rgb * fade * fade;
                }
                colour *= lerp(0.3, 1.0, i.color.a);

                // Cheap radial scatter: looking past the core picks up a faint haze of its colour.
                float along = max(dot(-_WorldSpaceCameraPos, -v), 0.0);
                float miss = length(_WorldSpaceCameraPos - v * min(along, distance(_WorldSpaceCameraPos, i.world)));
                colour += _CoreColor.rgb * 0.015 * (1.0 - shell) * saturate(1.0 - miss / 12.0);
                // The reactor glows hardest at its waist, so the column keeps its colour instead of blowing out to white.
                float core = 0.4 + 0.9 * saturate(1.0 - abs(i.world.y) / 1.65);
                core *= 0.55 + 0.9 * Noise(i.world * 2.2 - float3(0, _Time.y * 1.7, 0));
                float3 glowing = lerp(i.emission.rgb, _CoreColor.rgb * core, i.emission.a);
                float3 result = colour * (1.0 - i.emission.a);
                if (_Damage > 0.0)
                {
                    // Scorch patches spread, cracks open and glow like embers, and the lamps gutter.
                    float patches = Noise(i.local * 7.0) * 0.7 + Noise(i.local * 19.0) * 0.3;
                    float scorch = smoothstep(1.0 - _Damage * 0.85, 1.12 - _Damage * 0.85, patches);
                    float crack = 1.0 - smoothstep(0.0, 0.045 * _Damage, abs(Noise(i.local * 5.0 + 31.0) - 0.5));
                    result *= lerp(1.0, 0.12, scorch);
                    float flicker = 1.0 - _Damage * 0.6 * step(0.55, Noise(float3(_Time.y * 9.0, i.local.x * 3.0, i.local.y * 3.0)));
                    glowing *= lerp(1.0, 0.15, _Damage) * flicker;
                    result += float3(1.6, 0.35, 0.03) * crack * _Damage * (0.6 + 0.4 * Noise(i.local * 11.0 + _Time.y * 2.0));
                }
                return half4(result + glowing, 1); // no teal base under an alarm colour
            }
            ENDHLSL
        }
    }
}
