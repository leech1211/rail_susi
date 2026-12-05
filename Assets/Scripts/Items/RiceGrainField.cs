using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 레일 위 밥알(재화) 배치·획득. 다함께 차차차의 동전처럼 플레이어 앞쪽에 밥알 줄을 계속 깔아 두고,
/// 플레이어가 지나가며 닿으면 먹는다.
/// - 배치: 플레이어 앞 lookAhead(m) 안이 비면 다음 줄을 놓음. 줄 모양 = 한 줄로 쭉 / 옆 줄로 비스듬히 / 지그재그
/// - 판정: 레일 좌표 (간장 종지·젓가락과 같은 방식, 물리 미사용). 플레이어만 먹음
/// - 위치는 플레이어와 같은 "누적 거리" 좌표 → 바퀴가 넘어가도 비교가 단순
/// - 밥알은 오브젝트 풀 (처음에 만들어 두고 재사용 → WebGL 가비지 최소화)
/// 지갑에 넣는 일은 하지 않는다 (GameReward가 Collected를 세어 판이 끝날 때 입금).
/// 밥알 모양은 임시 도형 — 아트 단계에서 모델로 교체 (grainPrefab 지정 시 그것을 사용).
/// </summary>
public class RiceGrainField : MonoBehaviour
{
    enum Pattern { Line, Diagonal, Zigzag }

    class Grain
    {
        public Transform t;
        public float distance, lateral;
        public bool active;
        public float collectT = -1f;   // >= 0 이면 먹히는 연출 중
    }

    [SerializeField] RailPath rail;
    [Tooltip("밥알 모델 (비우면 임시 도형). 바닥이 로컬 y=0 근처")]
    [SerializeField] GameObject grainPrefab;
    [Tooltip("임시 도형용 머티리얼")]
    [SerializeField] Material grainMaterial;

    [Header("배치")]
    [SerializeField] int poolSize = 60;
    [Tooltip("플레이어 앞 이 거리(m)까지 밥알을 깔아 둠")]
    [SerializeField] float lookAhead = 45f;
    [Tooltip("판 시작 시 첫 줄까지 거리 (m)")]
    [SerializeField] float firstRowOffset = 10f;
    [Tooltip("한 줄의 밥알 수 (최소~최대)")]
    [SerializeField] Vector2Int grainsPerRow = new(5, 8);
    [Tooltip("밥알 사이 간격 (m)")]
    [SerializeField] float spacing = 0.9f;
    [Tooltip("줄과 줄 사이 빈 구간 (m, 최소~최대)")]
    [SerializeField] Vector2 rowGap = new(5f, 12f);
    [SerializeField] int laneCount = 5;

    [Header("판정·연출")]
    [SerializeField] float radius = 0.2f;
    [Tooltip("점프 중에도 먹기 (점프로 초밥을 넘으며 밥알을 놓치지 않게)")]
    [SerializeField] bool collectWhileAirborne = true;
    [SerializeField] float hoverHeight = 0.25f;
    [SerializeField] float bobHeight = 0.05f;
    [SerializeField] float spinSpeed = 120f;
    [SerializeField] Vector3 grainScale = new(0.16f, 0.14f, 0.26f);

    readonly List<Grain> grains = new();
    float nextRowDistance;
    int lastLane = -1;
    const float CollectTime = 0.2f;

    /// <summary>밥알 하나를 먹음 (먹은 초밥)</summary>
    public event Action<SushiMover> Collected;

    void Awake()
    {
        for (int i = 0; i < poolSize; i++)
        {
            GameObject go;
            if (grainPrefab != null) go = Instantiate(grainPrefab, transform);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
                go.transform.localScale = grainScale;
                var mr = go.GetComponent<MeshRenderer>();
                if (grainMaterial != null) mr.sharedMaterial = grainMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            go.name = "RiceGrain";
            go.SetActive(false);
            grains.Add(new Grain { t = go.transform });
        }
    }

    // 초기화는 GameManager.NewGame()이 순서대로 호출 (플레이어 위치가 정해진 다음)
    public void ResetAll()
    {
        foreach (var g in grains) Release(g);
        var p = SushiMover.Player;
        nextRowDistance = (p != null ? p.Distance : 0f) + firstRowOffset;
        lastLane = -1;
        FillAhead();
    }

    void Update()
    {
        if (rail == null) return;
        var p = SushiMover.Player;
        float dt = Time.deltaTime;

        foreach (var g in grains)
        {
            if (g.collectT >= 0f) { AnimateCollect(g, dt); continue; }
            if (!g.active) continue;
            if (p != null && g.distance < p.Distance - 5f) { Release(g); continue; }   // 지나친 밥알 회수
            Pose(g, 0f);
            if (p != null && CanCollect(p, g))
            {
                g.active = false;
                g.collectT = 0f;
                Collected?.Invoke(p);
            }
        }
        FillAhead();
    }

    bool CanCollect(SushiMover p, Grain g)
    {
        if (p.IsEliminated || !p.CanMove) return false;
        if (p.IsAirborne && !collectWhileAirborne) return false;
        return Mathf.Abs(g.distance - p.Distance) <= p.HalfLength + radius
            && Mathf.Abs(g.lateral - p.Lateral) <= p.HalfWidth + radius;
    }

    void FillAhead()
    {
        var p = SushiMover.Player;
        if (p == null || rail == null) return;
        while (nextRowDistance < p.Distance + lookAhead)
        {
            int count = UnityEngine.Random.Range(grainsPerRow.x, grainsPerRow.y + 1);
            if (FreeCount() < count) return;   // 풀이 모자라면 다음 프레임에
            PlaceRow(nextRowDistance, count);
            nextRowDistance += (count - 1) * spacing + UnityEngine.Random.Range(rowGap.x, rowGap.y);
        }
    }

    void PlaceRow(float start, int count)
    {
        var pattern = (Pattern)UnityEngine.Random.Range(0, 3);
        int lane = UnityEngine.Random.Range(0, laneCount);
        if (lane == lastLane) lane = (lane + 2) % laneCount;   // 같은 줄만 계속 나오지 않게
        int dir = lane <= 0 ? 1 : lane >= laneCount - 1 ? -1 : (UnityEngine.Random.value < 0.5f ? -1 : 1);

        for (int i = 0; i < count; i++)
        {
            int l = lane;
            switch (pattern)
            {
                case Pattern.Diagonal: l = Mathf.Clamp(lane + dir * (i / 2), 0, laneCount - 1); break;   // 두 알마다 한 줄씩
                case Pattern.Zigzag: l = Mathf.Clamp(lane + ((i / 2) % 2 == 0 ? 0 : dir), 0, laneCount - 1); break;
            }
            Spawn(start + i * spacing, LaneOffset(l));
            lastLane = l;
        }
    }

    void Spawn(float distance, float lateral)
    {
        foreach (var g in grains)
        {
            if (g.active || g.collectT >= 0f) continue;
            g.distance = distance;
            g.lateral = lateral;
            g.active = true;
            g.t.gameObject.SetActive(true);
            g.t.localScale = grainPrefab != null ? Vector3.one : grainScale;
            Pose(g, 0f);
            return;
        }
    }

    void AnimateCollect(Grain g, float dt)
    {
        // 먹히는 연출: 위로 튀며 작아짐
        g.collectT += dt;
        float k = Mathf.Clamp01(g.collectT / CollectTime);
        Pose(g, k * 0.6f);
        g.t.localScale = (grainPrefab != null ? Vector3.one : grainScale) * (1f - k);
        if (k >= 1f) Release(g);
    }

    void Release(Grain g)
    {
        g.active = false;
        g.collectT = -1f;
        g.t.gameObject.SetActive(false);
    }

    int FreeCount()
    {
        int n = 0;
        foreach (var g in grains) if (!g.active && g.collectT < 0f) n++;
        return n;
    }

    void Pose(Grain g, float lift)
    {
        rail.Evaluate(Mathf.Repeat(g.distance / rail.Length, 1f), g.lateral, out var pos, out var fwd, out var up);
        float bob = Mathf.Sin(Time.time * 3f + g.distance) * bobHeight;
        g.t.SetPositionAndRotation(pos + up * (hoverHeight + bob + lift),
            Quaternion.LookRotation(fwd, up) * Quaternion.Euler(0f, Time.time * spinSpeed + g.distance * 40f, 0f));
    }

    float LaneOffset(int lane)
    {
        if (laneCount <= 1) return 0f;
        float usable = rail.HalfWidth - 0.4f;   // 간장 종지와 같은 줄 기준
        return Mathf.Lerp(-usable, usable, lane / (float)(laneCount - 1));
    }
}
