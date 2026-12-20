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
    // 처짐(Drape): 격자 해상도, 밥 속으로 살짝 파묻는 깊이(m), 밥 밖으로 나간 부분이 떨어지는 세기(1/m)
    // 격자가 촘촘하면 칸마다 정점이 1~2개뿐이라 밑면 대신 윗면을 재게 됨 → 성기게 (모델 정점 ~2,000개 기준)
    const int DrapeGrid = 9;
    const float DrapeSink = 0.006f;
    const float DrapeGravity = 2.2f;
    const float DrapeMaxLift = 0.02f;

    [Tooltip("네타 길이 배율 (1 = 밥과 비슷, 1.3~1.5 = 길게 늘어짐). 밥 밖으로 나간 부분은 아래로 처진다")]
    [SerializeField, Range(0.8f, 2.2f)] float netaLength = 1f;

    readonly List<Mesh> generatedMeshes = new();
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int MaskTexId = Shader.PropertyToID("_MaskTex");
    static readonly int SpecStrengthId = Shader.PropertyToID("_SpecStrength");
    static Mesh cubeMesh, sphereMesh, cylinderMesh;
    // 소스 셰이더는 정점 색 알파를 쓰므로 정점 색(흰색)을 넣은 복사본
    static Mesh coloredCube, coloredSphere;

    Transform parts;
    MaterialPropertyBlock mpb;

    public SushiCatalog Catalog => catalog;

    /// <summary>네타 길이 배율. 바꾼 뒤 Build를 다시 불러야 반영된다.</summary>
    public float NetaLength { get => netaLength; set => netaLength = value; }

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
        var length = SushiLoadout.Equipped(catalog, SushiCatalog.Slot.Length);
        if (length != null) netaLength = length.length;
        Build(SushiLoadout.Equipped(catalog, SushiCatalog.Slot.Core),
              SushiLoadout.Equipped(catalog, SushiCatalog.Slot.Topping),
              SushiLoadout.Equipped(catalog, SushiCatalog.Slot.Sauce));
    }

    /// <summary>지정한 부품으로 다시 조립. 순서: 밥 → 네타 → 소스 → 토핑</summary>
    public void Build(SushiCatalog.Part core, SushiCatalog.Part topping, SushiCatalog.Part sauce = null)
    {
        if (catalog == null || visual == null) return;
        EnsureMeshes();
        mpb ??= new MaterialPropertyBlock();

        // 이전 부품 제거 후 새로 (꾸미기를 바꿀 때만 불리므로 비용 무시 가능)
        if (parts != null) { parts.gameObject.SetActive(false); Destroy(parts.gameObject); }
        ReleaseGeneratedMeshes();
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

        // 네타 모델: 상자에 맞춰 넣은 뒤(길이 배율 적용) 밥 표면에 덮이도록 처지게 만든다 (Drape)
        if (core != null && core.mesh != null)
        {
            float coreH = h * NetaModelHeight;
            float coreBottom = bottom + riceH - h * NetaModelOverlap;
            var netaBox = new Vector3(w * 0.96f, coreH, l * 1.08f * netaLength);
            var netaM = core.keepProportions
                ? FitMatrixUniform(core.mesh, core.modelYaw, coreBottom, netaBox)
                : FitMatrix(core.mesh, core.modelYaw, new Vector3(0f, coreBottom + coreH * 0.5f, 0f), netaBox);
            bool hasRice = catalog.riceMesh != null;
            var riceM = hasRice ? FitMatrix(catalog.riceMesh, catalog.riceModelYaw, riceCenter, riceSize) : Matrix4x4.identity;
            var draped = DrapeOverRice(core.mesh, netaM, hasRice ? catalog.riceMesh : null, riceM, riceCenter, riceSize, bottom);
            float netaTop = AddBaked("Core", draped, core.material);
            netaTop = BuildSauce(sauce, draped, TopSampler(draped), netaTop,
                                 hasRice ? catalog.riceMesh : null, riceM, riceCenter, riceSize);
            if (topping != null) BuildTopping(topping, netaTop - 0.02f, w, l);
            return;
        }

        // 네타 (모델 없을 때 도형): 밥 위를 덮고 앞뒤·양옆으로 살짝 늘어짐
        float netaH = h * 0.2f;
        float netaY = bottom + riceH + netaH * 0.5f - 0.01f;
        Color coreColor = core != null ? core.color : Color.gray;
        // 도형은 처지지 않으므로 길이만 반영 (모델이 생기면 처짐까지 적용됨)
        Box("Core", new Vector3(0f, netaY, 0f), new Vector3(w * 1.02f, netaH, l * 1.03f * netaLength), coreColor);
        float top = netaY + netaH * 0.5f;

        if (core != null && core.stripeColor.a > 0.01f)
        {
            for (int i = -1; i <= 1; i++)
                Box("Stripe", new Vector3(0f, top + 0.002f, i * l * 0.26f), new Vector3(w * 1.04f, 0.012f, l * 0.06f),
                    core.stripeColor, Quaternion.Euler(0f, 22f, 0f));
            top += 0.008f;
        }

        // 도형 네타: 윗면 모양의 평면 메쉬(그리지 않음)를 만들어 모델 네타와 같은 소스 코드를 쓴다
        if (sauce != null && sauce.sauceStyle != SushiCatalog.SauceStyle.None && catalog.sauceMaterial != null)
        {
            var topPlane = FlatTop(w * 1.02f, l * 1.03f * netaLength, top);
            var riceM0 = catalog.riceMesh != null ? FitMatrix(catalog.riceMesh, catalog.riceModelYaw, riceCenter, riceSize) : Matrix4x4.identity;
            top = BuildSauce(sauce, topPlane, TopSampler(topPlane), top, catalog.riceMesh, riceM0, riceCenter, riceSize);
        }

        if (topping != null) BuildTopping(topping, top, w, l);
    }

    // ───────────────────────── 소스 ─────────────────────────
    // 디자인 문서 2.6: 소스 = 「바르는 방식 × 색·광택」. 모델 없이 네타·밥 메쉬에서 코드로 만든다 (0크레딧).

    const float SauceCoatOffset = 0.0025f;   // 코팅을 네타 표면 위로 띄우는 거리 (깜빡임 방지)

    /// <summary>
    /// 소스를 붙이고, 토핑을 올릴 새 윗면 높이를 돌려준다.
    /// neta: 부품 좌표로 옮긴(처진) 네타 메쉬. 도형 네타는 윗면 평면 메쉬(FlatTop)를 넘긴다.
    /// topAt(x, z): 네타 윗면 높이 (네타 밖이면 float.MinValue)
    /// 1차 검토 피드백(디자인 문서 2.6 ⑤): 「무엇을 했는지」가 한눈에 읽히도록 과장한다.
    /// </summary>
    float BuildSauce(SushiCatalog.Part sauce, Mesh neta, System.Func<float, float, float> topAt, float top,
                     Mesh rice, Matrix4x4 riceM, Vector3 riceCenter, Vector3 riceSize)
    {
        if (sauce == null || sauce.sauceStyle == SushiCatalog.SauceStyle.None || catalog.sauceMaterial == null || neta == null) return top;
        EnsureMeshes();
        int seed = sauce.id.GetHashCode();
        var rng = new System.Random(seed);
        float R(float min, float max) => min + (float)rng.NextDouble() * (max - min);

        Bounds nb = neta.bounds;
        float halfW = nb.extents.x, halfL = nb.extents.z;
        // 가운데는 밥 기준 (처진 네타는 앞뒤가 비대칭이라 경계 중심이 한쪽으로 쏠림)
        float cx = riceCenter.x, cz = riceCenter.z;
        float Top(float x, float z) { float t = topAt(x, z); return t > float.MinValue ? t : top; }

        switch (sauce.sauceStyle)
        {
            case SushiCatalog.SauceStyle.Brush:
                // 붓자국: 시작은 진하고 끝은 마른 붓처럼 갈라진 한 획 (네타 길이 방향)
                AddSauceMesh("SauceBrush", Coat(neta), sauce.color, BrushMask());
                return top + 0.002f;

            case SushiCatalog.SauceStyle.Drip:
                AddSauceMesh("SauceCoat", Coat(neta), sauce.color, null);
                // 밥은 네타 바로 아래 밥알 사이만 살짝 물든 정도 (구이 초밥 사진 참고)
                if (rice != null)
                {
                    // 번짐 진하기는 코팅과 따로 (흰 밥 위라 너무 옅으면 안 보이고, 진하면 밥이 소스에 덮인 듯 보임)
                    var stain = sauce.color; stain.a = 0.9f;
                    AddSauceMesh("SauceStain", RiceStain(rice, riceM, riceCenter, riceSize, seed), stain, null);
                }
                return top + 0.002f;

            case SushiCatalog.SauceStyle.Splash:
                // 표면을 따라 퍼진 얼룩·고임·흐른 자국 (소스 뿌린 만두 사진 참고)
                AddSauceMesh("SauceSplash", Coat(neta), sauce.color, SplashMask(seed));
                return top + 0.002f;

            case SushiCatalog.SauceStyle.Under:
                // 네타 밑 밥 윗면에 바른 층 → 네타 가장자리(앞뒤 끝 쪽) 아래로 조금 보인다
                if (rice != null) AddSauceMesh("SauceUnder", UnderLayer(rice, riceM, riceCenter, riceSize, seed), sauce.color, null);
                return top;

            case SushiCatalog.SauceStyle.Zigzag:
            {
                // 가는 줄을 촘촘하게 여러 번 가로질러 뿌림. 네타 폭보다 넓게 → 가장자리에서 아래로 흘러내림
                // 처진 끝은 폭이 좁아지므로 위치(z)마다 실제 네타 폭을 재서 그보다 살짝만 넓게
                const int Zigs = 14, Steps = 10;
                float spanL = halfL * 0.86f;
                var pts = new List<Vector3>();
                for (int k = 0; k <= Zigs * Steps; k++)
                {
                    float t = k / (float)(Zigs * Steps);
                    float tri = 1f - Mathf.Abs(t * Zigs % 2f - 1f);   // 0→1→0 삼각파
                    float z = nb.center.z + Mathf.Lerp(-spanL, spanL, t);
                    float side = Mathf.SmoothStep(0f, 1f, tri) * 2f - 1f;   // -1 ~ 1
                    float edge = LocalHalfWidth(topAt, cx, z, side, halfW);
                    float x = cx + side * edge * 1.06f + R(-0.004f, 0.004f);
                    pts.Add(new Vector3(x, DrapedTop(topAt, x, z, cx, halfW, top) + SauceThinRadius * 0.5f, z));
                }
                SmoothHeights(pts, SauceThinRadius);
                AddSauceMesh("SauceLine", Tube(pts, SauceThinRadius, 6), sauce.color, null);
                return top + SauceThinRadius;
            }

            case SushiCatalog.SauceStyle.Drizzle:
                if (catalog.sauceThickMaterial == null) return top;
                return BuildDrizzle(sauce, topAt, nb, cx, halfW, halfL, top, seed);

            case SushiCatalog.SauceStyle.Pour:
                if (catalog.sauceThickMaterial == null) return top;
                return BuildPour(sauce, neta, nb, cx, halfW, halfL, top, seed);

            case SushiCatalog.SauceStyle.Oil:
                if (catalog.sauceOilMaterial == null) return top;
                return BuildOil(sauce, neta, nb, cx, halfW, halfL, top, seed);

            case SushiCatalog.SauceStyle.Dots:
                for (int i = 0; i < 5; i++)
                {
                    float z = cz + Mathf.Lerp(-halfL, halfL, (i + 0.5f) / 5f) * 0.6f;
                    float x = cx + (i % 2 == 0 ? -1f : 1f) * halfW * R(0.1f, 0.4f);
                    float r = R(0.022f, 0.032f);
                    SaucePiece("SauceDot", coloredSphere, new Vector3(x, Top(x, z) + r * 0.25f, z), new Vector3(r * 2f, r * 0.9f, r * 2f), sauce.color);
                }
                return top + 0.01f;

            case SushiCatalog.SauceStyle.Dollop:
            {
                float y = Top(cx, cz) - 0.004f;
                float[] radii = { 0.075f, 0.055f, 0.032f };
                foreach (var r in radii)
                {
                    SaucePiece("SauceDollop", coloredSphere, new Vector3(cx, y + r * 0.45f, cz), new Vector3(r * 2f, r * 1.15f, r * 2f), sauce.color);
                    y += r * 0.75f;
                }
                return y;
            }
        }
        return top;
    }

    const float SauceThinRadius = 0.014f;   // 뿌린 줄 굵기 (반지름, m)

    // ── 짜서 얹은 소스 (Drizzle) ──
    const float DrizzleWidthRatio = 0.1f;    // 평균 반폭 / 네타 반폭 (네타 폭의 약 1/10 굵기의 끈)
    const float DrizzleHeightRatio = 1.05f;  // 높이 / 반폭 — 클수록 봉긋 (묽은 소스는 작게 → 납작하게 퍼짐)
    const float DrizzlePasses = 3f;          // 네타를 가로지르는 왕복 횟수
    const int DrizzleSamples = 320;          // 노즐 경로 샘플 수 (시간 등간격)
    const int DrizzleSides = 16;             // 단면 둘레 정점 수
    const int DrizzleCapRings = 5;           // 끝 반구 링 수

    /// <summary>
    /// 짜서 얹은 소스: 노즐이 지나간 경로를 따라 굵기가 변하는 반타원 끈.
    /// 1) 노즐 경로: 네타 길이 방향으로 나아가며 폭 방향으로 왕복 (시간 등간격 샘플)
    /// 2) 굵기 = 질량 보존: 단면적 A = Q / v → 반폭 a ∝ √(v̄ / v). 방향을 바꾸는 가장자리에서 느려져 굵게 맺힘
    /// 3) 높이: 네타 윗면을 따라가고(밖으로 나가면 아래로 처짐), 먼저 짠 줄과 겹치는 곳은 그 위로 올라탐
    /// 4) 단면: 위는 봉긋한 반타원 + 표면에 닿는 가장자리가 살짝 퍼진 발(표면 장력), 아래는 납작
    /// 5) 시작은 뭉툭한 방울, 끝은 가늘어지며 반구로 닫힘. 정점 색 R = 접촉 그늘
    /// 6) 끈 아래에 넓고 옅은 그림자 리본 → 네타 위에 얹힌 느낌
    /// </summary>
    float BuildDrizzle(SushiCatalog.Part sauce, System.Func<float, float, float> topAt, Bounds nb,
                       float cx, float halfW, float halfL, float top, int seed)
    {
        var rng = new System.Random(seed ^ 0x5a5a);
        float R(float min, float max) => min + (float)rng.NextDouble() * (max - min);
        const int N = DrizzleSamples;
        float spanL = halfL * 0.78f;
        float wob = R(0f, 6.28f);

        // 1) 노즐 경로 (위에서 본 XZ). 폭은 z마다 실제 네타 폭을 재되, 같은 z를 반복해 재지 않게 캐시
        var halfCache = new Dictionary<int, float>();
        float EdgeAt(float z, float side)
        {
            int key = Mathf.RoundToInt(z * 200f) * 2 + (side < 0f ? 0 : 1);
            if (!halfCache.TryGetValue(key, out var e)) halfCache[key] = e = LocalHalfWidth(topAt, cx, z, side, halfW);
            return e;
        }
        int passCount = Mathf.CeilToInt(DrizzlePasses * 2f) + 1;
        var reach = new float[passCount];
        for (int i = 0; i < passCount; i++) reach[i] = R(0.92f, 1.06f);   // 손으로 짠 듯 왕복마다 닿는 폭이 다름
        // 꺾이는 곳의 회전 반지름이 끈 굵기보다 작으면 단면 링이 서로 접혀 찢어짐 →
        // 꺾일 때만 노즐이 앞으로 더 나아가게(z에 sin 2φ 항) 해서 반지름 ≥ rMin 보장. 가운데는 살짝 S자로 휨 (손으로 짠 느낌)
        float phRate = DrizzlePasses * Mathf.PI * 2f, zRate = spanL * 2f;
        float rMin = halfW * DrizzleWidthRatio * 1.45f * 1.4f;
        float loopB = Mathf.Max(0f, (Mathf.Sqrt(rMin * halfW * phRate * phRate) - zRate) / (2f * phRate));
        var xz = new Vector2[N];
        for (int k = 0; k < N; k++)
        {
            float t = k / (N - 1f);
            float ph = t * phRate;
            float s = Mathf.Cos(ph);
            float z = nb.center.z + Mathf.Lerp(-spanL, spanL, t) + loopB * Mathf.Sin(2f * ph) + 0.008f * Mathf.Sin(t * 23f + wob);
            float r = reach[Mathf.Clamp((int)(ph / Mathf.PI + 0.5f), 0, passCount - 1)];
            float x = cx + s * EdgeAt(z, s) * r;
            xz[k] = new Vector2(x, z);
        }

        // 2) 굵기: 노즐 속도 v에 반비례하는 단면적 (+ 손떨림처럼 흐름이 조금씩 변함)
        var speed = new float[N];
        float vMean = 0f;
        for (int k = 0; k < N; k++)
        {
            var d = xz[Mathf.Min(k + 1, N - 1)] - xz[Mathf.Max(k - 1, 0)];
            speed[k] = Mathf.Max(d.magnitude, 1e-5f);
            vMean += speed[k];
        }
        vMean /= N;
        var a = new float[N];
        for (int k = 0; k < N; k++)
        {
            float flow = 1f + 0.3f * (ValueNoise(k * 0.09f, seed) - 0.5f);
            a[k] = halfW * DrizzleWidthRatio * Mathf.Clamp(Mathf.Sqrt(flow * vMean / speed[k]), 0.7f, 1.45f);
        }
        a = Smooth1D(a, 3);   // 흐름은 연속적 → 굵기도 부드럽게
        for (int k = 0; k < N; k++)
        {
            float t = k / (N - 1f);
            a[k] *= Mathf.Lerp(1.25f, 1f, Mathf.SmoothStep(0f, 1f, t / 0.04f));          // 시작: 처음 짤 때 뭉친 방울
            a[k] *= Mathf.Lerp(0.45f, 1f, Mathf.SmoothStep(0f, 1f, (1f - t) / 0.08f));   // 끝: 힘을 빼며 가늘어짐
        }

        // 3) 높이: 네타 윗면(밖이면 처짐) + 먼저 짠 줄 위로 올라탐
        var y = new float[N];
        for (int k = 0; k < N; k++) y[k] = DrapedTop(topAt, xz[k].x, xz[k].y, cx, halfW, top);
        y = Smooth1D(y, 2);
        var lift = new float[N];
        for (int k = 0; k < N; k++)
        {
            float pathLen = 0f;
            for (int j = k - 1; j >= 0; j--)
            {
                pathLen += (xz[j + 1] - xz[j]).magnitude;
                if (pathLen < (a[k] + a[j]) * 2f) continue;   // 바로 앞 구간(자기 자신)은 제외
                float reachR = (a[k] + a[j]) * 0.95f;
                float d = (xz[k] - xz[j]).magnitude;
                if (d >= reachR) continue;
                float o = Mathf.SmoothStep(0f, 1f, 1f - d / reachR);
                lift[k] = Mathf.Max(lift[k], o * a[j] * DrizzleHeightRatio * 0.8f + (y[j] + lift[j] - y[k]) * o);
            }
        }
        lift = Smooth1D(lift, 2);

        // 4) 링 (중심·접선·단면 축·반폭·스케일) — 앞뒤에 반구 뚜껑 링을 붙인다
        var centers = new List<Vector3>(); var tans = new List<Vector3>(); var ups = new List<Vector3>();
        var radii = new List<float>(); var scales = new List<float>();
        var pts = new Vector3[N];
        for (int k = 0; k < N; k++) pts[k] = new Vector3(xz[k].x, y[k] + Mathf.Max(lift[k], 0f), xz[k].y);
        Vector3 SurfaceUp(Vector3 p)
        {
            const float e = 0.008f;
            float hx0 = topAt(p.x - e, p.z), hx1 = topAt(p.x + e, p.z), hz0 = topAt(p.x, p.z - e), hz1 = topAt(p.x, p.z + e);
            if (hx0 == float.MinValue || hx1 == float.MinValue || hz0 == float.MinValue || hz1 == float.MinValue) return Vector3.up;
            var n = new Vector3(-(hx1 - hx0) / (2f * e), 1f, -(hz1 - hz0) / (2f * e)).normalized;
            return Vector3.Slerp(Vector3.up, n, 0.75f);
        }
        Vector3 Tan(int k) => (pts[Mathf.Min(k + 1, N - 1)] - pts[Mathf.Max(k - 1, 0)]).normalized;

        void AddRing(Vector3 c, Vector3 t, Vector3 up, float r, float sc)
        { centers.Add(c); tans.Add(t); ups.Add(up); radii.Add(r); scales.Add(sc); }

        float maxH = 0f;
        for (int k = 0; k < N; k++) maxH = Mathf.Max(maxH, a[k] * DrizzleHeightRatio + lift[k]);
        // 시작 뚜껑 (바깥 → 안쪽 순서)
        {
            var t0 = Tan(0); var up0 = SurfaceUp(pts[0]);
            for (int c = DrizzleCapRings; c >= 1; c--)
            {
                float f = c / (float)DrizzleCapRings;
                AddRing(pts[0] - t0 * (f * a[0] * 0.85f), t0, up0, a[0], Mathf.Sqrt(1f - f * f));
            }
        }
        for (int k = 0; k < N; k++) AddRing(pts[k], Tan(k), SurfaceUp(pts[k]), a[k], 1f);
        {
            var t1 = Tan(N - 1); var up1 = SurfaceUp(pts[N - 1]);
            for (int c = 1; c <= DrizzleCapRings; c++)
            {
                float f = c / (float)DrizzleCapRings;
                AddRing(pts[N - 1] + t1 * (f * a[N - 1] * 0.85f), t1, up1, a[N - 1], Mathf.Sqrt(1f - f * f));
            }
        }

        // 5) 단면 메쉬
        const int S = DrizzleSides;
        int rings = centers.Count;
        var verts = new Vector3[rings * S];
        var colors = new Color[verts.Length];
        for (int i = 0; i < rings; i++)
        {
            var t = tans[i];
            var side = Vector3.Cross(ups[i], t);
            side = side.sqrMagnitude < 1e-6f ? Vector3.right : side.normalized;
            var up = Vector3.Cross(t, side).normalized;
            float r = radii[i], hgt = r * DrizzleHeightRatio, sc = scales[i];
            // 중심을 표면보다 살짝 아래로 → 휜 표면에서도 가장자리가 뜨지 않음
            var c = centers[i] - up * (hgt * 0.08f);
            for (int s = 0; s < S; s++)
            {
                float ang = s / (float)S * Mathf.PI * 2f;
                float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                float u = cs * r * (1f + 0.16f * Mathf.Pow(1f - Mathf.Abs(sn), 3f));   // 표면에 닿는 가장자리 발
                float v = sn >= 0f ? Mathf.Pow(sn, 0.8f) * hgt : sn * hgt * 0.3f;          // 위는 봉긋, 아래는 납작
                verts[i * S + s] = c + (side * u + up * v) * sc;
                float ao = Mathf.Lerp(0.5f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.3f, 0.7f, sn)));
                colors[i * S + s] = new Color(ao, ao, ao, 1f);
            }
        }
        var tris = new List<int>(rings * S * 6);
        for (int i = 1; i < rings; i++)
        {
            int b0 = (i - 1) * S, b1 = i * S;
            for (int s = 0; s < S; s++)
            {
                int s1 = (s + 1) % S;
                // 바깥을 향하는 감김 (Unity: 시계 방향이 앞면)
                tris.Add(b0 + s); tris.Add(b1 + s1); tris.Add(b1 + s);
                tris.Add(b0 + s); tris.Add(b0 + s1); tris.Add(b1 + s1);
            }
        }
        var mesh = new Mesh { name = "SauceDrizzle" };
        mesh.vertices = verts;
        mesh.colors = colors;
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        // 끝 꼭짓점(스케일 0, 한 점에 모인 링)은 법선이 흐트러지므로 접선 방향으로
        var normals = mesh.normals;
        for (int s = 0; s < S; s++) { normals[s] = -tans[0]; normals[(rings - 1) * S + s] = tans[rings - 1]; }
        mesh.normals = normals;
        mesh.RecalculateBounds();
        generatedMeshes.Add(mesh);
        AddSauceMesh("SauceDrizzle", mesh, sauce.color, null, catalog.sauceThickMaterial);

        // 6) 접촉 그림자 리본: 끈보다 넓고, 가운데 진하고 가장자리로 사라짐
        var sv = new Vector3[N * 3];
        var sc2 = new Color[sv.Length];
        var st = new List<int>(N * 12);
        for (int k = 0; k < N; k++)
        {
            var up = SurfaceUp(pts[k]);
            var side = Vector3.Cross(up, Tan(k)).normalized;
            var basePt = new Vector3(xz[k].x, y[k] + 0.0015f, xz[k].y);
            float w = a[k] * 1.9f;
            sv[k * 3] = basePt - side * w; sv[k * 3 + 1] = basePt; sv[k * 3 + 2] = basePt + side * w;
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Min(k, N - 1 - k) / 6f);
            sc2[k * 3] = new Color(1f, 1f, 1f, 0f); sc2[k * 3 + 1] = new Color(1f, 1f, 1f, fade); sc2[k * 3 + 2] = new Color(1f, 1f, 1f, 0f);
            if (k == 0) continue;
            int p = (k - 1) * 3, q = k * 3;
            for (int j = 0; j < 2; j++)
            {
                st.Add(p + j); st.Add(q + j); st.Add(q + j + 1);
                st.Add(p + j); st.Add(q + j + 1); st.Add(p + j + 1);
            }
        }
        var shadow = new Mesh { name = "SauceDrizzleShadow" };
        shadow.vertices = sv;
        shadow.colors = sc2;
        var sn2 = new Vector3[sv.Length];
        for (int i = 0; i < sn2.Length; i++) sn2[i] = Vector3.up;
        shadow.normals = sn2;
        shadow.uv = new Vector2[sv.Length];
        shadow.SetTriangles(st, 0);
        shadow.RecalculateBounds();
        generatedMeshes.Add(shadow);
        AddSauceMesh("SauceDrizzleShadow", shadow, new Color(0.12f, 0.04f, 0.02f, 0.3f), null, catalog.sauceMaterial, 0f);

        return top + maxH;
    }

    // ── 부어서 퍼진 소스 (Pour: 연어 마요) ──
    const float PourCell = 0.012f;           // 높이맵 격자 간격 (m)
    const float PourThickRatio = 0.09f;      // 최대 두께 / 네타 반폭 — 묽어서 얇게 퍼짐
    const float PourStrokeRatio = 0.17f;     // 붓는 줄기 반폭 / 네타 반폭 — 블러로 넓게 퍼져 경로가 흐려짐
    const float PourPasses = 2.5f;           // 길이 방향으로 나아가며 폭 방향 왕복 횟수
    const float PourThreshold = 0.42f;       // 이 값 아래는 소스 없음 (높이면 연어가 더 드러남)

    /// <summary>
    /// 묽게 부어 퍼진 소스 (연어 마요 사진 참고): 줄 대신 하나로 이어진 얇은 층.
    /// 1) 네타 윗면을 위에서 본 격자에 래스터화 (윗면 높이맵)
    /// 2) 넓고 흔들리는 붓는 경로 + 고인 웅덩이를 가우시안으로 찍어 「소스 양」 장(field)을 만든다
    /// 3) 블러 = 퍼짐(점성 확산) → 줄기끼리 합쳐져 경로가 흐려짐
    /// 4) 노이즈를 섞은 문턱값으로 자름 → 불규칙한 가장자리, 군데군데 연어가 드러남
    /// 5) 두께 = 평평한 윗면 + 둥근 가장자리 (표면 장력): smoothstep(문턱 위 양)
    /// 메타볼을 2D 높이맵으로 만든 것과 같아서, 겹친 곳이 자연스럽게 녹아 합쳐진다.
    /// </summary>
    float BuildPour(SushiCatalog.Part sauce, Mesh neta, Bounds nb, float cx, float halfW, float halfL, float top, int seed)
    {
        var rng = new System.Random(seed ^ 0x3c3c);
        float R(float min, float max) => min + (float)rng.NextDouble() * (max - min);
        float cell = PourCell;
        float minX = nb.min.x - cell, minZ = nb.min.z - cell;
        int NX = Mathf.CeilToInt((nb.size.x + cell * 2f) / cell) + 1;
        int NZ = Mathf.CeilToInt((nb.size.z + cell * 2f) / cell) + 1;
        var topH = RasterTop(neta, minX, minZ, cell, NX, NZ);

        // 2) 소스 양
        var field = new float[NX, NZ];
        void Splat(float px, float pz, float r, float amp)
        {
            int x0 = Mathf.Max(0, (int)((px - minX - r * 2f) / cell)), x1 = Mathf.Min(NX - 1, (int)((px - minX + r * 2f) / cell) + 1);
            int z0 = Mathf.Max(0, (int)((pz - minZ - r * 2f) / cell)), z1 = Mathf.Min(NZ - 1, (int)((pz - minZ + r * 2f) / cell) + 1);
            float inv = 1f / (r * r);
            for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
            {
                float dx = minX + x * cell - px, dz = minZ + z * cell - pz;
                field[x, z] += amp * Mathf.Exp(-(dx * dx + dz * dz) * inv);
            }
        }
        // 넓은 리본 몇 줄: 폭 방향으로 가로지르며 길이 방향으로 나아감. 왕복마다 닿는 폭·굵기가 달라 경로가 규칙적이지 않게
        float stroke = halfW * PourStrokeRatio;
        float spanL = halfL * 0.7f, wob = R(0f, 6.28f), ph0 = R(-0.4f, 0.4f);
        const int M = 160;
        float pathLen = 0f, lastX = 0f, lastZ = 0f;
        for (int k = 0; k < M; k++)
        {
            float t = k / (M - 1f);
            float ph = ph0 + t * PourPasses * Mathf.PI * 2f;
            float reach = Mathf.Lerp(0.55f, 0.85f, ValueNoise(ph / Mathf.PI * 1.3f, seed + 5));
            float x = cx + Mathf.Cos(ph) * halfW * reach + halfW * 0.12f * (ValueNoise(t * 9f, seed) - 0.5f);
            float z = nb.center.z + Mathf.Lerp(-spanL, spanL, t) + halfL * 0.08f * Mathf.Sin(t * 13f + wob);
            float r = stroke * Mathf.Lerp(0.6f, 1.3f, ValueNoise(t * 11f + 3f, seed));
            Splat(x, z, r, 1f);
            if (k > 0) pathLen += Mathf.Sqrt((x - lastX) * (x - lastX) + (z - lastZ) * (z - lastZ));
            lastX = x; lastZ = z;
        }
        // 줄기 위에 고인 곳 몇 개 (흐름이 멈춘 곳) — 세기는 줄기 하나의 세기와 비슷하게
        float lineVal = stroke * 1.77f / Mathf.Max(pathLen / M, 1e-4f);
        for (int i = 0; i < 4; i++)
            Splat(cx + R(-0.5f, 0.5f) * halfW, nb.center.z + R(-0.65f, 0.65f) * halfL, stroke * R(0.9f, 1.4f), lineVal * R(0.5f, 0.9f));

        // 3) 퍼짐: 분리형 박스 블러 여러 번 ≈ 가우시안
        int blur = Mathf.Max(1, Mathf.RoundToInt(stroke * 0.45f / cell));
        for (int pass = 0; pass < 2; pass++) field = BoxBlur(field, NX, NZ, blur);

        // 정규화: 상위 값(90%)을 1로 → 웅덩이 하나가 전체 두께를 좌우하지 않게
        var vals = new List<float>();
        for (int x = 0; x < NX; x++) for (int z = 0; z < NZ; z++) if (field[x, z] > 1e-4f && topH[x, z] > float.MinValue) vals.Add(field[x, z]);
        if (vals.Count == 0) return top;
        vals.Sort();
        float norm = 1f / Mathf.Max(vals[(int)(vals.Count * 0.9f)], 1e-5f);

        // 4)·5) 두께
        float H = halfW * PourThickRatio;
        var thick = new float[NX, NZ];
        var edge = new float[NX, NZ];   // 문턱 위 양 (부호 있음) → 가장자리 윤곽 보간용
        float maxT = 0f;
        for (int x = 0; x < NX; x++) for (int z = 0; z < NZ; z++)
        {
            edge[x, z] = -1f;
            if (topH[x, z] == float.MinValue) continue;
            float px = minX + x * cell, pz = minZ + z * cell;
            float f = Mathf.Min(field[x, z] * norm, 1.3f);
            float n = Noise2(px / (stroke * 0.9f), pz / (stroke * 0.9f), seed) * 0.7f + Noise2(px / (stroke * 0.3f), pz / (stroke * 0.3f), seed + 7) * 0.3f;
            float e = f - (PourThreshold + (n - 0.5f) * 0.3f);
            edge[x, z] = e;
            if (e <= 0f) continue;
            // 둥근 가장자리(접촉각): 경계에서 가파르게 솟고 안쪽은 완만 (ease-out). 윗면은 양·잔물결에 따라 출렁 → 광택이 흐름
            float rise = 1f - Mathf.Pow(1f - Mathf.Clamp01(e / 0.3f), 2f);
            float ripple = 0.82f + 0.18f * Noise2(px / (stroke * 0.8f), pz / (stroke * 0.8f), seed + 13);
            thick[x, z] = H * rise * (0.55f + 0.45f * Mathf.Min(f, 1.2f)) * ripple;
            maxT = Mathf.Max(maxT, thick[x, z]);
        }

        // 얇은 가장자리는 살짝 어둡게 (네타 색이 비침)
        var mesh = HeightfieldMesh("SaucePour", topH, thick, edge, NX, NZ, minX, minZ, cell, th =>
        {
            float ao = Mathf.Lerp(0.72f, 1f, Mathf.Clamp01(th / Mathf.Max(H * 0.6f, 1e-5f)));
            return new Color(ao, ao, ao, 1f);
        });
        AddSauceMesh("SaucePour", mesh, sauce.color, null, catalog.sauceThickMaterial);
        return top + maxT;
    }

    /// <summary>
    /// 높이맵 소스 메쉬 (Pour·Oil 공용): 네타 윗면(topH) 위에 두께(thick)만큼 올린 격자 면.
    /// edge = 문턱 위 양(부호 있음). 두께 0인 바깥 정점은 문턱 교차점으로 당기고 표면 아래로 살짝 묻어 → 매끈하고 뜨지 않는 윤곽.
    /// colorOf(두께) = 정점 색.
    /// </summary>
    Mesh HeightfieldMesh(string name, float[,] topH, float[,] thick, float[,] edge, int NX, int NZ,
                         float minX, float minZ, float cell, System.Func<float, Color> colorOf)
    {
        // 메쉬: 소스가 있는 칸만
        var index = new int[NX, NZ];
        var verts = new List<Vector3>();
        var colors = new List<Color>();
        for (int x = 0; x < NX; x++) for (int z = 0; z < NZ; z++)
        {
            index[x, z] = -1;
            if (topH[x, z] == float.MinValue) continue;
            bool near = false;
            for (int ox = -1; ox <= 1 && !near; ox++) for (int oz = -1; oz <= 1; oz++)
            {
                int nx = x + ox, nz = z + oz;
                if (nx >= 0 && nz >= 0 && nx < NX && nz < NZ && thick[nx, nz] > 0f) { near = true; break; }
            }
            if (!near) continue;
            float th = thick[x, z];
            index[x, z] = verts.Count;
            // 가파른 옆면에서는 격자 사이 실제 네타 면이 격자보다 볼록해 얇은 소스를 뚫고 나옴(톱니) → 기울기만큼 더 띄운다
            float slope = 0f;
            if (x > 0 && topH[x - 1, z] > float.MinValue) slope = Mathf.Max(slope, Mathf.Abs(topH[x - 1, z] - topH[x, z]));
            if (x < NX - 1 && topH[x + 1, z] > float.MinValue) slope = Mathf.Max(slope, Mathf.Abs(topH[x + 1, z] - topH[x, z]));
            if (z > 0 && topH[x, z - 1] > float.MinValue) slope = Mathf.Max(slope, Mathf.Abs(topH[x, z - 1] - topH[x, z]));
            if (z < NZ - 1 && topH[x, z + 1] > float.MinValue) slope = Mathf.Max(slope, Mathf.Abs(topH[x, z + 1] - topH[x, z]));
            var pos = new Vector3(minX + x * cell, topH[x, z] + (th > 0f ? th + 0.001f + slope * 0.35f : -0.002f), minZ + z * cell);
            if (th <= 0f)
            {
                // 바깥 정점을 소스 쪽 이웃과의 문턱 교차점으로 당긴다 (마칭 스퀘어처럼) → 격자 계단 없이 매끈한 윤곽
                var shift = Vector2.zero; int cnt = 0;
                for (int ox = -1; ox <= 1; ox++) for (int oz = -1; oz <= 1; oz++)
                {
                    if (ox == 0 && oz == 0) continue;   // 대각선 이웃도 포함 (빠지면 대각선으로만 닿은 정점이 가시처럼 튀어나옴)
                    int nx = x + ox, nz = z + oz;
                    if (nx < 0 || nz < 0 || nx >= NX || nz >= NZ || thick[nx, nz] <= 0f) continue;
                    float e0 = edge[x, z], e1 = edge[nx, nz];
                    float s = Mathf.Clamp(e0 / Mathf.Min(e0 - e1, -1e-5f), 0f, 0.95f);   // e0 < 0 < e1 → 교차 비율
                    shift += new Vector2(ox, oz) * (s * cell); cnt++;
                }
                if (cnt > 0)
                {
                    shift /= cnt;
                    pos.x += shift.x; pos.z += shift.y;
                    // 당긴 자리의 윗면 높이 (이웃 사이 선형 보간)
                    int sx = Mathf.Clamp(x + (int)Mathf.Sign(shift.x), 0, NX - 1), sz = Mathf.Clamp(z + (int)Mathf.Sign(shift.y), 0, NZ - 1);
                    float tx = Mathf.Abs(shift.x) / cell, tz = Mathf.Abs(shift.y) / cell;
                    float hx = topH[sx, z] > float.MinValue ? topH[sx, z] : topH[x, z];
                    float hz = topH[x, sz] > float.MinValue ? topH[x, sz] : topH[x, z];
                    pos.y = topH[x, z] + (hx - topH[x, z]) * tx + (hz - topH[x, z]) * tz - 0.0015f;
                }
            }
            verts.Add(pos);
            colors.Add(colorOf(th));
        }
        var tris = new List<int>();
        for (int x = 0; x < NX - 1; x++) for (int z = 0; z < NZ - 1; z++)
        {
            int a = index[x, z], b = index[x, z + 1], c = index[x + 1, z], d = index[x + 1, z + 1];
            if (a < 0 || b < 0 || c < 0 || d < 0) continue;
            if (thick[x, z] <= 0f && thick[x, z + 1] <= 0f && thick[x + 1, z] <= 0f && thick[x + 1, z + 1] <= 0f) continue;
            tris.Add(a); tris.Add(b); tris.Add(c);
            tris.Add(c); tris.Add(b); tris.Add(d);
        }
        var mesh = new Mesh { name = name };
        if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetColors(colors);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        generatedMeshes.Add(mesh);
        return mesh;
    }

    // ── 맑은 기름 (Oil: 칠리 오일) ──
    const float OilThickRatio = 0.06f;   // 고인 곳 최대 두께 / 네타 반폭 — 거의 막
    const int OilFlowSteps = 14;         // 낮은 곳으로 흐르는 반복 수 (많을수록 골·가장자리로 더 모임)
    const float OilThreshold = 0.22f;    // 이 값 아래는 기름 없음
    const int OilFlakes = 20;            // 고춧가루 조각 수

    /// <summary>
    /// 칠리 오일: 묽은 기름이 위에서 떨어져 낮은 곳(연어 결 사이 골·가장자리)으로 흘러 고인 막 + 가라앉은 고춧가루.
    /// 1) 네타 윗면 높이맵 위에 몇 줄기로 떨어뜨린 양을 가우시안으로 찍고 살짝 퍼뜨림
    /// 2) 흐름: 칸마다 (윗면 + 기름 높이)가 낮은 이웃으로 낙차에 비례해 일부를 보냄 (얕은 물 흐름의 단순판)
    ///    → 골에 고이고 비탈엔 흐른 자국
    /// 3) 두께 = 양 (고원형이 아니라 양만큼) → 셰이더가 두께로 색을 정함 (비어-람베르트: 얇으면 주황, 고이면 적갈색)
    /// 4) 고춧가루: 두꺼운(고인) 칸에서 뽑아 반쯤 잠기게 → 기름 막 밑에 있어 같이 물듦
    /// </summary>
    float BuildOil(SushiCatalog.Part sauce, Mesh neta, Bounds nb, float cx, float halfW, float halfL, float top, int seed)
    {
        var rng = new System.Random(seed ^ 0x0f0f);
        float R(float min, float max) => min + (float)rng.NextDouble() * (max - min);
        float cell = PourCell;
        float minX = nb.min.x - cell, minZ = nb.min.z - cell;
        int NX = Mathf.CeilToInt((nb.size.x + cell * 2f) / cell) + 1;
        int NZ = Mathf.CeilToInt((nb.size.z + cell * 2f) / cell) + 1;
        var topH = RasterTop(neta, minX, minZ, cell, NX, NZ);
        bool In(int x, int z) => x >= 0 && z >= 0 && x < NX && z < NZ && topH[x, z] > float.MinValue;

        // 1) 떨어뜨린 양: 길이 방향으로 지나가며 흔들리는 줄기 2개 + 큰 방울
        var amt = new float[NX, NZ];
        void Splat(float px, float pz, float r, float a)
        {
            int x0 = Mathf.Max(0, (int)((px - minX - r * 2f) / cell)), x1 = Mathf.Min(NX - 1, (int)((px - minX + r * 2f) / cell) + 1);
            int z0 = Mathf.Max(0, (int)((pz - minZ - r * 2f) / cell)), z1 = Mathf.Min(NZ - 1, (int)((pz - minZ + r * 2f) / cell) + 1);
            float inv = 1f / (r * r);
            for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
            {
                if (!In(x, z)) continue;
                float dx = minX + x * cell - px, dz = minZ + z * cell - pz;
                amt[x, z] += a * Mathf.Exp(-(dx * dx + dz * dz) * inv);
            }
        }
        float r0 = halfW * 0.12f;
        for (int s = 0; s < 2; s++)
        {
            float off = (s == 0 ? -1f : 1f) * halfW * R(0.15f, 0.35f), ph = R(0f, 6.28f);
            for (int k = 0; k < 60; k++)
            {
                float t = k / 59f;
                float x = cx + off + halfW * 0.18f * Mathf.Sin(t * 9f + ph);
                float z = nb.center.z + Mathf.Lerp(-0.75f, 0.75f, t) * halfL;
                Splat(x, z, r0 * Mathf.Lerp(0.6f, 1.3f, ValueNoise(t * 8f + s * 5f, seed)), 1f);
            }
        }
        for (int i = 0; i < 6; i++) Splat(cx + R(-0.6f, 0.6f) * halfW, nb.center.z + R(-0.7f, 0.7f) * halfL, r0 * R(1f, 1.8f), R(3f, 6f));
        amt = BoxBlur(amt, NX, NZ, 1);

        // 정규화 (상위 90%를 1로)
        float Norm()
        {
            var vals = new List<float>();
            for (int x = 0; x < NX; x++) for (int z = 0; z < NZ; z++) if (In(x, z) && amt[x, z] > 1e-4f) vals.Add(amt[x, z]);
            if (vals.Count == 0) return 0f;
            vals.Sort();
            return 1f / Mathf.Max(vals[(int)(vals.Count * 0.9f)], 1e-5f);
        }
        float n0 = Norm();
        if (n0 == 0f) return top;
        for (int x = 0; x < NX; x++) for (int z = 0; z < NZ; z++) amt[x, z] *= n0;

        // 2) 흐름: 낙차가 있는 이웃으로 양의 일부를 보냄. 양 1 ≈ 높이 flowH (기름이 쌓이면 수면이 올라가 옆으로 번짐)
        float flowH = halfW * 0.03f;
        int[] ox4 = { 1, -1, 0, 0 }, oz4 = { 0, 0, 1, -1 };
        for (int it = 0; it < OilFlowSteps; it++)
        {
            var next = (float[,])amt.Clone();
            for (int x = 0; x < NX; x++) for (int z = 0; z < NZ; z++)
            {
                if (!In(x, z) || amt[x, z] <= 1e-4f) continue;
                float s0 = topH[x, z] + amt[x, z] * flowH;
                float drop = 0f;
                var d = new float[4];
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + ox4[k], nz = z + oz4[k];
                    if (!In(nx, nz)) continue;
                    d[k] = Mathf.Max(0f, s0 - (topH[nx, nz] + amt[nx, nz] * flowH));
                    drop += d[k];
                }
                if (drop <= 0f) continue;
                float outAmt = amt[x, z] * 0.3f * Mathf.Clamp01(drop / (cell * 0.5f));
                next[x, z] -= outAmt;
                for (int k = 0; k < 4; k++) if (d[k] > 0f) next[x + ox4[k], z + oz4[k]] += outAmt * d[k] / drop;
            }
            amt = next;
        }
        amt = BoxBlur(amt, NX, NZ, 1);   // 칸 단위 흐름이 남기는 줄무늬(번갈아 쌓임) 제거

        // 3) 두께 = 양. 가장자리는 노이즈 문턱으로 끊어 군데군데 맺힘
        float H = halfW * OilThickRatio;
        var thick = new float[NX, NZ];
        var edge = new float[NX, NZ];
        float maxA = 0f;
        for (int x = 0; x < NX; x++) for (int z = 0; z < NZ; z++)
        {
            edge[x, z] = -1f;
            if (!In(x, z)) continue;
            float px = minX + x * cell, pz = minZ + z * cell;
            float n = Noise2(px / (r0 * 1.5f), pz / (r0 * 1.5f), seed + 21);
            float e = amt[x, z] - (OilThreshold + (n - 0.5f) * 0.12f);
            edge[x, z] = e;
            if (e <= 0f) continue;
            float a = Mathf.Min(amt[x, z], 2.5f);
            // 고인 곳 가장자리가 둥글게 맺히고(메니스커스) 잔물결이 있어야 작은 하이라이트가 반짝임
            float ripple = 0.75f + 0.25f * Noise2(px / (r0 * 0.5f), pz / (r0 * 0.5f), seed + 29);
            thick[x, z] = H * a * Mathf.SmoothStep(0f, 1f, e / 0.1f) * ripple;
            maxA = Mathf.Max(maxA, a);
        }
        if (maxA <= 0f) return top;
        // 정점 색 A = 두께(0~1) → 셰이더 흡수량
        float aMax = H * Mathf.Min(maxA, 2.5f);
        var mesh = HeightfieldMesh("SauceOil", topH, thick, edge, NX, NZ, minX, minZ, cell,
                                   th => new Color(1f, 1f, 1f, Mathf.Clamp01(th / Mathf.Max(aMax * 0.7f, 1e-6f))));
        AddSauceMesh("SauceOil", mesh, sauce.color, null, catalog.sauceOilMaterial);

        // 4) 고춧가루: 두꺼운 칸일수록 잘 뽑히게 (가중 추첨), 반쯤 잠기게
        var cand = new List<Vector2Int>();
        var weight = new List<float>();
        float wSum = 0f;
        for (int x = 0; x < NX; x++) for (int z = 0; z < NZ; z++)
            if (thick[x, z] > aMax * 0.25f) { cand.Add(new Vector2Int(x, z)); float w = thick[x, z] * thick[x, z]; weight.Add(w); wSum += w; }
        Color[] flakeCols = { new Color(0.78f, 0.14f, 0.05f), new Color(0.35f, 0.05f, 0.03f), new Color(0.9f, 0.32f, 0.08f) };
        for (int i = 0; i < OilFlakes && cand.Count > 0; i++)
        {
            float pick = R(0f, wSum), acc = 0f;
            int ci = 0;
            for (; ci < cand.Count - 1; ci++) { acc += weight[ci]; if (acc >= pick) break; }
            var c = cand[ci];
            float px = minX + c.x * cell + R(-0.5f, 0.5f) * cell, pz = minZ + c.y * cell + R(-0.5f, 0.5f) * cell;
            float size = halfW * R(0.045f, 0.085f);
            // 기름 면 위로 살짝 드러나게: 완전히 잠기면 고인 곳의 진한 흡수색에 묻혀 안 보임
            Piece(coloredCube, "ChiliFlake", new Vector3(px, topH[c.x, c.y] + thick[c.x, c.y] + size * 0.04f, pz),
                  new Vector3(size, size * 0.18f, size * R(0.5f, 0.9f)), flakeCols[i % flakeCols.Length],
                  Quaternion.Euler(R(-12f, 12f), R(0f, 180f), R(-12f, 12f)));
        }
        return top + H;
    }

    /// <summary>네타 윗면을 격자에 래스터화: 칸 중심 위에서 내린 수직선이 만나는 가장 높은 점 (없으면 float.MinValue)</summary>
    static float[,] RasterTop(Mesh m, float minX, float minZ, float cell, int NX, int NZ)
    {
        var h = new float[NX, NZ];
        for (int x = 0; x < NX; x++) for (int z = 0; z < NZ; z++) h[x, z] = float.MinValue;
        var v = m.vertices;
        var t = m.triangles;
        for (int i = 0; i < t.Length; i += 3)
        {
            Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(d) < 1e-9f) continue;
            int x0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - minX) / cell));
            int x1 = Mathf.Min(NX - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - minX) / cell));
            int z0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - minZ) / cell));
            int z1 = Mathf.Min(NZ - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - minZ) / cell));
            for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
            {
                float px = minX + x * cell, pz = minZ + z * cell;
                float w0 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / d;
                float w1 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / d;
                float w2 = 1f - w0 - w1;
                if (w0 < 0f || w1 < 0f || w2 < 0f) continue;
                float y = w0 * a.y + w1 * b.y + w2 * c.y;
                if (y > h[x, z]) h[x, z] = y;
            }
        }
        return h;
    }

    static float[,] BoxBlur(float[,] src, int NX, int NZ, int r)
    {
        var tmp = new float[NX, NZ];
        var dst = new float[NX, NZ];
        for (int z = 0; z < NZ; z++) for (int x = 0; x < NX; x++)
        {
            float s = 0f; int n = 0;
            for (int o = -r; o <= r; o++) { int xx = x + o; if (xx < 0 || xx >= NX) continue; s += src[xx, z]; n++; }
            tmp[x, z] = s / n;
        }
        for (int x = 0; x < NX; x++) for (int z = 0; z < NZ; z++)
        {
            float s = 0f; int n = 0;
            for (int o = -r; o <= r; o++) { int zz = z + o; if (zz < 0 || zz >= NZ) continue; s += tmp[x, zz]; n++; }
            dst[x, z] = s / n;
        }
        return dst;
    }

    /// <summary>2D 값 노이즈 (0~1)</summary>
    static float Noise2(float x, float z, int seed)
    {
        int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
        float fx = x - ix, fz = z - iz;
        fx = fx * fx * (3f - 2f * fx); fz = fz * fz * (3f - 2f * fz);
        float H(int a, int b) => Hash01(a * 73856093 ^ b * 19349663 ^ seed * 83492791);
        return Mathf.Lerp(Mathf.Lerp(H(ix, iz), H(ix + 1, iz), fx), Mathf.Lerp(H(ix, iz + 1), H(ix + 1, iz + 1), fx), fz);
    }

    static float[] Smooth1D(float[] src, int radius)
    {
        var dst = new float[src.Length];
        for (int k = 0; k < src.Length; k++)
        {
            float sum = 0f; int cnt = 0;
            for (int o = -radius; o <= radius; o++) { sum += src[Mathf.Clamp(k + o, 0, src.Length - 1)]; cnt++; }
            dst[k] = sum / cnt;
        }
        return dst;
    }

    /// <summary>네타 위 높이. 네타 밖(가장자리 너머)이면 가장자리 높이에서 벗어난 거리만큼 아래로 → 줄이 흘러내림</summary>
    static float DrapedTop(System.Func<float, float, float> topAt, float x, float z, float cx, float halfW, float fallback)
    {
        float t = topAt(x, z);
        if (t > float.MinValue) return t;
        // 가운데 쪽으로 조금씩 들어가며 가장자리를 찾는다
        for (float s = 0.96f; s > 0.3f; s -= 0.04f)
        {
            float xi = cx + (x - cx) * s;
            t = topAt(xi, z);
            if (t > float.MinValue) return t - Mathf.Min(Mathf.Abs(x - xi) * 1.6f, 0.025f);
        }
        return fallback;
    }

    /// <summary>z 위치에서 네타 가장자리까지의 거리 (side 쪽 방향으로 바깥까지 걸어 나가며 잼)</summary>
    static float LocalHalfWidth(System.Func<float, float, float> topAt, float cx, float z, float side, float maxHalf)
    {
        float dir = side < 0f ? -1f : 1f, d = 0f;
        while (d < maxHalf && topAt(cx + dir * (d + 0.01f), z) > float.MinValue) d += 0.01f;
        return Mathf.Max(d, 0.02f);
    }

    /// <summary>줄 높이를 이웃 점과 섞어 매끄럽게 (가라앉지 않게 아래로는 조금만)</summary>
    static void SmoothHeights(List<Vector3> pts, float r)
    {
        var ys = new float[pts.Count];
        for (int k = 0; k < pts.Count; k++)
        {
            float sum = 0f; int cnt = 0;
            for (int o = -2; o <= 2; o++) { int j = Mathf.Clamp(k + o, 0, pts.Count - 1); sum += pts[j].y; cnt++; }
            ys[k] = Mathf.Max(sum / cnt, pts[k].y - r * 0.4f);
        }
        for (int k = 0; k < pts.Count; k++) pts[k] = new Vector3(pts[k].x, ys[k], pts[k].z);
    }

    /// <summary>도형 네타의 윗면 평면 (그리지 않고 소스 계산용): 폭 w × 길이 len, 높이 y</summary>
    Mesh FlatTop(float w, float len, float y)
    {
        const int NX = 12, NZ = 16;
        var verts = new Vector3[(NX + 1) * (NZ + 1)];
        var normals = new Vector3[verts.Length];
        for (int z = 0; z <= NZ; z++) for (int x = 0; x <= NX; x++)
        {
            verts[z * (NX + 1) + x] = new Vector3((x / (float)NX - 0.5f) * w, y, (z / (float)NZ - 0.5f) * len);
            normals[z * (NX + 1) + x] = Vector3.up;
        }
        var tris = new List<int>();
        for (int z = 0; z < NZ; z++) for (int x = 0; x < NX; x++)
        {
            int i = z * (NX + 1) + x;
            tris.Add(i); tris.Add(i + NX + 1); tris.Add(i + 1);
            tris.Add(i + 1); tris.Add(i + NX + 1); tris.Add(i + NX + 2);
        }
        var m = new Mesh { name = "FlatTop", vertices = verts, normals = normals };
        m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        generatedMeshes.Add(m);
        return m;
    }

    /// <summary>
    /// 네타 윗면 높이: 위에서 (x, z)로 내린 수직선이 네타 삼각형과 만나는 가장 높은 점 (레이캐스트와 같음, 콜라이더 없이).
    /// 격자·정점 방식은 정점 간격(약 2.5cm)이 넓어 비탈에서 줄이 2~3cm 떠 보였음.
    /// 꾸미기를 바꿀 때만 불리고 점 수십 개 × 삼각형 3천 개 수준이라 비용 무시 가능.
    /// </summary>
    static System.Func<float, float, float> TopSampler(Mesh m)
    {
        var verts = m.vertices;
        var tris = m.triangles;
        var b = m.bounds;
        return (px, pz) =>
        {
            if (px < b.min.x || px > b.max.x || pz < b.min.z || pz > b.max.z) return float.MinValue;
            float best = float.MinValue;
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 a = verts[tris[i]], c1 = verts[tris[i + 1]], c2 = verts[tris[i + 2]];
                // 위에서 본(XZ) 삼각형 안에 있는지 → 무게중심 좌표로 높이 보간
                float d = (c1.z - c2.z) * (a.x - c2.x) + (c2.x - c1.x) * (a.z - c2.z);
                if (Mathf.Abs(d) < 1e-9f) continue;
                float w0 = ((c1.z - c2.z) * (px - c2.x) + (c2.x - c1.x) * (pz - c2.z)) / d;
                float w1 = ((c2.z - a.z) * (px - c2.x) + (a.x - c2.x) * (pz - c2.z)) / d;
                float w2 = 1f - w0 - w1;
                if (w0 < 0f || w1 < 0f || w2 < 0f) continue;
                float y = w0 * a.y + w1 * c1.y + w2 * c2.y;
                if (y > best) best = y;
            }
            return best;
        };
    }

    /// <summary>
    /// 네타 윗면 껍데기: 위를 향한 면만 복사해 표면 위로 살짝 띄운다. 옆면으로 갈수록 옅어짐 (정점 알파).
    /// UV는 위에서 본 평면 투영 — u = 길이 방향(0~1), v = 폭 방향(0~1) → 붓자국·얼룩 무늬 텍스처를 그대로 입힌다.
    /// </summary>
    Mesh Coat(Mesh neta)
    {
        var verts = neta.vertices;
        var normals = neta.normals;
        var b = neta.bounds;
        var colors = new Color[verts.Length];
        var uvs = new Vector2[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.55f, normals[i].y));
            colors[i] = new Color(1f, 1f, 1f, a);
            uvs[i] = new Vector2((verts[i].z - b.min.z) / Mathf.Max(b.size.z, 1e-4f), (verts[i].x - b.min.x) / Mathf.Max(b.size.x, 1e-4f));
            verts[i] += normals[i] * SauceCoatOffset;
        }
        var mesh = ShellMesh(neta.name + "_Coat", verts, normals, colors, neta.triangles);
        mesh.uv = uvs;
        return mesh;
    }

    /// <summary>밥 메쉬를 부품 좌표로 옮기고, 꼭대기 높이·둘레 각도를 함께 돌려준다 (번짐·밑에 바르기 공용)</summary>
    void RiceShell(Mesh rice, Matrix4x4 riceM, out Vector3[] verts, out Vector3[] normals, out float topY)
    {
        var src = rice.vertices;
        var srcN = rice.normals;
        var nM = riceM.inverse.transpose;
        verts = new Vector3[src.Length];
        normals = new Vector3[src.Length];
        topY = float.MinValue;
        for (int i = 0; i < src.Length; i++)
        {
            verts[i] = riceM.MultiplyPoint3x4(src[i]);
            normals[i] = nM.MultiplyVector(srcN[i]).normalized;
            topY = Mathf.Max(topY, verts[i].y);
        }
    }

    static float Hash01(int x)
    {
        unchecked { x = (x << 13) ^ x; return ((x * (x * x * 15731 + 789221) + 1376312589) & 0x7fffffff) / 2147483647f; }
    }

    /// <summary>
    /// 밥 번짐 (1차 피드백: 너무 심함 → 구이 초밥 사진처럼).
    /// 네타 바로 아래 밥 윗부분만 옅게 물들고, 정점마다 진하기가 달라 밥알 사이에 스민 듯 얼룩덜룩하게.
    /// </summary>
    Mesh RiceStain(Mesh rice, Matrix4x4 riceM, Vector3 riceCenter, Vector3 riceSize, int seed)
    {
        RiceShell(rice, riceM, out var verts, out var normals, out float topY);
        var rng = new System.Random(seed);
        float p1 = (float)rng.NextDouble() * 6.28f, p2 = (float)rng.NextDouble() * 6.28f;
        float hw = riceSize.x * 0.5f, hl = riceSize.z * 0.5f, H = riceSize.y;
        var colors = new Color[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            var v = verts[i];
            float ang = Mathf.Atan2((v.z - riceCenter.z) / hl, (v.x - riceCenter.x) / hw);
            float n = 0.5f + 0.3f * Mathf.Sin(ang * 3f + p1) + 0.2f * Mathf.Sin(ang * 8f + p2);
            // 처진 네타가 밥 옆면 위쪽 약 60%를 덮으므로(측정값), 그 가장자리 바로 아래 띠만 보이게: 높이의 75~95%
            float reach = H * Mathf.Lerp(0.75f, 0.95f, Mathf.Clamp01(n));
            float depth = topY - v.y;
            float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(reach * 0.72f, reach, depth));
            a *= Mathf.Lerp(0.3f, 1f, Hash01(i * 7 + seed));    // 밥알마다 다르게 물듦
            colors[i] = new Color(1f, 1f, 1f, a);
            verts[i] += normals[i] * 0.002f;
        }
        return ShellMesh(rice.name + "_Stain", verts, normals, colors, rice.triangles);
    }

    /// <summary>
    /// 밑에 바르기 (와사비): 밥 윗면에 두툼한 층. 네타에 거의 가려지고 앞뒤 끝 쪽만 조금 더 내려와 보인다.
    /// </summary>
    Mesh UnderLayer(Mesh rice, Matrix4x4 riceM, Vector3 riceCenter, Vector3 riceSize, int seed)
    {
        RiceShell(rice, riceM, out var verts, out var normals, out float topY);
        var rng = new System.Random(seed);
        float p1 = (float)rng.NextDouble() * 6.28f;
        float hw = riceSize.x * 0.5f, hl = riceSize.z * 0.5f, H = riceSize.y;
        var colors = new Color[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            var v = verts[i];
            float zn = Mathf.Abs(v.z - riceCenter.z) / hl;             // 0 가운데 ~ 1 앞뒤 끝
            float ang = Mathf.Atan2((v.z - riceCenter.z) / hl, (v.x - riceCenter.x) / hw);
            float reach = H * (0.30f + 0.16f * zn * zn + 0.03f * Mathf.Sin(ang * 5f + p1));
            float depth = topY - v.y;
            float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(reach * 0.85f, reach, depth));
            colors[i] = new Color(1f, 1f, 1f, a);
            // 바른 페이스트 두께: 위쪽일수록 두툼하게 부풀림 (밥알 사이를 메움)
            verts[i] += normals[i] * Mathf.Lerp(0.003f, 0.008f, a);
        }
        return ShellMesh(rice.name + "_Under", verts, normals, colors, rice.triangles);
    }

    // ── 무늬 텍스처 (코드로 생성, 한 번만 만들어 공유). u = 길이 방향, v = 폭 방향 ──

    static Texture2D brushMask;
    static readonly Dictionary<int, Texture2D> splashMasks = new();

    static float ValueNoise(float x, int seed)
    {
        int i = Mathf.FloorToInt(x);
        float f = x - i;
        f = f * f * (3f - 2f * f);
        return Mathf.Lerp(Hash01(i * 374761 + seed), Hash01((i + 1) * 374761 + seed), f);
    }

    /// <summary>
    /// 붓자국 (1차 피드백: 붓질의 경로가 보여야 함, 먹 붓자국 사진 참고).
    /// 한쪽 끝에서 진하고 뭉툭하게 시작 → 붓털 줄마다 다른 지점에서 먹이 말라 → 끝은 가늘게 갈라진 줄무늬.
    /// </summary>
    static Texture2D BrushMask()
    {
        if (brushMask != null) return brushMask;
        const int W = 256, H = 128;
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
        {
            float v = y / (H - 1f);
            // 붓털 줄: 몇 줄씩 묶여 같은 곳에서 마름 (줄무늬 굵기)
            float dry = Mathf.Lerp(0.38f, 0.92f, ValueNoise(y * 0.35f, 11)) + (Hash01(y + 99) - 0.5f) * 0.08f;
            float start = 0.03f + 0.05f * ValueNoise(y * 0.2f, 23);
            for (int x = 0; x < W; x++)
            {
                float u = x / (W - 1f);
                float centre = 0.5f + 0.07f * Mathf.Sin(u * Mathf.PI);                     // 살짝 휜 획
                float half = Mathf.Lerp(0.40f, 0.30f, u) + 0.025f * Mathf.Sin(u * 23f + 1.7f) + 0.015f * Mathf.Sin(u * 61f);
                float d = Mathf.Abs(v - centre);
                float a = 0f;
                if (d < half && u > start)
                {
                    if (u < dry) a = 1f;
                    else
                    {
                        float t = (u - dry) / Mathf.Max(1f - dry, 1e-3f);                // 마른 구간 진행도
                        float n = ValueNoise(u * 9f + y * 7.3f, 37);
                        a = n > Mathf.Lerp(0.2f, 0.9f, t) ? 1f : 0f;
                    }
                    a *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(half, half - 0.03f, d));  // 가장자리 부드럽게
                    a *= Mathf.Lerp(1f, 0.8f, u);                                          // 끝으로 갈수록 먹이 옅어짐
                }
                px[y * W + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        brushMask = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "SauceBrushMask", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        brushMask.SetPixels32(px);
        brushMask.Apply(false, true);
        return brushMask;
    }

    /// <summary>
    /// 뿌린 얼룩 (1차 피드백: 소스 뿌린 만두 사진 참고).
    /// 폭 방향으로 가로지르는 구불구불한 줄기 몇 개 + 줄기 위에 고인 웅덩이 + 흩어진 방울.
    /// </summary>
    static Texture2D SplashMask(int seed)
    {
        if (splashMasks.TryGetValue(seed, out var cached) && cached != null) return cached;
        const int W = 256, H = 128;
        var alpha = new float[W * H];
        var rng = new System.Random(seed);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        void Blob(float cu, float cv, float ru, float rv, float strength)
        {
            int x0 = Mathf.Max(0, (int)((cu - ru) * W)), x1 = Mathf.Min(W - 1, (int)((cu + ru) * W) + 1);
            int y0 = Mathf.Max(0, (int)((cv - rv) * H)), y1 = Mathf.Min(H - 1, (int)((cv + rv) * H) + 1);
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
            {
                float du = (x / (W - 1f) - cu) / ru, dv = (y / (H - 1f) - cv) / rv;
                float d = Mathf.Sqrt(du * du + dv * dv);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 0.75f, d)) * strength;
                alpha[y * W + x] = Mathf.Max(alpha[y * W + x], a);
            }
        }

        // 줄기: 폭 방향(v)으로 가로지르며 흔들림, 굵기가 변하고 군데군데 고임
        int streams = 4;
        for (int s = 0; s < streams; s++)
        {
            float u0 = Mathf.Lerp(0.18f, 0.82f, (s + R(0.2f, 0.8f)) / streams);
            float slope = R(-0.15f, 0.15f), phase = R(0f, 6.28f);
            float v0 = R(0.05f, 0.2f), v1 = R(0.8f, 0.95f);
            for (float v = v0; v <= v1; v += 0.004f)
            {
                float u = u0 + slope * (v - 0.5f) + 0.035f * Mathf.Sin(v * 9f + phase);
                float thick = Mathf.Lerp(0.008f, 0.02f, ValueNoise(v * 7f + s * 13f, seed));
                Blob(u, v, thick, thick * 2f, R(0.75f, 0.95f));
            }
            for (int p = 0; p < 3; p++)
            {
                float v = R(v0, v1);
                float u = u0 + slope * (v - 0.5f) + 0.035f * Mathf.Sin(v * 9f + phase);
                Blob(u + R(-0.01f, 0.01f), v, R(0.025f, 0.045f), R(0.05f, 0.09f), R(0.8f, 1f));
            }
        }
        // 흩어진 작은 방울
        for (int i = 0; i < 14; i++) Blob(R(0.08f, 0.92f), R(0.15f, 0.85f), R(0.006f, 0.014f), R(0.012f, 0.028f), R(0.7f, 1f));

        var px = new Color32[W * H];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha[i]) * 255f));
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "SauceSplashMask", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        tex.SetPixels32(px);
        tex.Apply(false, true);
        splashMasks[seed] = tex;
        return tex;
    }

    /// <summary>알파가 거의 0인 삼각형은 버린 껍데기 메쉬 (반투명 그리기 양 줄이기)</summary>
    Mesh ShellMesh(string name, Vector3[] verts, Vector3[] normals, Color[] colors, int[] tris)
    {
        var kept = new List<int>(tris.Length);
        for (int i = 0; i < tris.Length; i += 3)
        {
            if (colors[tris[i]].a < 0.01f && colors[tris[i + 1]].a < 0.01f && colors[tris[i + 2]].a < 0.01f) continue;
            kept.Add(tris[i]); kept.Add(tris[i + 1]); kept.Add(tris[i + 2]);
        }
        var mesh = new Mesh { name = name };
        if (verts.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.vertices = verts;
        mesh.normals = normals;
        mesh.colors = colors;
        mesh.SetTriangles(kept, 0);
        mesh.RecalculateBounds();
        generatedMeshes.Add(mesh);
        return mesh;
    }

    /// <summary>점을 이은 둥근 관 (마요 줄). 양 끝은 반구 대신 납작한 뚜껑.</summary>
    Mesh Tube(List<Vector3> pts, float r, int sides)
    {
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i < pts.Count; i++)
        {
            var t = (pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
            var side = Vector3.Cross(Vector3.up, t);
            side = side.sqrMagnitude < 1e-6f ? Vector3.right : side.normalized;
            var up = Vector3.Cross(t, side);
            for (int s = 0; s < sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2f;
                var dir = Mathf.Cos(a) * side + Mathf.Sin(a) * up;
                verts.Add(pts[i] + new Vector3(dir.x * r, dir.y * r * 0.75f, dir.z * r));   // 살짝 납작하게 (짜낸 소스)
                normals.Add(dir);
            }
            if (i == 0) continue;
            int b0 = (i - 1) * sides, b1 = i * sides;
            for (int s = 0; s < sides; s++)
            {
                int s1 = (s + 1) % sides;
                tris.Add(b0 + s); tris.Add(b1 + s); tris.Add(b1 + s1);
                tris.Add(b0 + s); tris.Add(b1 + s1); tris.Add(b0 + s1);
            }
        }
        // 끝 뚜껑
        for (int end = 0; end < 2; end++)
        {
            int ring = end == 0 ? 0 : (pts.Count - 1) * sides;
            var n = end == 0 ? (pts[0] - pts[1]).normalized : (pts[^1] - pts[^2]).normalized;
            int c = verts.Count;
            verts.Add(end == 0 ? pts[0] : pts[^1]); normals.Add(n);
            for (int s = 0; s < sides; s++)
            {
                int s1 = (s + 1) % sides;
                if (end == 0) { tris.Add(c); tris.Add(ring + s1); tris.Add(ring + s); }
                else { tris.Add(c); tris.Add(ring + s); tris.Add(ring + s1); }
            }
        }
        var colors = new Color[verts.Count];
        for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
        var mesh = new Mesh { name = "SauceLine" };
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.colors = colors;
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        generatedMeshes.Add(mesh);
        return mesh;
    }

    void AddSauceMesh(string name, Mesh mesh, Color color, Texture mask, Material material = null, float specular = -1f)
    {
        var go = new GameObject(name);
        go.layer = visual.gameObject.layer;
        go.transform.SetParent(parts, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material != null ? material : catalog.sauceMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mpb.Clear();
        mpb.SetColor(BaseColorId, color);
        if (mask != null) mpb.SetTexture(MaskTexId, mask);
        if (specular >= 0f) mpb.SetFloat(SpecStrengthId, specular);
        mr.SetPropertyBlock(mpb);
    }

    void SaucePiece(string name, Mesh mesh, Vector3 pos, Vector3 scale, Color color)
    {
        var go = new GameObject(name);
        go.layer = visual.gameObject.layer;
        go.transform.SetParent(parts, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = catalog.sauceMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mpb.Clear();
        mpb.SetColor(BaseColorId, color);
        mr.SetPropertyBlock(mpb);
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

    /// <summary>
    /// FitMesh와 같은 맞춤을 행렬 하나로: 메쉬 좌표 → 부품 묶음(미터) 좌표.
    /// 처짐처럼 정점을 직접 바꿀 부품은 이 행렬로 미리 옮겨 둔 뒤 변형한다.
    /// </summary>
    /// <summary>
    /// 비율을 지키며 맞춘다: 폭·길이 중 먼저 닿는 쪽에 맞춘 한 배율을 세 축에 똑같이 쓰고, 밑면을 bottomY에 둔다.
    /// </summary>
    static Matrix4x4 FitMatrixUniform(Mesh mesh, float yaw, float bottomY, Vector3 size)
    {
        var rot = Quaternion.Euler(0f, yaw, 0f);
        var mb = mesh.bounds;
        var b = new Bounds(rot * mb.center, Vector3.zero);
        for (int i = 0; i < 8; i++)
            b.Encapsulate(rot * (mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
        float s = Mathf.Min(size.x / Mathf.Max(b.size.x, 1e-4f), size.z / Mathf.Max(b.size.z, 1e-4f));
        var center = new Vector3(0f, bottomY + b.size.y * s * 0.5f, 0f);
        return Matrix4x4.TRS(center - b.center * s, Quaternion.identity, Vector3.one * s) * Matrix4x4.Rotate(rot);
    }

    static Matrix4x4 FitMatrix(Mesh mesh, float yaw, Vector3 center, Vector3 size)
    {
        var rot = Quaternion.Euler(0f, yaw, 0f);
        var mb = mesh.bounds;
        var b = new Bounds(rot * mb.center, Vector3.zero);
        for (int i = 0; i < 8; i++)
            b.Encapsulate(rot * (mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
        var s = new Vector3(size.x / Mathf.Max(b.size.x, 1e-4f), size.y / Mathf.Max(b.size.y, 1e-4f), size.z / Mathf.Max(b.size.z, 1e-4f));
        return Matrix4x4.TRS(center - Vector3.Scale(b.center, s), Quaternion.identity, s) * Matrix4x4.Rotate(rot);
    }

    /// <summary>
    /// 네타를 밥 표면에 덮이게 만든다 (중력에 축 늘어진 느낌).
    /// 1) 위에서 본 격자(XZ)마다 네타 밑면 높이와 밥 윗면 높이를 잰다
    /// 2) 칸마다 "밥 윗면 − 네타 밑면"만큼 네타를 올리거나 내린다 → 네타 밑면이 밥 곡면을 따라감 (두께는 유지)
    /// 3) 밥 밖으로 나간 칸은 가장 가까운 밥 칸의 이동량에서 (밥까지 거리)² × 중력만큼 더 내린다 → 끝이 아래로 처짐
    /// 4) 이동량을 부드럽게 퍼뜨린 뒤 정점마다 보간해 적용
    /// 원본 메쉬는 건드리지 않고 새 메쉬를 만든다 (꾸미기를 바꿀 때만 계산).
    /// </summary>
    Mesh DrapeOverRice(Mesh src, Matrix4x4 netaM, Mesh rice, Matrix4x4 riceM, Vector3 riceCenter, Vector3 riceSize, float floorY)
    {
        var verts = src.vertices;
        for (int i = 0; i < verts.Length; i++) verts[i] = netaM.MultiplyPoint3x4(verts[i]);

        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (var v in verts) { minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x); minZ = Mathf.Min(minZ, v.z); maxZ = Mathf.Max(maxZ, v.z); }
        const int N = DrapeGrid;
        float dx = Mathf.Max((maxX - minX) / (N - 1), 1e-4f), dz = Mathf.Max((maxZ - minZ) / (N - 1), 1e-4f);
        int Cx(float x) => Mathf.Clamp(Mathf.RoundToInt((x - minX) / dx), 0, N - 1);
        int Cz(float z) => Mathf.Clamp(Mathf.RoundToInt((z - minZ) / dz), 0, N - 1);

        var netaBottom = new float[N, N];
        var riceTop = new float[N, N];
        for (int x = 0; x < N; x++) for (int z = 0; z < N; z++) { netaBottom[x, z] = float.MaxValue; riceTop[x, z] = float.MinValue; }
        foreach (var v in verts) { int x = Cx(v.x), z = Cz(v.z); netaBottom[x, z] = Mathf.Min(netaBottom[x, z], v.y); }

        // 밥 윗면: 모델이 있으면 정점 최고점, 없으면 상자 윗면
        float hw = riceSize.x * 0.5f, hl = riceSize.z * 0.5f;
        if (rice != null)
        {
            foreach (var rv in rice.vertices)
            {
                var p = riceM.MultiplyPoint3x4(rv);
                if (p.x < minX - dx || p.x > maxX + dx || p.z < minZ - dz || p.z > maxZ + dz) continue;
                int x = Cx(p.x), z = Cz(p.z);
                riceTop[x, z] = Mathf.Max(riceTop[x, z], p.y);
            }
        }
        else
        {
            for (int x = 0; x < N; x++) for (int z = 0; z < N; z++)
            {
                float px = minX + x * dx, pz = minZ + z * dz;
                if (Mathf.Abs(px - riceCenter.x) <= hw && Mathf.Abs(pz - riceCenter.z) <= hl) riceTop[x, z] = riceCenter.y + riceSize.y * 0.5f;
            }
        }

        // 이동량: 네타와 밥이 모두 있는 칸만 먼저 계산
        var offset = new float[N, N];
        var known = new bool[N, N];
        for (int x = 0; x < N; x++) for (int z = 0; z < N; z++)
        {
            if (netaBottom[x, z] == float.MaxValue || riceTop[x, z] == float.MinValue) continue;
            // 처짐은 주로 내리는 방향. 밥에 파묻힌 곳을 크게 들어 올리면 모양이 부풀어서 위로는 조금만
            offset[x, z] = Mathf.Min(riceTop[x, z] - netaBottom[x, z] - DrapeSink, DrapeMaxLift);
            known[x, z] = true;
        }

        // 빈 칸은 이웃 평균으로 채워 나감 (가장 가까운 밥 칸의 이동량이 퍼짐)
        for (int pass = 0; pass < N * 2; pass++)
        {
            bool any = false;
            var next = (bool[,])known.Clone();
            for (int x = 0; x < N; x++) for (int z = 0; z < N; z++)
            {
                if (known[x, z]) continue;
                float sum = 0f; int cnt = 0;
                for (int ox = -1; ox <= 1; ox++) for (int oz = -1; oz <= 1; oz++)
                {
                    int nx = x + ox, nz = z + oz;
                    if (nx < 0 || nz < 0 || nx >= N || nz >= N || !known[nx, nz]) continue;
                    sum += offset[nx, nz]; cnt++;
                }
                if (cnt > 0) { offset[x, z] = sum / cnt; next[x, z] = true; any = true; }
            }
            known = next;
            if (!any) break;
        }

        // 밥 밖으로 나간 만큼 아래로 처짐 (밥 바닥 모양은 타원이지만 상자 거리로 충분)
        for (int x = 0; x < N; x++) for (int z = 0; z < N; z++)
        {
            float px = minX + x * dx, pz = minZ + z * dz;
            float ox = Mathf.Max(0f, Mathf.Abs(px - riceCenter.x) - hw);
            float oz = Mathf.Max(0f, Mathf.Abs(pz - riceCenter.z) - hl);
            offset[x, z] -= DrapeGravity * (ox * ox + oz * oz);
        }

        // 부드럽게 (울퉁불퉁한 밥알 높이가 네타에 그대로 찍히지 않게)
        for (int pass = 0; pass < 1; pass++)
        {
            var blurred = new float[N, N];
            for (int x = 0; x < N; x++) for (int z = 0; z < N; z++)
            {
                float sum = 0f; int cnt = 0;
                for (int ox = -1; ox <= 1; ox++) for (int oz = -1; oz <= 1; oz++)
                {
                    int nx = Mathf.Clamp(x + ox, 0, N - 1), nz = Mathf.Clamp(z + oz, 0, N - 1);
                    sum += offset[nx, nz]; cnt++;
                }
                blurred[x, z] = sum / cnt;
            }
            offset = blurred;
        }

        // 정점마다 격자 이동량을 보간해 적용
        for (int i = 0; i < verts.Length; i++)
        {
            float gx = Mathf.Clamp((verts[i].x - minX) / dx, 0f, N - 1.001f);
            float gz = Mathf.Clamp((verts[i].z - minZ) / dz, 0f, N - 1.001f);
            int x0 = (int)gx, z0 = (int)gz;
            float tx = gx - x0, tz = gz - z0;
            float o = Mathf.Lerp(Mathf.Lerp(offset[x0, z0], offset[x0 + 1, z0], tx),
                                 Mathf.Lerp(offset[x0, z0 + 1], offset[x0 + 1, z0 + 1], tx), tz);
            // 아주 길면 끝이 바닥(접시)에 닿아 눕는다 — 바닥 아래로 파고들지 않게
            verts[i].y = Mathf.Max(verts[i].y + o, floorY + 0.004f);
        }

        var mesh = new Mesh { name = src.name + "_Draped" };
        if (verts.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.vertices = verts;
        mesh.uv = src.uv;
        mesh.subMeshCount = src.subMeshCount;
        for (int s = 0; s < src.subMeshCount; s++) mesh.SetTriangles(src.GetTriangles(s), s);
        mesh.normals = SmoothNormals(verts, mesh.triangles);
        // 노멀맵을 쓰는 네타(아부리 등)는 원본 접선이 있어야 한다 — 없으면 노멀맵이 엉뚱한 방향으로 적용돼 얼룩처럼 보임.
        // 새로 계산하면(RecalculateTangents) GLB 노멀맵과 기준이 달라 조각조각 어두워지므로, 원본 접선을 같은 변환으로 돌려 쓴다
        var srcTan = src.tangents;
        if (srcTan.Length == verts.Length)
        {
            for (int i = 0; i < srcTan.Length; i++)
            {
                var t = netaM.MultiplyVector(new Vector3(srcTan[i].x, srcTan[i].y, srcTan[i].z)).normalized;
                srcTan[i] = new Vector4(t.x, t.y, t.z, srcTan[i].w);
            }
            mesh.tangents = srcTan;
        }
        mesh.RecalculateBounds();
        generatedMeshes.Add(mesh);
        return mesh;
    }

    /// <summary>같은 위치의 정점(UV 이음매로 나뉜 것)끼리 법선을 합쳐 이음매에 각이 서지 않게.</summary>
    static Vector3[] SmoothNormals(Vector3[] verts, int[] tris)
    {
        var acc = new Dictionary<Vector3Int, Vector3>();
        Vector3Int Key(Vector3 p) => new(Mathf.RoundToInt(p.x * 1e4f), Mathf.RoundToInt(p.y * 1e4f), Mathf.RoundToInt(p.z * 1e4f));
        for (int i = 0; i < tris.Length; i += 3)
        {
            var n = Vector3.Cross(verts[tris[i + 1]] - verts[tris[i]], verts[tris[i + 2]] - verts[tris[i]]);
            for (int k = 0; k < 3; k++)
            {
                var key = Key(verts[tris[i + k]]);
                acc[key] = acc.TryGetValue(key, out var a) ? a + n : n;
            }
        }
        var normals = new Vector3[verts.Length];
        for (int i = 0; i < verts.Length; i++) normals[i] = acc.TryGetValue(Key(verts[i]), out var n) ? n.normalized : Vector3.up;
        return normals;
    }

    /// <summary>이미 부품 묶음 좌표로 옮긴 메쉬를 그대로 붙인다. 윗면 높이를 돌려줌 (토핑 위치용).</summary>
    float AddBaked(string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name);
        go.layer = visual.gameObject.layer;
        go.transform.SetParent(parts, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material != null ? material : catalog.partMaterial;
        return mesh.bounds.max.y;
    }

    void ReleaseGeneratedMeshes()
    {
        foreach (var m in generatedMeshes) if (m != null) Destroy(m);
        generatedMeshes.Clear();
    }

    void OnDestroy() => ReleaseGeneratedMeshes();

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
        coloredCube = WithWhiteColors(cubeMesh);
        coloredSphere = WithWhiteColors(sphereMesh);
    }

    static Mesh WithWhiteColors(Mesh src)
    {
        var m = Instantiate(src);
        m.name = src.name + "_Colored";
        var c = new Color[m.vertexCount];
        for (int i = 0; i < c.Length; i++) c[i] = Color.white;
        m.colors = c;
        return m;
    }

    static Mesh BuiltinMesh(PrimitiveType type)
    {
        var tmp = GameObject.CreatePrimitive(type);
        var mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
        DestroyImmediate(tmp);
        return mesh;
    }
}
