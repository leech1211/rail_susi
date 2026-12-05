using UnityEngine;

/// <summary>
/// 초밥 꾸미기 씬: 들어오면 꾸미기 화면을 열고, 닫으면(「로비로」 버튼 / Esc) 로비로 돌아간다.
/// 꾸미기 화면(CustomizePanel)은 어느 씬에 놓이든 같은 코드 — 씬 이동은 이 컴포넌트만 안다.
/// </summary>
public class CustomizeScene : MonoBehaviour
{
    [SerializeField] CustomizePanel panel;

    void OnEnable() { if (panel != null) panel.Closed += SceneFlow.LoadLobby; }
    void OnDisable() { if (panel != null) panel.Closed -= SceneFlow.LoadLobby; }

    void Start() { if (panel != null) panel.Open(); }
}
