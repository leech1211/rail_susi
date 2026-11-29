using System;
using UnityEngine;

/// <summary>
/// 쉐프가 초밥을 레일에 올려놓는다 = 레일 위 초밥이 늘어나는 유일한 경로.
/// (줄어드는 경로는 손님 젓가락뿐 → 두 속도의 균형으로 레일 위 초밥 수가 정해짐)
///
/// - 레일 위 AI 초밥이 목표 개수(TargetCount)보다 적으면, placeInterval마다 하나씩 올려놓음
/// - 올려놓는 줄: 레일 5줄 중 앞뒤가 비어 있는 줄을 랜덤으로
/// - 플레이어가 놓는 지점 바로 뒤(playerClearance 안)에 있으면 기다림 → 눈앞에 갑자기 생기지 않게
/// - 연출: 쉐프 손의 초밥(heldSushi)이 포물선을 그리며 레일로 내려앉은 순간 풀에서 꺼낸 초밥으로 바뀜
/// - TargetCount는 8.5일차 난이도 관리자가 밖에서 조절할 수 있게 공개
/// </summary>
public class ChefSpawner : MonoBehaviour
{
    [SerializeField] RailPath rail;
    [SerializeField] SushiPool pool;

    [Header("놓는 위치")]
    [Tooltip("쉐프 앞 레일 지점 (진행도)")]
    [SerializeField, Range(0f, 1f)] float placeProgress = 0.97f;
    [SerializeField] int laneCount = 5;
    [Tooltip("놓을 줄의 앞뒤로 이 거리(m) 안에 초밥이 있으면 그 줄은 제외")]
    [SerializeField] float laneClearDistance = 2.5f;
    [Tooltip("플레이어가 놓는 지점 뒤 이 거리(m) 안에 있으면 놓지 않고 기다림")]
    [SerializeField] float playerClearance = 8f;

    [Header("개수·속도")]
    [Tooltip("레일 위 AI 초밥 목표 개수 (난이도에 따라 바뀔 값)")]
    [SerializeField] int targetCount = 8;
    [Tooltip("게임 시작 시 레일에 미리 깔려 있는 개수")]
    [SerializeField] int initialCount = 5;
    [Tooltip("하나 올려놓은 뒤 다음까지 최소 간격 (초)")]
    [SerializeField] float placeInterval = 1.2f;
    [Tooltip("손에서 레일까지 내려놓는 연출 시간 (초)")]
    [SerializeField] float placeDuration = 0.5f;

    [Header("연출")]
    [Tooltip("쉐프 손 위치")]
    [SerializeField] Transform hand;
    [Tooltip("쉐프가 들고 있는 초밥 모형 (연출용, 판정 없음)")]
    [SerializeField] Transform heldSushi;
    [Tooltip("내려놓을 때 살짝 숙이는 쉐프 몸")]
    [SerializeField] Transform chefBody;

    float cooldown, placeTimer = -1f;
    int placingLane;
    Vector3 bodyBasePos;

    public int TargetCount { get => targetCount; set => targetCount = Mathf.Max(0, value); }
    public float PlaceInterval { get => placeInterval; set => placeInterval = Mathf.Max(0.1f, value); }
    public int OnRail => pool.ActiveCount;
    public int Placed { get; private set; }
    public event Action<SushiMover> SushiPlaced;

    void Awake() { if (chefBody != null) bodyBasePos = chefBody.localPosition; }

    // 초기화는 GameManager.NewGame()이 순서대로 호출

    /// <summary>게임 시작·재시작: 레일을 비우고 처음 개수만큼 미리 깔아 둠.</summary>
    public void ResetAll()
    {
        pool.ReleaseAll();
        placeTimer = -1f;
        cooldown = 0f;
        Placed = 0;
        if (heldSushi != null) heldSushi.gameObject.SetActive(true);
        PrePlace();
    }

    void PrePlace()
    {
        float len = rail.Length;
        var player = Player();
        for (int i = 0; i < initialCount; i++)
        {
            // 레일을 고르게 나눠, 플레이어 앞 8m ~ 뒤 4m 구간은 비워 둠
            for (int tries = 0; tries < 10; tries++)
            {
                float d = (i + UnityEngine.Random.value * 0.6f) / initialCount * len;
                if (player != null)
                {
                    float rel = SushiMover.WrapDistance(d - player.Distance, len);
                    if (rel > -4f && rel < 8f) continue;
                }
                int lane = UnityEngine.Random.Range(0, laneCount);
                if (!LaneClearAt(d, lane)) continue;
                pool.Get(d, LaneLateral(lane));
                break;
            }
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;

        if (placeTimer >= 0f)   // 내려놓는 중
        {
            placeTimer += dt;
            float k = Mathf.Clamp01(placeTimer / placeDuration);
            Vector3 from = hand != null ? hand.position : transform.position;
            Vector3 to = RailPoint(placingLane) + Vector3.up * 0.25f;
            Vector3 apex = (from + to) * 0.5f + Vector3.up * 0.8f;
            if (heldSushi != null)   // 포물선 (2차 베지어)
                heldSushi.position = Vector3.Lerp(Vector3.Lerp(from, apex, k), Vector3.Lerp(apex, to, k), k);
            if (chefBody != null) chefBody.localPosition = bodyBasePos + Vector3.down * 0.1f * Mathf.Sin(k * Mathf.PI);
            if (k >= 1f) FinishPlacing();
            return;
        }

        if (heldSushi != null && hand != null) heldSushi.position = hand.position;
        cooldown -= dt;
        if (cooldown > 0f || pool.ActiveCount >= targetCount || PlayerTooClose()) return;

        int lane = PickLane();
        if (lane < 0) return;
        placingLane = lane;
        placeTimer = 0f;
    }

    void FinishPlacing()
    {
        placeTimer = -1f;
        cooldown = placeInterval;
        if (chefBody != null) chefBody.localPosition = bodyBasePos;
        // 내려놓는 사이 그 줄에 다른 초밥이 들어왔으면 이번 건 취소 (손에 다시 쥠)
        float d = placeProgress * rail.Length;
        if (!LaneClearAt(d, placingLane) || PlayerTooClose()) return;
        var s = pool.Get(d, LaneLateral(placingLane));
        Placed++;
        SushiPlaced?.Invoke(s);
    }

    int PickLane()
    {
        float d = placeProgress * rail.Length;
        int start = UnityEngine.Random.Range(0, laneCount);
        for (int i = 0; i < laneCount; i++)
        {
            int lane = (start + i) % laneCount;
            if (LaneClearAt(d, lane)) return lane;
        }
        return -1;
    }

    bool LaneClearAt(float railDistance, int lane)
    {
        float lat = LaneLateral(lane);
        float len = rail.Length;
        foreach (var o in SushiMover.All)
        {
            if (o.IsEliminated) continue;
            if (Mathf.Abs(o.Lateral - lat) >= 0.3f + o.HalfWidth) continue;
            float along = Mathf.Abs(SushiMover.WrapDistance(o.Distance - railDistance, len));
            if (along < laneClearDistance) return false;
        }
        // 이 초밥을 놓아도 그 주변에 플레이어가 지나갈 줄이 하나는 남아야 함
        return RailTraffic.LeavesOpenLane(rail, railDistance, lat);
    }

    bool PlayerTooClose()
    {
        var p = Player();
        if (p == null) return false;
        float behind = SushiMover.WrapDistance(placeProgress * rail.Length - p.Distance, rail.Length);   // +면 플레이어가 놓는 지점 뒤
        return behind > -1.5f && behind < playerClearance;
    }

    float LaneLateral(int lane)
    {
        float m = rail.HalfWidth - 0.3f;
        return laneCount <= 1 ? 0f : Mathf.Lerp(-m, m, lane / (float)(laneCount - 1));
    }

    Vector3 RailPoint(int lane)
    {
        rail.Evaluate(placeProgress, LaneLateral(lane), out var pos, out _, out _);
        return pos;
    }

    static SushiMover Player()
    {
        foreach (var f in Freshness.All) return f.Mover;
        return null;
    }
}
