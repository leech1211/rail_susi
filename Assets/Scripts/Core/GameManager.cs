using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 한 판의 흐름: 준비 → 카운트다운 → 플레이 → 결과 → (재시작) → 준비 …
/// - 재시작 시 모든 시스템 초기화를 이 한 곳에서, 정해진 순서로 한다.
/// - 카운트다운 동안은 Time.timeScale = 0으로 게임 세계 전체(초밥·손님·쉐프·신선도·난이도)를 멈춘다.
///   카운트다운 자체는 실제 시간(unscaledDeltaTime)으로 흐른다.
/// - 탈락하면 먹히는 연출이 끝날 때까지 기다린 뒤 결과 데이터를 만들어 GameEnded로 알린다.
///   (결과 화면·최고 기록은 이 이벤트를 받아 표시·저장 — 화면과 흐름을 분리)
/// 시작 연출(쉐프가 내 초밥을 올려 줌)은 다른 맵을 만든 뒤 추가 예정 → 그때 Ready 단계에 끼워 넣는다.
/// </summary>
[DefaultExecutionOrder(-100)]
public class GameManager : MonoBehaviour
{
    public enum State { Ready, Countdown, Playing, Result }

    /// <summary>한 판의 결과 (실행 중에만 쓰는 데이터 — 저장은 최고 기록 쪽에서 필요한 값만)</summary>
    public struct GameResult
    {
        public float survivalTime;
        public int totalScore;
        public Dictionary<string, int> scoreBySource;
        public int levelReached;        // 1부터
        public int laps;
        public EliminationReason reason;
    }

    [Header("References")]
    [SerializeField] SushiMover player;
    [SerializeField] ScoreBoard scoreBoard;
    [SerializeField] DifficultyDirector difficulty;
    [SerializeField] ChefSpawner chef;
    [SerializeField] SoySauceSpawner soySauce;
    [SerializeField] RiceGrainField riceGrains;

    [Header("Timing (실제 시간, 초)")]
    [SerializeField] float countdownSeconds = 3f;
    [Tooltip("탈락 후 결과로 넘어가기까지 (젓가락이 들고 가서 먹는 연출 시간)")]
    [SerializeField] float resultDelay = 1.5f;

    public State Current { get; private set; } = State.Ready;
    /// <summary>카운트다운 남은 시간 (3 → 0)</summary>
    public float CountdownLeft { get; private set; }
    /// <summary>이번 판 생존 시간 (플레이 중에만 증가)</summary>
    public float SurvivalTime { get; private set; }
    public GameResult LastResult { get; private set; }
    /// <summary>결과 화면 위에 다른 화면(꾸미기 등)이 열려 있으면 재시작 키를 막는다.</summary>
    public bool RestartKeysBlocked { get; set; }

    public event Action<State> StateChanged;
    public event Action GameStarted;               // 카운트다운이 끝나고 조작 시작
    public event Action<GameResult> GameEnded;     // 결과 확정

    float resultTimer = -1f;
    EliminationReason lastReason;

    void OnEnable() { if (player != null) player.Eliminated += OnPlayerEliminated; }
    void OnDisable()
    {
        if (player != null) player.Eliminated -= OnPlayerEliminated;
        Time.timeScale = 1f;   // 에디터에서 멈춘 채로 남지 않게
    }

    void Start() => NewGame();

    /// <summary>모든 시스템을 초기화하고 카운트다운부터 다시 시작.</summary>
    public void NewGame()
    {
        Time.timeScale = 1f;   // 초기화 중에는 정상 시간
        SetState(State.Ready);

        // ── 초기화 순서 (의존 관계 순) ──
        // 1) 점수 (콤보 등 점수 모듈은 ScoreReset 이벤트로 함께 초기화)
        if (scoreBoard != null) scoreBoard.ResetScore();
        // 2) 플레이어: 위치·탈락 상태 → Revived 이벤트로 신선도·부딪힘 무적 초기화
        player.Revive();
        // 3) 난이도: 시간 0, 1단계 값 적용, 손님 자리 (처음 손님만 앉고 나머지는 숨김)
        if (difficulty != null) difficulty.ResetDifficulty();
        // 4) 손님 젓가락: 공격 중이던 상태·경고 표시 정리
        foreach (var h in ChopstickHazard.All) h.ResetHazard();
        // 5) 쉐프: AI 초밥을 풀로 모두 회수 후 처음 개수만 다시 깔기 (플레이어 위치를 기준으로 비켜 깔기 → 2번 다음)
        if (chef != null) chef.ResetAll();
        // 6) 간장 종지
        if (soySauce != null) soySauce.ResetAll();
        // 7) 밥알: 남은 것 회수 후 플레이어 앞쪽부터 다시 깔기 (플레이어 위치 기준 → 2번 다음)
        if (riceGrains != null) riceGrains.ResetAll();

        SurvivalTime = 0f;
        resultTimer = -1f;
        CountdownLeft = countdownSeconds;
        // 세계 정지. timeScale은 다음 프레임부터 적용되므로, 이번 프레임에 플레이어·신선도·난이도 시간이
        // 흐르지 않도록 플레이어도 함께 멈춰 둠 (신선도·난이도는 플레이어가 움직일 때만 흐름)
        player.CanMove = false;
        Time.timeScale = 0f;
        SetState(State.Countdown);
    }

    // 실제 시간 간격 (로딩·탭 전환 직후 한 프레임이 크게 튀어 카운트다운을 건너뛰지 않게 0.1초로 제한)
    static float RealDelta => Mathf.Min(Time.unscaledDeltaTime, 0.1f);

    void Update()
    {
        switch (Current)
        {
            case State.Countdown:
                CountdownLeft -= RealDelta;
                if (CountdownLeft <= 0f)
                {
                    CountdownLeft = 0f;
                    Time.timeScale = 1f;
                    player.CanMove = true;
                    SetState(State.Playing);
                    GameStarted?.Invoke();
                }
                break;

            case State.Playing:
                if (!player.IsEliminated) SurvivalTime += Time.deltaTime;
                if (resultTimer >= 0f)
                {
                    resultTimer += RealDelta;
                    if (resultTimer >= resultDelay) Finish();
                }
                break;

            case State.Result:
                if (!RestartKeysBlocked && RestartPressed()) NewGame();
                break;
        }
    }

    void OnPlayerEliminated(SushiMover s, EliminationReason reason)
    {
        if (Current != State.Playing) return;
        lastReason = reason;
        resultTimer = 0f;   // 먹히는 연출을 보여 준 뒤 결과로
    }

    void Finish()
    {
        resultTimer = -1f;
        var result = new GameResult
        {
            survivalTime = SurvivalTime,
            totalScore = scoreBoard != null ? scoreBoard.Total : 0,
            scoreBySource = scoreBoard != null ? new Dictionary<string, int>(scoreBoard.BySource) : new Dictionary<string, int>(),
            levelReached = difficulty != null ? difficulty.LevelIndex + 1 : 1,
            laps = player.CompletedLaps,
            reason = lastReason,
        };
        LastResult = result;
        SetState(State.Result);
        GameEnded?.Invoke(result);
    }

    void SetState(State s)
    {
        Current = s;
        StateChanged?.Invoke(s);
    }

    // Enter는 결과 화면에서 선택된 버튼(다시 하기 / 꾸미기)을 누르는 키로 UI가 처리 → 여기서는 R·Start만
    static bool RestartPressed() =>
        (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
        || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);
}
