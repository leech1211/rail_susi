using TMPro;
using UnityEngine;

/// <summary>
/// 잠깐 떠올랐다 사라지는 글자 (부딪힘 -10, 간장 +15, 레벨업, 아슬아슬 회피 등).
/// 하나의 글자 오브젝트를 재사용: Play를 다시 부르면 처음부터 다시 재생.
/// 실제 시간(unscaled)으로 움직임 → 카운트다운 등 게임 시간이 멈춰도 표시는 자연스럽게.
/// </summary>
[RequireComponent(typeof(TMP_Text))]
public class HudPopup : MonoBehaviour
{
    [SerializeField] float duration = 1.2f;
    [Tooltip("사라지는 동안 위로 떠오르는 거리 (픽셀)")]
    [SerializeField] float rise = 40f;
    [Tooltip("나타날 때 커졌다 줄어드는 정도")]
    [SerializeField] float punch = 0.35f;

    TMP_Text label;
    RectTransform rt;
    Vector2 basePos;
    float age = -1f;
    Color color;

    void Awake()
    {
        label = GetComponent<TMP_Text>();
        rt = (RectTransform)transform;
        basePos = rt.anchoredPosition;
        label.alpha = 0f;
    }

    public void Play(string text, Color c, float seconds = -1f)
    {
        if (label == null) Awake();
        label.text = text;
        color = c;
        if (seconds > 0f) duration = seconds;
        age = 0f;
        Apply();
    }

    public void Stop()
    {
        age = -1f;
        if (label != null) label.alpha = 0f;
    }

    void Update()
    {
        if (age < 0f) return;
        age += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        if (age >= duration) { Stop(); return; }
        Apply();
    }

    void Apply()
    {
        float t = age / Mathf.Max(0.01f, duration);
        // 처음 0.15초 동안 크게 → 원래 크기, 마지막 40% 구간에서 흐려짐
        float pop = 1f + punch * Mathf.Clamp01(1f - age / 0.15f);
        rt.localScale = Vector3.one * pop;
        rt.anchoredPosition = basePos + Vector2.up * (rise * t);
        var c = color;
        c.a *= t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
        label.color = c;
    }
}
