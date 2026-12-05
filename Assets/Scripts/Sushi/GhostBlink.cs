using UnityEngine;

/// <summary>
/// 부딪힌 뒤 충돌을 무시하는 동안(SushiMover.IsGhost) 초밥을 깜빡인다. 연출 전용 — 판정은 SushiMover가 한다.
/// Renderer.forceRenderingOff로 끄고 켜므로 각 렌더러의 enabled(외형 조립이 쓰는 값)는 건드리지 않는다.
/// 외형이 다시 조립돼도 따라가도록 깜빡임이 시작될 때마다 렌더러 목록을 새로 모은다.
/// </summary>
[DefaultExecutionOrder(60)]   // SushiMover(0) 다음
public class GhostBlink : MonoBehaviour
{
    [SerializeField] SushiMover mover;
    [Tooltip("깜빡일 대상 (초밥의 Visual)")]
    [SerializeField] Transform visual;
    [Tooltip("초당 깜빡임 횟수")]
    [SerializeField] float blinkRate = 10f;
    [Tooltip("보이는 시간 비율 (0~1)")]
    [SerializeField, Range(0.1f, 0.9f)] float onRatio = 0.55f;

    Renderer[] renderers = System.Array.Empty<Renderer>();
    bool blinking;
    float t;

    void Awake()
    {
        if (mover == null) mover = GetComponent<SushiMover>();
    }

    void OnDisable() => SetHidden(false);

    void LateUpdate()
    {
        bool ghost = mover != null && mover.IsGhost && !mover.IsEliminated;
        if (ghost && !blinking)
        {
            renderers = visual.GetComponentsInChildren<Renderer>(true);
            t = 0f;
        }
        blinking = ghost;
        if (!ghost) { SetHidden(false); return; }

        t += Time.deltaTime;
        SetHidden(Mathf.Repeat(t * blinkRate, 1f) > onRatio);
    }

    void SetHidden(bool hidden)
    {
        foreach (var r in renderers) if (r != null) r.forceRenderingOff = hidden;
    }
}
