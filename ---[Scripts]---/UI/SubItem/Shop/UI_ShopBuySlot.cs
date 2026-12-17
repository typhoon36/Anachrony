using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/*
 * File: UI_ShopBuySlot.cs
 * Desc: 아이템 구매 슬롯
 */
public class UI_ShopBuySlot : UI_ItemSlot
{
    enum Images
    {
        BuyItemImage,
    }

    enum Texts
    {
        BuyItemPrice,
        StockText,
        MagInfoText,   // 무기: 기본 탄창 장탄 수 (프리팹에 없으면 생략)
    }

    Sprite buySprite;
    string itemPriceText;
    string stockText;
    string magInfoText;
    bool isSoldOut;

    public override bool Init()
    {
        if (base.Init() == false) return false;

        BindImage(typeof(Images));
        BindText(typeof(Texts));

        icon = GetImage((int)Images.BuyItemImage);

        ApplyVisual();

        gameObject.BindEvent(OnClickBuyButton, Define.UIEvent.Click);

        return true;
    }

    public void SetInfo(ItemData itemData, int? displayPrice = null)
    {
        Init(); // Start() 전에 호출돼도 Bind 완료 보장 (새로 생성된 슬롯 대비)

        item = itemData;

        buySprite = item.itemIcon;
        itemPriceText = (displayPrice ?? item.itemPrice).ToString();
        stockText = "";
        isSoldOut = false;

        // 무기만: 기본 탄창 장탄 수 표시 (DefaultMagId 없으면 생략)
        magInfoText = "";
        if (item is WeaponItemData w && w.defaultMagId >= 0
            && Managers.Data.TryGetItem(w.defaultMagId, out ItemData m)
            && m is MagazineItemData mag)
            magInfoText = Loc.Format("{0}발", mag.capacity);


        ApplyVisual();   // 풀에서 재사용돼도 아이콘/가격이 바로 갱신되도록
    }

    ///<summary>
    /// 재고 표시
    /// </summary>
    /// <param name="stock">현재 재고 수량</param>
    /// <param name="maxStock">최대 재고 수량</param>
    public void SetStock(int stock, int maxStock)
    {
        Init();

        // stock < 0이면 무제한
        isSoldOut = maxStock >= 0 && stock <= 0;
        stockText = maxStock >= 0 ? $"{stock}/{maxStock}" : Loc.Get("재고 많음");

        RefreshStockVisual();
    }

    // 아이콘, 가격, 재고 표시를 한 번에 반영
    void ApplyVisual()
    {
        if (icon != null) icon.sprite = buySprite;

        TextMeshProUGUI priceLabel = GetText((int)Texts.BuyItemPrice);
        if (priceLabel != null)
            priceLabel.text = itemPriceText;

        TextMeshProUGUI magLabel = GetText((int)Texts.MagInfoText);
        if (magLabel != null)
        {
            bool hasMag = !string.IsNullOrEmpty(magInfoText);
            magLabel.gameObject.SetActive(hasMag); // 무기가 아니면 오브젝트째 숨김 (풀 재사용 대비 매번 갱신)
            if (hasMag) magLabel.text = magInfoText;
        }

        RefreshStockVisual();
    }

    void RefreshStockVisual()
    {
        TextMeshProUGUI stockLabel = GetText((int)Texts.StockText);
        if (stockLabel != null)
        {
            stockLabel.text = stockText;
            stockLabel.color = isSoldOut ? Color.red : Color.white;
        }

        if (icon != null)
            icon.color = isSoldOut ? new Color(1f, 1f, 1f, 0.35f) : Color.white;
    }

    void OnClickBuyButton(PointerEventData eventData)
    {
        // 우클릭: 상세 팝업 (품절이어도 확인 가능하도록 품절 검사보다 먼저)
        if (eventData.button == PointerEventData.InputButton.Right)
        {
            SlotTip?.OnSlotTip(false);
            GetComponentInParent<UI_ShopPopup>()?.ShowItemDetail(item);
            return;
        }
        if (isSoldOut)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("품절된 아이템입니다.", Color.yellow);
            return;
        }

        SlotTip?.OnSlotTip(false);

        // 상점 팝업에 아이템 선택 전달
        UI_ShopPopup shopPopup = GetComponentInParent<UI_ShopPopup>();
        if (shopPopup != null)
        {
            shopPopup.SelectItemForBuy(item);
        }
    }

    public override void SetInfo() { }
}