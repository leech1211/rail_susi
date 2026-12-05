using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 플레이 중 HUD (uGUI + TextMeshPro, 한글 폰트 Noto Sans KR).
/// 표시만 담당: 값은 각 시스템에서 읽고(점수·신선도·시간은 매 프레임), 순간 알림은 이벤트로 받는다.
///   - 점수판 ScoreAdded → 점수 글자 튕김 (큰 점수만. 생존 점수처럼 매초 조금씩 오르는 건 튕기지 않음)
///   - 부딪힘 Damaged → "부딪힘 -10" / 간장 ItemCollected → "간장 +15"
///   - 난이도 LevelChanged → "러시! n단계"
///   - GameManager 상태 → 카운트다운 3·2·1·출발!, 결과 화면에서는 HUD 숨김
/// 기능 모듈(아슬아슬 회피 등)의 표시는 이 파일이 아니라 각 모듈의 HUD가 맡는다 → 모듈을 지워도 이 파일은 그대로.
/// </summary>
public class GameHud : MonoBehaviour
{
    [Header("Sources")]
    [SerializeField] GameManager game;
    [SerializeField] ScoreBoard scoreBoard;
    [SerializeField] Freshness freshness;
    [SerializeField] BumpDamage bumpDamage;
    [SerializeField] DifficultyDirector difficulty;
    [SerializeField] SoySauceSpawner soySauce;
    [SerializeField] GameReward reward;

    [Header("UI")]
    [SerializeField] CanvasGroup root;
    [SerializeField] TMP_Text scoreText;
    [SerializeField] Image freshnessFill;
    [SerializeField] TMP_Text freshnessText;
    [SerializeField] TMP_Text timeText;
    [SerializeField] TMP_Text levelText;
    [Tooltip("이번 판에 먹은 밥알")]
    [SerializeField] TMP_Text riceText;
    [SerializeField] TMP_Text countdownText;
    [SerializeField] HudPopup freshnessPopup;
    [SerializeField] HudPopup bannerPopup;

    [Header("Look")]
    [SerializeField] Color freshHigh = new(0.35f, 0.85f, 0.35f);
    [SerializeField] Color freshMid = new(1f, 0.82f, 0.2f);
    [SerializeField] Color freshLow = new(0.95f, 0.25f, 0.18f);
    [Tooltip("이 비율 아래면 게이지가 깜빡여 위험을 알림")]
    [SerializeField, Range(0f, 1f)] float dangerRatio = 0.25f;
    [Tooltip("점수 글자를 튕기게 하는 최소 점수 (생존 점수의 매초 증가는 제외)")]
    [SerializeField] int punchMinPoints = 50;
    [SerializeField] float goSeconds = 0.8f;

    static readonly Color BumpColor = new(1f, 0.35f, 0.3f);
    static readonly Color RecoverColor = new(0.45f, 0.8f, 1f);
    static readonly Color RushColor = new(1f, 0.55f, 0.15f);
    static readonly Color GoColor = new(1f, 0.85f, 0.2f);

    float scorePunch;
    int shownSecond = -1, shownLevel = -1, shownScore = -1;

    void OnEnable()
    {
        if (scoreBoard != null) scoreBoard.ScoreAdded += OnScoreAdded;
        if (bumpDamage != null) bumpDamage.Damaged += OnBumped;
        if (soySauce != null) soySauce.ItemCollected += OnSoySauce;
        if (reward != null) reward.RunRiceChanged += OnRunRice;
        if (difficulty != null) difficulty.LevelChanged += OnLevelChanged;
        if (game != null) game.StateChanged += OnStateChanged;
    }

    void OnDisable()
    {
        if (scoreBoard != null) scoreBoard.ScoreAdded -= OnScoreAdded;
        if (bumpDamage != null) bumpDamage.Damaged -= OnBumped;
        if (soySauce != null) soySauce.ItemCollected -= OnSoySauce;
        if (reward != null) reward.RunRiceChanged -= OnRunRice;
        if (difficulty != null) difficulty.LevelChanged -= OnLevelChanged;
        if (game != null) game.StateChanged -= OnStateChanged;
    }

    void Start()
    {
        if (game != null) OnStateChanged(game.Current);
        if (reward != null) OnRunRice(reward.RunRice);
    }

    float ricePunch;
    void OnRunRice(int total)
    {
        if (riceText == null) return;
        riceText.text = $"밥알  {total:N0}";
        if (total > 0) ricePunch = 1f;
    }

    void OnScoreAdded(string source, int points, int total) { if (points >= punchMinPoints) scorePunch = 1f; }
    void OnBumped(SushiMover other, float amount) => freshnessPopup?.Play($"부딪힘 -{amount:0}", BumpColor);
    void OnSoySauce(SoySaucePickup pickup, float gained) { if (gained > 0.5f) freshnessPopup?.Play($"간장 +{gained:0}", RecoverColor); }

    void OnLevelChanged(int index)
    {
        if (index <= 0) return;   // 새 판 시작 때 1단계로 돌아가는 건 알리지 않음
        bannerPopup?.Play($"러시!  {index + 1}단계", RushColor, 2f);
    }

    void OnStateChanged(GameManager.State s)
    {
        if (root != null) root.alpha = s == GameManager.State.Result ? 0f : 1f;
        if (s == GameManager.State.Ready || s == GameManager.State.Countdown)
        {
            freshnessPopup?.Stop();
            bannerPopup?.Stop();
        }
    }

    void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        UpdateScore(dt);
        UpdateFreshness();
        UpdateTimeAndLevel();
        UpdateCountdown();
        ricePunch = Mathf.Max(0f, ricePunch - dt * 6f);
        if (riceText != null) riceText.rectTransform.localScale = Vector3.one * (1f + 0.2f * ricePunch);
    }

    void UpdateScore(float dt)
    {
        if (scoreText == null || scoreBoard == null) return;
        if (scoreBoard.Total != shownScore)
        {
            shownScore = scoreBoard.Total;
            scoreText.text = shownScore.ToString("N0");
        }
        scorePunch = Mathf.Max(0f, scorePunch - dt * 5f);
        scoreText.rectTransform.localScale = Vector3.one * (1f + 0.25f * scorePunch);
    }

    void UpdateFreshness()
    {
        if (freshness == null) return;
        float n = freshness.Normalized;
        if (freshnessFill != null)
        {
            // 채움 이미지의 오른쪽 끝(anchorMax.x)을 신선도 비율로 → 둥근 모서리 스프라이트를 써도 모양이 찌그러지지 않음
            var fr = freshnessFill.rectTransform;
            fr.anchorMax = new Vector2(Mathf.Max(0.001f, n), fr.anchorMax.y);
            freshnessFill.enabled = n > 0f;
            var c = n > 0.5f ? Color.Lerp(freshMid, freshHigh, (n - 0.5f) * 2f) : Color.Lerp(freshLow, freshMid, n * 2f);
            if (n < dangerRatio && n > 0f) c = Color.Lerp(c, Color.white, 0.5f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 12f)));
            freshnessFill.color = c;
        }
        if (freshnessText != null) freshnessText.text = Mathf.CeilToInt(freshness.Current).ToString();
    }

    void UpdateTimeAndLevel()
    {
        if (timeText != null && game != null)
        {
            int sec = Mathf.FloorToInt(game.SurvivalTime);
            if (sec != shownSecond) { shownSecond = sec; timeText.text = $"{sec / 60}:{sec % 60:00}"; }
        }
        if (levelText != null && difficulty != null && difficulty.LevelIndex != shownLevel)
        {
            shownLevel = difficulty.LevelIndex;
            levelText.text = $"{shownLevel + 1}단계";
        }
    }

    void UpdateCountdown()
    {
        if (countdownText == null || game == null) return;
        string text = null;
        Color c = Color.white;
        float scale = 1f;
        if (game.Current == GameManager.State.Countdown)
        {
            int n = Mathf.CeilToInt(game.CountdownLeft);
            text = n > 0 ? n.ToString() : "출발!";
            float frac = game.CountdownLeft - Mathf.Floor(game.CountdownLeft);   // 숫자가 바뀔 때 크게 → 줄어듦
            scale = 1f + 0.4f * frac;
        }
        else if (game.Current == GameManager.State.Playing && game.SurvivalTime < goSeconds)
        {
            text = "출발!";
            float t = game.SurvivalTime / goSeconds;
            c = GoColor;
            c.a = 1f - t;
            scale = 1f + 0.3f * t;
        }
        countdownText.enabled = text != null;
        if (text == null) return;
        countdownText.text = text;
        countdownText.color = c;
        countdownText.rectTransform.localScale = Vector3.one * scale;
    }
}
