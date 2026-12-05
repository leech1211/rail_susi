using System;
using UnityEngine;

/// <summary>
/// 재화 지갑 (M2). 일반 재화 "밥알"을 브라우저 로컬 저장(PlayerPrefs)에 보관한다.
/// 정적 클래스인 이유: 지갑은 씬·맵과 상관없이 하나뿐이고, 결과 화면·꾸미기 화면 등 여러 곳이 같은 값을 본다.
/// 특수 재화(황금 접시)는 아직 쓰는 곳이 없어 만들지 않음 → 필요해지면 같은 방식으로 키를 하나 더 둔다.
/// </summary>
public static class Wallet
{
    const string RiceKey = "wallet.rice";

    /// <summary>현재 밥알</summary>
    public static int Rice => PlayerPrefs.GetInt(RiceKey, 0);

    /// <summary>(바뀐 뒤 잔액)</summary>
    public static event Action<int> Changed;

    // 에디터에서 도메인 리로드 없이 플레이를 다시 시작할 때 이전 구독이 남지 않게
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetEvents() => Changed = null;

    public static void AddRice(int amount)
    {
        if (amount <= 0) return;
        Set(Rice + amount);
    }

    /// <summary>잔액이 충분하면 빼고 true.</summary>
    public static bool TrySpendRice(int amount)
    {
        if (amount < 0 || Rice < amount) return false;
        if (amount > 0) Set(Rice - amount);
        return true;
    }

    static void Set(int value)
    {
        PlayerPrefs.SetInt(RiceKey, Mathf.Max(0, value));
        PlayerPrefs.Save();   // WebGL은 Save를 불러야 바로 기록됨
        Changed?.Invoke(Rice);
    }

#if UNITY_EDITOR
    [UnityEditor.MenuItem("Tools/Sushi/Wallet +500 밥알 (테스트)")]
    static void DebugAdd() => AddRice(500);

    [UnityEditor.MenuItem("Tools/Sushi/Wallet 초기화 (테스트)")]
    static void DebugClear() => Set(0);
#endif
}
