using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 성능 확인용 fps 표시 (F3으로 켜고 끔, 기본은 꺼짐).
/// 0.5초 동안의 평균 fps와 가장 느렸던 프레임 시간을 보여 줌 → 웹 빌드에서 끊김 확인용.
/// 게임 시간이 멈춰도(카운트다운) 실제 시간 기준으로 잰다.
/// </summary>
public class FpsCounter : MonoBehaviour
{
    [SerializeField] TMP_Text label;
    [SerializeField] bool visibleOnStart;
    [SerializeField] float sampleSeconds = 0.5f;

    float elapsed, worst;
    int frames;

    void Start() { if (label != null) label.enabled = visibleOnStart; }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame && label != null)
            label.enabled = !label.enabled;

        float dt = Time.unscaledDeltaTime;
        elapsed += dt;
        frames++;
        if (dt > worst) worst = dt;
        if (elapsed < sampleSeconds) return;

        if (label != null && label.enabled)
        {
            float fps = frames / elapsed;
            string color = fps >= 55f ? "#9CF29C" : fps >= 30f ? "#FFD966" : "#FF7A6B";
            label.text = $"<color={color}>{fps:0} fps</color>  <size=80%>최저 {worst * 1000f:0}ms</size>";
        }
        elapsed = 0f; frames = 0; worst = 0f;
    }
}
