// Art card after the Echo VR menus (see ArtSource/REFERENCES.md): picture, two clipped corners,
// thin pale border, dark fade behind the label, pale blue glow when pointed at.
// uv0 = position in metres from the centre, uv1 = (half width, half height, corner cut, hover).
Shader "CoreZero/Card"
{
    Properties { _MainTex ("Art", 2D) = "white" {} _Fade ("Label fade", Range(0, 1)) = 1 _Border ("Border metres", Float) = 0.0026 }
    SubShader
    {
        Tags { "Queue" = "Transparent+900" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off ZTest Always
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float _Fade, _Border;

            struct Attributes { float4 position : POSITION; float4 color : COLOR; float2 local : TEXCOORD0; float4 shape : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; float4 color : COLOR; float2 local : TEXCOORD0; float4 shape : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = TransformObjectToHClip(i.position.xyz);
                o.color = i.color; o.local = i.local; o.shape = i.shape;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = i.local, half_ = i.shape.xy;
                float cut = i.shape.z, hover = i.shape.w;
                float2 q = abs(p) - half_;
                float corner = ((p.x * p.y < 0.0 ? abs(p.x) + abs(p.y) : -1.0) - (half_.x + half_.y - cut)) * 0.7071;
                float d = max(max(q.x, q.y), corner);
                float aa = max(fwidth(d), 1e-5);

                float inside = saturate(0.5 - d / aa);
                float border = saturate(0.5 + (d + lerp(_Border, 0.0055, hover)) / aa) * step(1e-4, _Border + hover);
                float3 art = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, p / (2.0 * half_) + 0.5).rgb * i.color.rgb;
                // Scrim: nothing at the middle, 88% black by the top of the heading, level from there down.
                float fade = _Fade * smoothstep(0.0, 0.5, -p.y / half_.y);
                art = lerp(art * (1.0 + 0.18 * hover), 0.0, fade * 0.88);
                float3 edge = lerp(float3(0.2, 0.26, 0.33), float3(0.05, 0.62, 0.95), hover);
                float3 colour = lerp(art, edge, border);
                float halo = (1.0 - inside) * exp(-max(d, 0.0) * 170.0) * 0.85 * hover;
                colour = lerp(edge, colour, inside);
                return half4(colour, (inside + halo) * i.color.a);
            }
            ENDHLSL
        }
    }
}
