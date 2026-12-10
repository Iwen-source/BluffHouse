Shader "BluffHouse/Toon"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _ShadowColor ("Shadow Tint (cool)", Color) = (0.68,0.72,0.88,1)
        _WarmTint ("Terminator Warmth", Color) = (1.0,0.62,0.42,1)
        _Threshold ("Shadow Threshold", Range(0,1)) = 0.45
        _Softness ("Terminator Wrap", Range(0,1)) = 0.45
        _AmbientLift ("Ambient Lift", Range(0,1)) = 0.32
        _RimColor ("Rim Color", Color) = (1,1,1,1)
        _RimPower ("Rim Power", Range(0.5,8)) = 4
        _RimStrength ("Rim Strength", Range(0,2)) = 0.22
        _SpecStrength ("Spec Strength", Range(0,2)) = 0.10
        _SpecSize ("Spec Size", Range(4,256)) = 90
        _Grain ("Surface Grain", Range(0,0.4)) = 0.06
        _OutlineColor ("Outline Color", Color) = (0.07,0.05,0.09,1)
        _OutlinePixels ("Outline Pixels", Range(0,8)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ShadowColor;
            half4 _WarmTint;
            half4 _RimColor;
            half4 _OutlineColor;
            half _Threshold;
            half _Softness;
            half _AmbientLift;
            half _RimPower;
            half _RimStrength;
            half _SpecStrength;
            half _SpecSize;
            half _Grain;
            half _OutlinePixels;
        CBUFFER_END
        ENDHLSL

        // 柔和半写实主通道：包裹光照 + 冷阴影 + 暖交界 + 边缘光 + 表面微噪声。
        // 参考 Liar's Bar 的观感——没有描边、没有硬色阶，靠明暗与冷暖塑形。
        Pass
        {
            Name "SoftForward"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Back
            ZWrite On
            ZTest LEqual
            Stencil { Ref 1 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma vertex SoftVert
            #pragma fragment SoftFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            Varyings SoftVert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 SoftFrag(Varyings input) : SV_Target
            {
                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = normalize(_WorldSpaceCameraPos.xyz - input.positionWS);
                Light mainLight = GetMainLight();
                half ndl = dot(normalWS, mainLight.direction);

                // 包裹式明暗：交界线宽而软，不做硬色阶。
                half wrapped = saturate((ndl + _Softness) / (1.0h + _Softness));
                half shaped = pow(wrapped, 1.15h);

                half3 baseColor = _BaseColor.rgb;
                half3 tint = lerp(_ShadowColor.rgb, mainLight.color.rgb, shaped);
                half3 color = baseColor * tint;

                // 环境补光，保证背光面还有颜色而不死黑。
                color += baseColor * SampleSH(normalWS) * _AmbientLift;

                // 明暗交界处透出的暖色，模拟皮肤/毛皮下的散射。
                half terminator = saturate(1.0h - abs(ndl) * 3.0h);
                color += baseColor * _WarmTint.rgb * terminator * 0.12h;

                half rim = pow(saturate(1.0h - dot(normalWS, viewDirWS)), _RimPower) * _RimStrength;
                color += _RimColor.rgb * rim * shaped;

                half3 halfway = normalize(mainLight.direction + viewDirWS);
                half specular = pow(saturate(dot(normalWS, halfway)), _SpecSize) * _SpecStrength;
                color += specular * mainLight.color.rgb;

                // 极弱的三维噪声，破掉纯塑料的平涂感。
                half grain = frac(sin(dot(input.positionWS * 37.0h, half3(12.9898h, 78.233h, 37.719h))) * 43758.5453h);
                color *= 1.0h + (grain - 0.5h) * _Grain;

                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        // 描边通道：默认关闭（_OutlinePixels = 0）。保留是因为剪影档需要硬边。
        Pass
        {
            Name "ToonOutline"
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite On
            ZTest LEqual
            Stencil { Ref 1 Comp NotEqual Pass Keep }

            HLSLPROGRAM
            #pragma vertex OutlineVert
            #pragma fragment OutlineFrag

            struct OutlineAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct OutlineVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            OutlineVaryings OutlineVert(OutlineAttributes input)
            {
                OutlineVaryings output;
                float4 positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float3 normalWS = normalize(TransformObjectToWorldNormal(input.normalOS));
                float3 normalVS = normalize(TransformWorldToViewDir(normalWS));
                float2 direction = normalVS.xy;
                float length2 = length(direction);
                direction = length2 > 1e-4 ? direction / length2 : float2(0.0, 1.0);
                positionCS.xy += direction * (_OutlinePixels * 2.0 / _ScreenParams.y) * positionCS.w;
                output.positionCS = positionCS;
                return output;
            }

            half4 OutlineFrag(OutlineVaryings input) : SV_Target
            {
                clip(_OutlinePixels - 0.001h);
                return half4(_OutlineColor.rgb, 1.0h);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
