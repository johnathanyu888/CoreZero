// Every solid surface in the station: GGX metal, paint and polymer lit by the ceiling lamps, a shadowed key light, the
// scene's real point and spot lights (PC; Quest has a cheap reactor term instead) and short-lived lights from shots;
// baked occlusion (vertex alpha) plus SSAO where the renderer has it; reflections
// from the baked station cubemap; distance fog. The meshes have no UVs, so fine detail is triplanar.
Shader "CoreZero/Hull"
{
    Properties
    {
        [NoScaleOffset] _Maps ("Surface maps", 2DArray) = "" {}
        [NoScaleOffset] _Env ("Station reflection", Cube) = "black" {}
        _EnvStrength ("Reflection", Float) = 1
        _Wall ("Arena wall", Float) = 0
        // Downloaded hero models (keyword _HERO) bring their own textures, laid out as glTF does.
        [NoScaleOffset] _BaseMap ("Hero colour", 2D) = "gray" {}
        [NoScaleOffset] [Normal] _BumpMap ("Hero normal", 2D) = "bump" {}
        [NoScaleOffset] _OrmMap ("Hero occlusion, roughness, metallic", 2D) = "white" {}
        [NoScaleOffset] _EmissionMap ("Hero emission", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _EnvStrength;
            float4 _Tint;     // per unit: recolours the lit parts (weapon core, enemy trait)
            float _Damage;    // per unit, 0 to 1: blackened, embers along the edges, lamps guttering to red
            float _Highlight; // per item, 0 to 1: a cyan rim on whatever the hand points at
            float4 _Rim;      // per enemy: an outline of light, so dark drones stand off dark walls
            float _Wall;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma shader_feature_local _HERO

            TEXTURE2D_ARRAY(_Maps); SAMPLER(sampler_Maps);
            TEXTURECUBE(_Env); SAMPLER(sampler_Env);
            #if defined(_HERO)
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap); TEXTURE2D(_BumpMap); TEXTURE2D(_OrmMap); TEXTURE2D(_EmissionMap);
            #endif
            float _Alarm, _CorePulse, _Dark; // _Dark: how far the grid has failed
            float _Quest; // set globally when there is no post pass: tone mapping then happens here
            float4 _CoreColor; // set globally from reactor health
            float4 _FxPos[8], _FxColor[8]; // short-lived lights from shots and explosions (w = reach)

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float4 color : COLOR; // linear base colour, ambient occlusion in alpha
                float4 surface : TEXCOORD0; float4 emission : TEXCOORD1; // metallic/roughness/map layer/chamfer, emission + reactor flag
                UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1;
                float4 color : TEXCOORD2; float4 surface : TEXCOORD3; float4 emission : TEXCOORD4;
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
                #if defined(_HERO)
                o.emission = 0.0; // read per pixel; surface.xy is the texture coordinate
                #endif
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
                return min(a2 / (d * d) * visibility * fresnel, 8.0) * nl;
            }

            // Analytic split-sum environment BRDF (Karis 2014).
            float3 EnvReflect(float3 f0, float roughness, float nv)
            {
                float4 r = roughness * float4(-1.0, -0.0275, -0.572, 0.022) + float4(1.0, 0.0425, 1.04, -0.04);
                float a = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
                float2 ab = float2(-1.04, 1.04) * a + r.zw;
                return f0 * ab.x + ab.y;
            }

            static const float3 Cool = float3(0.62, 0.8, 1.0);
            // Layout.cs: the arena box and its cut edges; the keel lamps of arena_box() hang every 40 m from z = 24.
            static const float3 Middle = float3(0.0, 9.0, 114.0), Half = float3(60.0, 45.0, 120.0);
            static const float Chamfer = 30.0;

            // How much of the light from direction l reaches p (from the hall's middle) through the windows arena_box() cuts: where the
            // ray leaves the octagon, is there glass or frame? Softer the further it has come. Worked out rather than shadow-mapped, so
            // that Quest has it too.
            float Glazed(float3 p, float3 l, float blur)
            {
                float side = l.x < 0.0 ? -1.0 : 1.0;
                float wall = (Half.x - side * p.x) / max(side * l.x, 1e-3), top = l.y > 1e-3 ? (Half.y - p.y) / l.y : 1e5;
                float slant = (Half.x + Half.y - Chamfer - side * p.x - p.y) / max(side * l.x + l.y, 1e-3);
                float end = (Half.z - sign(l.z) * p.z) / max(abs(l.z), 1e-3);
                float t = min(min(wall, top), min(slant, end));
                float3 q = p + l * t;
                blur = blur * (0.15 + 0.022 * t);
                #define OPEN(a, b) smoothstep(-blur, blur, (a) - (b))
                if (t == end) return l.z < 0.0 ? 0.0 : OPEN(q.y, 2.0) * lerp(1.0, OPEN(abs(frac(q.x / 30.0 + 0.5) - 0.5) * 30.0, 0.65), 0.9);
                float off = abs(frac((q.z + 70.0) / 40.0 + 0.5) - 0.5) * 40.0;         // from the nearest rib
                float lit = OPEN(off, 1.9) * OPEN(q.z, 1.5 - 112.8) * lerp(1.0, OPEN(abs(off - 20.0), 0.2), 0.8); // ribs, the near bulkhead, mullions
                if (t == wall) lit *= OPEN(q.y, -4.2) * OPEN(Half.y - Chamfer - 0.4, q.y);
                else if (t == top) lit *= OPEN(abs(q.x), 3.0);
                else lit *= OPEN(Half.y - 0.5, q.y);
                return saturate(lit);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normal);
                float3 v = normalize(GetWorldSpaceViewDir(i.world));
                float metallic = i.surface.x, roughness = i.surface.y, worn = i.surface.w;
                float3 base = i.color.rgb;

                #if defined(_HERO)
                float2 uv = i.surface.xy;
                float4 orm = SAMPLE_TEXTURE2D(_OrmMap, sampler_BaseMap, uv);
                base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
                metallic = orm.b;
                roughness = clamp(orm.g, 0.2, 1.0);
                worn = 0.0;
                i.surface = 0.0;
                i.color.a = orm.r;
                i.emission.rgb = SAMPLE_TEXTURE2D(_EmissionMap, sampler_BaseMap, uv).rgb * 4.0;
                if (_Tint.a > 0.0) i.emission.rgb = _Tint.rgb * max(i.emission.r, max(i.emission.g, i.emission.b));
                // Tangents from the screen, so any export will do.
                float3 bump = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, uv));
                float3 px = ddx(i.world), py = ddy(i.world);
                float2 ux = ddx(uv), uy = ddy(uv);
                float3 across = cross(py, n), along = cross(n, px);
                float3 tangent = across * ux.x + along * uy.x, binormal = across * ux.y + along * uy.y;
                float unit = rsqrt(max(max(dot(tangent, tangent), dot(binormal, binormal)), 1e-12));
                n = normalize(tangent * unit * bump.x + binormal * unit * bump.y + n * bump.z);
                float3 weight = float3(0, 1, 0);
                float4 tx = 0.5, ty = 0.5, tz = 0.5;
                #else
                // Fine relief, triplanar in object space so it rides moving parts.
                float layer = i.surface.z + 0.05; // interpolation may land a hair under a whole number
                float3 weight = pow(abs(normalize(i.localNormal)), 4.0);
                weight /= weight.x + weight.y + weight.z;
                // A half marks things held near the eye: the same grain, six times finer.
                float near = step(0.3, frac(layer));
                layer = floor(layer);
                // Wall plating and grating are real sizes (9 m and 1 m a tile), the rest is grain.
                float tiles = layer == 4.0 ? 0.11 : layer == 5.0 ? 1.0 : layer == 6.0 ? 4.0 : lerp(2.0, 7.0, near) * (1.0 - 0.5 * _Wall);
                float3 p = i.local * tiles;
                float4 tx = SAMPLE_TEXTURE2D_ARRAY(_Maps, sampler_Maps, p.zy, layer), ty = SAMPLE_TEXTURE2D_ARRAY(_Maps, sampler_Maps, p.xz, layer),
                       tz = SAMPLE_TEXTURE2D_ARRAY(_Maps, sampler_Maps, p.xy, layer);
                float3 slope = weight.x * float3(0.0, tx.g * 2.0 - 1.0, tx.r * 2.0 - 1.0)
                             + weight.y * float3(ty.r * 2.0 - 1.0, 0.0, ty.g * 2.0 - 1.0)
                             + weight.z * float3(tz.r * 2.0 - 1.0, tz.g * 2.0 - 1.0, 0.0);
                n = normalize(n + TransformObjectToWorldDir(slope, false) / max(length(unity_ObjectToWorld._m00_m10_m20), 1e-3));
                roughness = clamp(roughness + (weight.x * tx.a + weight.y * ty.a + weight.z * tz.a - 0.5) * 0.5, 0.2, 1.0);
                // Seams and holes stay dark.
                float solid = layer < 4.0 || layer > 5.0 ? 1.0 : smoothstep(0.0, 0.6, weight.x * tx.b + weight.y * ty.b + weight.z * tz.b);
                base *= lerp(0.12, 1.0, solid);
                i.color.a *= lerp(0.3, 1.0, solid);
                #endif

                // Thin chamfers have lost their finish, unevenly: bare metal where the grain is high.
                float rubbed = worn * (0.45 + 0.55 * smoothstep(0.4, 0.6, weight.x * tx.b + weight.y * ty.b + weight.z * tz.b));
                base = lerp(base, base * 1.9 + 0.012, rubbed);
                roughness = lerp(roughness, 0.42, rubbed * 0.6);
                float char_ = saturate(_Damage * 1.1);
                base *= 1.0 - 0.9 * char_;
                roughness = lerp(roughness, 0.8, char_ * 0.7);

                float3 diffuse = base * (1.0 - metallic * 0.85);
                float3 f0 = lerp(0.03, saturate(base * 1.7 + 0.04 * (1.0 - char_)), metallic);
                float nv = saturate(dot(n, v));

                float ao = i.color.a, direct = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor screen = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.position));
                ao *= screen.indirectAmbientOcclusion;
                direct = screen.directAmbientOcclusion;
                #endif
                direct *= lerp(0.45, 1.0, i.color.a);

                // A fifth of the old flat fill: just enough that nothing is pure black.
                float3 colour = diffuse * Cool * (0.13 + 0.055 * n.y) * ao;

                Light key = GetMainLight(TransformWorldToShadowCoord(i.world));
                // The gas giant is the key light: warm, low, and only through the glass. What it does not reach it fills softly, as half
                // the sky would; from the other side the sun's far rim and the stars, faint and cold.
                float3 inside = i.world - Middle;
                float shine = Glazed(inside, key.direction, 1.0), glow = Glazed(inside, key.direction, 9.0) * (1.0 - 0.5 * _Dark);
                colour += key.color * shine * key.shadowAttenuation * direct * (diffuse * saturate(dot(n, key.direction)) + Specular(n, v, key.direction, f0, roughness));
                colour += key.color * 0.34 * glow * direct * (diffuse * saturate(dot(n, key.direction) * 0.7 + 0.3) + Specular(n, v, key.direction, f0, max(roughness, 0.45)) * 0.8);
                static const float3 Sun = float3(0.78, 0.58, -0.24);
                colour += Cool * 0.55 * direct * (diffuse * saturate(dot(n, Sun) * 0.8 + 0.2) + Specular(n, v, Sun, f0, max(roughness, 0.4)) * 0.6);
                // Work lights down in the pit, along the edges of its decks: everything above is lit from below by them, a little.
                float deep = exp(-max(i.world.y + 36.0, 0.0) * 0.085) * (1.0 - 0.9 * _Dark);
                colour += diffuse * float3(0.55, 0.85, 1.0) * 1.5 * deep * (0.62 - 0.38 * n.y) * ao;

                // The two nearest ceiling lamps.
                float bay = clamp(floor((i.world.z - 24.0) / 40.0), 0.0, 3.0);
                for (int k = 0; k < 2; k++)
                {
                    float3 to = float3(clamp(i.world.x, -2.0, 2.0), 51.0, (bay + k) * 40.0 + 24.0) - i.world;
                    float d2 = dot(to, to);
                    float3 dir = to / sqrt(max(d2, 1e-3));
                    // Shades aim the light down: strong pools on what is below, little on the ceiling and upper walls.
                    float cone = smoothstep(-0.05, 0.75, dir.y);
                    // The fixture over the reactor is the key light; the rest of the hall stays dimmer.
                    float3 lamp = (1.0 - 0.95 * _Dark) * Cool * (bay + k < 0.5 ? 11.0 : 8.0) * cone / (1.0 + 0.0011 * d2);
                    colour += lamp * direct * (diffuse * saturate(dot(n, dir)) + Specular(n, v, dir, f0, max(roughness, 0.3)) * 0.6);
                }

                #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                InputData inputData = (InputData)0; // names the cluster macros expect
                inputData.positionWS = i.world;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.position);
                uint lightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightCount)
                    Light light = GetAdditionalLight(lightIndex, i.world, half4(1, 1, 1, 1));
                    float reaching = light.distanceAttenuation / (1.0 + 0.4 * light.distanceAttenuation) * light.shadowAttenuation; // finite up close
                    colour += light.color * reaching * direct * (diffuse * saturate(dot(n, light.direction) * 0.9 + 0.1) + Specular(n, v, light.direction, f0, max(roughness, 0.3)));
                LIGHT_LOOP_END
                #endif

                // Reactor: a sphere light at the origin. Wrap diffuse, widened specular; warm only near it.
                float dist = length(i.world);
                float3 l = -i.world / max(dist, 0.001);
                float falloff = 1.0 / (1.0 + dist * dist * 0.02);
                float wrap = saturate((dot(n, l) + 0.35) / 1.35);
                float wide = saturate(roughness + 2.5 / max(2.0 * dist, 2.5) * 0.35);
                #if !defined(_ADDITIONAL_LIGHTS) && !defined(_CLUSTER_LIGHT_LOOP)
                // Its niche (Layout.AlcoveFront, AlcoveReach) hides it from everything beside the opening, as the PC's shadows do.
                float shaded = max(abs(i.world.x), abs(i.world.y)) - max(i.world.z, 1.2) * (3.2 / 1.2);
                float seen = i.world.z < 1.15 ? step(max(abs(i.world.x), abs(i.world.y)), 3.7) : smoothstep(0.6, -0.6, shaded);
                colour += (diffuse * wrap * 4.0 + 0.45 * Specular(n, v, l, f0, wide)) * _CoreColor.rgb * _CorePulse * falloff * direct * seen;
                #endif

                // Reflections: the baked station, projected onto the arena box, plus the live reactor.
                float3 r = reflect(-v, n);
                float3 exits = (Half * (step(0.0, r) * 2.0 - 1.0) - (i.world - Middle)) / (r + 1e-5);
                float3 hit = i.world - Middle + r * min(exits.x, min(exits.y, exits.z));
                float3 env = SAMPLE_TEXTURECUBE_LOD(_Env, sampler_Env, hit, roughness * 6.0).rgb * _EnvStrength * (1.0 - 0.88 * _Dark);
                // Nothing shadows this term, so it stays near the reactor and off the walls.
                env += _CoreColor.rgb * pow(saturate(dot(r, l)), 2.0 + 40.0 * (1.0 - roughness)) * falloff * saturate(1.3 - dist * 0.1) * (1.0 - _Wall);
                colour += env * EnvReflect(f0, roughness, nv) * ao;

                // With the grid down, a red emergency lamp high on each side of every other rib.
                if (_Dark > 0.0)
                {
                    float3 beacon = float3(sign(i.world.x) * 24.0, 14.0, floor((i.world.z + 16.0) / 40.0) * 40.0 + 4.0) - i.world;
                    float far = dot(beacon, beacon);
                    colour += _Dark * (diffuse + 0.012) * lerp(13.0, 6.0, _Quest) * float3(1.0, 0.037, 0.02) * (0.75 + 0.25 * sin(_Time.y * 3.0)) * saturate(dot(n, beacon) * rsqrt(far) * 0.7 + 0.3) / (1.0 + 0.012 * far);
                }

                // Alarm beacon: a red bar of light sweeping the walls.
                float2 beam = float2(cos(_Time.y * 2.4), sin(_Time.y * 2.4));
                colour += _Wall * diffuse * float3(5.0, 0.2, 0.15) * _Alarm * pow(saturate(dot(normalize(i.world.xz + 1e-4), beam)), 12.0);

                for (int f = 0; f < 8; f++)
                {
                    float3 to = _FxPos[f].xyz - i.world;
                    float reach = max(_FxPos[f].w, 0.01), d = length(to);
                    float fade = saturate(1.0 - d / reach);
                    float3 dir = to / max(d, 0.001);
                    colour += ((diffuse * 2.0 + 0.01) * saturate(dot(n, dir) * 0.7 + 0.3) + Specular(n, v, dir, f0, max(roughness, 0.25)) * 0.5) * _FxColor[f].rgb * fade * fade;
                }

                // The reactor glows hardest at its waist and beats, with bands of heat climbing it.
                float core = (1.4 + 4.6 * saturate(1.0 - abs(i.world.y) / 1.65)) * (0.75 + 0.25 * sin(i.world.y * 5.0 - _Time.y * 3.0)) * _CorePulse;
                float3 glowing = lerp(i.emission.rgb, _CoreColor.rgb * float3(1.0, 0.45, 0.6) * core, i.emission.a);
                if (_Damage > 0.0)
                {
                    // Lamps turn red, fade and gutter with every step of damage, while the edges heat up from nothing to amber.
                    float lit = max(glowing.r, max(glowing.g, glowing.b));
                    glowing = lerp(glowing, float3(0.55, 0.012, 0.008) * lit, saturate(_Damage * 1.5 - 0.35));
                    glowing *= 1.0 - 0.85 * _Damage;
                    glowing *= 1.0 - 0.7 * _Damage * step(0.6, frac(sin(floor(_Time.y * 11.0)) * 43758.5));
                    colour += float3(1.5, 0.2, 0.01) * i.surface.w * pow(_Damage, 1.5);
                }
                // The ACES pass drags bright cyan towards mint, so send it in bluer; the blue peak that feeds bloom stays.
                glowing.g *= lerp(1.0, 0.55 / (0.6 + glowing.b), saturate(1.0 - 4.0 * glowing.r / max(glowing.b, 1e-3)) * (1.0 - _Quest));
                // No bloom on Quest: cap the brightness, not each channel, and drop the lit surface beneath, or deep blue turns cyan.
                glowing *= 1.0 - 0.997 * _Dark * _Wall * (1.0 - i.emission.a); // the station's own strips go out
                float peak = max(glowing.r, max(glowing.g, glowing.b));
                glowing /= lerp(1.0, max(1.0, peak / 1.3), _Quest);
                colour *= 1.0 - saturate(peak) * _Quest;
                colour = colour * (1.0 - i.emission.a) + glowing;
                float outline = 1.0 - saturate(dot(normalize(i.normal), v)); // the shape itself, not its fine relief
                colour += float3(0.08, 0.62, 1.0) * _Highlight * (2.8 * smoothstep(0.62, 0.92, outline) + 0.03); // an outline: the metal keeps its own colour

                colour = MixFog(colour, ComputeFogFactor(TransformWorldToHClip(i.world).z));
                colour += _Rim.rgb * pow(outline, 4.0); // after the fog, so distance does not swallow it
                // Quest has no post pass, so its exposure and filmic curve (ACES fit, Narkowicz) are applied here.
                float3 film = colour * 1.2;
                film = saturate(film * (2.51 * film + 0.03) / (film * (2.43 * film + 0.59) + 0.14));
                colour = lerp(colour, film, _Quest);
                return half4(colour, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(Attributes i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 world = TransformObjectToWorld(i.position.xyz), towards = _LightDirection;
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                towards = normalize(_LightPosition - world);
                #endif
                float4 clip = TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(i.normal), towards));
                return ApplyShadowClamping(clip);
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass // feeds SSAO
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 normal : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = TransformObjectToHClip(i.position.xyz);
                o.normal = TransformObjectToWorldNormal(i.normal);
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(normalize(i.normal), 0); }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 position : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = TransformObjectToHClip(i.position.xyz);
                return o;
            }
            half frag(Varyings i) : SV_Target { return i.position.z; }
            ENDHLSL
        }
    }
}
