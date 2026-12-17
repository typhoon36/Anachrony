using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[CreateAssetMenu(fileName = "NewTrader")]
public class TraderData : ScriptableObject
{
    public int traderId;
    public string traderName;

    [Tooltip("상인 설정")]
    [TextArea(2, 10)]
    public string traderDescription;

    [Header("인게임 머니")]
    public Define.Currency preferredCurrency = Define.Currency.Credit;
    public Sprite traderIcon;
    public List<int> stockItemIds;
    public List<int> availableQuestIds;

    [System.Serializable]
    public class TraderStockEntry
    {
        public int itemId;
        public int maxStock = -1;
        public int maxBuyLimit = -1;
    }

    public List<TraderStockEntry> stockEntries;
    public bool buysAnyItem = true;
    public List<Define.ItemType> buyableItemTypes;

    [Header("재고 새로고침")]
    [Tooltip("재고가 새로고침되는 간격(분). 0이면 상인 Id 기준 기본 표(TraderService.DEFAULT_RESTOCK_MINUTES)를 쓴다. 상인마다 다르게 주면 새로고침 시각이 어긋난다.")]
    [Min(0f)] public float restockIntervalMinutes = 0f;

    [Header("카르마 연동")]
    public bool isFence = false;

    // Fence 전용: 판매 풀은 시트 Shop 탭의 해당 상인 Id 행(stockEntries)을 그대로 쓰고,
    // 갱신할 때마다 풀에서 아래 개수만큼 무작위로 뽑아 "중고 상태"로 진열한다.
    // (기존 에셋에는 이 필드가 직렬화돼 있지 않아도 아래 기본값이 적용된다)
    [Header("Fence 중고 진열 (isFence일 때만 사용)")]
    [Min(1)] public int fenceMinOfferCount = 6;                     // 한 번에 진열하는 종류 수(최소)
    [Min(1)] public int fenceMaxOfferCount = 10;                    // 한 번에 진열하는 종류 수(최대)
    [Range(0.05f, 1f)] public float fenceMinCondition = 0.25f;      // 내구도 비율 하한 (0.25 = 25%)
    [Range(0.05f, 1f)] public float fenceMaxCondition = 0.85f;      // 내구도 비율 상한
    [Min(0.1f)] public float fenceUsedItemWeight = 3f;              // 중고 장비(무기/방어구)가 뽑힐 가중치. 1이면 다른 아이템과 같은 확률, 클수록 자주 나옴



    [Header("컨텍스트 메뉴 지원 (수리/보험)")]
    public bool canRepair = true;
    public bool canInsure = false;

    // 상인별 수리 차등화
    [Header("수리 차등화")]
    [Range(0.5f, 2f)] public float repairCostMultiplier = 1f;   // 수리비 배율.
    [Range(0f, 2f)] public float repairQualityRatio = 1f; // 수리 열화 계수. 낮을수록 품질이 좋음.

    // 레이드 후 즉시 치료 취급 여부. 
    [Header("레이드 후 치료")]
    public bool canHeal = false;
    public float healCostPerHp = 3f;// 일반 체력: 잃은 체력 1당 비용 (Credit)

    // 부상 종류별 치료비 (Credit 기준, 우호도 할인 전)
    public int healCostLightBleed = 1500;
    public int healCostHeavyBleed = 3000;
    public int healCostFracture = 4000;
    public int healCostDestroyed = 8000;            // 파괴된 부위를 되살리고 최대 체력까지 회복


    [Range(0f, 1f)] public float insuranceRate = 0.15f;    //보험 비용 = itemPrice * insuranceRate

    // 보험 반환 대기 시간(초). 
    [Header("보험 반환 시간")]
    public float insuranceReturnDelaySec = 0f;
    public float insuranceMailboxExpireSec = 0f;    // 메신저 도착 후 수령 가능한 기한

    public bool CanBuyItem(ItemData item)
    {
        if (item == null) return false;
        if (buysAnyItem) return true;
        if (buyableItemTypes == null || buyableItemTypes.Count == 0) return false;

        return buyableItemTypes.Contains(item.itemType);
    }

    // 이 상인이 해당 아이템을 판매하고 있는지
    public bool SellsItem(int itemId)
    {
        return GetAllStockItemIds().Contains(itemId);
    }

    //상인이 파는 아이템 ID 전체가 필요할 때
    public List<int> GetAllStockItemIds()
    {
        if (stockEntries != null && stockEntries.Count > 0)
            return stockEntries.Select(e => e.itemId).ToList();

        return stockItemIds ?? new List<int>();
    }

    // 해당 아이템의 최대 재고. 
    public int GetMaxStock(int itemId)
    {
        if (stockEntries == null) return -1;

        foreach (TraderStockEntry entry in stockEntries)
        {
            if (entry.itemId == itemId) return entry.maxStock;
        }


        return -1;
    }

    // 해당 아이템의 누적 구매 제한.
    public int GetMaxBuyLimit(int itemId)
    {
        if (stockEntries == null) return -1;

        foreach (TraderStockEntry entry in stockEntries)
        {
            if (entry.itemId == itemId) return entry.maxBuyLimit;
        }

        return -1;
    }

    /// <summary>
    /// 퀘스트 시트의 TraderId 기준으로 수주 가능 퀘스트 목록을 다시 채웁니다.
    /// </summary>
    public void SetAvailableQuests(IEnumerable<int> questIds)
    {
        availableQuestIds = new List<int>(questIds);
    }
}