using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 결과 화면 (uGUI + TextMeshPro). BestRecordStore.RecordChecked를 받아 표시하고,
/// 결과가 아닌 상태로 바뀌면 숨는다. "다시 하기"(R) → GameManager.NewGame(), "로비로"(Esc) → 로비 씬.
/// 표시만 담당: 기록 저장·흐름은 모름. 글자는 한글 폰트(Noto Sans KR) 사용.
/// 점수 출처 이름(ScoreBoard 출처 문자열)을 화면용 이름으로 바꾸는 표를 둔다 — 출처를 추가해도 표에 없으면 원래 이름으로 표시.
/// </summary>
public class ResultScreen : MonoBehaviour
{
    [SerializeField] GameManager game;
    [SerializeField] BestRecordStore records;

    [Header("UI")]
    [SerializeField] CanvasGroup panel;
    [SerializeField] TMP_Text title;
    [SerializeField] TMP_Text stats;
    [SerializeField] TMP_Text best;
    [SerializeField] TMP_Text newBadge;
    [SerializeField] Button restartButton;
    [Tooltip("나타날 때 페이드 시간 (실제 시간)")]
    [SerializeField] float fadeTime = 0.25f;

    [Header("재화·화면 이동 (없으면 생략)")]
    [SerializeField] GameReward reward;
    [SerializeField] TMP_Text rewardText;
    [Tooltip("로비로 돌아가기 (꾸미기는 로비에서)")]
    [SerializeField] Button lobbyButton;

    float fade = -1f;

    void Awake()
    {
        Hide();
        if (restartButton != null) restartButton.onClick.AddListener(() => { if (game != null) game.NewGame(); });
        if (lobbyButton != null) lobbyButton.onClick.AddListener(SceneFlow.LoadLobby);
    }

    void OnEnable()
    {
        if (records != null) records.RecordChecked += Show;
        if (game != null) game.StateChanged += OnStateChanged;
        if (reward != null) reward.Rewarded += OnRewarded;
    }

    void OnDisable()
    {
        if (records != null) records.RecordChecked -= Show;
        if (game != null) game.StateChanged -= OnStateChanged;
        if (reward != null) reward.Rewarded -= OnRewarded;
    }

    void OnStateChanged(GameManager.State s) { if (s != GameManager.State.Result) Hide(); }

    void OnRewarded(int earned, int balance)
    {
        if (rewardText != null) rewardText.text = $"<color=#FFD866>+{earned:N0} 밥알</color>   <size=80%><color=#BBBBBB>보유 {balance:N0}</color></size>";
    }

    void Hide()
    {
        fade = -1f;
        if (panel == null) return;
        panel.alpha = 0f;
        panel.interactable = false;
        panel.blocksRaycasts = false;
    }

    void Show(GameManager.GameResult r, BestRecordStore.RecordInfo info)
    {
        title.text = r.reason == EliminationReason.Caught ? "젓가락에 잡혔어요!" : "초밥이 상했어요!";

        var sb = new StringBuilder();
        sb.AppendLine($"<size=120%><b>점수  {r.totalScore:N0}</b></size>");
        sb.AppendLine($"생존 시간  {FormatTime(r.survivalTime)}");
        sb.AppendLine($"{r.levelReached}단계 도달   ·   {r.laps}바퀴");
        if (r.scoreBySource != null && r.scoreBySource.Count > 0)
        {
            sb.AppendLine();
            foreach (var kv in r.scoreBySource) sb.AppendLine($"<color=#BBBBBB>{SourceLabel(kv.Key)}</color>  {kv.Value:N0}");
        }
        stats.text = sb.ToString();

        best.text = $"최고 기록  {info.bestScore:N0}점   ·   {FormatTime(info.bestTime)}";
        string badge = info.firstPlay ? "첫 기록!"
                     : info.newBestScore && info.newBestTime ? "최고 점수·시간 갱신!"
                     : info.newBestScore ? "최고 점수 갱신!"
                     : info.newBestTime ? "최고 시간 갱신!" : "";
        newBadge.text = badge;
        newBadge.gameObject.SetActive(badge.Length > 0);

        panel.interactable = true;
        panel.blocksRaycasts = true;
        fade = 0f;
        if (restartButton != null) restartButton.Select();   // 게임패드·키보드로도 바로 누를 수 있게
    }

    void Update()
    {
        if (fade < 0f || panel == null) return;
        if ((Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            || (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame)) { fade = -1f; SceneFlow.LoadLobby(); return; }
        fade += Time.unscaledDeltaTime;
        panel.alpha = Mathf.Clamp01(fade / Mathf.Max(0.01f, fadeTime));
        if (newBadge.gameObject.activeSelf)   // 신기록 배지 살짝 맥동
            newBadge.transform.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(Time.unscaledTime * 6f));
    }

    public static string FormatTime(float seconds)
    {
        int t = Mathf.FloorToInt(seconds);
        return $"{t / 60}:{t % 60:00}.{Mathf.FloorToInt((seconds - t) * 10f)}";
    }

    static string SourceLabel(string source) => source switch
    {
        "CloseCall" => "아슬아슬 회피",
        "Survival" => "생존",
        _ => source,
    };
}
