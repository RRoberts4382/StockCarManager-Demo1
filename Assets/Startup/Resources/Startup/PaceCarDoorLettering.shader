Shader "StockCarManager/PaceCarDoorLettering"
{
    Properties
    {
        [PerRendererData] _MainTex ("Font Atlas", 2D) = "white" {}
        _Ink ("Lettering", Color) = (0.051, 0.078, 0.114, 1)
        _Outline ("Outline", Color) = (0.90, 0.71, 0.29, 1)
        _Shadow ("Drop Shadow", Color) = (0.062, 0.078, 0.113, 0.68)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;

            CBUFFER_START(UnityPerMaterial)
                float4 _Ink;
                float4 _Outline;
                float4 _Shadow;
            CBUFFER_END

            struct Attributes
            {
                float3 position : POSITION;
                float2 uv : TEXCOORD0;
                float4 glyphBounds : TEXCOORD1;
                float2 shadowOffset : TEXCOORD2;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 glyphBounds : TEXCOORD1;
                float2 shadowOffset : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position);
                output.uv = input.uv;
                output.glyphBounds = input.glyphBounds;
                output.shadowOffset = input.shadowOffset;
                return output;
            }

            half GlyphAlpha(float2 uv, float4 bounds, float2 texel)
            {
                // Outline and shadow taps may leave the rectangle packed for this glyph.
                // Clamp the filter footprint to avoid picking up neighbouring glyphs.
                float2 filterMargin = min(texel * 0.5, (bounds.zw - bounds.xy) * 0.5);
                float2 sampleUv = clamp(uv, bounds.xy + filterMargin, bounds.zw - filterMargin);
                half alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sampleUv).a;
                return (all(uv >= bounds.xy) && all(uv <= bounds.zw)) ? alpha : 0.0h;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 texel = abs(_MainTex_TexelSize.xy);
                float4 bounds = input.glyphBounds;
                half fill = GlyphAlpha(input.uv, bounds, texel);
                half edge = fill;
                // The diagonal taps keep the stroke approximately round.
                [unroll] for (int tap = 0; tap < 8; ++tap)
                {
                    float angle = tap * 0.78539816;
                    float2 offset = float2(cos(angle), sin(angle)) * (texel * 2.7);
                    edge = max(edge, GlyphAlpha(input.uv + offset, bounds, texel));
                }

                float2 shadowUv = input.uv - input.shadowOffset;
                half shadow = 0.5 * GlyphAlpha(shadowUv, bounds, texel);
                shadow += 0.125 * (
                    GlyphAlpha(shadowUv + float2(texel.x, 0), bounds, texel) +
                    GlyphAlpha(shadowUv - float2(texel.x, 0), bounds, texel) +
                    GlyphAlpha(shadowUv + float2(0, texel.y), bounds, texel) +
                    GlyphAlpha(shadowUv - float2(0, texel.y), bounds, texel));

                half borderAlpha = edge * (1.0 - fill);
                half shadowAlpha = shadow * _Shadow.a * (1.0 - edge) * (1.0 - fill);
                half3 color = fill * _Ink.rgb + borderAlpha * _Outline.rgb + shadowAlpha * _Shadow.rgb;
                return half4(color, fill + borderAlpha + shadowAlpha);
            }
            ENDHLSL
        }
    }
}
