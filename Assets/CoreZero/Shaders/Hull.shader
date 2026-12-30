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

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float4 color : COLOR; // linear base colour, ambient occlusion in alpha
                float2 surface : TEXCOORD0; float4 emission : TEXCOORD1; // metallic/roughness, emission + reactor flag
                UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1;
                float4 color : TEXCOORD2; float2 surface : TEXCOORD3; float4 emission : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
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

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normal);
                float3 v = normalize(GetWorldSpaceViewDir(i.world));
                float metallic = i.surface.x, roughness = i.surface.y;
                float3 diffuse = i.color.rgb * (1.0 - metallic * 0.7);
                float3 f0 = lerp(0.04, i.color.rgb, metallic);

                Light key = GetMainLight();
                float3 colour = diffuse * (float3(0.45, 0.52, 0.68) * (0.7 + 0.3 * n.y) + key.color * saturate(dot(n, key.direction)));
                colour += f0 * key.color * Specular(n, v, key.direction, roughness);

                // Reactor core: a 4 m sphere light. Wrap diffuse, widened specular, soft falloff.
                float dist = length(i.world);
                float3 l = -i.world / max(dist, 0.001);
                float falloff = 1.0 / (1.0 + dist * dist * 0.006);
                float wrap = saturate((dot(n, l) + 0.35) / 1.35);
                float wide = saturate(roughness + 4.0 / max(2.0 * dist, 4.0) * 0.35);
                colour += (diffuse * wrap * 1.6 + f0 * Specular(n, v, l, wide)) * _CoreColor.rgb * falloff;

                float fresnel = pow(1.0 - saturate(dot(n, v)), 4.0);
                colour += f0 * fresnel * 0.25;
                colour *= lerp(0.3, 1.0, i.color.a);

                // Cheap radial scatter: looking past the core picks up a faint haze of its colour.
                float along = max(dot(-_WorldSpaceCameraPos, -v), 0.0);
                float miss = length(_WorldSpaceCameraPos - v * min(along, distance(_WorldSpaceCameraPos, i.world)));
                colour += _CoreColor.rgb * 0.05 * saturate(1.0 - miss / 12.0);
                return half4(colour + lerp(i.emission.rgb, _CoreColor.rgb * 2.2, i.emission.a), 1);
            }
            ENDHLSL
        }
    }
}
