using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 초밥 외형 만들기: 밥 + 코어 재료(네타, 줄무늬) + 토핑을 간단한 도형으로 조립해 Visual 아래에 붙인다.
/// - 판정·이동과 무관 (SushiMover는 크기 값만 사용) → 외형을 바꿔도 레이싱 성능은 동일 (4차 결정)
/// - Visual의 연출(기울기·늘이기)은 부모인 Visual 트랜스폼에 걸리므로 조립한 부품도 함께 움직인다
/// - 색은 공용 머티리얼 하나 + MaterialPropertyBlock → 머티리얼 에셋이 늘지 않음
/// - followPlayerLoadout: 저장된 내 꾸미기(SushiLoadout)를 따라가며 바뀌면 다시 조립 (플레이어·미리보기용)
/// 아트 단계(M3)에서 부품별 모델로 바꿀 때는 Build 안의 도형 생성만 교체하면 된다.
/// </summary>
public class SushiAppearance : MonoBehaviour
{
    [SerializeField] SushiCatalog catalog;
    [Tooltip("부품을 붙일 대상 (초밥의 Visual 자식). 이 오브젝트의 기본 메쉬는 숨긴다")]
    [SerializeField] Transform visual;
    [Tooltip("저장된 내 꾸미기를 따라감")]
    [SerializeField] bool followPlayerLoadout = true;
    [Tooltip("초밥 크기 (m): 폭, 높이, 길이 — 비우면 Visual 스케일")]
    [SerializeField] Vector3 bodySize = Vector3.zero;

    const string PartsName = "AppearanceParts";
    // 네타 모델 상자: 높이(초밥 높이 대비)와 밥 윗부분과 겹치는 깊이 — 아치 모양 네타가 밥을 덮도록
    const float NetaModelHeight = 0.5f;
    const float NetaModelOverlap = 0.2f;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static Mesh cubeMesh, sphereMesh, cylinderMesh;

    Transform parts;
    MaterialPropertyBlock mpb;

    public SushiCatalog Catalog => catalog;

    void Awake()
    {
        if (visual == null) visual = transform;
    }

    void OnEnable()
    {
        if (followPlayerLoadout)
        {
            SushiLoadout.Changed += ApplyPlayerLoadout;
            ApplyPlayerLoadout();
        }
    }

    void OnDisable()
    {
        if (followPlayerLoadout) SushiLoadout.Changed -= ApplyPlayerLoadout;
    }

    void ApplyPlayerLoadout()
    {
        if (catalog == null) return;
        Build(SushiLoadout.Equipped(catalog, SushiCatalog.Slot.Core),
              SushiLoadout.Equipped(catalog, SushiCatalog.Slot.Topping));
    }

    /// <summary>지정한 부품으로 다시 조립.</summary>
    public void Build(SushiCatalog.Part core, SushiCatalog.Part topping)
    {
        if (catalog == null || visual == null) return;
        EnsureMeshes();
        mpb ??= new MaterialPropertyBlock();

        // 이전 부품 제거 후 새로 (꾸미기를 바꿀 때만 불리므로 비용 무시 가능)
        if (parts != null) { parts.gameObject.SetActive(false); Destroy(parts.gameObject); }
        var visualRenderer = visual.GetComponent<MeshRenderer>();
        if (visualRenderer != null) visualRenderer.enabled = false;

        // Visual은 (폭, 높이, 길이)로 늘려 둔 단위 큐브 → 부품 묶음에 역스케일을 걸어 안쪽을 미터 단위로 쓴다
        Vector3 vs = visual.localScale;
        Vector3 size = bodySize == Vector3.zero ? vs : bodySize;
        parts = new GameObject(PartsName).transform;
        parts.SetParent(visual, false);
        parts.localScale = new Vector3(1f / vs.x, 1f / vs.y, 1f / vs.z);

        float w = size.x, h = size.y, l = size.z;
        float bottom = -h * 0.5f;

        // 밥: 아래 64% (모든 초밥 공통). 모델이 있으면 모델을 같은 상자 크기에 맞춰 넣는다
        float riceH = h * 0.64f;
        var riceCenter = new Vector3(0f, bottom + riceH * 0.5f, 0f);
        var riceSize = new Vector3(w * 0.84f, riceH, l * 0.86f);
        if (catalog.riceMesh != null)
            FitMesh("Rice", catalog.riceMesh, catalog.riceMaterial, catalog.riceModelYaw, riceCenter, riceSize);
        else Box("Rice", riceCenter, riceSize, catalog.riceColor);

        // 네타 모델: 밥 윗부분을 감싸며 앞뒤로 늘어지는 아치 → 상자 아랫부분을 밥 윗부분과 겹친다
        if (core != null && core.mesh != null)
        {
            float coreH = h * NetaModelHeight;
            float coreBottom = bottom + riceH - h * NetaModelOverlap;
            FitMesh("Core", core.mesh, core.material, core.modelYaw,
                    new Vector3(0f, coreBottom + coreH * 0.5f, 0f), new Vector3(w * 0.96f, coreH, l * 1.08f));
            if (topping != null) BuildTopping(topping, coreBottom + coreH - 0.02f, w, l);
            return;
        }

        // 네타 (모델 없을 때 도형): 밥 위를 덮고 앞뒤·양옆으로 살짝 늘어짐
        float netaH = h * 0.2f;
        float netaY = bottom + riceH + netaH * 0.5f - 0.01f;
        Color coreColor = core != null ? core.color : Color.gray;
        Box("Core", new Vector3(0f, netaY, 0f), new Vector3(w * 1.02f, netaH, l * 1.03f), coreColor);
        float top = netaY + netaH * 0.5f;

        if (core != null && core.stripeColor.a > 0.01f)
        {
            for (int i = -1; i <= 1; i++)
                Box("Stripe", new Vector3(0f, top + 0.002f, i * l * 0.26f), new Vector3(w * 1.04f, 0.012f, l * 0.06f),
                    core.stripeColor, Quaternion.Euler(0f, 22f, 0f));
            top += 0.008f;
        }

        if (topping != null) BuildTopping(topping, top, w, l);
    }

    void BuildTopping(SushiCatalog.Part t, float top, float w, float l)
    {
        // 위치는 고정 시드로 흩뿌림 → 매번 같은 모양
        var rng = new System.Random(t.id.GetHashCode());
        float R(float min, float max) => min + (float)rng.NextDouble() * (max - min);

        switch (t.shape)
        {
            case SushiCatalog.ToppingShape.Seeds:   // 깨: 작은 알갱이 넓게
                for (int i = 0; i < 16; i++)
                    Piece(sphereMesh, "Seed", new Vector3(R(-w, w) * 0.4f, top + 0.008f, R(-l, l) * 0.42f),
                          new Vector3(0.035f, 0.018f, 0.05f), t.color, Quaternion.Euler(0f, R(0f, 180f), 0f));
                break;

            case SushiCatalog.ToppingShape.Scallion:   // 쪽파: 납작한 초록 고리 몇 개
                for (int i = 0; i < 9; i++)
                    Piece(cylinderMesh, "Scallion", new Vector3(R(-w, w) * 0.3f, top + 0.012f, R(-l, l) * 0.36f),
                          new Vector3(0.075f, 0.012f, 0.075f), t.color, Quaternion.Euler(R(-12f, 12f), 0f, R(-12f, 12f)));
                break;

            case SushiCatalog.ToppingShape.Roe:   // 날치알: 가운데 소복하게
                for (int i = 0; i < 22; i++)
                {
                    float a = R(0f, Mathf.PI * 2f), r = Mathf.Sqrt(R(0f, 1f));
                    var p = new Vector3(Mathf.Cos(a) * r * w * 0.3f, 0f, Mathf.Sin(a) * r * l * 0.3f);
                    p.y = top + 0.025f + (1f - r) * 0.035f;
                    Piece(sphereMesh, "Roe", p, Vector3.one * 0.055f, t.color, Quaternion.identity);
                }
                break;
        }
    }

    /// <summary>
    /// 부품 메쉬(밥·네타 모델)를 넣고, 메쉬 경계를 재서 주어진 상자(center, size)에 꼭 맞게 늘린다.
    /// → 모델 원본 크기·원점이 어떻든 초밥 크기 설정만 따르므로 모델을 바꿔 끼워도 코드 수정 없음.
    /// 색은 텍스처 그대로 (MaterialPropertyBlock 안 씀).
    /// </summary>
    void FitMesh(string name, Mesh mesh, Material material, float yaw, Vector3 center, Vector3 size)
    {
        // 크기를 맞출 바깥 묶음(fit) → 긴 쪽을 Z로 돌린 메쉬
        var fit = new GameObject(name).transform;
        fit.SetParent(parts, false);
        var go = new GameObject(name + "Mesh");
        go.layer = visual.gameObject.layer;
        var t = go.transform;
        t.SetParent(fit, false);
        var rot = Quaternion.Euler(0f, yaw, 0f);
        t.localRotation = rot;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material != null ? material : catalog.partMaterial;

        // 회전 후 경계 (y축 회전이라 8개 꼭짓점을 돌려 다시 감싼다)
        var mb = mesh.bounds;
        var b = new Bounds(rot * mb.center, Vector3.zero);
        for (int i = 0; i < 8; i++)
            b.Encapsulate(rot * (mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));

        var s = new Vector3(size.x / Mathf.Max(b.size.x, 1e-4f), size.y / Mathf.Max(b.size.y, 1e-4f), size.z / Mathf.Max(b.size.z, 1e-4f));
        fit.localScale = s;
        fit.localPosition = center - Vector3.Scale(b.center, s);
    }

    void Box(string name, Vector3 pos, Vector3 size, Color color) => Box(name, pos, size, color, Quaternion.identity);
    void Box(string name, Vector3 pos, Vector3 size, Color color, Quaternion rot) => Piece(cubeMesh, name, pos, size, color, rot);

    void Piece(Mesh mesh, string name, Vector3 pos, Vector3 scale, Color color, Quaternion rot)
    {
        var go = new GameObject(name);
        go.layer = visual.gameObject.layer;
        var t = go.transform;
        t.SetParent(parts, false);
        t.localPosition = pos;
        t.localRotation = rot;
        t.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = catalog.partMaterial;
        mr.shadowCastingMode = scale.y < 0.05f ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
        mpb.Clear();
        mpb.SetColor(BaseColorId, color);
        mpb.SetColor(ColorId, color);
        mr.SetPropertyBlock(mpb);
    }

    static void EnsureMeshes()
    {
        if (cubeMesh != null) return;
        cubeMesh = BuiltinMesh(PrimitiveType.Cube);
        sphereMesh = BuiltinMesh(PrimitiveType.Sphere);
        cylinderMesh = BuiltinMesh(PrimitiveType.Cylinder);
    }

    static Mesh BuiltinMesh(PrimitiveType type)
    {
        var tmp = GameObject.CreatePrimitive(type);
        var mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
        DestroyImmediate(tmp);
        return mesh;
    }
}
