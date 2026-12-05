using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 내 초밥 꾸미기 상태 저장 (PlayerPrefs): 슬롯별 장착 부품 + 구매한 부품 목록.
/// 정적 클래스 — 지갑(Wallet)처럼 게임 전체에 하나. 부품 정보(가격·색)는 SushiCatalog가, 소유·장착 여부는 여기가 안다.
/// 키: "custom.equip.{Slot}" = 부품 id / "custom.owned" = "Core:tuna,Topping:roe,…"
/// </summary>
public static class SushiLoadout
{
    const string OwnedKey = "custom.owned";
    static string EquipKey(SushiCatalog.Slot slot) => $"custom.equip.{slot}";

    static HashSet<string> owned;

    /// <summary>장착이 바뀜 (외형 다시 만들기 신호)</summary>
    public static event Action Changed;

    static string OwnKey(SushiCatalog.Slot slot, string id) => $"{slot}:{id}";

    // 에디터에서 도메인 리로드 없이 플레이를 다시 시작해도 저장소(PlayerPrefs)에서 새로 읽도록 캐시 비우기
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCache()
    {
        owned = null;
        Changed = null;
    }

    static HashSet<string> Owned
    {
        get
        {
            if (owned == null)
            {
                owned = new HashSet<string>();
                string raw = PlayerPrefs.GetString(OwnedKey, "");
                foreach (var s in raw.Split(',')) if (s.Length > 0) owned.Add(s);
            }
            return owned;
        }
    }

    /// <summary>장착한 부품 (저장값이 없거나 카탈로그에 없으면 기본 부품)</summary>
    public static SushiCatalog.Part Equipped(SushiCatalog catalog, SushiCatalog.Slot slot) =>
        catalog.Find(slot, PlayerPrefs.GetString(EquipKey(slot), ""));

    /// <summary>기본 부품(슬롯 첫 항목)·무료 부품은 항상 보유</summary>
    public static bool IsOwned(SushiCatalog catalog, SushiCatalog.Slot slot, SushiCatalog.Part part) =>
        part == catalog.Default(slot) || part.price <= 0 || Owned.Contains(OwnKey(slot, part.id));

    public static bool IsEquipped(SushiCatalog catalog, SushiCatalog.Slot slot, SushiCatalog.Part part) =>
        Equipped(catalog, slot) == part;

    public static void Equip(SushiCatalog.Slot slot, SushiCatalog.Part part)
    {
        PlayerPrefs.SetString(EquipKey(slot), part.id);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    /// <summary>안 가진 부품이면 밥알로 산 뒤 장착. 이미 가졌으면 장착만. 돈이 모자라면 false.</summary>
    public static bool BuyOrEquip(SushiCatalog catalog, SushiCatalog.Slot slot, SushiCatalog.Part part)
    {
        if (!IsOwned(catalog, slot, part))
        {
            if (!Wallet.TrySpendRice(part.price)) return false;
            Owned.Add(OwnKey(slot, part.id));
            PlayerPrefs.SetString(OwnedKey, string.Join(",", Owned));
        }
        Equip(slot, part);
        return true;
    }

#if UNITY_EDITOR
    [UnityEditor.MenuItem("Tools/Sushi/꾸미기 초기화 (테스트)")]
    static void DebugClear()
    {
        PlayerPrefs.DeleteKey(OwnedKey);
        foreach (SushiCatalog.Slot s in Enum.GetValues(typeof(SushiCatalog.Slot))) PlayerPrefs.DeleteKey(EquipKey(s));
        PlayerPrefs.Save();
        owned = null;
        Changed?.Invoke();
    }
#endif
}
