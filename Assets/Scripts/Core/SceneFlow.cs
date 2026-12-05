using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 화면(씬) 흐름: 인트로 → 로비 → (꾸미기 ⇄ 로비) → 게임 → (결과에서) 로비.
/// 씬 이름을 한 곳에만 두어 화면마다 문자열을 흩어 쓰지 않는다.
/// 맵이 여러 개가 되면 Game 대신 로비에서 고른(또는 랜덤) 맵 씬 이름을 넘겨 LoadGame(map)으로 연다.
/// 씬 사이에 넘기는 데이터는 없음 — 꾸민 초밥·지갑·기록은 모두 로컬 저장(PlayerPrefs)에서 각 씬이 읽는다.
/// </summary>
public static class SceneFlow
{
    public const string Intro = "Intro";
    public const string Lobby = "Lobby";
    public const string Customize = "Customize";
    /// <summary>지금은 맵 하나 (기술 프로토타입 씬)</summary>
    public const string DefaultMap = "M1_Prototype";

    public static void LoadIntro() => Load(Intro);
    public static void LoadLobby() => Load(Lobby);
    public static void LoadCustomize() => Load(Customize);
    public static void LoadGame(string map = DefaultMap) => Load(map);

    static void Load(string scene)
    {
        Time.timeScale = 1f;   // 게임 씬의 카운트다운 정지 상태가 다음 씬으로 넘어가지 않게
        SceneManager.LoadScene(scene);
    }
}
