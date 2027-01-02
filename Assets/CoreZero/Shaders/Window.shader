// Armoured glass: clear, with the bay mirrored in it only at a slant, dust gathered along the frames, and fine scratches that show
// where the sun strikes them. uv runs 0 to 1 across each pane.
Shader "CoreZero/Window"
{
    Properties
    {
        [NoScaleOffset] _Maps ("Surface maps", 2DArray) = "" {}
        [NoScaleOffset] _Env ("Station reflection", Cube) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-100" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D_ARRAY(_Maps); SAMPLER(sampler_Maps); TEXTURECUBE(_Env); SAMPLER(sampler_Env);
            float _Quest, _Dark;

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float2 uv : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world = TransformObjectToWorld(i.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.uv = i.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 v = normalize(GetWorldSpaceViewDir(i.world)), n = normalize(i.normal);
                n *= sign(dot(n, v) + 1e-5);
                float nv = saturate(dot(n, v));
                float3 mirrored = SAMPLE_TEXTURECUBE_LOD(_Env, sampler_Env, reflect(-v, n), 1.5).rgb;
                float fresnel = 0.02 + 0.5 * pow(1.0 - nv, 5.0);
                float2 along = i.world.zy * 0.16 + i.world.xz * 0.05;
                float grain = SAMPLE_TEXTURE2D_ARRAY(_Maps, sampler_Maps, along, 1).b, streak = SAMPLE_TEXTURE2D_ARRAY(_Maps, sampler_Maps, along.yx * float2(0.35, 2.3), 2).b;
                float2 inset = min(i.uv, 1.0 - i.uv);
                float edge = exp(-min(inset.x, inset.y) * 26.0) + 0.7 * exp(-(inset.x + inset.y) * 13.0);
                float dust = edge * (0.35 + 0.9 * grain) * 0.045 + 0.001;
                float glint = smoothstep(0.66, 0.86, streak) * 0.007;
                Light key = GetMainLight();
                float lit = 0.25 + 0.75 * pow(saturate(dot(-v, key.direction) * 0.5 + 0.5), 3.0);
                float3 colour = mirrored * fresnel * 0.7 * (1.0 - 0.8 * _Dark) + key.color * (dust + glint) * lit * 0.18;
                return half4(colour, saturate(dust * 0.55 + fresnel * 0.4));
            }
            ENDHLSL
        }
    }
}
