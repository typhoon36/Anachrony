using Scripts.UI.SubItem;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

/*
 * File: UI_ShopPopup.BuyList.cs
 * Desc: UI_ShopPopup의 좌측 구매 목록 — 카테고리 필터, 목록 채우기, 상점 새로고침
 */
public partial class UI_ShopPopup
{
    #region === Buy List ===
    // 상인 갱신 타이머가 끝났을 때 열려 있는 상점의 목록을 다시 그린다.
    // 팝업이 풀링(비활성/활성)되므로 Awake/Destroy가 아니라 OnEnable/OnDisable에서 구독/해제한다.
    void OnEnable()
    {
        TraderService.Restocked += HandleTraderRestocked;
        SubscribeSellGridEvents();
    }

    void OnDisable()
    {
        TraderService.Restocked -= HandleTraderRestocked;
        UnsubscribeSellGridEvents();
    }

    void HandleTraderRestocked(int traderId)
    {
        if (CurrentTrader == null || CurrentTrader.traderId != traderId) return;

        _selectedItem = null; // 갱신으로 목록이 바뀌었으므로 선택 중이던 상품은 해제
        if (_isBuying) UpdateTransactionPanel();

        FillBuyList();

        foreach (UI_TraderSlot slot in _traderSlots)
        {
            if (slot.TraderData == CurrentTrader)
                slot.RefreshLoyalty();
        }
    }

    void OnClickRefreshShop(PointerEventData eventData)
    {
        if (CurrentTrader == null) return;

        Managers.Game.ResetTraderRestock(CurrentTrader.traderId);
        FillBuyList();

        // 상단 탭의 타이머 배지도 즉시 갱신
        foreach (UI_TraderSlot slot in _traderSlots)
        {
            if (slot.TraderData == CurrentTrader)
                slot.RefreshLoyalty();
        }

        Managers.UI.MakeSubItem<UI_Guide>().SetInfo("상점을 새로고침했습니다.", Color.white);
    }

    void BindCategoryButton(GameObject buttonObj, Define.ItemType? type)
    {
        if (buttonObj == null) return;

        _categoryButtons[buttonObj] = type;
        buttonObj.BindEvent((PointerEventData e) =>
        {
            _categoryFilter = type;
            RefreshCategoryHighlight();
            FillBuyList();
        }, Define.UIEvent.Click);
    }

    void RefreshCategoryHighlight()
    {
        foreach (var kv in _categoryButtons)
        {
            SetTint(kv.Key, kv.Value == _categoryFilter);
        }
    }

    void FillBuyList()
    {
        GameObject buyListObj = GetObject((int)Gameobjects.BuyList);

        if (buyListObj == null)
        {
            return;
        }

        // 기존 구매 슬롯 제거 (Poolable 자식은 풀로 반납)
        buyListObj.transform.DestroyAllChildren(true);
        _buyList.Clear();

        if (CurrentTrader.IsNull() == true) return;

        if (CurrentTrader.isFence)
        {
            FillFenceBuyList(buyListObj.transform);
            return;
        }

        List<int> stockItemIds = CurrentTrader.GetAllStockItemIds();

        if (stockItemIds.IsNull() == true)
        {
            return;
        }

        foreach (int itemId in stockItemIds)
        {
            AddBuySlot(buyListObj.transform, itemId);
        }
    }

    /// <summary>
    /// Fence: 시트 전체가 아니라, 이번 갱신 주기에 무작위로 뽑힌 중고 진열 목록만 보여준다.
    /// </summary>
    void FillFenceBuyList(Transform parent)
    {
        IReadOnlyList<TraderService.FenceOffer> offers = Managers.Game.GetFenceOffers(CurrentTrader);

        if (offers == null || offers.Count == 0)
        {
            Debug.LogWarning("[Shop] Fence 진열 목록이 비어 있습니다. 시트 Shop 탭의 Fence Id 행이 비어 있는지 확인하세요.");
            return;
        }

        foreach (TraderService.FenceOffer offer in offers)
        {
            AddBuySlot(parent, offer.itemId, offer);
        }
    }

    /// <summary>
    /// 아이템 데이터와 현재 카테고리를 확인한 뒤 구매 목록 슬롯을 생성한다.
    /// </summary>
    /// <param name="fenceOffer">Fence 중고 진열 정보. 일반 상인이면 null.</param>
    void AddBuySlot(Transform parent, int itemId, TraderService.FenceOffer fenceOffer = null)
    {
        if (Managers.Data.TryGetItem(itemId, out ItemData itemData) == false)
        {
            Debug.LogWarning($"[Shop] 아이템 데이터 없음: {itemId}"); // 조용한 실패 제거
            return;
        }

        if (_categoryFilter.HasValue && itemData.itemType != _categoryFilter.Value)
        {
            return;
        }

        UI_ShopBuySlot buyShop = Managers.UI.MakeSubItem<UI_ShopBuySlot>(parent: parent);
        buyShop.SetInfo(itemData, GetUnitBuyPrice(itemData));

        if (fenceOffer != null)
        {
            // Fence: 진열 수량과 내구도는 FenceOffer 기준
            buyShop.SetStock(fenceOffer.remain, fenceOffer.maxCount); // 내구도는 슬롯이 아닌 상세 팝업에서 표시
        }
        else
        {
            int maxStock = CurrentTrader.GetMaxStock(itemId);
            int currentStock = maxStock < 0 ? -1 : Managers.Game.GetItemStock(CurrentTrader, itemId);
            buyShop.SetStock(currentStock, maxStock);
        }

        _buyList.Add(buyShop);
    }

    // Fence 진열 개체의 내구도 비율. 일반 상인 / 내구도 없는 상품이면 false
    bool TryGetFenceCondition(int itemId, out float condition)
    {
        condition = 1f;
        if (CurrentTrader == null || !CurrentTrader.isFence) return false;
        if (!Managers.Game.TryGetFenceOffer(CurrentTrader, itemId, out var offer) || !offer.hasCondition) return false;
        condition = offer.condition;
        return true;
    }

    // 슬롯 표시가 = 결제가 (Fence는 내구도 배율 적용)
    int GetUnitBuyPrice(ItemData item)
    {
        int price = Managers.Game.GetBuyPrice(CurrentTrader, item);
        return TryGetFenceCondition(item.id, out float c)
            ? Mathf.Max(1, Mathf.RoundToInt(price * FenceStockRules.GetPriceMultiplier(c)))
            : price;
    }

    // 상점 슬롯 우클릭 → 상세 팝업(미리보기). 마스터 데이터를 건드리지 않도록 복제본 사용
    public void ShowItemDetail(ItemData master)
    {
        ItemData preview = Managers.Data.CallItem(master.id);
        if (preview == null) return;
        if (TryGetFenceCondition(master.id, out float c)) FenceStockRules.ApplyCondition(preview, c);
        Managers.UI.ShowPopupUI<UI_ItemDetailPopup>()?.Open(preview, true);
    }
    #endregion
}