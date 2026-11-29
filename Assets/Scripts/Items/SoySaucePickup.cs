using System;
using UnityEngine;

/// <summary>
/// 간장 종지 하나. 레일 좌표(진행 거리, 좌우 오프셋)에 놓이고, 신선도를 가진 초밥이 닿으면 회복시킨 뒤 사라진다.
/// - 판정은 젓가락·초밥끼리 막힘과 같은 레일 좌표 방식 (물리 미사용)
/// - 점프 중인 초밥은 위로 지나가서 먹지 못함
/// - 언제 다시 나타날지는 SoySauceSpawner가 결정 (이 클래스는 한 개의 생애만 담당)
/// </summary>
public class SoySaucePickup : MonoBehaviour
{
    [SerializeField] RailPath rail;
    [Tooltip("모델이 붙은 자식 (바닥이 로컬 y=0에 오도록 배치)")]
    [SerializeField] Transform visual;

    [Header("효과")]
    [Tooltip("신선도 회복량 (소 15 / 대 40)")]
    [SerializeField] float recoverAmount = 15f;
    [Tooltip("판정 반지름 (m)")]
    [SerializeField] float radius = 0.25f;

    [Header("움직임")]
    [Tooltip("켜면 컨베이어를 타고 함께 흐름. 끄면 레일 위 제자리 (기본: 꺼짐 — 현재 플레이어 속도로는 흐르는 종지를 따라잡기 어려움)")]
    [SerializeField] bool rideBelt = false;
    [SerializeField] float bobHeight = 0.06f;
    [SerializeField] float bobSpeed = 2.5f;
    [SerializeField] float spinSpeed = 45f;

    float distance, lateral;
    float appearTimer, collectTimer = -1f;
    Vector3 visualBaseScale;
    const float AppearTime = 0.25f, CollectTime = 0.25f;

    public bool IsActive { get; private set; }
    public bool IsBusy => IsActive || collectTimer >= 0f;   // 보이는 중이거나 먹히는 연출 중
    public float RecoverAmount => recoverAmount;
    public float Distance => distance;

    /// <summary>(종지, 먹은 초밥의 신선도, 실제 회복량)</summary>
    public event Action<SoySaucePickup, Freshness, float> Collected;

    void Awake()
    {
        if (visual != null) visualBaseScale = visual.localScale;
    }

    public void Place(float railDistance, float lateralOffset)
    {
        distance = railDistance;
        lateral = lateralOffset;
        IsActive = true;
        appearTimer = 0f;
        collectTimer = -1f;
        if (visual != null) { visual.gameObject.SetActive(true); visual.localScale = Vector3.zero; }
        Pose(0f);
    }

    public void Hide()
    {
        IsActive = false;
        collectTimer = -1f;
        if (visual != null) visual.gameObject.SetActive(false);
    }

    void Update()
    {
        if (rail == null) return;
        float dt = Time.deltaTime;

        if (collectTimer >= 0f)   // 먹히는 연출: 위로 튀며 작아짐
        {
            collectTimer += dt;
            float k = Mathf.Clamp01(collectTimer / CollectTime);
            Pose(k * 0.5f);
            if (visual != null) visual.localScale = visualBaseScale * (1f - k) * (1f + 0.3f * Mathf.Sin(k * Mathf.PI));
            if (k >= 1f) Hide();
            return;
        }
        if (!IsActive) return;

        if (rideBelt) distance += rail.BeltSpeed * dt;
        appearTimer += dt;
        if (visual != null)
        {
            float a = Mathf.Clamp01(appearTimer / AppearTime);
            float pop = a < 1f ? Mathf.Sin(a * Mathf.PI * 0.5f) * (1f + 0.25f * Mathf.Sin(a * Mathf.PI)) : 1f;
            visual.localScale = visualBaseScale * pop;
        }
        Pose(Mathf.Sin(Time.time * bobSpeed) * bobHeight + bobHeight);
        CheckCollect();
    }

    void Pose(float lift)
    {
        float len = rail.Length;
        rail.Evaluate(Mathf.Repeat(distance / len, 1f), lateral, out var pos, out var fwd, out var up);
        transform.SetPositionAndRotation(pos + up * lift,
            Quaternion.LookRotation(fwd, up) * Quaternion.Euler(0f, Time.time * spinSpeed, 0f));
    }

    void CheckCollect()
    {
        float len = rail.Length;
        foreach (var f in Freshness.All)
        {
            var m = f.Mover;
            if (m.IsEliminated || m.IsAirborne || m.Rail != rail) continue;
            float along = Mathf.Abs(SushiMover.WrapDistance(m.Distance - distance, len));
            float lat = Mathf.Abs(m.Lateral - lateral);
            if (along <= m.HalfLength + radius && lat <= m.HalfWidth + radius)
            {
                float gained = f.Recover(recoverAmount);
                IsActive = false;
                collectTimer = 0f;
                Collected?.Invoke(this, f, gained);
                return;
            }
        }
    }
}
