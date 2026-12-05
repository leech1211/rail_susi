using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 꾸미기 부품 목록 (데이터). 슬롯별로 고를 수 있는 부품과 가격·색·모양을 에셋 하나에 둔다.
/// - 부품 추가 = 이 에셋에 항목 추가 (코드 수정 없음)
/// - id는 저장 키로 쓰이므로 한 번 정하면 바꾸지 않는다 (표시 이름은 자유롭게 변경 가능)
/// - 슬롯마다 첫 번째 항목이 기본(무료·처음부터 보유)
/// 기획서의 초밥 구성(모양 + 코어 재료 + 익힘 + 소스 + 토핑) 중 M2는 코어 재료·토핑만. 나머지 슬롯은 enum에 추가해 확장.
/// 레이싱 성능에는 영향 없음 (4차 결정) — 외형 전용.
/// </summary>
[CreateAssetMenu(menuName = "Sushi/Sushi Catalog", fileName = "SushiCatalog")]
public class SushiCatalog : ScriptableObject
{
    public enum Slot { Core, Topping }

    /// <summary>토핑 모양 (회색 박스 단계의 간단한 도형 조합 — 아트 단계에서 모델로 교체)</summary>
    public enum ToppingShape { None, Seeds, Scallion, Roe }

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

        [Header("모델 (있으면 도형 대신 사용 — 코어 재료)")]
        [Tooltip("GLB 안의 메쉬만 참조 (GLB 내장 2048 텍스처가 웹 빌드에 딸려 들어가지 않게)")]
        public Mesh mesh;
        [Tooltip("추출·축소한 텍스처를 쓴 별도 머티리얼 (M_*)")]
        public Material material;
        [Tooltip("모델의 긴 쪽이 초밥 진행 방향(Z)이 되도록 돌리는 각도")]
        public float modelYaw = 0f;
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

    public List<Part> PartsOf(Slot slot) => slot == Slot.Core ? cores : toppings;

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
