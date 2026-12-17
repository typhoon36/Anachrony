using Scripts.UI.Scene;
using Scripts.UI.SubItem;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/*
 * File: UI_ShopPopup.cs
 * Desc: 장비, 소비 등의 아이템을 구매/판매할 수 있는 3단 구조 Popup UI
 *
 * 이 클래스는 책임별 partial class로 나뉘어 있습니다. (폴더: UI_ShopPopup/)
 *   UI_ShopPopup.cs            : 바인딩 enum, 상태 필드, Init, 상점 세션, 모드 전환, 이벤트 등록
 *   UI_ShopPopup.Header.cs     : 상단 상인 탭, 보유 금액, 우호도 패널
 *   UI_ShopPopup.BuyList.cs    : 좌측 구매 목록, 카테고리 필터, 새로고침
 *   UI_ShopPopup.Buy.cs        : 구매 흐름 (선택, 수량, 결제, 지급)
 *   UI_ShopPopup.Sell.cs       : 판매 흐름 (판매대 그리드, 합계, 정산)
 *   UI_ShopPopup.StashGrid.cs  : 우측 플레이어 스태시 그리드 등록/해제
 */
public partial class UI_ShopPopup : UI_Popup
{
    enum Gameobjects
    {
        TopTraderLayoutGroup,

        // Left Panel (상인 물품)
        BuyList,

        // Middle Panel - BUY 모드
        TransactionPanel,
        PurchaseLimitPanel,

        // Middle Panel
        ToSellPanel,
        SellGrid,   // 판매대 그리드(UI_GridContainer). 스태시에서 드래그해 올려 두면 "팔 물건"이 칸을 차지한 채 보인다.

        // Right Panel (플레이어 스태시)
        PlayerStashGrid,
    }

    enum Button
    {
        ExitButton,
        TabQuestButton,
        BuyTabButton,
        SellTabButton,
        RefreshShopButton,
        CategoryAllButton,
        CategoryWeaponButton,
        CategoryAmmoButton,
        CategoryMagazineButton,
        CategoryArmorButton,
        CategoryUseButton,
        DealButton,
        ClearTableButton,
    }

    enum InputField
    {
        QuantityInputField,
    }

    enum Texts
    {
        PlayerGoldText,

        // 우측 상단 우호도 패널 
        PlayerLevelText,
        CurrentLoyaltyLevelText,
        CurrentLoyaltyValueText,
        TradeVolumeText,
        NextLoyaltyLevelText,
        NextLoyaltyPlayerLevelText,
        NextLoyaltyValueText,
        PlayerNameText,

        // BUY 패널
        SelectedItemName,
        TotalPriceText,
        DealButtonText,
        PurchaseLimitText,
    }

    enum Images { SelectedItemIcon, }

    // 선택되지 않은 탭/카테고리 버튼의 색
    static readonly Color InactiveTint = new Color(1, 1, 1, 0.4f);

    // 재고가 무제한(-1)인 아이템의 한 번에 살 수 있는 최대 수량
    const int UnlimitedStockMaxQuantity = 999;

    public static UI_ShopPopup Instance { get; set; }
    public TraderData CurrentTrader { get; set; }
    public bool IsSellMode => !_isBuying;

    // 상점 & 팝업 참조
    List<UI_TraderSlot> _traderSlots = new List<UI_TraderSlot>();
    UI_QuestPopup _questPopup; // 상점전용 퀘스트 탭 팝업

    // 구매 관련 
    List<UI_ShopBuySlot> _buyList = new List<UI_ShopBuySlot>();
    Define.ItemType? _categoryFilter = null;
    Dictionary<GameObject, Define.ItemType?> _categoryButtons = new Dictionary<GameObject, Define.ItemType?>();

    ItemData _selectedItem;

    bool _isBuying = true;
    int _quantity = 1;
    int _maxQuantity = 1;
    int _purchaseLimitRemaining = -1;

    // 상인이 바뀌어도 유지할 표시 상태
    ItemData _limitInfoItem;                 // 구매 현황 패널이 보여줄 아이템(선택/구매/제한 도달 시 갱신)
    int _lastBuyTotal;                       // 마지막 구매 합계
    Define.Currency _lastBuyCurrency;
    bool _hasLastBuyTotal;

    // 판매 관련 (판매대 그리드는 UI_ShopPopup.Sell.cs의 _sellGrid)

    public override bool Init()
    {
        if (base.Init() == false) return false;

        popupType = Define.Popup.Shop;
        Instance = this;

        // 자식 객체 불러오기
        BindObject(typeof(Gameobjects));
        BindObject(typeof(Button));
        BindObject(typeof(InputField));
        BindText(typeof(Texts));
        BindImage(typeof(Images));

        // 판매대 그리드 연결 (바인딩 직후, ToSellPanel을 끄기 전에)
        SetupSellGrid();

        // UI 이벤트 핸들러 등록
        SetEventHandler();

        GetObject((int)Gameobjects.TransactionPanel).SetActive(false);
        GameObject toSellPanel = GetObject((int)Gameobjects.ToSellPanel);
        if (toSellPanel.IsNull() == false)
        {
            toSellPanel.SetActive(false);
        }

        LoadTopTraders();

        UI_BottomMenuBar.Create(transform);
        Managers.UI.ClosePopupUI(this);

        return true;
    }

    #region === UI Helpers ===
    /// <summary>
    /// 바인딩된 텍스트가 있을 때만 문자열을 대입한다. (프리팹에 없는 텍스트는 건너뜀)
    /// </summary>
    void SetText(Texts key, string value)
    {
        TextMeshProUGUI text = GetText((int)key);
        if (text != null)
            text.text = value;
    }

    TMP_InputField GetQuantityField()
    {
        return GetObject(typeof(InputField), (int)InputField.QuantityInputField)?.GetComponent<TMP_InputField>();
    }

    /// <summary>
    /// 탭/카테고리 버튼의 이미지 색으로 선택 여부를 표시한다.
    /// </summary>
    static void SetTint(GameObject buttonObj, bool active)
    {
        if (buttonObj == null) return;

        Image image = buttonObj.GetComponent<Image>();
        if (image != null)
            image.color = active ? Color.white : InactiveTint;
    }
    #endregion

    #region Shop Session
    public void Open(TraderData trader)
    {
        Init(); // Start() 전에 Open되어도 Bind 완료 보장

#if UNITY_EDITOR
        // 에디터에서 상점 관련 씬을 직접 Play하면 마스터 데이터가 없다 → 캐시로 폴백
        if (Managers.Data.IsLoaded == false && Managers.Data.TryLoadAllFromCache())
            Managers.Game.ApplyStartData();
#endif

        if (Managers.Data.IsLoaded == false)
            Debug.LogError("[Shop] 마스터 데이터 미로드. CustomScene부터 시작하세요.");

        CurrentTrader = trader;

        RefreshTraderTabHighlight();

        UpdatePlayerGold();
        RefreshLoyaltyPanel();

        _categoryFilter = null;
        RefreshCategoryHighlight();
        FillBuyList();

        ClearSellStaging();
        SetMode(true);
        RefreshPurchaseLimitPanel();   // 새 상인 기준으로 같은 아이템의 구매 현황을 다시 표시

        PrepareShopStashGrid();

        if (!Managers.Game.isPopups[Define.Popup.Shop])
            Managers.UI.OnPopupUI(this);
    }

    public void CloseFromQuestTab() => ExitShop();

    public void ExitShop()
    {
        UnregisterShopStashGrid();
        ClearSellStaging();

        CurrentTrader = null;
        Managers.Game.IsInteract = false;
        _questPopup = null;

        Managers.UI.CloseAllPopupUI();
    }
    #endregion

    #region Shop Mode
    void SetMode(bool isBuying)
    {
        _isBuying = isBuying;
        RefreshDealButtonInteractable();

        _selectedItem = null;
        GetObject((int)Gameobjects.TransactionPanel).SetActive(isBuying);

        GameObject toSellPanel = GetObject((int)Gameobjects.ToSellPanel);
        if (toSellPanel != null) toSellPanel.SetActive(!isBuying);

        GameObject buyListObjForMode = GetObject((int)Gameobjects.BuyList);
        if (buyListObjForMode != null) buyListObjForMode.SetActive(true);

        SetTint(GetObject(typeof(Button), (int)Button.BuyTabButton), isBuying);
        SetTint(GetObject(typeof(Button), (int)Button.SellTabButton), !isBuying);

        if (isBuying)
        {
            // 판매 모드에서 돌아왔을 때 거래 버튼 문구가 "판매"로 남지 않도록 되돌린다.
            SetText(Texts.DealButtonText, Loc.Get("구매"));
            ShowLastBuyTotal();   // 판매 합계/상인 전환으로 0이 되지 않도록 마지막 구매 합계를 복원
        }
        else
        {
            RefreshSellTotal();
        }
    }

    void RefreshDealButtonInteractable()
    {
        UnityEngine.UI.Button dealButton = GetObject(typeof(Button), (int)Button.DealButton)?.GetComponent<UnityEngine.UI.Button>();
        if (dealButton != null)
            dealButton.interactable = _isBuying || HasSellItems;
    }
    #endregion

    #region UI Events
    void OnClickBuyTab(PointerEventData eventData) => SetMode(true);
    void OnClickSellTab(PointerEventData eventData) => SetMode(false);

    void OnClickDeal(PointerEventData eventData)
    {
        if (_isBuying)
        {
            if (_selectedItem == null) return;

            TMP_InputField qtyField = GetQuantityField();
            if (qtyField != null)
                OnQuantityInputEndEdit(qtyField.text);

            ExecuteBuy();
        }
        else
        {
            ExecuteSellAll();
        }
    }

    void OnClickTabQuest(PointerEventData eventData)
    {
        // 최초 1회만 Instantiate, 이후엔 재사용 (Destroy 안 함 → 상태 보존)
        if (_questPopup.IsNull() == true)
        {
            _questPopup = Managers.UI.ShowPopupUI<UI_QuestPopup>();
        }

        _questPopup.Open(CurrentTrader);
        HideUI(); // 자신은 숨기고 Destroy 안 함 — 필터/스크롤 상태 유지

        UnregisterShopStashGrid();

        // CurrentTrader는 유지 — 같은 트레이더 세션이 Quest 탭으로 이어지는 것이므로 초기화하면 안 됨
    }

    // "테이블 비우기": 판매대에 올려 둔 아이템을 스태시로 되돌린다.
    void OnClickClearTable(PointerEventData eventData) => ReturnSellItemsToStash();

    /// <summary>
    /// UI 이벤트 핸들러 등록
    /// </summary>
    void SetEventHandler()
    {
        GetObject(typeof(Button), (int)Button.ExitButton).BindEvent((PointerEventData eventData) =>
        {
            ExitShop();
        }, Define.UIEvent.Click);

        GetObject(typeof(Button), (int)Button.TabQuestButton).BindEvent(OnClickTabQuest, Define.UIEvent.Click);

        GameObject buyTabBtn = GetObject(typeof(Button), (int)Button.BuyTabButton);
        if (buyTabBtn != null)
            buyTabBtn.BindEvent(OnClickBuyTab, Define.UIEvent.Click);

        GameObject sellTabBtn = GetObject(typeof(Button), (int)Button.SellTabButton);
        if (sellTabBtn != null)
            sellTabBtn.BindEvent(OnClickSellTab, Define.UIEvent.Click);

        GameObject refreshBtn = GetObject(typeof(Button), (int)Button.RefreshShopButton);
        if (refreshBtn != null)
            refreshBtn.BindEvent(OnClickRefreshShop, Define.UIEvent.Click);

        GetObject(typeof(Button), (int)Button.DealButton).BindEvent(OnClickDeal, Define.UIEvent.Click);

        GameObject clearBtn = GetObject(typeof(Button), (int)Button.ClearTableButton);
        if (clearBtn != null)
            clearBtn.BindEvent(OnClickClearTable, Define.UIEvent.Click);

        BindCategoryButton(GetObject(typeof(Button), (int)Button.CategoryAllButton), null);
        BindCategoryButton(GetObject(typeof(Button), (int)Button.CategoryWeaponButton), Define.ItemType.Weapon);
        BindCategoryButton(GetObject(typeof(Button), (int)Button.CategoryAmmoButton), Define.ItemType.Ammo);
        BindCategoryButton(GetObject(typeof(Button), (int)Button.CategoryMagazineButton), Define.ItemType.Magazine);
        BindCategoryButton(GetObject(typeof(Button), (int)Button.CategoryArmorButton), Define.ItemType.Armor);
        BindCategoryButton(GetObject(typeof(Button), (int)Button.CategoryUseButton), Define.ItemType.Use);

        TMP_InputField qtyField = GetQuantityField();
        if (qtyField != null)
        {
            qtyField.contentType = TMP_InputField.ContentType.IntegerNumber;
            qtyField.onEndEdit.RemoveListener(OnQuantityInputEndEdit);
            qtyField.onEndEdit.AddListener(OnQuantityInputEndEdit);
        }
    }
    #endregion
}