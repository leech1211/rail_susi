using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 인트로 화면: 제목 + "아무 키나 눌러 시작". 키보드·마우스·게임패드·터치 어느 입력이든 로비로.
/// 첫 입력을 받는 화면이 따로 있는 이유: 웹 브라우저는 사용자가 한 번 누르기 전에는 소리를 낼 수 없어
/// (나중에 BGM을 넣을 때) 여기서 첫 입력을 받아 두면 로비부터 소리가 난다.
/// </summary>
public class IntroScreen : MonoBehaviour
{
    [SerializeField] TMP_Text pressText;
    [SerializeField] RectTransform titleRoot;
    [Tooltip("입력을 받기 시작하기까지 (씬이 뜨자마자 이전 입력으로 넘어가지 않게)")]
    [SerializeField] float inputDelay = 0.4f;

    float t;
    bool leaving;

    void Update()
    {
        t += Time.unscaledDeltaTime;
        if (pressText != null)
        {
            var c = pressText.color;
            c.a = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(t * 3.5f));
            pressText.color = c;
        }
        if (titleRoot != null)   // 제목이 살짝 둥실둥실
            titleRoot.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.3f) * 2f);

        if (!leaving && t > inputDelay && AnyPressed())
        {
            leaving = true;
            SceneFlow.LoadLobby();
        }
    }

    static bool AnyPressed()
    {
        if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) return true;
        if (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame)) return true;
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) return true;
        var pad = Gamepad.current;
        return pad != null && (pad.startButton.wasPressedThisFrame || pad.buttonSouth.wasPressedThisFrame);
    }
}
