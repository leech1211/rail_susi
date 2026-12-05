// 칠리 오일처럼 맑고 얇은 기름막 셰이더 (URP, WebGL 대응)
// - 1패스(곱하기): 비어-람베르트 흡수 — 투과색 = exp(-σ · 두께). 얇은 곳은 맑은 주황, 고인 곳은 진한 적갈색으로
//   밑의 네타 색에 곱해짐 → 연어 결이 비쳐 보임. σ는 소스 색에서 계산: σ = -ln(색)
// - 2패스(더하기): 작고 쨍한 하이라이트 + 프레넬 반사 (비스듬히 볼수록 반사가 셈)
// - 정점 색 A = 두께(0~1). 가장자리는 0이라 경계가 저절로 사라짐
// - 색은 MaterialPropertyBlock(_BaseColor)으로 소스마다 바꿈
Shader "Sushi/SauceOil"
{
    Properties
    {
        _BaseColor ("Color (흡수 기준색)", Color) = (0.58, 0.09, 0.03, 1)
        _Density ("Density (진하기)", Range(0, 4)) = 0.9
        _Gloss ("Gloss", Range(32, 1024)) = 160
        _SpecStrength ("Specular", Range(0, 4)) = 3
        _Reflect ("Fresnel Reflection", Range(0, 2)) = 0.9
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Density;
            half _Gloss;
            half _SpecStrength;
            half _Reflect;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            half4 color : COLOR;
        };

        Varyings vert (Attributes i)
        {
            Varyings o;
            VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
            o.positionCS = p.positionCS;
            o.positionWS = p.positionWS;
            o.normalWS = TransformObjectToWorldNormal(i.normalOS);
            o.color = i.color;
            return o;
        }
        ENDHLSL

        // 1) 흡수: 밑의 색에 투과색을 곱한다
        Pass
        {
            Name "OilAbsorb"
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor Zero
            ZWrite Off
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag (Varyings i) : SV_Target
            {
                half3 sigma = -log(max(_BaseColor.rgb, half3(0.02, 0.02, 0.02)));
                half3 t = exp(-sigma * i.color.a * _Density);
                return half4(t, 1);
            }
            ENDHLSL
        }

        // 2) 반사: 하이라이트 + 프레넬을 더한다
        Pass
        {
            Name "OilGloss"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag (Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                Light light = GetMainLight();
                half3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 h = normalize(light.direction + v);
                half spec = pow(saturate(dot(n, h)), _Gloss) * _SpecStrength;
                // 보조 「카메라 위쪽 조명」: 실제 빛 방향과 상관없이 어느 각도에서 봐도 기름이 반짝이게 (사진 조명의 소프트박스 역할)
                half3 lf = normalize(v + half3(0, 1.2h, 0));
                spec += pow(saturate(dot(reflect(-v, n), lf)), _Gloss * 0.6h) * _SpecStrength * 0.5h;
                half fres = 0.04h + 0.96h * pow(1.0h - saturate(dot(n, v)), 5.0h);
                half3 refl = SampleSH(reflect(-v, n)) * fres * _Reflect;
                half cover = saturate(i.color.a * 5.0h);   // 아주 얇은 가장자리는 반사도 사라짐
                return half4((light.color * spec + refl) * cover, 0);
            }
            ENDHLSL
        }
    }
}
