using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 꾸미기 부품 목록 (데이터). 슬롯별로 고를 수 있는 부품과 가격·색·모양을 에셋 하나에 둔다.
/// - 부품 추가 = 이 에셋에 항목 추가 (코드 수정 없음)
/// - id는 저장 키로 쓰이므로 한 번 정하면 바꾸지 않는다 (표시 이름은 자유롭게 변경 가능)
/// - 슬롯마다 첫 번째 항목이 기본(무료·처음부터 보유)
/// 기획서의 초밥 구성(모양 + 코어 재료 + 익힘 + 소스 + 토핑) 중 지금은 코어 재료·토핑·소스 + 네타 길이(확인용). 나머지 슬롯은 enum 뒤에 추가해 확장.
/// 레이싱 성능에는 영향 없음 (4차 결정) — 외형 전용.
/// </summary>
[CreateAssetMenu(menuName = "Sushi/Sushi Catalog", fileName = "SushiCatalog")]
public class SushiCatalog : ScriptableObject
{
    // 저장 키에 이름이 쓰이므로 이름은 바꾸지 않고 뒤에만 추가
    public enum Slot { Core, Topping, Length, Sauce }

    /// <summary>토핑 모양 (회색 박스 단계의 간단한 도형 조합 — 아트 단계에서 모델로 교체)</summary>
    public enum ToppingShape { None, Seeds, Scallion, Roe }

    /// <summary>
    /// 소스를 바르는 방식 (디자인 문서 2.6 ①). 소스는 모델 없이 「방식 × 색·광택」 데이터로만 정의한다.
    /// Brush 붓자국 / Zigzag 촘촘히 뿌린 줄 / Dots 점 찍기 / Dollop 한 숟갈 얹기 / Drip 코팅 + 밥으로 살짝 번짐
    /// Splash 표면에 퍼진 얼룩·흐른 자국 / Under 네타 밑 밥 위에 바름 (가장자리로 살짝 보임)
    /// Drizzle 짜서 얹은 두툼한 끈 (노즐 속도에 따라 굵기가 변하는 반타원 단면, 불투명 셰이더)
    /// Pour 묽게 부어 퍼진 층 (경로가 보이지 않고 가장자리가 불규칙한 웅덩이, 연어 마요 사진 참고)
    /// Oil 맑은 기름막이 골에 고이고 고춧가루가 가라앉음 (칠리 오일)
    /// 저장 데이터(카탈로그 에셋)에 숫자로 들어가므로 뒤에만 추가.
    /// </summary>
    public enum SauceStyle { None, Brush, Zigzag, Dots, Dollop, Drip, Splash, Under, Drizzle, Pour, Oil }

    [Serializable]
    public class Part
    {
        public string id;
        public string displayName;
        public int price;
        public Color color = Color.white;
        [Tooltip("코어 재료: 줄무늬 색 (알파 0이면 줄무늬 없음)")]
        public Color stripeColor = new Color(1f, 1f, 1f, 0f);
        [Tooltip("토핑 전용")]
        public ToppingShape shape;
        [Tooltip("길이 전용: 네타 길이 배율 (1 = 밥과 비슷, 1.4 = 길게 늘어짐, 1.8 = 밥을 다 덮음)")]
        public float length = 1f;
        [Tooltip("소스 전용: 바르는 방식. 색(color)의 알파 = 코팅·번짐 진하기")]
        public SauceStyle sauceStyle;

        [Header("모델 (있으면 도형 대신 사용 — 코어 재료)")]
        [Tooltip("GLB 안의 메쉬만 참조 (GLB 내장 2048 텍스처가 웹 빌드에 딸려 들어가지 않게)")]
        public Mesh mesh;
        [Tooltip("추출·축소한 텍스처를 쓴 별도 머티리얼 (M_*)")]
        public Material material;
        [Tooltip("모델의 긴 쪽이 초밥 진행 방향(Z)이 되도록 돌리는 각도")]
        public float modelYaw = 0f;
        [Tooltip("켜면 모델 비율을 그대로 두고 크기만 맞춘다 (얇게 휜 네타가 상자 높이로 늘어나 두꺼워지지 않게)")]
        public bool keepProportions;
    }

    [Tooltip("모든 부품이 같이 쓰는 머티리얼 (색은 MaterialPropertyBlock으로)")]
    public Material partMaterial;
    public Color riceColor = new Color(0.97f, 0.96f, 0.92f);

    [Header("밥 (모든 초밥 공통 — 꾸미기로 바꾸지 않는 부품)")]
    [Tooltip("밥 메쉬 (GLB 안의 메쉬). 비우면 riceColor 상자로 대신. " +
             "GLB 오브젝트가 아닌 메쉬만 참조 → GLB 내장 2048 텍스처가 웹 빌드에 딸려 들어가지 않음")]
    public Mesh riceMesh;
    [Tooltip("밥 머티리얼 (추출·축소한 텍스처 사용)")]
    public Material riceMaterial;
    [Tooltip("모델의 긴 쪽이 초밥 진행 방향(Z)이 되도록 돌리는 각도")]
    public float riceModelYaw = 0f;

    public List<Part> cores = new();
    public List<Part> toppings = new();
    [Tooltip("네타 길이 (모든 재료에 공통으로 적용). 밥 밖으로 나간 부분은 아래로 처진다")]
    public List<Part> lengths = new();
    [Tooltip("소스 (색·광택·바르는 방식만 가진 데이터 — 모델 없음)")]
    public List<Part> sauces = new();

    [Tooltip("소스 머티리얼 (Sushi/SauceGlaze: 반투명 + 광택, 정점 색 알파로 번짐 표현)")]
    public Material sauceMaterial;
    [Tooltip("두툼한 소스 머티리얼 (Sushi/SauceThick: 불투명 + 랩 라이팅 + 투 로브 광택) — Drizzle 방식용")]
    public Material sauceThickMaterial;
    [Tooltip("맑은 기름 머티리얼 (Sushi/SauceOil: 두께에 따른 흡수 곱하기 + 광택 더하기) — Oil 방식용")]
    public Material sauceOilMaterial;

    public List<Part> PartsOf(Slot slot) => slot switch
    {
        Slot.Core => cores,
        Slot.Topping => toppings,
        Slot.Length => lengths,
        _ => sauces,
    };

    public Part Find(Slot slot, string id)
    {
        var list = PartsOf(slot);
        foreach (var p in list) if (p.id == id) return p;
        return list.Count > 0 ? list[0] : null;
    }

    public Part Default(Slot slot)
    {
        var list = PartsOf(slot);
        return list.Count > 0 ? list[0] : null;
    }
}
