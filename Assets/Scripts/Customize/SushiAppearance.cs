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
            var netaM = FitMatrix(core.mesh, core.modelYaw,
                                  new Vector3(0f, coreBottom + coreH * 0.5f, 0f),
                                  new Vector3(w * 0.96f, coreH, l * 1.08f * netaLength));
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

        // 도형 네타: 윗면이 평평한 상자 → 코팅은 얇은 상자, 높이는 상수
        if (sauce != null && sauce.sauceStyle != SushiCatalog.SauceStyle.None && catalog.sauceMaterial != null)
        {
            var coreLen = l * 1.03f * netaLength;
            if (sauce.sauceStyle is SushiCatalog.SauceStyle.Brush or SushiCatalog.SauceStyle.Drip)
                SaucePiece("SauceCoat", coloredCube, new Vector3(0f, top + 0.002f, 0f),
                           new Vector3(w * 1.02f + 0.004f, 0.005f, coreLen + 0.004f), sauce.color);
            float flatTop = top;
            var riceM0 = catalog.riceMesh != null ? FitMatrix(catalog.riceMesh, catalog.riceModelYaw, riceCenter, riceSize) : Matrix4x4.identity;
            top = BuildSauce(sauce, null, (x, z) => Mathf.Abs(x) <= w * 0.51f && Mathf.Abs(z) <= coreLen * 0.5f ? flatTop : float.MinValue,
                             top, catalog.riceMesh, riceM0, riceCenter, riceSize);
        }

        if (topping != null) BuildTopping(topping, top, w, l);
    }

    // ───────────────────────── 소스 ─────────────────────────
    // 디자인 문서 2.6: 소스 = 「바르는 방식 × 색·광택」. 모델 없이 네타·밥 메쉬에서 코드로 만든다 (0크레딧).

    const float SauceCoatOffset = 0.0025f;   // 코팅을 네타 표면 위로 띄우는 거리 (깜빡임 방지)
    const float SauceLineRadius = 0.021f;    // 지그재그 줄 굵기 (반지름, m)

    /// <summary>
    /// 소스를 붙이고, 토핑을 올릴 새 윗면 높이를 돌려준다.
    /// neta: 부품 좌표로 옮긴(처진) 네타 메쉬 — 있으면 코팅을 그 모양 그대로 덮는다. 없으면 도형 네타(코팅은 호출한 쪽에서).
    /// topAt(x, z): 네타 윗면 높이 (네타 밖이면 float.MinValue)
    /// </summary>
    float BuildSauce(SushiCatalog.Part sauce, Mesh neta, System.Func<float, float, float> topAt, float top,
                     Mesh rice, Matrix4x4 riceM, Vector3 riceCenter, Vector3 riceSize)
    {
        if (sauce == null || sauce.sauceStyle == SushiCatalog.SauceStyle.None || catalog.sauceMaterial == null) return top;
        EnsureMeshes();
        var rng = new System.Random(sauce.id.GetHashCode());
        float R(float min, float max) => min + (float)rng.NextDouble() * (max - min);

        // 네타 윗면이 있는 범위 (줄·점을 그 안에만 놓기 위해)
        Bounds nb = neta != null ? neta.bounds : new Bounds(Vector3.zero, Vector3.zero);
        float halfW, halfL;
        if (neta != null) { halfW = nb.extents.x; halfL = nb.extents.z; }
        else { halfW = 0f; halfL = 0f; while (halfW < 2f && topAt(halfW + 0.01f, 0f) > float.MinValue) halfW += 0.01f; while (halfL < 3f && topAt(0f, halfL + 0.01f) > float.MinValue) halfL += 0.01f; }
        // 가운데는 밥 기준 (처진 네타는 앞뒤가 비대칭이라 경계 중심이 한쪽으로 쏠림)
        float cx = riceCenter.x, cz = riceCenter.z;
        // 처진 끝부분은 아래로 꺾여 있어 줄이 흘러내려 보이므로 밥 위쪽(가운데)에 집중
        float spanL = Mathf.Min(halfL, riceSize.z * 0.5f) * 0.82f;
        float spanW = halfW * 0.62f;
        float Top(float x, float z) { float t = topAt(x, z); return t > float.MinValue ? t : top; }

        switch (sauce.sauceStyle)
        {
            case SushiCatalog.SauceStyle.Brush:
                if (neta != null) AddSauceMesh("SauceCoat", Coat(neta), sauce.color);
                return top + 0.002f;

            case SushiCatalog.SauceStyle.Drip:
                if (neta != null) AddSauceMesh("SauceCoat", Coat(neta), sauce.color);
                // 밥에 스며든 자국은 코팅보다 진하게 (흰 밥 위라 옅으면 안 보임)
                if (rice != null)
                {
                    var stain = sauce.color; stain.a = Mathf.Max(stain.a, 0.9f);
                    AddSauceMesh("SauceStain", RiceStain(rice, riceM, riceCenter, riceSize, sauce.id.GetHashCode()), stain);
                }
                return top + 0.002f;

            case SushiCatalog.SauceStyle.Zigzag:
            {
                // 왼쪽 → 오른쪽을 오가며 앞뒤로 진행하는 줄 (꺾이는 곳은 살짝 둥글게)
                const int Zigs = 5, Steps = 14;
                var pts = new List<Vector3>();
                for (int k = 0; k <= Zigs * Steps; k++)
                {
                    float t = k / (float)(Zigs * Steps);
                    float seg = t * Zigs;
                    float tri = 1f - Mathf.Abs(seg % 2f - 1f);              // 0→1→0 삼각파
                    float x = cx + Mathf.Lerp(-spanW, spanW, Mathf.SmoothStep(0f, 1f, tri));
                    float z = cz + Mathf.Lerp(-spanL, spanL, t);
                    pts.Add(new Vector3(x, Top(x, z) + SauceLineRadius * 0.55f, z));
                }
                // 높이 표가 격자 단위라 계단처럼 튐 → 이웃 점 높이로 부드럽게 (가라앉지 않게 최고값 쪽으로)
                var ys = new float[pts.Count];
                for (int k = 0; k < pts.Count; k++)
                {
                    float sum = 0f; int cnt = 0;
                    for (int o = -4; o <= 4; o++) { int j = Mathf.Clamp(k + o, 0, pts.Count - 1); sum += pts[j].y; cnt++; }
                    ys[k] = Mathf.Max(sum / cnt, pts[k].y - SauceLineRadius * 0.4f);
                }
                for (int k = 0; k < pts.Count; k++) pts[k] = new Vector3(pts[k].x, ys[k], pts[k].z);
                AddSauceMesh("SauceLine", Tube(pts, SauceLineRadius, 7), sauce.color);
                return top + SauceLineRadius;
            }

            case SushiCatalog.SauceStyle.Dots:
                for (int i = 0; i < 5; i++)
                {
                    float z = cz + Mathf.Lerp(-spanL, spanL, (i + 0.5f) / 5f) + R(-0.02f, 0.02f);
                    float x = cx + (i % 2 == 0 ? -1f : 1f) * spanW * R(0.2f, 0.6f);
                    float r = R(0.022f, 0.032f);
                    SaucePiece("SauceDot", coloredSphere, new Vector3(x, Top(x, z) + r * 0.25f, z), new Vector3(r * 2f, r * 0.9f, r * 2f), sauce.color);
                }
                return top + 0.01f;

            case SushiCatalog.SauceStyle.Dollop:
            {
                // 소프트아이스크림처럼 작아지며 3단으로 쌓인 덩어리
                // 둥근 덩어리 밑면이 표면에 살짝 파묻히게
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

    /// <summary>붓질 코팅: 네타 중 위를 향한 면만 복사해 표면 위로 살짝 띄운다. 옆면으로 갈수록 옅어짐 (정점 알파).</summary>
    Mesh Coat(Mesh neta)
    {
        var verts = neta.vertices;
        var normals = neta.normals;
        var colors = new Color[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.55f, normals[i].y));
            colors[i] = new Color(1f, 1f, 1f, a);
            verts[i] += normals[i] * SauceCoatOffset;
        }
        return ShellMesh(neta.name + "_Coat", verts, normals, colors, neta.triangles);
    }

    /// <summary>
    /// 밥 번짐: 밥 메쉬를 복사해 윗부분(네타 바로 아래)은 진하게, 아래로 갈수록 옅게.
    /// 둘레를 따라 번진 길이가 들쭉날쭉하게 → 소스가 줄줄이 흘러내린 자국처럼 보인다.
    /// </summary>
    Mesh RiceStain(Mesh rice, Matrix4x4 riceM, Vector3 riceCenter, Vector3 riceSize, int seed)
    {
        var src = rice.vertices;
        var srcN = rice.normals;
        var nM = riceM.inverse.transpose;
        var verts = new Vector3[src.Length];
        var normals = new Vector3[src.Length];
        float topY = float.MinValue;
        for (int i = 0; i < src.Length; i++)
        {
            verts[i] = riceM.MultiplyPoint3x4(src[i]);
            normals[i] = nM.MultiplyVector(srcN[i]).normalized;
            topY = Mathf.Max(topY, verts[i].y);
        }

        // 둘레 각도별 흘러내린 길이: 저주파 사인 몇 개를 겹친 값 (소스마다 같은 모양)
        var rng = new System.Random(seed);
        float p1 = (float)rng.NextDouble() * 6.28f, p2 = (float)rng.NextDouble() * 6.28f, p3 = (float)rng.NextDouble() * 6.28f;
        float hw = riceSize.x * 0.5f, hl = riceSize.z * 0.5f, H = riceSize.y;
        var colors = new Color[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            var v = verts[i];
            float ang = Mathf.Atan2((v.z - riceCenter.z) / hl, (v.x - riceCenter.x) / hw);
            float n = 0.5f + 0.25f * Mathf.Sin(ang * 3f + p1) + 0.17f * Mathf.Sin(ang * 7f + p2) + 0.08f * Mathf.Sin(ang * 13f + p3);
            // 밥 윗부분 약 30~40%는 네타에 가려지므로 그 아래까지 내려와야 보인다 → 길이는 높이의 55~105%
            float drip = H * Mathf.Lerp(0.55f, 1.05f, Mathf.Clamp01(n));
            float depth = topY - v.y;
            float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(drip * 0.7f, drip, depth));
            colors[i] = new Color(1f, 1f, 1f, a);
            verts[i] += normals[i] * 0.002f;
        }
        return ShellMesh(rice.name + "_Stain", verts, normals, colors, rice.triangles);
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

    void AddSauceMesh(string name, Mesh mesh, Color color)
    {
        var go = new GameObject(name);
        go.layer = visual.gameObject.layer;
        go.transform.SetParent(parts, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = catalog.sauceMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mpb.Clear();
        mpb.SetColor(BaseColorId, color);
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
