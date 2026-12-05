using System;
using UnityEngine;

/// <summary>
/// 한 판이 끝나면 밥알을 지급한다 (M2: 플레이 → 재화).
/// GameManager.GameEnded를 받아 점수·생존 시간으로 지급량을 계산 → Wallet에 더하고 Rewarded로 알린다.
/// 결과 화면은 Rewarded를 받아 "+N 밥알"만 표시 (지급 규칙은 모름).
/// 지급 규칙은 Inspector 값으로 조절 — 경제 밸런스는 개발 후반부에 튜닝.
/// </summary>
public class GameReward : MonoBehaviour
{
    [SerializeField] GameManager game;

    [Tooltip("점수 몇 점당 밥알 1개")]
    [SerializeField] int pointsPerRice = 25;
    [Tooltip("생존 10초마다 추가 밥알")]
    [SerializeField] int ricePer10Seconds = 1;
    [Tooltip("한 판 최소 지급량 (금방 끝나도 조금은 받게)")]
    [SerializeField] int minRice = 5;

    /// <summary>(이번 판 지급량, 지급 후 잔액)</summary>
    public event Action<int, int> Rewarded;

    void OnEnable() { if (game != null) game.GameEnded += OnGameEnded; }
    void OnDisable() { if (game != null) game.GameEnded -= OnGameEnded; }

    public int Calculate(GameManager.GameResult r)
    {
        int fromScore = pointsPerRice > 0 ? r.totalScore / pointsPerRice : 0;
        int fromTime = Mathf.FloorToInt(r.survivalTime / 10f) * ricePer10Seconds;
        return Mathf.Max(minRice, fromScore + fromTime);
    }

    void OnGameEnded(GameManager.GameResult r)
    {
        int earned = Calculate(r);
        Wallet.AddRice(earned);
        Rewarded?.Invoke(earned, Wallet.Rice);
    }
}
