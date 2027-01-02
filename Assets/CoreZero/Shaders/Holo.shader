// Diegetic glass: dark translucent body, two clipped corners, thin glowing frame, faint grid and scanlines.
// Depth-tested, so hands and beams pass in front of it. uv0 = metres from the centre,
// uv1 = (half width, half height, corner cut, hover). Vertex colour = body.
Shader "CoreZero/Holo"
{
    Properties
    {
        [HDR] _Frame ("Frame", Color) = (0.05, 1.1, 1.5, 1)
        _Line ("Frame metres", Float) = 0.0016
        _Grid ("Grid", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Frame;
                float _Line, _Grid;
            CBUFFER_END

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
                float2 p = i.local, size = i.shape.xy;
                float hover = i.shape.w;
                float2 q = abs(p) - size;
                float corner = ((p.x * p.y < 0.0 ? abs(p.x) + abs(p.y) : -1.0) - (size.x + size.y - i.shape.z)) * 0.7071;
                float d = max(max(q.x, q.y), corner);
                float aa = max(fwidth(d), 1e-5);
                float inside = saturate(0.5 - d / aa);
                float edge = inside * saturate(0.5 + (d + _Line * (1.0 + hover)) / aa) * step(1e-5, _Line);

                // Grid lines 4 cm apart fade out before they get thinner than a pixel; scanlines drift slowly up.
                float2 cell = abs(frac(p / 0.04 + 0.5) - 0.5) * 0.04, w = max(fwidth(p), 1e-5);
                float2 lines_ = saturate(1.0 - cell / w) * saturate(0.0016 / w);
                float scan = (0.5 + 0.5 * sin((p.y - _Time.y * 0.01) * 1200.0)) * saturate(0.0012 / w.y);
                float3 body = i.color.rgb + _Frame.rgb * (_Grid * (0.05 * max(lines_.x, lines_.y) + 0.012 * scan) + 0.12 * hover);

                float halo = (1.0 - inside) * exp(-max(d, 0.0) * 220.0) * (0.25 + 0.5 * hover) * step(1e-5, _Line);
                float3 colour = lerp(_Frame.rgb, lerp(body, _Frame.rgb * (1.0 + hover), edge), inside);
                return half4(colour, max(inside * lerp(i.color.a, 1.0, edge), halo * _Frame.a));
            }
            ENDHLSL
        }
    }
}
