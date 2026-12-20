// 네타 셰이더 (URP, WebGL 대응) — 디자인 문서 2.5 「조리 상태 = 머티리얼 변형」 (0크레딧)
// 기준 그림: Docs/DevLog/images/concept_salmon_cooking_states.png (사용자가 원하는 모습)
// - 생 네타 텍스처(_BaseMap)를 그대로 쓰고, 기준 그림의 느낌을 코드로 맞춘다
//   · 채도·밝기 보정 + 흰 지방 줄을 더 하얗게 → 주황 + 선명한 흰 줄
//   · 젖은 광택: 좁고 강한 하이라이트(반짝 점) + 넓은 은은한 광택 + 그늘 쪽 따뜻한 빛(살이 빛을 머금는 느낌)
// - 아부리(겉만 토치, _Cook > 0): 위를 향한 면만
//   · 익은 겉면이 연분홍·베이지로 하얗게 변함 (줄무늬는 비침)
//   · 갈색 그을음 얼룩 + 검은 탄 점 (물체 좌표 3D 노이즈 → UV 이음매와 무관, 초밥이 움직여도 고정)
//   · 녹은 기름이라 그을린 곳일수록 더 반짝임
// - _Tint: 전체 색 변화 (훈제·간장 절임 같은 다른 조리 상태도 같은 셰이더로 시험하기 위한 자리)
Shader "Sushi/NetaCooked"
{
    Properties
    {
        _BaseMap ("Base (생 네타 텍스처)", 2D) = "white" {}
        _Tint ("Tint (전체 색 변화)", Color) = (1, 1, 1, 1)
        _Saturation ("Saturation", Range(0, 2)) = 1.25
        _Brightness ("Brightness", Range(0.5, 2)) = 1.12
        _FatBoost ("Fat Stripe Whiten", Range(0, 1)) = 0.8
        [Header(Aburi)]
        _Cook ("Cook (0 = 생, 1 = 아부리)", Range(0, 1)) = 0
        _CookedColor ("Cooked Surface (익은 겉면)", Color) = (1.0, 0.72, 0.55, 1)
        _CharColor ("Char (갈색 그을음)", Color) = (0.45, 0.25, 0.11, 1)
        _BurntColor ("Burnt (검은 탄 점)", Color) = (0.13, 0.06, 0.03, 1)
        _CharScale ("Char Noise Scale (1/m)", Float) = 16
        _SpeckScale ("Speck Noise Scale (1/m)", Float) = 70
        _UpStart ("Up Facing Start (normal.y)", Range(0, 1)) = 0.2
        [Header(Lighting)]
        _Gloss ("Sharp Gloss", Range(8, 512)) = 220
        _SpecStrength ("Sharp Specular", Range(0, 3)) = 1.3
        _SheenGloss ("Broad Gloss", Range(2, 64)) = 14
        _SheenStrength ("Broad Specular", Range(0, 1)) = 0.12
        _WarmColor ("Shadow Warmth", Color) = (1, 0.45, 0.25, 1)
        _WarmStrength ("Shadow Warmth Strength", Range(0, 1)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _Tint;
            half _Saturation;
            half _Brightness;
            half _FatBoost;
            half _Cook;
            half4 _CookedColor;
            half4 _CharColor;
            half4 _BurntColor;
            float _CharScale;
            float _SpeckScale;
            half _UpStart;
            half _Gloss;
            half _SpecStrength;
            half _SheenGloss;
            half _SheenStrength;
            half4 _WarmColor;
            half _WarmStrength;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
            };

            // 값 노이즈 (3D) — 텍스처 없이 그을음 얼룩을 만든다
            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float ValueNoise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i + float3(0, 0, 0)), Hash(i + float3(1, 0, 0)), f.x),
                                 lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
                                 lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            float Fbm(float3 p)
            {
                float v = 0.0, a = 0.5;
                for (int k = 0; k < 4; k++) { v += a * ValueNoise(p); p = p * 2.03 + 7.1; a *= 0.5; }
                return v;   // 대략 0~1
            }

            Varyings vert (Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.positionOS = i.positionOS.xyz;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;

                // ── 생 네타: 기준 그림처럼 진한 주황 + 선명한 흰 줄 ──
                half lum = dot(tex, half3(0.299, 0.587, 0.114));
                // 흰 지방 줄 = 파랑·초록이 높은 밝은 픽셀 (주황 살은 파랑이 낮음)
                half fat = smoothstep(0.45, 0.7, min(tex.g, tex.b) + 0.15);
                half3 baseCol = lerp(lum.xxx, tex, _Saturation) * _Brightness;
                baseCol = lerp(baseCol, half3(1.0, 0.94, 0.88), fat * _FatBoost);
                baseCol = saturate(baseCol) * _Tint.rgb;

                // ── 아부리 ──
                half up = smoothstep(_UpStart, 0.85, n.y) * _Cook;
                float broad = Fbm(i.positionOS * _CharScale);             // 넓은 그을음 얼룩
                float speck = ValueNoise(i.positionOS * _SpeckScale);     // 작은 탄 점
                // 익은 겉면: 살이 하얗게 익어 연분홍·베이지로 (줄무늬는 밝기 차이로 비침)
                // 기준 그림: 주황빛이 남은 채 겉만 밝아짐 → 완전히 덮지 않고 절반쯤
                half3 cooked = _CookedColor.rgb * (0.8 + 0.3 * lum);
                half3 albedo = lerp(baseCol, cooked, up * 0.6);
                // 그을음은 곱하기가 아니라 갈색으로 칠함 (곱하면 분홍 위에서 붉은 얼룩이 됨)
                half charM = smoothstep(0.46, 0.68, broad) * up;
                albedo = lerp(albedo, _CharColor.rgb, charM * 0.75);
                // 탄 점: 그을음 근처에 촘촘한 점으로 흩뿌림
                half burnt = smoothstep(0.62, 0.85, speck) * smoothstep(0.4, 0.62, broad) * up;
                albedo = lerp(albedo, _BurntColor.rgb, burnt * 0.9);

                // ── 조명: 반 램버트 + 젖은 광택 ──
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light light = GetMainLight(shadowCoord);
                half atten = lerp(0.5, 1.0, light.shadowAttenuation);
                half3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half nl = dot(n, light.direction);
                half ndl = saturate(nl) * 0.6 + 0.4;
                half3 h = normalize(light.direction + v);
                half nh = saturate(dot(n, h));
                // 녹은 기름: 그을린 곳일수록 반짝임 (탄 점은 무광)
                half oily = 1.0 + charM * 0.5 - burnt * 0.8;
                half spec = (pow(nh, _Gloss) * _SpecStrength + pow(nh, _SheenGloss) * _SheenStrength) * oily;
                // 그늘 쪽 따뜻한 빛: 생선살이 빛을 머금은 듯 (익으면 줄어듦)
                half warm = saturate(1.0 - saturate(nl) * 1.5) * _WarmStrength * (1.0 - up * 0.6);

                half3 col = albedo * (SampleSH(n) + light.color * ndl * 0.85 * atten)
                          + albedo * _WarmColor.rgb * warm
                          + light.color * spec * atten;
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };

            float4 vert (Attributes i) : SV_POSITION
            {
                float3 posWS = TransformObjectToWorld(i.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(i.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
            }

            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 vert (float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
