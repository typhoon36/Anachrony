using System;
using System.Collections.Generic;
using UnityEngine;

/*
 * 모든 아이템의 부모 클래스
 */
[Serializable]
public abstract class ItemData
{
    public int id;
    public string itemName;
    public Define.ItemType itemType = Define.ItemType.Unknown;
    public int itemPrice;
    [NonSerialized]
    public Dictionary<Define.Currency, int> itemPrices = new Dictionary<Define.Currency, int>();

    public bool canDiscardInRaid = true;
    public string itemNameEng = "";
    public bool hasStorage = false;
    public int storageSize = 0;
    public bool moddableInRaid = true;
    public float ergonomicsModifier = 0f;
    public string categoryPath = "";

    public int GetPrice(Define.Currency currency)
    {
        if (itemPrices != null && itemPrices.TryGetValue(currency, out int explicitPrice) && explicitPrice > 0)
            return explicitPrice;

        return CurrencyExchange.ConvertFromRub(itemPrice, currency);
    }
    public int itemCount = 1;
    public int itemMaxCount = 99;
    public float weight = 0f;

    public bool isQuestItem = false;

    // Found in Raid(FIR) - 레이드 중 루팅으로 획득한 아이템에만 true. 상점 구매/스태시 복원/보험 반환 시엔 false.
    // HandOverItem/FindItem 퀘스트가 requireFoundInRaid=true일 때 이 값을 검사한다.
    public bool isFoundInRaid = false;

    // 이번 레이드에 "가지고 들어간" 아이템 표시. ItemData 참조가 복제/복원으로 바뀌어도 따라가도록 플래그로 둔다.
    // 레이드 성공 후 이 플래그가 켜진 아이템만 isFoundInRaid를 해제한다. (세이브 대상)
    public bool broughtInRaid = false;

    public bool isInsured = false;
    public int insuredTraderId = -1;

    // 즐겨찾기/고정/잠금 - 인벤토리 정렬 및 실수 방지용 플래그. 세이브 대상.
    public bool isFavorite = false;
    public bool isPinned = false;
    public bool isLocked = false; // true면 드롭/버리기 등 파괴적 조작을 UI에서 막는다

    // 사용자 지정 태그(마킹)
    public string customTag = "";

    // 그리드(스태시/조끼/배낭/주머니/보안 컨테이너)에 놓인 위치. 세이브 대상.
    // 저장 때(InventoryGridPersistence.SaveGrid)마다 기록하고, 복원 때 이 자리에 그대로 놓는다.
    // 위치를 저장한 적이 없는 아이템(구버전 세이브, 상점 구매 직후 등)은 gridPlaced가 false라 First-Fit으로 놓는다.
    public bool gridPlaced = false;
    public int gridCol;
    public int gridRow;
    public bool gridRotated;

    [NonSerialized] public GameObject itemObject; // 세이브 제외: 에셋 참조는 instanceID라 재실행 시 무효

    [TextArea] public string itemDesc;

    //grid Size
    public int gridWidth = 1;
    public int gridHeight = 1;


    [NonSerialized] public Sprite itemIcon;

    // 로드 후 마스터 테이블에서 아이콘/오브젝트 복원
    public void RestoreAssets()
    {
        if (itemIcon != null && itemObject != null) return;
        if (Managers.Data.Item.TryGetValue(id, out ItemData master))
        {
            if (itemIcon == null) itemIcon = master.itemIcon;
            if (itemObject == null) itemObject = master.itemObject;
        }
    }


    public virtual bool CanQuickSlot => false;

    public virtual void OnQuickSlot() { }


    // Deep Copy 
    public ItemData ItemClone()
    {
        if (this is EquipmentData)
        {
            if (this is ArmorItemData)
            {
                return AddItemValue<ArmorItemData>((this as ArmorItemData).ArmorClone());
            }
            else if (this is WeaponItemData)
            {
                return AddItemValue<WeaponItemData>((this as WeaponItemData).WeaponClone());
            }
        }
        else if (this is UseItemData)
        {
            return AddItemValue<UseItemData>((this as UseItemData).UseClone());
        }
        else if (this is AmmoItemData)
        {
            return AddItemValue<AmmoItemData>((this as AmmoItemData).AmmoClone());
        }
        else if (this is MagazineItemData)
        {
            return AddItemValue<MagazineItemData>((this as MagazineItemData).MagazineClone());
        }

        else if (this is KeyItemData)
        {
            KeyItemData clone = (this as KeyItemData).KeyClone();
            clone.currentUses = clone.maxUses;
            return AddItemValue<KeyItemData>(clone);
        }
        else if (this is JunkItemData)
        {
            return AddItemValue<JunkItemData>((this as JunkItemData).JunkClone());
        }

        return null;
    }

    T AddItemValue<T>(T item) where T : ItemData
    {
        item.id = this.id;
        item.itemName = this.itemName;
        item.itemType = this.itemType;
        item.itemPrice = this.itemPrice;
        item.itemPrices = this.itemPrices != null ? new Dictionary<Define.Currency, int>(this.itemPrices) : new Dictionary<Define.Currency, int>();
        item.itemCount = this.itemCount;
        item.itemMaxCount = this.itemMaxCount;
        item.gridWidth = this.gridWidth;
        item.gridHeight = this.gridHeight;
        item.itemObject = this.itemObject;
        item.itemDesc = this.itemDesc;
        item.itemIcon = this.itemIcon;
        item.isInsured = this.isInsured;
        item.insuredTraderId = this.insuredTraderId;
        item.isFavorite = this.isFavorite;
        item.isPinned = this.isPinned;
        item.isLocked = this.isLocked;
        item.customTag = this.customTag;
        item.weight = this.weight;
        item.isQuestItem = this.isQuestItem;
        item.isFoundInRaid = this.isFoundInRaid;
        item.broughtInRaid = this.broughtInRaid;
        item.canDiscardInRaid = this.canDiscardInRaid;
        item.itemNameEng = this.itemNameEng;
        item.hasStorage = this.hasStorage;
        item.storageSize = this.storageSize;
        item.moddableInRaid = this.moddableInRaid;
        item.ergonomicsModifier = this.ergonomicsModifier;
        item.categoryPath = this.categoryPath;
        item.canDiscardInRaid = this.canDiscardInRaid;
        item.itemNameEng = this.itemNameEng;
        item.hasStorage = this.hasStorage;
        item.storageSize = this.storageSize;

        return item;
    }
}