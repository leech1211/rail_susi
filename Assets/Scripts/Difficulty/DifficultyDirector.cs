using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 난이도 관리자. 플레이어가 살아 있는 시간을 재고, 맵의 DifficultyProfile 값을 각 시스템에 밖에서 적용한다.
/// - 신선도 감소 배율 → Freshness.DrainMultiplier
/// - 레일 위 초밥 목표 개수·놓는 간격 → ChefSpawner
/// - 손님 공격 간격·경고 시간·집는 원·손 닿는 범위 → 앉아 있는 모든 ChopstickHazard
/// - 손님 수 → customerSeats 순서대로 CustomerPresence.Arrive()
/// 초밥·손님·쉐프 코드는 난이도를 전혀 모름 (한 방향 의존) → 이 컴포넌트를 끄면 1단계 값으로 고정된 게임이 됨.
/// </summary>
[DefaultExecutionOrder(-50)]   // 다른 시스템보다 먼저 이번 프레임 값을 적용
public class DifficultyDirector : MonoBehaviour
{
    [SerializeField] DifficultyProfile profile;
    [SerializeField] SushiMover player;
    [SerializeField] Freshness freshness;
    [SerializeField] ChefSpawner chef;
    [Tooltip("손님이 앉는 순서 (맵마다 다르게). 앞에서부터 customerCount명")]
    [SerializeField] List<CustomerPresence> customerSeats = new();

    public float Elapsed { get; private set; }
    public int LevelIndex { get; private set; }
    public int LevelCount => profile != null ? profile.levels.Count : 0;
    public DifficultyProfile.Level Current { get; private set; }

    /// <summary>(새 단계 번호, 0부터)</summary>
    public event Action<int> LevelChanged;

    // 초기화는 GameManager.NewGame()이 순서대로 호출 (여기서 따로 Start/Revived에 반응하지 않음)

    public void ResetDifficulty()
    {
        Elapsed = 0f;
        LevelIndex = 0;
        if (profile == null) return;
        Current = profile.Evaluate(0f);
        int n = Current.customerCount;
        for (int i = 0; i < customerSeats.Count; i++)
        {
            if (i < n) customerSeats[i].PresentNow();
            else customerSeats[i].HideNow();
        }
        Apply(Current);
    }

    void Update()
    {
        if (profile == null || player == null) return;
        if (!player.IsEliminated && player.CanMove) Elapsed += Time.deltaTime;   // 살아서 움직이는 시간만

        Current = profile.Evaluate(Elapsed);
        Apply(Current);

        int idx = profile.LevelIndexAt(Elapsed);
        if (idx != LevelIndex)
        {
            LevelIndex = idx;
            LevelChanged?.Invoke(idx);
        }

        // 손님 등장: 목표 수보다 적게 앉아 있으면 다음 자리 손님이 걸어 들어옴
        int present = 0;
        foreach (var c in customerSeats) if (c.IsPresent) present++;
        if (present < Current.customerCount)
        {
            foreach (var c in customerSeats) if (!c.IsPresent) { c.Arrive(); break; }
        }
    }

    void Apply(DifficultyProfile.Level v)
    {
        if (freshness != null) freshness.DrainMultiplier = v.drainMultiplier;
        if (chef != null)
        {
            chef.TargetCount = v.aiTargetCount;
            chef.PlaceInterval = v.placeInterval;
        }
        foreach (var h in ChopstickHazard.All)
            h.ApplyDifficulty(v.attackIntervalScale, v.warningTime, v.grabRadius, v.reach);
    }
}
