using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 키보드·게임패드로 선택된 버튼을 살짝 키워 어느 버튼이 골라져 있는지 보이게 한다 (메뉴 화면용).
/// 실제 시간으로 움직이므로 게임이 멈춰 있어도 동작.
/// </summary>
public class SelectedPop : MonoBehaviour
{
    [SerializeField] float selectedScale = 1.08f;
    [SerializeField] float speed = 14f;

    void Update()
    {
        bool selected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
        float pulse = selected ? selectedScale + 0.015f * Mathf.Sin(Time.unscaledTime * 5f) : 1f;
        float s = Mathf.Lerp(transform.localScale.x, pulse, 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime));
        transform.localScale = new Vector3(s, s, 1f);
    }
}
