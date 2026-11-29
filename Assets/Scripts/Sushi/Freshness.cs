using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 신선도 게이지 (핵심). 시간이 지나면 줄고, 간장 종지로 회복, 0이 되면 초밥이 상해 탈락(Spoiled).
/// - 이동(SushiMover)은 신선도를 모른다. 신선도가 SushiMover의 탈락 API를 호출할 뿐 (한 방향 의존).
/// - 아이템은 Freshness.All 목록으로 "회복받을 수 있는 초밥"을 찾는다 → 지금은 플레이어만 해당.
/// </summary>
[RequireComponent(typeof(SushiMover))]
public class Freshness : MonoBehaviour
{
    [Tooltip("최대 신선도")]
    [SerializeField] float max = 100f;
    [Tooltip("초당 감소량 (아이템 없으면 max / drain 초 만에 상함)")]
    [SerializeField] float drainPerSecond = 2f;

    static readonly List<Freshness> all = new();
    public static IReadOnlyList<Freshness> All => all;

    SushiMover mover;

    public float Current { get; private set; }
    public float Max => max;
    public float Normalized => max > 0f ? Current / max : 0f;
    public SushiMover Mover => mover;
    /// <summary>외부 배율 (얼음 조각 등 감소 둔화 아이템용, M3). 1 = 기본.</summary>
    public float DrainMultiplier { get; set; } = 1f;

    /// <summary>(현재값, 변화량)</summary>
    public event Action<float, float> Changed;
    public event Action Depleted;

    void Awake()
    {
        mover = GetComponent<SushiMover>();
        Current = max;
    }

    void OnEnable()
    {
        all.Add(this);
        mover.Revived += OnRevived;
    }

    void OnDisable()
    {
        all.Remove(this);
        mover.Revived -= OnRevived;
    }

    void OnRevived(SushiMover _) => ResetFreshness();

    public void ResetFreshness()
    {
        float prev = Current;
        Current = max;
        Changed?.Invoke(Current, Current - prev);
    }

    /// <summary>회복. 실제로 늘어난 양을 돌려준다 (가득 찼으면 0).</summary>
    public float Recover(float amount)
    {
        if (mover.IsEliminated || amount <= 0f) return 0f;
        float prev = Current;
        Current = Mathf.Min(max, Current + amount);
        float gained = Current - prev;
        if (gained > 0f) Changed?.Invoke(Current, gained);
        return gained;
    }

    /// <summary>피해 (부딪힘 등). 0이 되면 상해서 탈락.</summary>
    public void Damage(float amount)
    {
        if (mover.IsEliminated || amount <= 0f) return;
        float prev = Current;
        Current = Mathf.Max(0f, Current - amount);
        Changed?.Invoke(Current, Current - prev);
        if (Current <= 0f)
        {
            Depleted?.Invoke();
            mover.Eliminate(EliminationReason.Spoiled);
        }
    }

    void Update()
    {
        if (mover.IsEliminated || !mover.CanMove) return;   // 탈락했거나 멈춘 동안(시작 연출 등)은 감소하지 않음
        float prev = Current;
        Current = Mathf.Max(0f, Current - drainPerSecond * DrainMultiplier * Time.deltaTime);
        if (Current != prev) Changed?.Invoke(Current, Current - prev);
        if (Current <= 0f)
        {
            Depleted?.Invoke();
            mover.Eliminate(EliminationReason.Spoiled);
        }
    }
}
