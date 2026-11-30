Shader "StockCarManager/Track Lane Paint"
{
    Properties
    {
        [MainColor] _BaseColor("Paint color", Color) = (1,1,1,1)
        _Smoothness("Smoothness", Range(0,1)) = .5
        _MarkingAaSamples("Track AA samples", Float) = 1
        _DistanceFilterScale("Distance filter scale", Vector) = (1,1,0,0)
    }
    SubShader
    {
        // Composite over the pavement before its rubber and skid overlays.
        Tags { "Queue"="Transparent-30" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Lane paint"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            #define _SURFACE_TYPE_TRANSPARENT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Smoothness;
                float _MarkingAaSamples;
                float4 _DistanceFilterScale;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 paintUV : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 paintUV : TEXCOORD2;
                half fog : TEXCOORD3;
                half3 vertexLighting : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS);
                Varyings result;
                result.positionCS = pos.positionCS;
                result.positionWS = pos.positionWS;
                result.normalWS = TransformObjectToWorldNormal(input.normalOS);
                result.paintUV = input.paintUV;
                result.fog = ComputeFogFactor(pos.positionCS.z);
                result.vertexLighting = VertexLighting(pos.positionWS, result.normalWS);
                return result;
            }

            float Coverage(float2 uv, float2 pixelWidth)
            {
                float2 halfPixel = pixelWidth * .5;
                float2 overlap = min(uv + halfPixel, 1.0) - max(uv - halfPixel, -1.0);
                float2 axisCoverage = saturate(overlap / pixelWidth);
                return axisCoverage.x * axisCoverage.y;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.paintUV;
                float2 dx = ddx(uv);
                float2 dy = ddy(uv);
                float2 pixelWidth = max(abs(dx) + abs(dy), .0001);
                float alpha;
                if (_MarkingAaSamples < 2.0 && _DistanceFilterScale.x <= 1.0)
                {
                    alpha = step(max(abs(uv.x), abs(uv.y)), 1.0);
                }
                else
                {
                    alpha = Coverage(uv, pixelWidth);
                    if (_MarkingAaSamples >= 8.0)
                    {
                        // Filter quadrants of the projected pixel for diagonal and foreshortened edges.
                        float2 a = (dx + dy) * .25;
                        float2 b = (dx - dy) * .25;
                        float2 quadrant = pixelWidth * .5;
                        alpha = .25 * (Coverage(uv + a, quadrant) + Coverage(uv - a, quadrant) +
                            Coverage(uv + b, quadrant) + Coverage(uv - b, quadrant));
                    }

                    // Fade before the outer mesh can clip the filter footprint in the distance.
                    float2 fade = 1.0 - smoothstep(float2(7.0, 1.1), float2(10.0, 1.6),
                        pixelWidth / _DistanceFilterScale.xy);
                    alpha *= fade.x * fade.y;
                }
                clip(alpha - .001);

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = NormalizeNormalPerPixel(input.normalWS);
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                lighting.fogCoord = input.fog;
                lighting.vertexLighting = input.vertexLighting;
                lighting.bakedGI = SampleSH(lighting.normalWS);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = half4(1, 1, 1, 1);

                SurfaceData paint = (SurfaceData)0;
                paint.albedo = _BaseColor.rgb;
                paint.smoothness = _Smoothness;
                paint.normalTS = half3(0, 0, 1);
                paint.occlusion = 1;
                paint.alpha = alpha;
                half4 color = UniversalFragmentPBR(lighting, paint);
                return half4(MixFog(color.rgb, input.fog), alpha);
            }
            ENDHLSL
        }
    }
}
