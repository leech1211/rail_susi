// 초밥 소스용 셰이더 (URP, WebGL 대응)
// - 반투명 + 강한 하이라이트 → 간장·타레의 윤기
// - 정점 색 알파로 진하기를 조절 → 밥으로 흘러 번지는 자국을 메쉬 하나로 표현 (텍스처 없음)
// - 색은 MaterialPropertyBlock(_BaseColor)으로 소스마다 바꿈 → 머티리얼 에셋 1개
// - _MaskTex(알파 무늬): 붓자국·기름 얼룩처럼 메쉬보다 촘촘한 무늬 (코드로 만든 텍스처를 MaterialPropertyBlock으로)
Shader "Sushi/SauceGlaze"
{
    Properties
    {
        _BaseColor ("Color (A = 진하기)", Color) = (0.35, 0.17, 0.05, 0.7)
        _Gloss ("Gloss", Range(8, 256)) = 72
        _SpecStrength ("Specular", Range(0, 2)) = 0.9
        _MaskTex ("Mask (A)", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Gloss;
                half _SpecStrength;
                float4 _MaskTex_ST;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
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
                o.uv = i.uv;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                Light light = GetMainLight();
                half3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                // 반 램버트: 그늘진 쪽도 너무 어둡지 않게 (마요처럼 밝은 소스가 회색으로 보이지 않도록)
                half ndl = saturate(dot(n, light.direction)) * 0.6 + 0.4;
                half3 h = normalize(light.direction + v);
                half spec = pow(saturate(dot(n, h)), _Gloss) * _SpecStrength;

                half4 c = _BaseColor * i.color;
                c.a *= SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, i.uv).a;
                half3 col = c.rgb * (SampleSH(n) + light.color * ndl * 0.85) + light.color * spec * c.a;
                return half4(col, saturate(c.a + spec * c.a));
            }
            ENDHLSL
        }
    }
}
