Shader "StockCarManager/TeamHaulerCabPaint"
{
    Properties
    {
        _BaseMap ("Tractor texture", 2D) = "white" {}
        _Primary ("Team base", Color) = (0.2, 0.3, 0.5, 1)
        _Secondary ("Team secondary", Color) = (0.1, 0.15, 0.3, 1)
        _Accent ("Team trim", Color) = (0.8, 0.7, 0.2, 1)
        _Variant ("Tractor variant", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _Primary, _Secondary, _Accent;
                float _Variant;
                float4x4 _WorldToCab;
            CBUFFER_END

            struct Attributes
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.position.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normal);
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half3 AtlasColor(half3 sRGB)
            {
                #if defined(UNITY_COLORSPACE_GAMMA)
                    return sRGB / 255.0;
                #else
                    return SRGBToLinear(sRGB / 255.0);
                #endif
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 original = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                half3 paint = _Primary.rgb;
                half mask;
                if (_Variant > 1.5)
                {
                    half3 red = AtlasColor(half3(96, 18, 8));
                    half3 delta = AtlasColor(half3(18, 20, 61)) - red;
                    half flame = saturate(dot(original - red, delta) / dot(delta, delta));
                    mask = 1 - smoothstep(.016, .031, distance(original, red + delta * flame));
                    paint = lerp(_Primary.rgb, _Secondary.rgb, flame);
                }
                else
                {
                    half3 originalPaint = _Variant < .5 ? AtlasColor(half3(60, 68, 73)) : AtlasColor(half3(10, 66, 47));
                    mask = 1 - smoothstep(.006, .015, distance(original, originalPaint));
                    float3 cab = mul(_WorldToCab, float4(input.positionWS, 1)).xyz;
                    float shoulder = _Variant < .5 ? 1.37 : 1.54;
                    float stripe = abs(cab.y - shoulder);
                    half side = step(.65, abs(cab.x));
                    paint = lerp(paint, _Secondary.rgb, side * (1 - smoothstep(.064, .074, stripe)));
                    paint = lerp(paint, _Accent.rgb, side * (1 - smoothstep(.014, .022, stripe)));
                }
                half3 albedo = lerp(original, paint, mask);
                half3 normal = normalize(input.normalWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half diffuse = saturate(dot(normal, sun.direction)) * sun.shadowAttenuation;
                half3 lighting = SampleSH(normal) + sun.color * diffuse;
                half3 halfway = normalize(sun.direction + GetWorldSpaceNormalizeViewDir(input.positionWS));
                half specular = pow(saturate(dot(normal, halfway)), 33) * diffuse * lerp(.08, .19, mask);
                return half4(MixFog(albedo * lighting + sun.color * specular, input.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
