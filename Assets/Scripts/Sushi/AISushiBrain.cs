using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// AI 초밥 두뇌 (가벼운 AI). 플레이어 입력과 똑같이 SushiMover에 명령만 보낸다.
///
/// ① 줄 바꾸기 — 가끔(기본 8~15초마다), 깜빡이 + 기울기로 미리 알린 뒤 옆 줄로 천천히 이동.
///    플레이어가 가까이(keepAwayDistance 안) 있으면 미룸 → 주로 거리가 있을 때 바꿈.
/// ② 끼어들기 기믹 — 플레이어가 적당히 뒤(cutInPlayerDistance)로 다가올 때마다 한 번, 낮은 확률(cutInChance)로
///    일부러 플레이어 줄로 들어옴. 예고 시간을 더 길게 줘서 피하거나 뛰어넘을 수 있게 함. 들이받으면 플레이어 신선도 감소.
/// ③ 젓가락 회피 — 자신을 노리는 경고가 뜨면 경고당 한 번만 확률(dodgeChance) 판정 → 성공하면 옆으로 빠르게 피함.
///    AI가 비킨 자리에 플레이어가 있으면 대신 잡히는 상황이 생김.
/// ④ 속도 — 초밥마다 컨베이어의 speedRange 배로 달라서 느린 초밥이 "느린 차" 역할.
/// </summary>
[RequireComponent(typeof(SushiMover))]
public class AISushiBrain : MonoBehaviour
{
    enum State { Cruise, Telegraph, Changing }

    [Header("속도")]
    [Tooltip("컨베이어 대비 속도 배율 범위 (등장할 때마다 랜덤)")]
    [SerializeField] Vector2 speedRange = new(0.8f, 1.0f);

    [Header("줄 바꾸기")]
    [Tooltip("줄 바꾸기 시도 간격 범위 (초)")]
    [SerializeField] Vector2 laneChangeInterval = new(8f, 15f);
    [Tooltip("바꾸기 전 깜빡이·기울기로 알리는 시간 (초)")]
    [SerializeField] float telegraphTime = 0.6f;
    [Tooltip("줄 바꿀 때 좌우 입력 세기 (1 = 최고 속도). 낮을수록 천천히 옮김")]
    [SerializeField, Range(0.1f, 1f)] float laneChangeInput = 0.45f;
    [Tooltip("플레이어가 앞뒤로 이 거리(m) 안에 있으면 평소 줄 바꾸기를 미룸")]
    [SerializeField] float keepAwayDistance = 6f;
    [Tooltip("옮길 줄의 앞뒤로 이 거리(m) 안에 다른 초밥이 있으면 그 줄로 가지 않음")]
    [SerializeField] float laneClearDistance = 2f;
    [SerializeField] int laneCount = 5;

    [Header("끼어들기 기믹 (플레이어 앞으로)")]
    [Tooltip("플레이어가 내 뒤 구간에 들어올 때(추월 기회)마다 플레이어 줄로 끼어들 확률")]
    [SerializeField, Range(0f, 1f)] float cutInChance = 0.04f;
    [Tooltip("플레이어가 이만큼 뒤에 있을 때만 끼어들기 (m) — 너무 가까우면 피할 수 없으니 제외")]
    [SerializeField] Vector2 cutInPlayerDistance = new(6f, 14f);
    [Tooltip("끼어들기 예고 시간 (초) — 평소보다 길게")]
    [SerializeField] float cutInTelegraphTime = 0.9f;

    [Header("젓가락 회피")]
    [Tooltip("나를 노리는 젓가락 경고 1번당 피할 확률")]
    [SerializeField, Range(0f, 1f)] float dodgeChance = 0.1f;

    [Header("깜빡이 (선택)")]
    [SerializeField] Renderer blinkerLeft;
    [SerializeField] Renderer blinkerRight;
    [SerializeField] float blinkHz = 5f;

    SushiMover mover;
    SushiVisualFeedback fx;
    State state;
    float timer, stuckTimer, lastLateral, blinkClock;
    int targetLane, direction;
    bool isCutIn, isDodge, cutInRolled;
    readonly HashSet<ChopstickHazard> judged = new();

    // 통계 (검증·튜닝용)
    public int LaneChanges { get; private set; }
    public int CutIns { get; private set; }
    public int CutInRolls { get; private set; }
    public int DodgeRolls { get; private set; }
    public int Dodges { get; private set; }
    public bool IsCuttingIn => isCutIn && state != State.Cruise;

    void Awake()
    {
        mover = GetComponent<SushiMover>();
        fx = GetComponent<SushiVisualFeedback>();
    }

    void OnEnable() { mover.Revived += OnSpawned; }
    void OnDisable() { mover.Revived -= OnSpawned; }

    /// <summary>등장(SpawnAt) 시 초기화.</summary>
    void OnSpawned(SushiMover _)
    {
        mover.SpeedMultiplier = Random.Range(speedRange.x, speedRange.y);
        baseSpeedMul = mover.SpeedMultiplier;
        wallSlowTimer = 0f;
        state = State.Cruise;
        timer = Random.Range(laneChangeInterval.x, laneChangeInterval.y);
        judged.Clear();
        isCutIn = isDodge = cutInRolled = false;
        SetSignal(0);
        mover.SetLateralInput(0f);
    }

    void Update()
    {
        if (mover.IsEliminated || mover.Rail == null) { SetSignal(0); return; }
        float dt = Time.deltaTime;
        blinkClock += dt;

        CheckChopsticks();
        BreakWalls(dt);

        switch (state)
        {
            case State.Cruise:
                mover.SetLateralInput(0f);
                if (TryCutIn()) break;
                timer -= dt;
                if (timer <= 0f) Decide();
                break;

            case State.Telegraph:
                mover.SetLateralInput(0f);
                timer -= dt;
                if (timer <= 0f) { state = State.Changing; stuckTimer = 0f; lastLateral = mover.Lateral; }
                break;

            case State.Changing:
            {
                float goal = LaneLateral(targetLane);
                float diff = goal - mover.Lateral;
                if (Mathf.Abs(diff) < 0.05f) { Finish(); break; }
                mover.SetLateralInput(Mathf.Sign(diff) * (isDodge ? 1f : laneChangeInput));
                // 옆 초밥에 막혀 못 가면 포기
                stuckTimer = Mathf.Abs(mover.Lateral - lastLateral) < 0.001f ? stuckTimer + dt : 0f;
                lastLateral = mover.Lateral;
                if (stuckTimer > 0.5f) Finish();
                break;
            }
        }

        UpdateSignal();
    }

    // ───────── 줄 바꾸기 결정 ─────────

    void Decide()
    {
        var player = Player();
        int myLane = NearestLane(mover.Lateral);
        float len = mover.Rail.Length;

        if (player != null)
        {
            float playerAhead = SushiMover.WrapDistance(player.Distance - mover.Distance, len);   // +면 플레이어가 앞

            // ① 평소 줄 바꾸기: 플레이어가 가까우면 미룸
            if (Mathf.Abs(playerAhead) < keepAwayDistance)
            {
                timer = Random.Range(1f, 2f);
                return;
            }
        }

        // 옆 줄 중 비어 있는 곳 (플레이어가 뒤에서 오는 줄은 피함)
        int first = Random.value < 0.5f ? -1 : 1;
        for (int k = 0; k < 2; k++)
        {
            int lane = myLane + (k == 0 ? first : -first);
            if (lane < 0 || lane >= laneCount || !LaneClear(lane) || PlayerApproachingIn(lane)) continue;
            Begin(lane, telegraphTime, cutIn: false);
            return;
        }
        timer = Random.Range(1f, 2f);   // 갈 곳이 없으면 잠시 뒤 다시
    }

    /// <summary>
    /// ② 끼어들기 판정 — "플레이어가 내 뒤 구간(cutInPlayerDistance)에 들어올 때마다 한 번" cutInChance로 굴림.
    /// 플레이어는 컨베이어보다 2배 이상 빨라 이 구간을 약 3초 만에 지나가므로, 줄 바꾸기 타이밍과 따로 판정해야
    /// "추월할 때 가끔 끼어든다"가 의도한 빈도로 일어남.
    /// </summary>
    bool TryCutIn()
    {
        var player = Player();
        if (player == null) { cutInRolled = false; return false; }
        float behind = -SushiMover.WrapDistance(player.Distance - mover.Distance, mover.Rail.Length);
        bool inWindow = behind >= cutInPlayerDistance.x && behind <= cutInPlayerDistance.y;
        if (!inWindow) { if (behind < cutInPlayerDistance.x || behind > cutInPlayerDistance.y * 1.5f) cutInRolled = false; return false; }
        if (cutInRolled) return false;
        cutInRolled = true;                               // 이번 접근에서는 한 번만 굴림
        CutInRolls++;
        if (Random.value >= cutInChance) return false;

        int myLane = NearestLane(mover.Lateral);
        int playerLane = NearestLane(player.Lateral);
        if (playerLane == myLane || Mathf.Abs(playerLane - myLane) > 2) return false;
        // 플레이어 줄까지 (최대 2칸) 지나가는 줄이 모두 비어 있어야 함
        int step = playerLane > myLane ? 1 : -1;
        for (int l = myLane + step; l != playerLane + step; l += step) if (!LaneClear(l)) return false;
        Begin(playerLane, cutInTelegraphTime, cutIn: true);
        return true;
    }

    void Begin(int lane, float telegraph, bool cutIn)
    {
        targetLane = lane;
        direction = lane > NearestLane(mover.Lateral) ? 1 : -1;
        isCutIn = cutIn;
        isDodge = false;
        state = State.Telegraph;
        timer = telegraph;
        LaneChanges++;
        if (cutIn) CutIns++;
    }

    void Finish()
    {
        state = State.Cruise;
        isCutIn = isDodge = false;
        mover.SetLateralInput(0f);
        timer = Random.Range(laneChangeInterval.x, laneChangeInterval.y);
    }

    // ───────── 젓가락 회피 ─────────

    void CheckChopsticks()
    {
        judged.RemoveWhere(h => h == null || !h.IsWarning);
        float len = mover.Rail.Length;
        foreach (var h in ChopstickHazard.All)
        {
            if (!h.IsWarning || judged.Contains(h)) continue;
            // 내리찍는 순간 내가 있을 위치가 젓가락 원 안인가
            float predicted = mover.Distance + mover.CurrentSpeed * h.WarningTimeLeft;
            float along = Mathf.Abs(SushiMover.WrapDistance(predicted - h.TargetDistance, len));
            float lat = Mathf.Abs(mover.Lateral - h.TargetLateral);
            if (along > mover.HalfLength + h.GrabRadius || lat > mover.HalfWidth + h.GrabRadius) continue;

            judged.Add(h);     // 경고 1번당 한 번만 판정
            DodgeRolls++;
            if (Random.value >= dodgeChance) continue;

            // 피함: 젓가락 원에서 멀어지는 쪽, 공간이 넓은 쪽으로 빠르게
            float maxLat = MaxLateral();
            int dir = (maxLat - h.TargetLateral) >= (h.TargetLateral + maxLat) ? 1 : -1;
            int lane = Mathf.Clamp(NearestLane(h.TargetLateral) + dir * 2, 0, laneCount - 1);
            if (!RailTraffic.LeavesOpenLane(mover.Rail, mover.Distance, LaneLateral(lane), mover)) continue;   // 피하다 벽을 만들면 안 피함
            targetLane = lane;
            direction = dir;
            isDodge = true;
            isCutIn = false;
            state = State.Changing;
            stuckTimer = 0f;
            lastLateral = mover.Lateral;
            Dodges++;
        }
    }

    // ───────── 벽 풀기 ─────────
    // 속도가 서로 달라 우연히 모든 줄이 막히는 일렬(벽)이 생기면, 그 중 맨 뒤 초밥이 잠깐 감속해 틈을 만든다.

    [Header("벽 풀기")]
    [SerializeField] float wallSlowFactor = 0.6f;
    [SerializeField] float wallSlowTime = 1.5f;
    float baseSpeedMul = 1f, wallSlowTimer, wallCheckTimer;
    public int WallBreaks { get; private set; }

    void BreakWalls(float dt)
    {
        if (wallSlowTimer > 0f)
        {
            wallSlowTimer -= dt;
            if (wallSlowTimer <= 0f) mover.SpeedMultiplier = baseSpeedMul;
            return;
        }
        wallCheckTimer -= dt;
        if (wallCheckTimer > 0f) return;
        wallCheckTimer = 0.2f;
        if (RailTraffic.IsWallAround(mover) && RailTraffic.IsRearmostInWall(mover))
        {
            baseSpeedMul = mover.SpeedMultiplier;
            mover.SpeedMultiplier = baseSpeedMul * wallSlowFactor;
            wallSlowTimer = wallSlowTime;
            WallBreaks++;
        }
    }

    // ───────── 깜빡이 / 기울기 ─────────

    void UpdateSignal()
    {
        bool signaling = (state == State.Telegraph || state == State.Changing) && !isDodge;
        SetSignal(signaling ? direction : 0);
    }

    void SetSignal(int dir)
    {
        if (fx != null) fx.IntentLean = state == State.Telegraph ? dir : 0f;
        float hz = isCutIn ? blinkHz * 1.6f : blinkHz;   // 끼어들기는 더 빠르게 깜빡임
        bool on = Mathf.Repeat(blinkClock * hz, 1f) < 0.5f;
        if (blinkerLeft != null) blinkerLeft.enabled = dir < 0 && on;
        if (blinkerRight != null) blinkerRight.enabled = dir > 0 && on;
    }

    // ───────── 줄 계산 ─────────

    float MaxLateral() => mover.Rail.HalfWidth - mover.HalfWidth;

    float LaneLateral(int lane)
    {
        float m = MaxLateral();
        return laneCount <= 1 ? 0f : Mathf.Lerp(-m, m, lane / (float)(laneCount - 1));
    }

    int NearestLane(float lateral)
    {
        float m = MaxLateral();
        if (laneCount <= 1 || m <= 0f) return 0;
        return Mathf.Clamp(Mathf.RoundToInt(Mathf.InverseLerp(-m, m, lateral) * (laneCount - 1)), 0, laneCount - 1);
    }

    bool LaneClear(int lane)
    {
        if (lane < 0 || lane >= laneCount) return false;
        float lat = LaneLateral(lane);
        float len = mover.Rail.Length;
        foreach (var o in SushiMover.All)
        {
            if (o == mover || o.IsEliminated) continue;
            if (Mathf.Abs(o.Lateral - lat) >= mover.HalfWidth + o.HalfWidth) continue;
            float along = SushiMover.WrapDistance(o.Distance - mover.Distance, len);
            if (along > -laneClearDistance && along < laneClearDistance + mover.HalfLength * 2f) return false;
        }
        // 옮긴 뒤에도 주변에 플레이어가 지나갈 줄이 하나는 남아야 함 (레일 벽 금지)
        return RailTraffic.LeavesOpenLane(mover.Rail, mover.Distance, lat, mover);
    }

    /// <summary>평소 줄 바꾸기에서 플레이어가 뒤에서 다가오는 줄은 피함 (끼어들기는 별도 확률로만).</summary>
    bool PlayerApproachingIn(int lane)
    {
        var p = Player();
        if (p == null) return false;
        float behind = -SushiMover.WrapDistance(p.Distance - mover.Distance, mover.Rail.Length);
        return NearestLane(p.Lateral) == lane && behind > 0f && behind < cutInPlayerDistance.y * 1.5f;
    }

    /// <summary>살아 있는 플레이어 (탈락했으면 null → 끼어들기·피하기 계산 안 함).</summary>
    static SushiMover Player()
    {
        var p = SushiMover.Player;
        return p != null && !p.IsEliminated ? p : null;
    }
}
