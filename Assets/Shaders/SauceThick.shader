// 짜서 얹는 두툼한 소스용 셰이더 (마요·스리라차 등, URP, WebGL 대응)
// - 불투명 + ZWrite On: 부피 있는 끈 메쉬끼리 정렬이 꼬이지 않게 (SauceGlaze는 얇은 막 전용)
// - 랩 라이팅 + 따뜻한 그늘색: 크림처럼 빛이 속으로 번지는 느낌, 흰 마요가 회색으로 죽지 않게
// - 투 로브 스페큘러: 넓고 약한 윤기 + 좁고 강한 하이라이트 → 끈을 따라 길게 빛나는 줄
// - 프레넬 림: 가장자리를 살짝 밝게 → 두께감
// - 정점 색 R = 접촉 그늘(AO): 네타에 닿는 아랫부분을 어둡게 → 표면 위에 얹힌 느낌
// - 색은 MaterialPropertyBlock(_BaseColor)으로 소스마다 바꿈
Shader "Sushi/SauceThick"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1, 0.97, 0.86, 1)
        _Wrap ("Wrap (속광)", Range(0, 1)) = 0.55
        _ShadowTint ("Shadow Tint (그늘색)", Color) = (0.86, 0.76, 0.62, 1)
        _Gloss ("Sharp Gloss", Range(16, 512)) = 80
        _SpecStrength ("Sharp Specular", Range(0, 2)) = 1.0
        _BroadGloss ("Broad Gloss", Range(2, 64)) = 12
        _BroadSpec ("Broad Specular", Range(0, 1)) = 0.2
        _Rim ("Rim", Range(0, 1)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Wrap;
                half4 _ShadowTint;
                half _Gloss;
                half _SpecStrength;
                half _BroadGloss;
                half _BroadSpec;
                half _Rim;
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

            half4 frag (Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                Light light = GetMainLight();
                half3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half ndl = dot(n, light.direction);

                // 랩 라이팅: 빛이 경계 너머까지 부드럽게 넘어감 (크림·페이스트의 속광)
                half wrap = saturate((ndl + _Wrap) / (1.0h + _Wrap));
                half3 tint = lerp(_ShadowTint.rgb, half3(1, 1, 1), saturate(ndl * 0.5h + 0.5h));

                half3 h = normalize(light.direction + v);
                half nh = saturate(dot(n, h));
                half spec = pow(nh, _Gloss) * _SpecStrength + pow(nh, _BroadGloss) * _BroadSpec;
                half fres = pow(1.0h - saturate(dot(n, v)), 4.0h) * _Rim;

                half ao = i.color.r;
                half3 albedo = _BaseColor.rgb;
                half3 ambient = SampleSH(n);
                half3 col = albedo * (ambient * ao + light.color * wrap * tint * 0.9h);
                col += light.color * spec * lerp(0.3h, 1.0h, ao);
                col += fres * (ambient + light.color * 0.4h) * lerp(albedo, half3(1, 1, 1), 0.5h) * ao;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
