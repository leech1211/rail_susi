using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 로비: 내 초밥 미리보기(꾸민 모습) + 밥알 잔액 + 최고 기록 + 「게임 시작」「초밥 꾸미기」.
/// 표시만 담당 — 값은 Wallet / BestRecordStore / SushiLoadout(미리보기 초밥이 직접 따라감)에서 읽는다.
/// Esc / 게임패드 East → 인트로로.
/// </summary>
public class LobbyScreen : MonoBehaviour
{
    [SerializeField] SushiPreview preview;
    [SerializeField] TMP_Text walletText;
    [SerializeField] TMP_Text bestText;
    [SerializeField] Button playButton;
    [SerializeField] Button customizeButton;
    [Tooltip("최고 기록을 보여 줄 맵 (지금은 맵 하나)")]
    [SerializeField] string mapId = SceneFlow.DefaultMap;

    bool leaving;

    void Awake()
    {
        if (playButton != null) playButton.onClick.AddListener(() => Go(() => SceneFlow.LoadGame()));
        if (customizeButton != null) customizeButton.onClick.AddListener(() => Go(SceneFlow.LoadCustomize));
    }

    void Start()
    {
        if (preview != null) preview.SetVisible(true);
        if (walletText != null) walletText.text = $"밥알  <b>{Wallet.Rice:N0}</b>";
        if (bestText != null)
        {
            bestText.text = BestRecordStore.HasRecordFor(mapId)
                ? $"최고 기록  {BestRecordStore.BestScoreFor(mapId):N0}점  ·  {ResultScreen.FormatTime(BestRecordStore.BestTimeFor(mapId))}"
                : "아직 기록이 없어요";
        }
        if (playButton != null) playButton.Select();   // 키보드·게임패드로 바로 시작
    }

    void Update()
    {
        if (leaving) return;
        bool back = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                 || (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
        if (back) Go(SceneFlow.LoadIntro);
    }

    void Go(System.Action load)
    {
        if (leaving) return;
        leaving = true;
        load();
    }
}
