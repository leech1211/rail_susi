using System;
using UnityEngine;

/// <summary>
/// 다른 초밥에 부딪히면 신선도가 깎인다 (플레이어 전용).
/// AI 초밥의 끼어들기, 착지 실패, 그냥 들이받기 모두 SushiMover.Bumped 하나로 들어온다.
/// 연달아 부딪혀도 한 번만 깎이도록 짧은 무적 시간을 둔다.
/// </summary>
[RequireComponent(typeof(SushiMover), typeof(Freshness))]
public class BumpDamage : MonoBehaviour
{
    [Tooltip("부딪힐 때 깎이는 신선도")]
    [SerializeField] float damage = 10f;
    [Tooltip("한 번 깎인 뒤 다시 깎이지 않는 시간 (초)")]
    [SerializeField] float invulnerableTime = 1f;

    SushiMover mover;
    Freshness freshness;
    float cooldown;

    /// <summary>(부딪힌 초밥, 깎인 양)</summary>
    public event Action<SushiMover, float> Damaged;

    void Awake()
    {
        mover = GetComponent<SushiMover>();
        freshness = GetComponent<Freshness>();
    }

    void OnEnable() { mover.Bumped += OnBumped; mover.Revived += OnRevived; }
    void OnDisable() { mover.Bumped -= OnBumped; mover.Revived -= OnRevived; }

    void OnRevived(SushiMover _) => cooldown = 0f;

    // Time.time 대신 자체 타이머 → 일시정지·시뮬레이션에서도 같은 결과
    void Update() => cooldown = Mathf.Max(0f, cooldown - Time.deltaTime);

    void OnBumped(SushiMover other)
    {
        if (cooldown > 0f || mover.IsEliminated) return;
        cooldown = invulnerableTime;
        freshness.Damage(damage);
        Damaged?.Invoke(other, damage);
    }
}
