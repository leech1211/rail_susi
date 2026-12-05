using System;
using UnityEngine;

/// <summary>
/// 이번 판에 레일에서 먹은 밥알을 세고, 판이 끝나면 지갑(Wallet)에 넣는다.
/// (12일차 변경: 점수 → 밥알 환산 방식 폐기. 재화는 레일 위 밥알을 직접 먹어서만 얻는다 — 다함께 차차차의 동전 방식)
/// - 판 도중에는 지갑에 넣지 않고 이번 판 개수(RunRice)만 셈 → 결과가 확정될 때 한 번에 입금
/// - HUD는 RunRiceChanged, 결과 화면은 Rewarded를 받아 표시만
/// </summary>
public class GameReward : MonoBehaviour
{
    [SerializeField] GameManager game;
    [SerializeField] RiceGrainField riceGrains;
    [Tooltip("밥알 하나당 재화")]
    [SerializeField] int ricePerGrain = 1;

    /// <summary>이번 판에 먹은 밥알 (재화 단위)</summary>
    public int RunRice { get; private set; }

    /// <summary>(이번 판 합계)</summary>
    public event Action<int> RunRiceChanged;
    /// <summary>(이번 판 지급량, 지급 후 잔액)</summary>
    public event Action<int, int> Rewarded;

    void OnEnable()
    {
        if (game != null) { game.GameEnded += OnGameEnded; game.StateChanged += OnStateChanged; }
        if (riceGrains != null) riceGrains.Collected += OnGrainCollected;
    }

    void OnDisable()
    {
        if (game != null) { game.GameEnded -= OnGameEnded; game.StateChanged -= OnStateChanged; }
        if (riceGrains != null) riceGrains.Collected -= OnGrainCollected;
    }

    void OnStateChanged(GameManager.State s)
    {
        if (s != GameManager.State.Countdown) return;   // 새 판 시작
        RunRice = 0;
        RunRiceChanged?.Invoke(RunRice);
    }

    void OnGrainCollected(SushiMover _)
    {
        RunRice += ricePerGrain;
        RunRiceChanged?.Invoke(RunRice);
    }

    void OnGameEnded(GameManager.GameResult r)
    {
        int earned = RunRice;
        Wallet.AddRice(earned);
        Rewarded?.Invoke(earned, Wallet.Rice);
    }
}
