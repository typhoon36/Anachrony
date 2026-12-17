using System.Collections.Generic;
using TMPro;
using UnityEngine;

/*
 * File: UI_ShopPopup.Sell.cs
 * Desc: UI_ShopPopup의 판매 흐름 — 판매대 그리드, 합계 표시, 정산, Ctrl+클릭 이동
 *
 * [Memo]
 *  타르코프 판매 방식: 스태시에서 아이템을 끌어다 "판매대 그리드"에 올려 두면 그 아이템이 칸을 차지한 채 보이고,
 *  [판매]를 누르면 올려 둔 것을 한꺼번에 정산한다. (이전: 판매 칩 목록 + 드롭존 → UI_GridContainer 하나로 대체)
 *
 *  판매대는 UI_GridContainer라서 드래그/드롭, 회전(R), 맞교환, Ctrl+드래그 개수 지정 이동을 그대로 쓴다.
 *  아이템 데이터(Managers.Game.InvenItem)는 [판매]를 누르기 전까지 건드리지 않는다.
 *  판매대와 상점 스태시는 UI 사본일 뿐이고, 인벤 팝업의 스태시 그리드/InvenItem이 원본이라서
 *  거래를 취소하거나 상점을 닫으면(ClearSellStaging) 원래 자리로 되돌아온다.
 */
public partial class UI_ShopPopup
{
    UI_GridContainer _sellGrid;

    #region === Sell Grid Setup ===
    // Init()에서 바인딩 직후 호출. 프리팹의 ToSellPanel 아래 SellGrid(UI_GridContainer)를 찾아 규칙을 건다.
    void SetupSellGrid()
    {
        GameObject sellGridGo = GetObject((int)Gameobjects.SellGrid);
        _sellGrid = sellGridGo != null ? sellGridGo.GetComponent<UI_GridContainer>() : null;

        if (_sellGrid == null)
        {
            Debug.LogError("[Shop] ToSellPanel 아래에 'SellGrid'(UI_GridContainer) 오브젝트가 없습니다. 가이드 문서의 에디터 작업을 확인하세요.");
            return;
        }

        // 판매할 수 없는 아이템은 판매대 칸에 놓이지 않고, 드래그 중 빨간 하이라이트가 뜬다.
        _sellGrid.PlaceFilter = item => GetSellRejectReason(item) == null;
    }

    // 판매대/스태시 그리드의 추가·제거 때마다 합계를 다시 계산한다. 팝업은 풀링되므로 OnEnable/OnDisable에서 구독/해제한다.
    // (UI_ShopPopup.BuyList.cs의 OnEnable/OnDisable에서 호출)
    void SubscribeSellGridEvents()
    {
        UI_GridContainer.OnItemAddedGlobal += HandleGridItemAdded;
        UI_GridContainer.OnItemRemovedGlobal += HandleGridItemRemoved;
    }

    void UnsubscribeSellGridEvents()
    {
        UI_GridContainer.OnItemAddedGlobal -= HandleGridItemAdded;
        UI_GridContainer.OnItemRemovedGlobal -= HandleGridItemRemoved;
    }

    void HandleGridItemAdded(ItemData item, UI_GridContainer container)
    {
        if (container == _sellGrid) RefreshSellTotal();
    }

    void HandleGridItemRemoved(ItemData item)
    {
        if (IsSellMode) RefreshSellTotal();   // 제거 이벤트는 컨테이너를 알려 주지 않으므로 판매 모드일 때 합계를 다시 계산한다.
    }
    #endregion

    #region === Sell Rules ===
    bool HasSellItems
    {
        get
        {
            if (_sellGrid == null) return false;

            foreach (UI_GridItem gridItem in _sellGrid.GetPlacedItems())
            {
                if (gridItem != null && gridItem.Item != null) return true;
            }
            return false;
        }
    }

    /// <summary> 판매할 수 없는 이유. 판매 가능하면 null. </summary>
    string GetSellRejectReason(ItemData item)
    {
        if (item == null || CurrentTrader == null) return "상인이 선택되지 않았습니다.";
        if (IsSellMode == false) return "판매 탭에서만 올릴 수 있습니다.";

        // [추가] 예전엔 IsSellMode && item != null 만 검사해서 상인의 매입 품목(buyableItemTypes)과 무관하게 아무거나 팔렸다.
        if (item.isQuestItem) return "퀘스트 아이템은 판매할 수 없습니다.";

        // 조끼/가방/보안 컨테이너는 안에 아이템이 있으면 팔 수 없다. (내용물이 함께 사라지는 사고 방지)
        if (item is ArmorItemData bag && UI_InvenPopup.BagHasItems(bag))
            return "내용물이 들어 있는 조끼/가방은 판매할 수 없습니다.";
        if (CurrentTrader.CanBuyItem(item) == false) return "이 상인은 사지 않는 물품입니다.";

        // 가격이 없는 아이템(열쇠 등)을 팔면 GetSellPrice의 Max(1, ...) 때문에 1원씩 받던 문제를 막는다.
        Define.Currency currency = Managers.Game.GetTraderCurrency(CurrentTrader);
        if (item.GetPrice(currency) <= 0) return "판매할 수 없는 물품입니다.";

        return null;
    }

    /// <summary>
    /// 스택 전체의 판매 금액. 
    /// [수정] 예전엔 GetSellPrice(1개 가격)만 더해서, 탄약 99발을 팔아도 1발 값만 받았다.
    /// </summary>
    int GetStackSellPrice(ItemData item)
    {
        if (item == null || CurrentTrader == null) return 0;

        long total = (long)Managers.Game.GetSellPrice(CurrentTrader, item) * Mathf.Max(1, item.itemCount);
        return (int)System.Math.Min(total, (long)int.MaxValue);
    }

    static void ShowGuide(string message, Color color)
    {
        Managers.UI.MakeSubItem<UI_Guide>().SetInfo(message, color);
    }
    #endregion

    #region === Sell Flow ===
    // 합계 텍스트/거래 버튼 갱신. 판매대에 올려진 아이템 기준으로 매번 새로 계산한다.
    void RefreshSellTotal()
    {
        RefreshDealButtonInteractable();

        // 구매 모드에서는 합계 텍스트/버튼 문구를 건드리지 않는다. (Open → ClearSellStaging이 0원으로 덮어쓰던 원인)
        if (IsSellMode == false || CurrentTrader == null) return;

        int total = 0;
        if (_sellGrid != null)
        {
            foreach (UI_GridItem gridItem in _sellGrid.GetPlacedItems())
            {
                if (gridItem == null || gridItem.Item == null) continue;
                total += GetStackSellPrice(gridItem.Item);
            }
        }

        Define.Currency currency = Managers.Game.GetTraderCurrency(CurrentTrader);

        TextMeshProUGUI totalText = GetText((int)Texts.TotalPriceText);
        if (totalText != null)
        {
            totalText.text = $"{total:N0}{CurrencyUtil.GetSymbol(currency)}";
            totalText.color = Color.white;
        }

        SetText(Texts.DealButtonText, Loc.Get("판매"));
    }

    void ExecuteSellAll()
    {
        if (HasSellItems == false) return;

        Define.Currency currency = Managers.Game.GetTraderCurrency(CurrentTrader);
        int earnAmount = SellGridItems();

        Managers.Game.AddCurrency(currency, earnAmount);
        UpdatePlayerGold();
        if (CurrentTrader != null)
        {
            Managers.Game.AddTraderTradeVolume(CurrentTrader.traderId, earnAmount);
            RefreshLoyaltyPanel();
        }

        ShowGuide($"{CurrencyUtil.GetSymbol(currency)} {earnAmount:N0}+", Color.yellow);

        RefreshSellTotal();
    }

    /// <summary>
    /// 판매대의 아이템을 데이터와 인벤 팝업 스태시에서 제거하고 판매 금액 합계를 반환한다.
    /// </summary>
    int SellGridItems()
    {
        int earnAmount = 0;
        List<UI_GridItem> toSell = new List<UI_GridItem>(_sellGrid.GetPlacedItems());

        foreach (UI_GridItem gridItem in toSell)
        {
            if (gridItem == null || gridItem.Item == null) continue;

            ItemData soldItem = gridItem.Item;
            earnAmount += GetStackSellPrice(soldItem);

            Managers.Game.RemoveInvenItem(soldItem);
            _sellGrid.RemoveItem(gridItem);
            SyncInvenStash(soldItem, false);   // 인벤토리 팝업의 스태시 그리드에서도 제거
        }

        return earnAmount;
    }

    /// <summary>
    /// 판매대 화면을 비운다. 아이템 데이터는 그대로 두고 뷰만 지운다. (상점 열기/닫기/상인 전환용)
    /// 원본은 InvenItem + 인벤 팝업 스태시이고, 상점 스태시 그리드는 Open 때 InvenItem으로 다시 채워지므로 되돌릴 필요가 없다.
    /// </summary>
    void ClearSellStaging()
    {
        _sellGrid?.ClearAllSilently();
        RefreshSellTotal();
    }

    /// <summary>
    /// "테이블 비우기": 판매대의 아이템을 상점 스태시 그리드로 되돌린다. 자리가 없으면 판매대에 남긴다.
    /// 제거 → 추가 순서는 UI_GridContainer.MoveWholeItem과 같다.
    /// </summary>
    void ReturnSellItemsToStash()
    {
        if (_sellGrid == null) return;

        UI_GridContainer stash = GetStashContainer();
        int notReturned = 0;

        foreach (UI_GridItem gridItem in new List<UI_GridItem>(_sellGrid.GetPlacedItems()))
        {
            if (gridItem == null || gridItem.Item == null) continue;

            ItemData item = gridItem.Item;
            if (stash == null || stash.HasSpaceFor(item) == false)
            {
                notReturned++;
                continue;
            }

            _sellGrid.RemoveItem(gridItem);
            stash.TryAdd(item);
        }

        if (notReturned > 0)
            ShowGuide(Loc.Format("스태시 공간이 부족해 {0}개가 판매대에 남았습니다.", notReturned), Color.yellow);

        RefreshSellTotal();
    }
    #endregion

    #region === Ctrl+클릭 빠른 이동 ===
    /// <summary>
    /// UI_InvenPopup.OnItemQuickMove가 가장 먼저 부른다. 상점이 열려 있고 이 상점의 그리드에서 일어난 클릭이면 여기서 처리하고 true를 돌려준다.
    /// [수정] 예전엔 상점 그리드에서 Ctrl+클릭하면 인벤 팝업의 스태시 그리드(상점에 보이는 건 그 사본)에 같은 아이템이 한 번 더 추가됐다.
    /// </summary>
    public static bool TryHandleQuickMove(ItemData item, UI_GridContainer source)
    {
        UI_ShopPopup shop = Instance;
        if (shop == null || shop._shopStashActive == false) return false;

        return shop.HandleQuickMove(item, source);
    }

    bool HandleQuickMove(ItemData item, UI_GridContainer source)
    {
        UI_GridContainer stash = GetStashContainer();

        // 판매대 → 스태시 (올려 둔 것을 다시 내린다)
        if (_sellGrid != null && source == _sellGrid)
        {
            if (stash != null && stash.HasSpaceFor(item))
            {
                InventoryGridTransfer.RemoveFromContainer(_sellGrid, item);
                stash.TryAdd(item);
            }
            else
            {
                ShowGuide("스태시 공간이 부족합니다!", Color.red);
            }
            return true;
        }

        // 스태시 → 판매대 (판매 탭에서만. 구매 탭에서는 아무 일도 하지 않는다)
        if (stash != null && source == stash)
        {
            if (IsSellMode == false) return true;

            string reason = GetSellRejectReason(item);
            if (reason != null)
            {
                ShowGuide(reason, Color.yellow);
                return true;
            }

            if (_sellGrid != null && _sellGrid.HasSpaceFor(item))
            {
                InventoryGridTransfer.RemoveFromContainer(stash, item);
                _sellGrid.TryAdd(item);
            }
            return true;
        }

        return false;   // 상점과 무관한 그리드
    }
    #endregion
}