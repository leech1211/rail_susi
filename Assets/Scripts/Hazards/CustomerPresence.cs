using UnityEngine;

/// <summary>
/// 손님 자리의 "있음/없음". 난이도가 오르면 손님이 레일 바깥에서 걸어 들어와 앉은 뒤 공격을 시작한다.
/// 앉는 동안은 공격하지 않음 → 갑자기 생긴 손님에게 잡히는 일이 없게.
/// </summary>
[RequireComponent(typeof(ChopstickHazard))]
public class CustomerPresence : MonoBehaviour
{
    [Tooltip("걸어 들어오는 동안 움직일 몸 (몸통·머리)")]
    [SerializeField] Transform[] bodyParts;
    [Tooltip("숨길 때 끌 렌더러 (몸통·머리·젓가락)")]
    [SerializeField] Renderer[] renderers;
    [SerializeField] float walkInDistance = 2.5f;
    [SerializeField] float walkInTime = 1.2f;
    [Tooltip("앉은 뒤 첫 공격까지 대기 (초)")]
    [SerializeField] float firstAttackDelay = 1.5f;

    ChopstickHazard hazard;
    Vector3[] baseLocal;
    float walkTimer = -1f;

    public bool IsPresent { get; private set; } = true;

    void Awake()
    {
        hazard = GetComponent<ChopstickHazard>();
        baseLocal = new Vector3[bodyParts.Length];
        for (int i = 0; i < bodyParts.Length; i++) baseLocal[i] = bodyParts[i].localPosition;
    }

    /// <summary>즉시 숨김 (재시작 시).</summary>
    public void HideNow()
    {
        IsPresent = false;
        walkTimer = -1f;
        hazard.ResetHazard();     // 경고 표시·젓가락 자세 초기화
        hazard.enabled = false;
        foreach (var r in renderers) if (r != null) r.enabled = false;
    }

    /// <summary>즉시 앉아 있는 상태 (게임 시작 시 처음 손님들).</summary>
    public void PresentNow()
    {
        IsPresent = true;
        walkTimer = -1f;
        SetOffset(0f);
        foreach (var r in renderers) if (r != null) r.enabled = true;
        hazard.enabled = true;
        hazard.ResetHazard();
    }

    /// <summary>걸어 들어와 앉기 (난이도 상승 시).</summary>
    public void Arrive()
    {
        if (IsPresent) return;
        IsPresent = true;
        walkTimer = 0f;
        hazard.enabled = false;
        foreach (var r in renderers) if (r != null) r.enabled = true;
        SetOffset(1f);
    }

    void Update()
    {
        if (walkTimer < 0f) return;
        walkTimer += Time.deltaTime;
        float k = Mathf.Clamp01(walkTimer / walkInTime);
        float bob = Mathf.Abs(Mathf.Sin(k * Mathf.PI * 4f)) * 0.08f * (1f - k);   // 걷는 듯 통통
        SetOffset(1f - Mathf.SmoothStep(0f, 1f, k), bob);
        if (k >= 1f)
        {
            walkTimer = -1f;
            hazard.enabled = true;
            hazard.ResetHazard();
            hazard.SetCooldown(firstAttackDelay);
        }
    }

    void SetOffset(float away, float bob = 0f)
    {
        // 손님은 레일을 바라봄(+z) → 레일 바깥은 -z
        for (int i = 0; i < bodyParts.Length; i++)
            bodyParts[i].localPosition = baseLocal[i] + new Vector3(0f, bob, -walkInDistance * away);
    }
}
