// Holographic menu surface (see ArtSource/REFERENCES.md): chamfered dark panel, neon border and halo.
// uv0 = position in metres from the centre, uv1 = (half width, half height, corner cut, highlight).
// highlight < 0 draws the flat vertex colour instead, which is how icons and bars share this material.
Shader "CoreZero/Panel"
{
    SubShader
    {
        Tags { "Queue" = "Transparent+900" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off ZTest Always // menus are never cut in half by a passing ring
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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
                if (i.shape.w < 0.0) return i.color;
                float2 p = i.local, half_ = i.shape.xy;
                float cut = i.shape.z, hover = i.shape.w;
                float2 q = abs(p) - half_;
                float box = max(q.x, q.y);
                // Cut the top-left and bottom-right corners at 45 degrees.
                float corner = ((p.x * p.y < 0.0 ? abs(p.x) + abs(p.y) : -1.0) - (half_.x + half_.y - cut)) * 0.7071;
                float d = max(box, corner);
                float aa = max(fwidth(d), 1e-5);

                float inside = saturate(0.5 - d / aa);
                float border = inside * saturate(0.5 + (d + 0.0028) / aa);
                float inner = inside * saturate(1.0 - abs(d + 0.009) / max(aa, 0.0008)) * 0.35;
                float halo = (1.0 - inside) * exp(-max(d, 0.0) * 260.0) * (0.35 + 0.4 * hover);
                // Accent bars on the two square corners.
                float bar = inside * step(d, -0.0) * step(half_.x * 0.45, p.x * sign(p.y)) * step(half_.y - 0.008, abs(p.y));

                float scan = 0.9 + 0.1 * step(0.5, frac(p.y * 190.0));
                float3 body = (float3(0.004, 0.008, 0.015) + i.color.rgb * (0.004 + 0.1 * hover + 0.012 * saturate(p.y / half_.y))) * scan;
                float line_ = saturate(border + inner + bar);
                float3 colour = lerp(body, i.color.rgb * (1.0 + hover), line_);
                float alpha = inside * lerp(0.93, 1.0, line_);
                colour = lerp(i.color.rgb, colour, inside);
                return half4(colour, (alpha + halo) * i.color.a);
            }
            ENDHLSL
        }
    }
}
