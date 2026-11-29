using System;
using UnityEngine;

/// <summary>
/// 레일 옆 손님의 젓가락 장애물.
/// 상태 흐름: 대기 → 경고(레일에 빨간 표시, 젓가락이 위로 다가옴) → 내리찍기 → 잡기 → 거두기 → (잡았으면) 먹기 → 대기
/// 노리는 위치: 지나가는 초밥이 "경고+내리찍기 시간 뒤에 도착할 위치"를 예측해서 노린다.
///   → 가만히 있으면 잡히고, 좌우로 피하거나 / 점프하거나 / 대시로 먼저 지나가면 피할 수 있다.
/// 판정: 물리 충돌 대신 레일 좌표(진행 거리, 좌우 오프셋)로 계산 → 연출 변형과 무관하게 공정.
/// </summary>
[ExecuteAlways]
public class ChopstickHazard : MonoBehaviour
{
    enum State { Idle, Warning, Strike, Grab, Retract, Eat }

    [Header("References")]
    [SerializeField] RailPath rail;
    [Tooltip("젓가락 끝(tip) 트랜스폼. 자식 막대들은 +z 방향(손 쪽)으로 길이 1만큼 뻗어 있어야 함")]
    [SerializeField] Transform chopsticks;
    [SerializeField] Transform leftStick;
    [SerializeField] Transform rightStick;
    [Tooltip("레일 위 경고 표시 (Cylinder 원판)")]
    [SerializeField] Renderer warningMarker;

    [Header("Seat (손님 위치)")]
    [Tooltip("손님이 앉은 레일 진행도 (0~1)")]
    [SerializeField, Range(0f, 1f)] float seatProgress = 0.1f;
    [Tooltip("레일 기준 손님 쪽 (-1 왼쪽 / +1 오른쪽). 시계방향 트랙에서는 -1이 바깥쪽")]
    [SerializeField] int side = -1;
    [Tooltip("레일 가장자리에서 손님까지 거리 (m)")]
    [SerializeField] float seatDistanceFromEdge = 0.9f;
    [Tooltip("젓가락을 뻗을 수 있는 레일 앞뒤 범위 (m)")]
    [SerializeField] float reach = 2.5f;

    [Header("Timing (초)")]
    [SerializeField] float warningTime = 1f;
    [SerializeField] float strikeTime = 0.12f;
    [SerializeField] float grabTime = 0.2f;
    [SerializeField] float retractTime = 0.45f;
    [SerializeField] float eatTime = 0.35f;
    [Tooltip("한 번 찍은 뒤 다음 공격까지 대기 시간 범위")]
    [SerializeField] Vector2 cooldownRange = new(3f, 6f);
    [Tooltip("게임 시작·재시작 직후 공격하지 않는 시간")]
    [SerializeField] float startGrace = 3f;

    [Header("Grab")]
    [Tooltip("젓가락이 집는 원 반지름 (m). 경고 표시 크기와 같음")]
    [SerializeField] float grabRadius = 0.45f;
    [Tooltip("초밥 판정 크기의 절반 (좌우, 앞뒤)")]
    [SerializeField] Vector2 sushiHalfSize = new(0.3f, 0.5f);
    [Tooltip("경고 중 젓가락이 떠 있는 높이 (m)")]
    [SerializeField] float hoverHeight = 1.1f;
    [Tooltip("내리찍었을 때 젓가락 끝 높이 (m). 초밥 몸통 가운데(약 0.25~0.3m)를 집는 높이")]
    [SerializeField] float strikeHeight = 0.3f;

    [Header("Marker")]
    [SerializeField] Color warnColorA = new(0.45f, 0.05f, 0.05f);
    [SerializeField] Color warnColorB = new(1f, 0.15f, 0.1f);
    [SerializeField] Color strikeColor = new(1f, 0.85f, 0.2f);

    State state;
    float timer, cooldown;
    float targetDistance, targetLateral;   // 레일 좌표
    Vector3 targetPos, targetUp, hoverPos, strikePos;
    Vector3 hand, restTip;
    SushiMover caught;
    MaterialPropertyBlock mpb;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    public bool IsAttacking => state != State.Idle;
    public event Action<SushiMover> SushiCaught;

    // ── AI 초밥이 "나를 노리는 젓가락"을 알 수 있도록 공개하는 정보 ──
    static readonly System.Collections.Generic.List<ChopstickHazard> all = new();
    public static System.Collections.Generic.IReadOnlyList<ChopstickHazard> All => all;
    public bool IsWarning => state == State.Warning;
    /// <summary>원 안에 들어가면 잡힐 수 있는 구간 (경고·내리찍기·집기). 빨라진 플레이어는 집는 중인 원으로 뛰어들 수 있음.</summary>
    public bool IsDangerZone => state == State.Warning || state == State.Strike || state == State.Grab;
    public float TargetDistance => targetDistance;
    public float TargetLateral => targetLateral;
    public float GrabRadius => grabRadius;
    public float WarningTimeLeft => state == State.Warning ? Mathf.Max(0f, warningTime - timer) : 0f;
    public float StrikeLeadTime => warningTime + strikeTime;
    /// <summary>젓가락이 초밥을 다 먹은 순간 (어느 손님이든). 오브젝트 풀이 초밥을 회수하는 데 사용.</summary>
    public static event Action<SushiMover> AnySushiEaten;

    void OnDisable() => all.Remove(this);

    // ── 난이도 관리자가 밖에서 조절하는 값 (손님 코드는 난이도를 모름) ──
    float cooldownScale = 1f;

    /// <summary>난이도 적용: 공격 간격 배율, 경고 시간, 집는 원 반지름, 손 닿는 범위.</summary>
    public void ApplyDifficulty(float attackIntervalScale, float warningSeconds, float radius, float reachMeters)
    {
        cooldownScale = Mathf.Max(0.05f, attackIntervalScale);
        if (state != State.Warning) warningTime = Mathf.Max(0.2f, warningSeconds);   // 경고 도중에는 바꾸지 않음 (공정성)
        grabRadius = Mathf.Max(0.1f, radius);
        reach = Mathf.Max(0.5f, reachMeters);
    }

    /// <summary>다음 공격까지 대기 시간을 직접 지정 (손님이 막 자리에 앉았을 때 등).</summary>
    public void SetCooldown(float seconds) { if (state == State.Idle) cooldown = seconds; }

    void OnEnable()
    {
        if (Application.isPlaying && !all.Contains(this)) all.Add(this);
        mpb ??= new MaterialPropertyBlock();
        PlaceSeat();
        if (Application.isPlaying) ResetHazard();
        else SetMarkerVisible(false);
    }

    void OnValidate() { if (!Application.isPlaying && isActiveAndEnabled) PlaceSeat(); }

    /// <summary>레일 좌표로 손님을 배치하고 손·젓가락 쉬는 위치를 계산.</summary>
    void PlaceSeat()
    {
        if (rail == null || chopsticks == null) return;
        float outward = side * (rail.HalfWidth + seatDistanceFromEdge);
        rail.EvaluateUnclamped(seatProgress, outward, out var pos, out _, out var up, out var right);
        Vector3 toRail = -right * side;
        transform.SetPositionAndRotation(pos, Quaternion.LookRotation(toRail, up));
        hand = pos + up * 1.25f + toRail * 0.35f;
        restTip = hand + up * 0.35f + toRail * 0.2f;
        PoseSticks(restTip, 0.04f);
    }

    /// <summary>게임 시작·재시작 시 초기 상태로.</summary>
    public void ResetHazard()
    {
        state = State.Idle;
        timer = 0f;
        caught = null;
        cooldown = startGrace + UnityEngine.Random.Range(0f, cooldownRange.x);
        PlaceSeat();
        SetMarkerVisible(false);
    }

    void Update()
    {
        if (!Application.isPlaying || rail == null) return;
        float dt = Time.deltaTime;
        timer += dt;

        switch (state)
        {
            case State.Idle:
                cooldown -= dt;
                if (cooldown <= 0f && TryPickTarget()) Enter(State.Warning);
                break;

            case State.Warning:
            {
                float t = timer / warningTime;
                // 앞 60% 동안 노리는 지점 위로 다가가고, 나머지는 떨리며 대기
                Vector3 tip = Vector3.Lerp(restTip, hoverPos, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.6f)));
                if (t > 0.6f) tip += UnityEngine.Random.insideUnitSphere * 0.02f;
                PoseSticks(tip, 0.05f);
                // 경고 표시: 점점 빨라지는 깜빡임 + 커지기
                float blink = 0.5f + 0.5f * Mathf.Sin(t * t * 40f);
                SetMarker(Color.Lerp(warnColorA, warnColorB, blink), Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(t * 1.5f)));
                if (timer >= warningTime) Enter(State.Strike);
                break;
            }

            case State.Strike:
            {
                float k = Mathf.Clamp01(timer / strikeTime);
                PoseSticks(Vector3.Lerp(hoverPos, strikePos, k * k), 0.05f);
                SetMarker(strikeColor, 1f);
                if (timer >= strikeTime) { Enter(State.Grab); CheckGrab(); }
                break;
            }

            case State.Grab:
                PoseSticks(strikePos, Mathf.Lerp(0.05f, 0.012f, Mathf.Clamp01(timer / 0.08f)));   // 집기
                if (caught == null) CheckGrab();
                CarryCaught();
                if (timer >= grabTime) Enter(State.Retract);
                break;

            case State.Retract:
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(timer / retractTime));
                PoseSticks(Vector3.Lerp(strikePos, restTip, k), caught != null ? 0.012f : 0.04f);
                CarryCaught();
                if (timer >= retractTime) Enter(caught != null ? State.Eat : State.Idle);
                break;
            }

            case State.Eat:
            {
                // 잡힌 초밥이 손님 쪽에서 작아지며 사라짐 (먹힘)
                float k = Mathf.Clamp01(timer / eatTime);
                CarryCaught();
                if (caught != null) caught.transform.localScale = Vector3.one * (1f - k);
                if (timer >= eatTime)
                {
                    var eaten = caught;
                    caught = null;
                    Enter(State.Idle);
                    if (eaten != null) AnySushiEaten?.Invoke(eaten);
                }
                break;
            }
        }
    }

    void Enter(State next)
    {
        state = next;
        timer = 0f;
        if (next == State.Idle)
        {
            cooldown = UnityEngine.Random.Range(cooldownRange.x, cooldownRange.y) * cooldownScale;
            SetMarkerVisible(false);
        }
        if (next == State.Retract) SetMarkerVisible(false);
    }

    /// <summary>reach 안으로 들어올 초밥을 골라, 도착 예상 지점을 노린다.</summary>
    bool TryPickTarget()
    {
        float len = rail.Length;
        float seatDist = seatProgress * len;
        float lead = warningTime + strikeTime;
        SushiMover best = null;
        float bestDelta = float.MaxValue, bestPredicted = 0f;

        foreach (var s in SushiMover.All)
        {
            if (s.IsEliminated || s.Rail != rail) continue;
            // 대시는 예측에 넣지 않음 → 대시로 먼저 지나가는 것도 회피 수단
            float predicted = s.Distance + s.BaseSpeed * s.SpeedMultiplier * lead;
            float delta = Mathf.Abs(Wrap(predicted - seatDist, len));
            if (delta <= reach && delta < bestDelta) { best = s; bestDelta = delta; bestPredicted = predicted; }
        }
        if (best == null) return false;

        float maxLat = rail.HalfWidth - sushiHalfSize.x;
        targetDistance = bestPredicted;
        targetLateral = Mathf.Clamp(best.Lateral, -maxLat, maxLat);
        rail.Evaluate(Mathf.Repeat(targetDistance / len, 1f), targetLateral, out targetPos, out _, out targetUp);
        hoverPos = targetPos + targetUp * hoverHeight;
        strikePos = targetPos + targetUp * strikeHeight;
        return true;
    }

    void CheckGrab()
    {
        float len = rail.Length;
        foreach (var s in SushiMover.All)
        {
            if (s.IsEliminated || s.IsAirborne || s.Rail != rail) continue;   // 점프 중이면 회피
            float along = Mathf.Abs(Wrap(s.Distance - targetDistance, len));
            float lat = Mathf.Abs(s.Lateral - targetLateral);
            float dx = Mathf.Max(0f, along - sushiHalfSize.y);
            float dy = Mathf.Max(0f, lat - sushiHalfSize.x);
            if (dx * dx + dy * dy <= grabRadius * grabRadius)
            {
                caught = s;
                s.Eliminate(EliminationReason.Caught);
                SushiCaught?.Invoke(s);
                return;
            }
        }
    }

    void CarryCaught()
    {
        if (caught == null) return;
        caught.transform.position = chopsticks.position;   // 젓가락 끝이 초밥 몸통 가운데를 집고 있음
    }

    /// <summary>젓가락 끝을 tip에 두고 손 쪽으로 뻗게 한다. 길이는 손까지 거리에 맞춰 늘어남(만화식).</summary>
    void PoseSticks(Vector3 tip, float halfGap)
    {
        if (chopsticks == null) return;
        Vector3 toHand = hand - tip;
        float dist = Mathf.Max(0.3f, toHand.magnitude);
        chopsticks.SetPositionAndRotation(tip, Quaternion.LookRotation(toHand / dist, transform.up));
        chopsticks.localScale = new Vector3(1f, 1f, dist);
        if (leftStick != null) leftStick.localPosition = new Vector3(-halfGap, 0f, 0.5f);
        if (rightStick != null) rightStick.localPosition = new Vector3(halfGap, 0f, 0.5f);
    }

    void SetMarker(Color c, float scale01)
    {
        if (warningMarker == null) return;
        SetMarkerVisible(true);
        var t = warningMarker.transform;
        t.SetPositionAndRotation(targetPos + targetUp * 0.015f, Quaternion.FromToRotation(Vector3.up, targetUp));
        float d = grabRadius * 2f * scale01;
        t.localScale = new Vector3(d, 0.002f, d);
        warningMarker.GetPropertyBlock(mpb);
        mpb.SetColor(BaseColorId, c);
        warningMarker.SetPropertyBlock(mpb);
    }

    void SetMarkerVisible(bool v) { if (warningMarker != null) warningMarker.enabled = v; }

    static float Wrap(float d, float len) => Mathf.Repeat(d + len * 0.5f, len) - len * 0.5f;
}
