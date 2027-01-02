// Every puff, spark, flash and shockwave of the effects in one draw: quads off one sheet of sixteen shapes. Colour arrives already
// multiplied; alpha says how much it hides of what is behind, so light (0) and smoke (1) share a pass.
Shader "CoreZero/Sprites"
{
    Properties { [NoScaleOffset] _MainTex ("Sheet", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float _Quest;
            struct Attributes { float4 position : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = TransformObjectToHClip(i.position.xyz);
                o.color = i.color; o.uv = i.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float shape = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).r;
                // Where a shape is brightest it burns towards white, as a light too strong for the eye does.
                float3 light = i.color.rgb * shape, hot = max(light.r, max(light.g, light.b)) * (1.0 - i.color.a);
                light = lerp(light, hot, saturate(hot * 0.35 - 0.15) * 0.8);
                return half4(light, shape * i.color.a);
            }
            ENDHLSL
        }
    }
}
