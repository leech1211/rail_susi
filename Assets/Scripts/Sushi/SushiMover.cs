using System;
using System.Collections.Generic;
using UnityEngine;

public enum EliminationReason
{
    Caught,    // 손님 젓가락에 잡힘
    Spoiled,   // 신선도 0 (7일차)
}

/// <summary>
/// 레일을 따라 진행도를 속도만큼 증가시키며 이동. 좌우 오프셋은 레일 폭 안으로 제한.
/// 대시·점프 상태도 여기서 관리 (플레이어/AI 공용, 입력은 외부에서 호출).
/// 연출(몸체 기울기·스쿼시, 카메라 효과)은 이벤트/프로퍼티를 구독하는 별도 컴포넌트가 담당.
/// </summary>
public class SushiMover : MonoBehaviour
{
    [Header("Rail")]
    [SerializeField] RailPath rail;
    [Tooltip("레일(컨베이어) 속도 대비 기본 속도 배율. AI = 1.0 (+ 두뇌가 0.8~1.0 변동), 플레이어 = 2.2 (점프로 초밥 하나를 넘는 속도, 6차 기획)")]
    [SerializeField, Range(0.5f, 3f)] float speedScale = 1f;
    [Tooltip("시작 진행도 (0~1)")]
    [SerializeField, Range(0f, 1f)] float startProgress = 0f;
    [Tooltip("시작 좌우 오프셋 (m)")]
    [SerializeField] float startLateral = 0f;

    [Header("Lateral")]
    [Tooltip("좌우 이동 최대 속도 (m/s)")]
    [SerializeField] float lateralSpeed = 5.5f;
    [Tooltip("좌우 가속·감속 응답 (클수록 즉각적, 덜 미끄러짐)")]
    [SerializeField] float lateralResponse = 20f;
    [Tooltip("초밥 반폭 — 레일 가장자리에서 튀어나가지 않게")]
    [SerializeField] float bodyHalfWidth = 0.3f;
    [Tooltip("가장자리에 부딪혔을 때 튕겨나오는 비율 (0 = 그냥 멈춤)")]
    [SerializeField, Range(0f, 1f)] float edgeBounce = 0.25f;

    [Header("Traffic (다른 초밥)")]
    [Tooltip("초밥 반길이 — 앞뒤 막힘 판정용 (몸체 길이 1.0m)")]
    [SerializeField] float bodyHalfLength = 0.5f;
    [Tooltip("점프 중 다른 초밥 위로 넘어가기. 현재 속도 차(약 0.2m/s)로는 0.6초 체공 동안 1m 초밥을 넘지 못해 착지 시 겹치므로 꺼 둠")]
    [SerializeField] bool canJumpOver = false;
    [Tooltip("켜면 다른 초밥에 막히지 않고, 닿는 순간(뒤·옆 모두) 부딪힘 처리 후 잠시 깜빡이며 모든 충돌을 무시 (플레이어용). 끄면 기존처럼 앞·옆에서 막힘 (AI용)")]
    [SerializeField] bool passThroughOnBump = false;
    [Tooltip("부딪힌 뒤 충돌을 무시하는 시간 (초). 끝나는 순간 다른 초밥과 겹쳐 있으면 빠져나올 때까지 연장")]
    [SerializeField] float ghostDuration = 1.5f;
    [Tooltip("닿음 판정 여유 (m) — 옆에서 밀고 들어오는 AI(맞닿은 채 멈춤)도 부딪힘으로 잡기 위함")]
    [SerializeField] float contactMargin = 0.03f;

    [Header("Dash")]
    [SerializeField] float dashDuration = 1f;
    [SerializeField] float dashSpeedBonus = 0.5f;   // +50%
    [SerializeField] float dashCooldown = 3f;

    [Header("Jump")]
    [SerializeField] float jumpAirTime = 0.6f;
    [SerializeField] float jumpHeight = 1.2f;
    [SerializeField] float jumpCooldown = 1.5f;

    [Header("Visual")]
    [Tooltip("레일 표면에서 띄우는 높이 (피벗이 중앙인 큐브면 반높이)")]
    [SerializeField] float heightOffset = 0.25f;

    // 상태
    float distance;          // 누적 이동 거리(m). 바퀴 수 계산용
    float lateral;
    float lateralVel;
    float lateralInput;
    float dashTimer, dashCdTimer;
    float jumpTimer, jumpCdTimer;
    int touchingEdge;        // -1 왼쪽 / 0 없음 / +1 오른쪽 (반동 이벤트 중복 방지)
    SushiMover blockedBy;    // 지금 앞을 막고 있는 초밥
    float ghostTimer;        // > 0 이면 충돌 무시 (passThroughOnBump)

    // 레일 위의 모든 초밥 목록 (장애물·순위 계산이 물리 충돌 없이 레일 좌표로 판정할 때 사용)
    static readonly List<SushiMover> all = new();
    public static IReadOnlyList<SushiMover> All => all;

    /// <summary>
    /// 플레이어 초밥 (없으면 null). "누가 플레이어인가"를 아는 유일한 곳 — AI·쉐프·길 막힘 규칙이 모두 여기를 본다.
    /// 탈락 여부는 부르는 쪽에서 IsEliminated로 판단.
    /// </summary>
    public static SushiMover Player { get; private set; }
    /// <summary>플레이어 입력(PlayerSushiInput)이 붙은 초밥인가.</summary>
    public bool IsPlayer { get; private set; }

    public RailPath Rail { get => rail; set => rail = value; }
    /// <summary>누적 이동 거리(m). 레일 좌표 판정용.</summary>
    public float Distance => distance;
    public bool IsEliminated { get; private set; }
    public bool CanMove { get; set; } = true;
    /// <summary>외부 배율 (아이템/디버프 등). 1 = 기본.</summary>
    public float SpeedMultiplier { get; set; } = 1f;

    public float BaseSpeed => rail != null ? rail.BeltSpeed * speedScale : 0f;
    public float CurrentSpeed => BaseSpeed * SpeedMultiplier * (IsDashing ? 1f + dashSpeedBonus : 1f);
    /// <summary>누적 진행도 (1.0 = 1바퀴). 순위 계산에 사용.</summary>
    public float TotalProgress => rail != null && rail.Length > 0f ? distance / rail.Length : 0f;
    public float LapProgress => Mathf.Repeat(TotalProgress, 1f);
    public int CompletedLaps => Mathf.FloorToInt(TotalProgress);
    public float Lateral => lateral;
    public float LateralVelocity => lateralVel;
    public float HalfWidth => bodyHalfWidth;
    public float HalfLength => bodyHalfLength;
    /// <summary>앞 초밥에 막혀 있으면 그 초밥, 아니면 null.</summary>
    public SushiMover BlockedBy => blockedBy;
    public float MaxLateralSpeed => lateralSpeed;
    public float HeightOffset => heightOffset;

    /// <summary>부딪힌 뒤 충돌 무시 중 (깜빡임 상태). 이 동안은 다른 초밥도 이 초밥에 막히지 않음.</summary>
    public bool IsGhost => ghostTimer > 0f;
    public float GhostDuration => ghostDuration;
    public bool IsDashing => dashTimer > 0f;
    public bool IsAirborne => jumpTimer > 0f;
    public float DashCooldownRemaining => dashCdTimer;
    public float JumpCooldownRemaining => jumpCdTimer;

    /// <summary>현재 점프 높이(m). 포물선.</summary>
    public float JumpOffset
    {
        get
        {
            if (!IsAirborne) return 0f;
            float k = 1f - jumpTimer / jumpAirTime;   // 0→1
            return 4f * jumpHeight * k * (1f - k);
        }
    }

    public event Action<int> LapCompleted;
    public event Action Jumped;
    public event Action Landed;
    public event Action DashStarted;
    /// <summary>가장자리 충돌 (side: -1 왼쪽 / +1 오른쪽, strength: 0~1)</summary>
    public event Action<int, float> EdgeBumped;
    public event Action<SushiMover, EliminationReason> Eliminated;
    public event Action<SushiMover> Revived;
    /// <summary>앞 초밥에 부딪힘 (막히기 시작한 순간 1회). 인자 = 부딪힌 초밥</summary>
    public event Action<SushiMover> Bumped;

    void OnEnable()
    {
        all.Add(this);
        IsPlayer = GetComponent<PlayerSushiInput>() != null;
        if (IsPlayer) Player = this;
    }

    void OnDisable()
    {
        all.Remove(this);
        if (Player == this) Player = null;
    }

    bool spawnedExternally;   // 풀/쉐프가 SpawnAt으로 놓은 초밥은 Start에서 시작 위치로 되돌리지 않음

    void Start() { if (!spawnedExternally) ResetToStart(); }

    /// <summary>레일의 원하는 위치에 새로 놓음 (쉐프·오브젝트 풀용). 탈락 상태·타이머를 모두 초기화.</summary>
    public void SpawnAt(float railDistance, float lateralOffset)
    {
        spawnedExternally = true;
        IsEliminated = false;
        CanMove = true;
        transform.localScale = Vector3.one;
        distance = railDistance;
        lateral = lateralOffset;
        lateralVel = lateralInput = 0f;
        dashTimer = dashCdTimer = jumpTimer = jumpCdTimer = 0f;
        touchingEdge = 0;
        blockedBy = null;
        ghostTimer = 0f;
        ApplyTransform();
        Revived?.Invoke(this);
    }

    /// <summary>탈락 처리. 이후 이동을 멈추고 트랜스폼 제어를 외부(젓가락 등)에 넘긴다.</summary>
    public void Eliminate(EliminationReason reason)
    {
        if (IsEliminated) return;
        IsEliminated = true;
        CanMove = false;
        lateralVel = lateralInput = 0f;
        dashTimer = jumpTimer = 0f;
        ghostTimer = 0f;
        Eliminated?.Invoke(this, reason);
    }

    /// <summary>탈락 상태를 풀고 시작 위치로 되돌림.</summary>
    public void Revive()
    {
        IsEliminated = false;
        CanMove = true;
        transform.localScale = Vector3.one;
        ResetToStart();
        Revived?.Invoke(this);
    }

    public void ResetToStart()
    {
        distance = rail != null ? startProgress * rail.Length : 0f;
        lateral = startLateral;
        lateralVel = lateralInput = 0f;
        dashTimer = dashCdTimer = jumpTimer = jumpCdTimer = 0f;
        touchingEdge = 0;
        blockedBy = null;
        ghostTimer = 0f;
        ApplyTransform();
    }

    /// <summary>-1(왼쪽) ~ 1(오른쪽)</summary>
    public void SetLateralInput(float value) => lateralInput = Mathf.Clamp(value, -1f, 1f);

    public bool TryDash()
    {
        if (!CanMove || dashCdTimer > 0f) return false;
        dashTimer = dashDuration;
        dashCdTimer = dashCooldown;
        DashStarted?.Invoke();
        return true;
    }

    public bool TryJump()
    {
        if (!CanMove || jumpCdTimer > 0f || IsAirborne) return false;
        jumpTimer = jumpAirTime;
        jumpCdTimer = jumpCooldown;
        Jumped?.Invoke();
        return true;
    }

    void Update()
    {
        if (rail == null || IsEliminated) return;   // 탈락 후에는 위치를 덮어쓰지 않음
        float dt = Time.deltaTime;

        bool wasAirborne = IsAirborne;
        dashTimer = Mathf.Max(0f, dashTimer - dt);
        dashCdTimer = Mathf.Max(0f, dashCdTimer - dt);
        jumpTimer = Mathf.Max(0f, jumpTimer - dt);
        jumpCdTimer = Mathf.Max(0f, jumpCdTimer - dt);
        if (wasAirborne && !IsAirborne)
        {
            if (!passThroughOnBump) ResolveLanding();   // 통과형은 아래 닿음 판정이 착지 겹침까지 처리
            Landed?.Invoke();
        }

        if (CanMove)
        {
            int lapsBefore = CompletedLaps;
            float wantedDistance = distance + CurrentSpeed * dt;
            distance = passThroughOnBump ? wantedDistance : ResolveForward(wantedDistance);
            int lapsAfter = CompletedLaps;
            if (lapsAfter > lapsBefore) LapCompleted?.Invoke(lapsAfter);

            float targetVel = lateralInput * lateralSpeed;
            lateralVel = Mathf.Lerp(lateralVel, targetVel, 1f - Mathf.Exp(-lateralResponse * dt));
            float wantedLateral = lateral + lateralVel * dt;
            lateral = passThroughOnBump ? wantedLateral : ResolveSideways(wantedLateral);

            float limit = Mathf.Max(0f, rail.HalfWidth - bodyHalfWidth);
            if (lateral > limit) { lateral = limit; HitEdge(+1); }
            else if (lateral < -limit) { lateral = -limit; HitEdge(-1); }
            else if (Mathf.Abs(lateral) < limit - 0.15f) touchingEdge = 0;

            if (passThroughOnBump) UpdateContact(dt);
        }

        ApplyTransform();
    }

    // ───────── 통과형 충돌 (플레이어): 막히지 않고, 닿으면 부딪힘 → 잠시 충돌 무시 ─────────

    /// <summary>
    /// 다른 초밥과 닿았는지(뒤·옆 모두, 여유 contactMargin) 확인. 충돌 무시 중이 아니면 Bumped + 충돌 무시 시작.
    /// 충돌 무시가 끝나는 순간에도 겹쳐 있으면 빠져나올 때까지 연장 → 끝나자마자 같은 초밥에 또 부딪히지 않음.
    /// </summary>
    void UpdateContact(float dt)
    {
        SushiMover touching = FindContact(contactMargin);
        if (ghostTimer > 0f)
        {
            ghostTimer -= dt;
            if (ghostTimer <= 0f && FindContact(0f) != null) ghostTimer = 0.05f;   // 아직 겹침 → 조금 더
            blockedBy = null;
            return;
        }
        if (touching == null) { blockedBy = null; return; }
        blockedBy = touching;
        ghostTimer = ghostDuration;
        Bumped?.Invoke(touching);
    }

    SushiMover FindContact(float margin)
    {
        float len = rail.Length;
        foreach (var o in all)
        {
            if (o == this || o.IsEliminated || o.rail != rail) continue;
            if (canJumpOver && (IsAirborne || o.IsAirborne)) continue;   // 점프로 넘어가는 중
            if (Mathf.Abs(o.lateral - lateral) >= bodyHalfWidth + o.bodyHalfWidth + margin) continue;
            if (Mathf.Abs(WrapDistance(o.distance - distance, len)) >= bodyHalfLength + o.bodyHalfLength + margin) continue;
            return o;
        }
        return null;
    }

    // ───────── 초밥끼리 막힘 (레일 좌표로 처리, 물리 미사용) ─────────

    /// <summary>앞 초밥과 겹치지 않도록 전진 거리를 제한. 막히면 Bumped 이벤트(처음 닿는 순간 1회).</summary>
    float ResolveForward(float wanted)
    {
        float len = rail.Length;
        SushiMover blocker = null;
        float result = wanted;
        foreach (var o in all)
        {
            if (!Blocks(o)) continue;
            if (Mathf.Abs(o.lateral - lateral) >= bodyHalfWidth + o.bodyHalfWidth - 0.001f) continue;   // 다른 줄
            float ahead = WrapDistance(o.distance - distance, len);
            if (ahead <= 0f) continue;                                                                   // 뒤에 있음
            float maxDist = distance + ahead - (bodyHalfLength + o.bodyHalfLength);
            if (result > maxDist) { result = Mathf.Max(distance, maxDist); blocker = o; }
        }
        if (blocker != null && blockedBy != blocker) Bumped?.Invoke(blocker);
        blockedBy = blocker;
        return result;
    }

    /// <summary>옆에 나란히 있는 초밥을 밀고 지나가지 못하게 좌우 이동을 제한.</summary>
    float ResolveSideways(float wanted)
    {
        float len = rail.Length;
        float result = wanted;
        foreach (var o in all)
        {
            if (!Blocks(o)) continue;
            float along = WrapDistance(o.distance - distance, len);
            if (Mathf.Abs(along) >= bodyHalfLength + o.bodyHalfLength - 0.001f) continue;   // 앞뒤로 안 겹침
            float minLat = bodyHalfWidth + o.bodyHalfWidth;
            if (o.lateral > lateral && lateral <= o.lateral - minLat + 0.001f && result > o.lateral - minLat)
            { result = o.lateral - minLat; lateralVel = Mathf.Min(0f, lateralVel); }
            else if (o.lateral < lateral && lateral >= o.lateral + minLat - 0.001f && result < o.lateral + minLat)
            { result = o.lateral + minLat; lateralVel = Mathf.Max(0f, lateralVel); }
        }
        return result;
    }

    /// <summary>
    /// 착지 실패 처리: 점프로 다 넘지 못하고 다른 초밥과 겹쳐 내려앉으면, 그 초밥 바로 뒤로 밀려나고 부딪힘으로 처리.
    /// </summary>
    void ResolveLanding()
    {
        float len = rail.Length;
        foreach (var o in all)
        {
            if (o == this || o.IsEliminated || o.rail != rail || o.IsAirborne) continue;
            if (Mathf.Abs(o.lateral - lateral) >= bodyHalfWidth + o.bodyHalfWidth - 0.001f) continue;
            float along = WrapDistance(o.distance - distance, len);
            float bodies = bodyHalfLength + o.bodyHalfLength;
            if (Mathf.Abs(along) >= bodies - 0.001f) continue;   // 안 겹침
            distance += along - bodies - 0.01f;                    // 그 초밥 바로 뒤로 (바퀴 수가 달라도 레일 기준 거리로 계산)
            blockedBy = o;
            Bumped?.Invoke(o);
            return;
        }
    }

    bool Blocks(SushiMover o)
    {
        if (o == this || o.IsEliminated || o.rail != rail) return false;
        if (IsGhost || o.IsGhost) return false;   // 부딪힌 뒤 충돌 무시 중인 초밥은 서로 막지 않음
        if (canJumpOver && (IsAirborne || o.IsAirborne)) return false;   // 점프로 넘어갈 수 있음
        return true;
    }

    /// <summary>레일 루프를 고려한 앞뒤 거리 차이 (-len/2 ~ +len/2). +면 상대가 앞.</summary>
    public static float WrapDistance(float d, float len) => Mathf.Repeat(d + len * 0.5f, len) - len * 0.5f;

    void HitEdge(int side)
    {
        float strength = Mathf.Clamp01(Mathf.Abs(lateralVel) / lateralSpeed);
        bool movingIntoEdge = lateralVel * side > 0f;
        if (touchingEdge != side && movingIntoEdge && strength > 0.2f)
        {
            EdgeBumped?.Invoke(side, strength);
            lateralVel = -lateralVel * edgeBounce;   // 살짝 튕겨나옴
        }
        else if (movingIntoEdge)
        {
            lateralVel = 0f;
        }
        touchingEdge = side;
    }

    void ApplyTransform()
    {
        if (rail == null) return;
        rail.Evaluate(LapProgress, lateral, out var pos, out var fwd, out var up);
        transform.SetPositionAndRotation(pos + up * (heightOffset + JumpOffset),
                                         Quaternion.LookRotation(fwd, up));
    }

    void OnValidate()
    {
        // 에디터에서 시작 위치 미리보기
        if (!Application.isPlaying && rail != null)
        {
            distance = startProgress * rail.Length;
            lateral = startLateral;
            ApplyTransform();
        }
    }
}
