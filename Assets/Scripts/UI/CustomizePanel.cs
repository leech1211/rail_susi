using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 초밥 꾸미기 화면 (M2). 꾸미기 씬에 놓인다 (로비의 「초밥 꾸미기」 → 꾸미기 씬).
/// - 슬롯(재료·소스·토핑·네타 길이)마다 카탈로그 부품을 버튼으로 나열 → 누르면 사거나(밥알) 장착
/// - 표시만 담당: 가격·색은 SushiCatalog, 소유·장착은 SushiLoadout, 잔액은 Wallet이 안다
/// - 부품 버튼은 템플릿 하나를 복제해 만든다 → 카탈로그에 부품을 추가하면 화면도 자동으로 늘어남
/// 씬과 무관: 지금은 꾸미기 씬(CustomizeScene)이 열고 닫힘을 받아 로비로 이동.
/// </summary>
public class CustomizePanel : MonoBehaviour
{
    [SerializeField] SushiCatalog catalog;
    [SerializeField] SushiPreview preview;

    [Header("UI")]
    [SerializeField] CanvasGroup panel;
    [SerializeField] TMP_Text walletText;
    [SerializeField] TMP_Text messageText;
    [SerializeField] RectTransform coreRow;
    [SerializeField] RectTransform toppingRow;
    [SerializeField] RectTransform lengthRow;
    [SerializeField] RectTransform sauceRow;
    [Tooltip("부품 버튼 템플릿 (비활성). 자식: Swatch(Image), Name(TMP), Status(TMP)")]
    [SerializeField] Button itemTemplate;
    [SerializeField] Button closeButton;

    [Header("Colors")]
    [SerializeField] Color normalColor = new Color(1f, 1f, 1f, 0.12f);
    [SerializeField] Color equippedColor = new Color(1f, 0.78f, 0.25f, 0.9f);
    [SerializeField] Color lockedTextColor = new Color(1f, 0.55f, 0.5f);

    class Item
    {
        public SushiCatalog.Slot slot;
        public SushiCatalog.Part part;
        public Button button;
        public Image background;
        public TMP_Text status;
    }

    readonly List<Item> items = new();
    float messageTimer;

    public bool IsOpen { get; private set; }
    public event Action Closed;

    void Awake()
    {
        if (itemTemplate != null) itemTemplate.gameObject.SetActive(false);
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        BuildItems(SushiCatalog.Slot.Core, coreRow);
        BuildItems(SushiCatalog.Slot.Topping, toppingRow);
        BuildItems(SushiCatalog.Slot.Sauce, sauceRow);
        BuildItems(SushiCatalog.Slot.Length, lengthRow);
        SetPanelVisible(false);
    }

    void OnEnable()
    {
        Wallet.Changed += OnWalletChanged;
        SushiLoadout.Changed += Refresh;
    }

    void OnDisable()
    {
        Wallet.Changed -= OnWalletChanged;
        SushiLoadout.Changed -= Refresh;
    }

    void OnWalletChanged(int _) => Refresh();

    void BuildItems(SushiCatalog.Slot slot, RectTransform row)
    {
        if (catalog == null || row == null || itemTemplate == null) return;
        foreach (var part in catalog.PartsOf(slot))
        {
            var btn = Instantiate(itemTemplate, row);
            btn.gameObject.SetActive(true);
            btn.name = $"Item_{slot}_{part.id}";
            var item = new Item
            {
                slot = slot,
                part = part,
                button = btn,
                background = btn.GetComponent<Image>(),
                status = btn.transform.Find("Status")?.GetComponent<TMP_Text>(),
            };
            var swatch = btn.transform.Find("Swatch")?.GetComponent<Image>();
            if (swatch != null)
            {
                bool none = (slot == SushiCatalog.Slot.Topping && part.shape == SushiCatalog.ToppingShape.None)
                         || (slot == SushiCatalog.Slot.Sauce && part.sauceStyle == SushiCatalog.SauceStyle.None);
                swatch.color = none ? new Color(1f, 1f, 1f, 0.15f) : new Color(part.color.r, part.color.g, part.color.b, 1f);
            }
            var label = btn.transform.Find("Name")?.GetComponent<TMP_Text>();
            if (label != null) label.text = part.displayName;
            btn.onClick.AddListener(() => OnItemClicked(item));
            items.Add(item);
        }
    }

    void OnItemClicked(Item item)
    {
        bool wasOwned = SushiLoadout.IsOwned(catalog, item.slot, item.part);
        if (SushiLoadout.BuyOrEquip(catalog, item.slot, item.part))
            ShowMessage(wasOwned ? $"{item.part.displayName} 장착!" : $"{item.part.displayName} 구매 완료! (밥알 -{item.part.price})");
        else
            ShowMessage($"밥알이 {item.part.price - Wallet.Rice}개 모자라요");
    }

    void ShowMessage(string msg)
    {
        if (messageText == null) return;
        messageText.text = msg;
        messageTimer = 2.5f;
    }

    void Refresh()
    {
        if (walletText != null) walletText.text = $"밥알  <b>{Wallet.Rice:N0}</b>";
        foreach (var it in items)
        {
            bool owned = SushiLoadout.IsOwned(catalog, it.slot, it.part);
            bool equipped = SushiLoadout.IsEquipped(catalog, it.slot, it.part);
            if (it.background != null) it.background.color = equipped ? equippedColor : normalColor;
            if (it.status == null) continue;
            if (equipped) { it.status.text = "장착 중"; it.status.color = Color.white; }
            else if (owned) { it.status.text = "보유"; it.status.color = new Color(0.8f, 0.8f, 0.8f); }
            else
            {
                it.status.text = $"밥알 {it.part.price}";
                it.status.color = Wallet.Rice >= it.part.price ? new Color(1f, 0.9f, 0.55f) : lockedTextColor;
            }
        }
    }

    public void Open()
    {
        IsOpen = true;
        if (messageText != null) messageText.text = "";
        Refresh();
        SetPanelVisible(true);
        if (preview != null) preview.SetVisible(true);
        // 키보드·게임패드로 바로 고를 수 있게 장착 중인 재료 버튼 선택
        foreach (var it in items)
            if (it.slot == SushiCatalog.Slot.Core && SushiLoadout.IsEquipped(catalog, it.slot, it.part)) { it.button.Select(); break; }
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        SetPanelVisible(false);
        if (preview != null) preview.SetVisible(false);
        Closed?.Invoke();
    }

    void SetPanelVisible(bool on)
    {
        if (panel == null) return;
        panel.alpha = on ? 1f : 0f;
        panel.interactable = on;
        panel.blocksRaycasts = on;
    }

    void Update()
    {
        if (IsOpen && BackPressed()) Close();
        if (messageTimer > 0f)
        {
            messageTimer -= Time.unscaledDeltaTime;
            if (messageTimer <= 0f && messageText != null) messageText.text = "";
        }
    }

    static bool BackPressed() =>
        (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        || (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
}
