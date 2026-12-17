using System.Collections.Generic;
using UnityEngine;

/*
 * 상인/경제 관련 로직 전담 서비스.
 */
public class TraderService
{
    readonly GameData _gameData;

    public TraderService(GameData gameData)
    {
        _gameData = gameData;
        ImportRestockState(_gameData.TraderRestockData);   // 세이브에 저장된 새로고침 일정/재고 복원 (없으면 빈 상태)
    }

    /// <summary> 상인별 우호도(로열티) </summary>
    public Dictionary<int, float> TraderLoyalty
    {
        get { return _gameData.TraderLoyalty; }
        set { _gameData.TraderLoyalty = value; }
    }
    /// <summary> 상인별 누적 거래량(구매+판매 총액) </summary>
    public Dictionary<int, long> TraderTradeVolume
    {
        get { return _gameData.TraderTradeVolume; }
        set { _gameData.TraderTradeVolume = value; }
    }

    /// <summary> traderId의 현재 우호도 누적 수치 </summary>
    public float GetTraderLoyalty(int traderId)
    {
        return TraderLoyalty.TryGetValue(traderId, out float v) ? v : 0f;
    }

    /// <summary> 우호도 증가 </summary>
    public void AddTraderLoyalty(int traderId, float amount)
    {
        TraderLoyalty[traderId] = GetTraderLoyalty(traderId) + amount;
    }

    /// <summary> 우호도 레벨에 따른 공용 할인율 </summary>
    public float GetTraderLoyaltyDiscount(int traderId)
    {
        int loyaltyLevel = GetTraderLoyaltyLevel(traderId);
        return (loyaltyLevel - 1) * 0.05f;
    }

    // 우호도 레벨업에 필요한 누적 수치 임계값 
    static readonly float[] LOYALTY_VALUE_THRESHOLD = { 1f, 2f };
    // 우호도 레벨업에 필요한 "플레이어 캐릭터 레벨" 
    static readonly int[] LOYALTY_PLAYER_LEVEL_REQ = { 15, 21 };
    // 우호도 레벨업에 필요한 "해당 상인 누적 지출액
    static readonly long[] LOYALTY_SPEND_THRESHOLD = { 15000, 60000 };

    /// <summary> 누적 수치를 1~3 레벨로 환산. </summary>
    public int GetTraderLoyaltyLevel(int traderId)
    {
        float v = GetTraderLoyalty(traderId);
        long spend = GetTraderTradeVolume(traderId);
        int level = 1;

        for (int i = 0; i < LOYALTY_VALUE_THRESHOLD.Length; i++)
        {
            bool valueMet = v >= LOYALTY_VALUE_THRESHOLD[i];
            bool playerLevelMet = Managers.Game.Level >= LOYALTY_PLAYER_LEVEL_REQ[i];
            bool spendMet = spend >= LOYALTY_SPEND_THRESHOLD[i];

            if (valueMet && playerLevelMet && spendMet)
                level = i + 2; // idx0 통과 -> 레벨2, idx1까지 통과 -> 레벨3
            else break;
        }

        return level;
    }

    /// <summary> 다음 우호도 레벨 정보 </summary>
    public bool TryGetNextLoyaltyRequirement(int traderId, out int nextLevel, out int requiredPlayerLevel, out float requiredValue, out long requiredSpend)
    {
        int currentLevel = GetTraderLoyaltyLevel(traderId);
        if (currentLevel >= 3)
        {
            nextLevel = 0;
            requiredPlayerLevel = 0;
            requiredValue = 0f;
            requiredSpend = 0L;
            return false;
        }

        int idx = currentLevel - 1; // 레벨1이면 idx0(1→2 임계값), 레벨2면 idx1(2→3 임계값)
        nextLevel = currentLevel + 1;
        requiredPlayerLevel = LOYALTY_PLAYER_LEVEL_REQ[idx];
        requiredValue = LOYALTY_VALUE_THRESHOLD[idx];
        requiredSpend = LOYALTY_SPEND_THRESHOLD[idx];
        return true;
    }

    /// <summary> 상인별 누적 거래량(구매+판매 총액) </summary>
    public long GetTraderTradeVolume(int traderId)
    {
        return TraderTradeVolume.TryGetValue(traderId, out long v) ? v : 0L;
    }

    /// <summary> 상인별 누적 거래량(구매+판매 총액) 증가 </summary>
    public void AddTraderTradeVolume(int traderId, long amount)
    {
        if (amount <= 0) return;
        TraderTradeVolume[traderId] = GetTraderTradeVolume(traderId) + amount;
    }

    /// <summary> 큰 숫자를 "2M", "84K" 형태로 축약 (거래량 표시용) </summary>
    public static string FormatAbbreviated(long value)
    {
        if (value >= 1_000_000L) return (value / 1_000_000f).ToString("0.#") + "M";

        if (value >= 1_000L) return (value / 1_000f).ToString("0.#") + "K";

        return value.ToString();
    }

    //====================== 스캐브 카르마 =================================================
    public const float FENCE_REP_PENALTY_PMC_KILLED_BY_SCAV = -0.15f; // 스캐브런 중 PMC 처치
    public const float FENCE_REP_PENALTY_SCAV_KILLED_BY_PMC = -0.03f; // PMC런 중 스캐브(민간인) 처치
    public const float FENCE_REP_BONUS_SCAV_EXTRACT = 0.02f;          // 스캐브런 추출 성공
    public const float FENCE_REP_PENALTY_SCAV_DEATH = -0.05f;         // 스캐브런 중 탈출 실패(사망/시간초과)
    public const float FENCE_REP_BONUS_KILL_COMMON = 0.004f;          // 스캐브런 중 일반 좀비 처치
    public const float FENCE_REP_BONUS_KILL_EXPLODER = 0.01f;         // 스캐브런 중 폭발 좀비 처치
    public const float FENCE_STAY_MAX_CHANCE = 1f;                    // 카르마 +1일 때, 타겟을 놓친 좀비가 제자리에 머물 확률
    public const float FENCE_KARMA_STOCK_MIN_RATIO = 0.3f;            // 카르마 최저일 때 재고 최소 비율
    public const float FENCE_KARMA_MAX_PRICE_PENALTY = 0.25f;         // 카르마 최저일 때 가격 최대 변동폭

    public float FenceReputation
    {
        get { return _gameData.FenceReputation; }
        set { _gameData.FenceReputation = Mathf.Clamp(value, -1f, 1f); }
    }

    // FenceReputation(-1~+1)을 0~1로 정규화. 스캐브 로드아웃 품질/쿨다운, Fence 상점 재고/가격 등이 공유하는 기준.
    public float GetFenceRepRatio() => Mathf.InverseLerp(-1f, 1f, FenceReputation);

    // 스캐브런 중 좀비 처치 시 카르마 회복. 좀비 종류별로 회복량이 다르다. (MonsterHealth.OnDeath에서 호출)
    public void RegisterKillKarma(Define.MonsterType monsterType)
    {
        if (MissionManager.Mode != RaidMode.Scav) return; // PMC런은 카르마 변화 없음

        float gain;
        switch (monsterType)
        {
            case Define.MonsterType.CommonInfected: gain = FENCE_REP_BONUS_KILL_COMMON; break;
            case Define.MonsterType.Exploder: gain = FENCE_REP_BONUS_KILL_EXPLODER; break;
            default: gain = 0f; break;
        }

        if (gain > 0f) FenceReputation += gain; // 세터가 -1~1로 Clamp
    }

    // 타겟을 놓친 좀비가 수색/배회 없이 제자리에 머물 확률(0~1). 카르마 0 이하면 0, +1이면 FENCE_STAY_MAX_CHANCE.
    public float GetScavStayChance() => Mathf.Clamp01(FenceReputation) * FENCE_STAY_MAX_CHANCE;

    // ── 가격 계산 ────────────────────────────────────────────────────────
    public Define.Currency GetTraderCurrency(TraderData trader)
      => trader.IsNull() == false ? trader.preferredCurrency : Define.Currency.Credit;   // 이 상인과 거래할 때 사용되는 통화

    /// <summary> 상점 구매가  </summary>
    public int GetBuyPrice(TraderData trader, int basePrice)
    {
        if (trader.IsNull() == true) return basePrice;
        float discount = GetTraderLoyaltyDiscount(trader.traderId);
        float price = basePrice * (1f - discount);

        // Fence는 카르마가 낮을수록 더 비싸게 판다
        if (trader.isFence)
        {
            price *= Mathf.Lerp(1f + FENCE_KARMA_MAX_PRICE_PENALTY, 1f, GetFenceRepRatio());
        }

        return Mathf.Max(1, Mathf.RoundToInt(price));
    }

    /// <summary> 상점 구매가 ; 다중통화 </summary>
    public int GetBuyPrice(TraderData trader, ItemData item)
    {
        if (item.IsNull() == true) return 0;
        Define.Currency currency = trader.IsNull() == false ? trader.preferredCurrency : Define.Currency.Credit;
        return GetBuyPrice(trader, item.GetPrice(currency));
    }


    /// <summary> 상점 판매가  </summary>
    public int GetSellPrice(TraderData trader, int basePrice)
    {
        if (trader.IsNull() == true) return basePrice;

        float bonus = GetTraderLoyaltyDiscount(trader.traderId);
        float price = basePrice * (1f + bonus);

        // Fence는 카르마가 낮을수록 매입가를 더 적게 쳐준다
        if (trader.isFence)
        {
            price *= Mathf.Lerp(1f - FENCE_KARMA_MAX_PRICE_PENALTY, 1f, GetFenceRepRatio());
        }

        return Mathf.Max(1, Mathf.RoundToInt(price));
    }



    // 상점 판매가 - 다중통화 버전
    public int GetSellPrice(TraderData trader, ItemData item)
    {
        if (item == null) return 0;
        Define.Currency currency = trader != null ? trader.preferredCurrency : Define.Currency.Credit;
        return GetSellPrice(trader, item.GetPrice(currency));
    }

    // ── 상인별 재고 새로고침 타이머 ───────────────────────────────────────
    // [수정 전] 모든 상인이 3600초 고정 + 남은 초를 세션 메모리에만 들고 있어서
    //          (1) 상인끼리 같은 시각에 갱신되고 (2) 게임을 끄면 타이머가 처음부터 다시 시작했다.
    // [수정 후] 상인마다 간격(TraderData.restockIntervalMinutes)과 "다음 갱신 UTC 시각"을 가진다.
    //          남은 시간 = 다음 갱신 시각 - 지금 이므로, 게임을 꺼 둔 시간도 그대로 흐른다. (GameData에 저장)

    // restockIntervalMinutes가 0인 상인에게 쓰는 기본 간격(분). 상인 Id 1,2,3... 순서로 적용되어 서로 다르다.
    static readonly float[] DEFAULT_RESTOCK_MINUTES = { 60f, 45f, 90f, 120f, 180f };
    const float MIN_RESTOCK_SEC = 60f;                 // 설정 실수(0.001분 등)로 매 프레임 갱신되는 것을 막는 하한
    const float RESTOCK_CHECK_INTERVAL_SEC = 1f;       // 갱신 시각 도래 검사 주기(초). 매 프레임 검사할 필요 없음

    // traderId -> 다음 갱신 시각(UTC Ticks)
    readonly Dictionary<int, long> _nextRestockUtcTicks = new Dictionary<int, long>();
    bool _schedulesSynced;                                    // 데이터 로드 후 모든 상인의 일정을 한 번 잡았는지
    float _restockCheckAccum = RESTOCK_CHECK_INTERVAL_SEC;    // 첫 Tick에서 바로 검사(불러오기 직후 지난 갱신 반영)

    static long NowTicks() => System.DateTime.UtcNow.Ticks;
    static long SecToTicks(float sec) => (long)(sec * System.TimeSpan.TicksPerSecond);
    static float TicksToSec(long ticks) => (float)((double)ticks / System.TimeSpan.TicksPerSecond);

    /// <summary> 상인의 재고 새로고침 간격(초). 상인 에셋 값이 0이면 상인 Id 기준 기본 표를 쓴다. </summary>
    public float GetRestockIntervalSec(int traderId)
    {
        TraderData trader = Managers.Data != null ? Managers.Data.GetTrader(traderId) : null;

        float minutes = trader != null ? trader.restockIntervalMinutes : 0f;
        if (minutes <= 0f)
        {
            int index = Mathf.Abs(traderId - 1) % DEFAULT_RESTOCK_MINUTES.Length;
            minutes = DEFAULT_RESTOCK_MINUTES[index];
        }

        return Mathf.Max(MIN_RESTOCK_SEC, minutes * 60f);
    }

    // 일정이 없으면 새로 잡는다. 처음 잡을 때는 간격의 35~100% 지점에서 시작해 상인끼리 시작 위상도 어긋나게 한다.
    long EnsureRestockSchedule(int traderId)
    {
        if (_nextRestockUtcTicks.TryGetValue(traderId, out long next)) return next;

        float firstDelaySec = GetRestockIntervalSec(traderId) * UnityEngine.Random.Range(0.35f, 1f);
        next = NowTicks() + SecToTicks(firstDelaySec);
        _nextRestockUtcTicks[traderId] = next;
        return next;
    }

    /// <summary> 상인별 재고 새로고침까지 남은 시간(초) </summary>
    public float GetTraderRestockRemaining(int traderId)
    {
        long next = EnsureRestockSchedule(traderId);
        float remain = TicksToSec(next - NowTicks());

        // 기기 시계를 과거로 돌려 타이머를 늘리는 것을 막는다. (남은 시간은 한 주기를 넘을 수 없다)
        float interval = GetRestockIntervalSec(traderId);
        if (remain > interval)
        {
            _nextRestockUtcTicks[traderId] = NowTicks() + SecToTicks(interval);
            remain = interval;
        }

        return Mathf.Max(0f, remain);
    }

    /// <summary> "상점 새로고침" 버튼 클릭 시 호출 - 해당 상인의 카운트다운을 리셋 </summary>
    public void ResetTraderRestock(int traderId)
    {
        _nextRestockUtcTicks[traderId] = NowTicks() + SecToTicks(GetRestockIntervalSec(traderId));
        RefillTraderStock(traderId);
    }

    /// <summary> GameManager.Update에서 매 프레임 호출된다. 시간 계산은 실시간(UTC)이라 deltaTime은 쓰지 않는다. </summary>
    public void Tick(float deltaTime)
    {
        _restockCheckAccum += Time.unscaledDeltaTime;
        if (_restockCheckAccum < RESTOCK_CHECK_INTERVAL_SEC) return;
        _restockCheckAccum = 0f;

        // 상인 에셋은 Resources에서 바로 읽으므로 시트 로드 완료를 기다릴 필요가 없다. (Managers.Data 자체가 아직 없을 때만 대기)
        if (Managers.Data == null) return;

        SyncSchedulesWithData();
        ProcessDueRestocks();
    }

    // 아직 한 번도 열어 보지 않은 상인도 시간이 흐르도록, 로드된 모든 상인의 일정을 한 번 잡아 둔다.
    void SyncSchedulesWithData()
    {
        if (_schedulesSynced) return;

        foreach (TraderData trader in Managers.Data.Traders)
        {
            if (trader != null) EnsureRestockSchedule(trader.traderId);
        }

        _schedulesSynced = true;
    }

    // 갱신 시각이 지난 상인의 재고를 새로고침한다.
    // 게임을 꺼 둔 동안 여러 주기가 지났더라도 재고는 한 번만 새로 채우고,
    // 다음 갱신 시각은 원래 주기(위상)를 유지한 채 "지금 이후"로 맞춘다.
    void ProcessDueRestocks()
    {
        if (_nextRestockUtcTicks.Count == 0) return;

        long now = NowTicks();
        List<int> dueTraders = null;
        foreach (KeyValuePair<int, long> pair in _nextRestockUtcTicks)
        {
            if (pair.Value > now) continue;

            if (dueTraders == null) dueTraders = new List<int>();
            dueTraders.Add(pair.Key);
        }

        if (dueTraders == null) return;

        foreach (int traderId in dueTraders)
        {
            long intervalTicks = SecToTicks(GetRestockIntervalSec(traderId));
            long missedCycles = (now - _nextRestockUtcTicks[traderId]) / intervalTicks + 1;
            _nextRestockUtcTicks[traderId] += missedCycles * intervalTicks;

            RefillTraderStock(traderId);
        }
    }

    // ── 상인별 아이템 재고(수량) ──────────────────────────────────────────
    readonly Dictionary<int, Dictionary<int, int>> _traderItemStock = new Dictionary<int, Dictionary<int, int>>();

    /// <summary> 현재 남은 재고. maxStock이 -1(무제한)이면 -1을 그대로 반환. </summary>
    public int GetItemStock(TraderData trader, int itemId)
    {
        if (trader.IsNull() == true) return -1;

        // Fence는 시트의 maxStock이 아니라, 갱신 때 뽑힌 진열 목록(FenceOffer)의 남은 수량을 쓴다.
        // (카르마에 따른 진열 수량 감소는 RollFenceOffers에서 이미 반영)
        if (trader.isFence)
            return TryGetFenceOffer(trader, itemId, out FenceOffer offer) ? offer.remain : 0;

        int maxStock = trader.GetMaxStock(itemId);
        if (maxStock < 0) return -1; // 무제한

        if (!_traderItemStock.TryGetValue(trader.traderId, out Dictionary<int, int> perItem))
        {
            perItem = new Dictionary<int, int>();
            _traderItemStock[trader.traderId] = perItem;
        }

        if (!perItem.TryGetValue(itemId, out int remain))
        {
            remain = maxStock;
            perItem[itemId] = remain;
        }

        return remain;
    }

    /// <summary> 
    /// 구매 시 재고 차감 시도. 무제한 재고면 항상 true. 
    /// 부족하면 false(호출부에서 수량 클램프해서 미리 방지하는 걸 권장).
    /// </summary>
    public bool ConsumeItemStock(TraderData trader, int itemId, int count)
    {
        if (trader.IsNull() == true || count <= 0) return true;

        if (trader.isFence)
        {
            if (!TryGetFenceOffer(trader, itemId, out FenceOffer fenceOffer) || fenceOffer.remain < count)
                return false;

            fenceOffer.remain -= count;
            return true;
        }

        int maxStock = trader.GetMaxStock(itemId);

        if (maxStock < 0) return true; // 무제한

        int remain = GetItemStock(trader, itemId);
        if (remain < count) return false;

        _traderItemStock[trader.traderId][itemId] = remain - count;
        return true;
    }

    /// <summary>
    /// 상점 새로고침(수동/자동 공통) 
    /// 캐시를 비워서 다음 GetItemStock 호출 때 maxStock으로 재충전되게
    /// </summary>
    public void RefillTraderStock(int traderId)
    {
        if (_traderItemStock.TryGetValue(traderId, out Dictionary<int, int> perItem))
        {
            perItem.Clear();
        }

        // Fence: 진열 목록을 버린다. 다음 GetFenceOffers 호출 때 새로 무작위로 뽑힌다.
        _fenceOffers.Remove(traderId);

        // 열려 있는 상점 UI가 목록을 다시 그리도록 알린다. (자연 갱신 타이머 종료 시에도 호출됨)
        Restocked?.Invoke(traderId);
    }

    /// <summary> 상인 재고가 갱신될 때(타이머 종료/수동 새로고침) 발생. 인자는 traderId. </summary>
    public static event System.Action<int> Restocked;

    #region === Fence 중고 진열 ================================================== 
    public const float FENCE_KARMA_CONDITION_SHIFT = 0.10f; // 카르마 최저/최고일 때 내구도 범위가 이동하는 폭(±)
    public const int FENCE_STACK_MIN = 3;                    // 내구도 없는 아이템(탄약/의료품 등) 진열 수량 최소
    public const int FENCE_STACK_MAX = 15;                   // 내구도 없는 아이템 진열 수량 최대
    public const int FENCE_AMMO_MIN = 30;                    // 탄약 진열 수량 최소
    public const int FENCE_AMMO_MAX = 90;                    // 탄약 진열 수량 최대

    /// <summary> Fence가 이번 갱신 주기에 진열한 상품 1종. (세이브 대상이라 Serializable) </summary>
    [System.Serializable]
    public class FenceOffer
    {
        public int itemId;
        public bool hasCondition;   // 무기/방어구처럼 내구도를 가지는 상품인지
        public float condition = 1f; // 내구도 비율 0~1 (hasCondition일 때만 의미 있음)
        public int maxCount;         // 진열 시작 수량
        public int remain;           // 남은 수량
    }

    // 세션 동안만 유지(세이브 대상 아님). traderId -> 현재 진열 목록
    readonly Dictionary<int, List<FenceOffer>> _fenceOffers = new Dictionary<int, List<FenceOffer>>();

    /// <summary> Fence의 현재 진열 목록. 아직 없으면(첫 조회/갱신 직후) 이 시점에 새로 뽑는다. </summary>
    public IReadOnlyList<FenceOffer> GetFenceOffers(TraderData trader)
    {
        if (trader.IsNull() == true || trader.isFence == false) return null;

        if (!_fenceOffers.TryGetValue(trader.traderId, out List<FenceOffer> offers))
        {
            offers = RollFenceOffers(trader);
            _fenceOffers[trader.traderId] = offers;
        }

        return offers;
    }

    public bool TryGetFenceOffer(TraderData trader, int itemId, out FenceOffer offer)
    {
        offer = null;

        IReadOnlyList<FenceOffer> offers = GetFenceOffers(trader);
        if (offers == null) return false;

        for (int i = 0; i < offers.Count; i++)
        {
            if (offers[i].itemId != itemId) continue;

            offer = offers[i];
            return true;
        }

        return false;
    }

    /// <summary>
    /// 시트에 Fence 판매 목록이 없을 때 쓰는 기본 풀.
    /// 판매가가 있는 아이템 전체(무기, 방어구, 탄약, 탄창, 의료품, 잡템)를 모은다.
    /// 퀘스트 아이템과 열쇠는 퀘스트를 건너뛰는 데 쓸 수 있어서 제외한다.
    /// </summary>
    List<int> BuildDefaultFencePool()
    {
        List<int> pool = new List<int>();

        foreach (ItemData item in Managers.Data.GetAllItems())
        {
            if (item == null) continue;
            if (item.itemPrice <= 0) continue;                       // 비매품 제외
            if (item.isQuestItem) continue;
            if (item.itemType == Define.ItemType.Unknown || item.itemType == Define.ItemType.Key) continue;

            pool.Add(item.id);
        }

        return pool;
    }

    // 아이템 종류별 진열 수량. 한 개씩만 의미 있는 장비류는 1개, 소모품/탄약은 여러 개.
    int RollFenceCount(ItemData data, int sheetMax)
    {
        if (sheetMax >= 0) return sheetMax;                           // 시트에서 수량을 지정했으면 그대로

        switch (data.itemType)
        {
            case Define.ItemType.Ammo: return Random.Range(FENCE_AMMO_MIN, FENCE_AMMO_MAX + 1);
            case Define.ItemType.Use:
            case Define.ItemType.Junk: return Random.Range(FENCE_STACK_MIN, FENCE_STACK_MAX + 1);
            case Define.ItemType.Magazine: return Random.Range(1, 4);
            default: return 1;                  // 무기/방어구(내구도 없는 모자·가방 포함)
        }
    }

    // 풀(시트의 stockEntries, 없으면 기본 풀)에서 가중치 랜덤으로 N종을 뽑는다.
    // - 내구도를 가진 상품(무기/방어구)은 가중치(fenceUsedItemWeight)가 높아 "중고 장비"가 자주 나오지만,
    //   나머지 아이템도 같은 풀에서 뽑히므로 구성은 매번 달라진다.
    // - 내구도를 가진 상품은 내구도 비율을 굴려 중고 상태로 진열한다.
    // - 카르마가 높을수록 종류 수가 많고(최저 30%), 내구도 범위가 위로 이동한다.
    List<FenceOffer> RollFenceOffers(TraderData trader)
    {
        List<FenceOffer> result = new List<FenceOffer>();

        // 시트 Shop 탭에 Fence 행이 채워져 있으면 그 목록을 쓰고, 비어 있으면 아이템 DB에서 자동으로 만든다.
        List<int> pool = new List<int>(trader.GetAllStockItemIds());

        if (pool.Count == 0)
        {
            pool = BuildDefaultFencePool();
        }

        // 후보(아이템 데이터 + 가중치). 아이템 데이터가 없는 ID는 건너뛴다.
        List<ItemData> candidates = new List<ItemData>();
        List<float> weights = new List<float>();
        float usedWeight = Mathf.Max(0.1f, trader.fenceUsedItemWeight);

        foreach (int id in pool)
        {
            if (Managers.Data.TryGetItem(id, out ItemData data) == false) continue;

            candidates.Add(data);
            weights.Add(FenceStockRules.SupportsCondition(data) ? usedWeight : 1f);
        }

        if (candidates.Count == 0)
        {
            Debug.LogWarning($"[Fence] 판매 후보가 없습니다. 아이템 DB에 판매가가 있는 아이템이 있는지 확인하세요. (Id={trader.traderId})");
            return result;
        }

        float repRatio = GetFenceRepRatio();

        int minOffer = Mathf.Max(1, Mathf.Min(trader.fenceMinOfferCount, trader.fenceMaxOfferCount));
        int maxOffer = Mathf.Max(minOffer, trader.fenceMaxOfferCount);
        int baseCount = Random.Range(minOffer, maxOffer + 1);
        int targetCount = Mathf.Clamp(
            Mathf.RoundToInt(baseCount * Mathf.Lerp(FENCE_KARMA_STOCK_MIN_RATIO, 1f, repRatio)), 1, candidates.Count);

        float condMin = Mathf.Min(trader.fenceMinCondition, trader.fenceMaxCondition);
        float condMax = Mathf.Max(trader.fenceMinCondition, trader.fenceMaxCondition);
        float shift = Mathf.Lerp(-FENCE_KARMA_CONDITION_SHIFT, FENCE_KARMA_CONDITION_SHIFT, repRatio);

        // 가중치 추첨(비복원): 한 번 뽑은 후보는 목록에서 빼서 중복 진열을 막는다.
        while (result.Count < targetCount && candidates.Count > 0)
        {
            float total = 0f;
            for (int i = 0; i < weights.Count; i++) total += weights[i];

            float roll = Random.value * total;
            int pickIndex = candidates.Count - 1;

            for (int i = 0; i < weights.Count; i++)
            {
                roll -= weights[i];
                if (roll <= 0f) { pickIndex = i; break; }
            }

            ItemData data = candidates[pickIndex];
            candidates.RemoveAt(pickIndex);
            weights.RemoveAt(pickIndex);

            FenceOffer offer = new FenceOffer { itemId = data.id };

            if (FenceStockRules.SupportsCondition(data))
            {
                offer.hasCondition = true;
                offer.condition = Mathf.Clamp(Random.Range(condMin, condMax) + shift, 0.05f, 1f);
                offer.maxCount = 1; // 중고 장비는 개체마다 상태가 다르므로 1개씩 진열
            }
            else
            {
                offer.maxCount = Mathf.Max(1, RollFenceCount(data, trader.GetMaxStock(data.id)));
            }

            offer.remain = offer.maxCount;
            result.Add(offer);
        }

        return result;
    }
    #endregion

    #region === 상인별 아이템 누적 구매 횟수 ================================================== 
    readonly Dictionary<int, Dictionary<int, int>> _traderItemPurchasedTotal = new Dictionary<int, Dictionary<int, int>>();

    /// <summary> 상인별 아이템 누적 구매 횟수를 반환합니다. </summary>
    public int GetPurchasedCount(TraderData trader, int itemId)
    {
        if (trader == null) return 0;
        if (!_traderItemPurchasedTotal.TryGetValue(trader.traderId, out Dictionary<int, int> perItem)) return 0;
        return perItem.TryGetValue(itemId, out int count) ? count : 0;
    }

    /// <summary> 남은 구매 가능 수량. 제한이 없으면 -1. </summary>
    public int GetRemainingBuyLimit(TraderData trader, int itemId)
    {
        if (trader == null) return -1;

        int maxBuyLimit = trader.GetMaxBuyLimit(itemId);
        if (maxBuyLimit < 0) return -1; // 제한 없음

        int remain = maxBuyLimit - GetPurchasedCount(trader, itemId);
        return Mathf.Max(0, remain);
    }

    /// <summary> 상인별 아이템 누적 구매 횟수를 증가시킵니다. </summary>
    public void AddPurchasedCount(TraderData trader, int itemId, int count)
    {
        if (trader == null || count <= 0) return;

        if (!_traderItemPurchasedTotal.TryGetValue(trader.traderId, out Dictionary<int, int> perItem))
        {
            perItem = new Dictionary<int, int>();
            _traderItemPurchasedTotal[trader.traderId] = perItem;
        }

        perItem.TryGetValue(itemId, out int current);
        perItem[itemId] = current + count;
    }
    #endregion  
    #region === 새로고침 상태 저장/복원 ==================================================
    /// <summary>
    /// 저장 직전에 호출된다. 상인별 다음 갱신 시각 + 남은 재고 + Fence 진열 + 누적 구매 횟수를 세이브용 목록으로 바꾼다.
    /// (재고/진열도 같이 저장해야 "타이머는 남았는데 재고만 다시 채워지는" 불일치가 없다)
    /// </summary>
    public List<TraderRestockSave> ExportRestockState()
    {
        HashSet<int> traderIds = new HashSet<int>(_nextRestockUtcTicks.Keys);
        foreach (int id in _traderItemStock.Keys) traderIds.Add(id);
        foreach (int id in _fenceOffers.Keys) traderIds.Add(id);
        foreach (int id in _traderItemPurchasedTotal.Keys) traderIds.Add(id);

        List<TraderRestockSave> result = new List<TraderRestockSave>();
        foreach (int traderId in traderIds)
        {
            TraderRestockSave save = new TraderRestockSave { traderId = traderId };

            if (_nextRestockUtcTicks.TryGetValue(traderId, out long next))
                save.nextRestockUtcTicks = next;

            if (_traderItemStock.TryGetValue(traderId, out Dictionary<int, int> stock))
                save.stocks = GameManager.ToDictionary<int, int>(stock);

            if (_traderItemPurchasedTotal.TryGetValue(traderId, out Dictionary<int, int> purchased))
                save.purchases = GameManager.ToDictionary<int, int>(purchased);

            if (_fenceOffers.TryGetValue(traderId, out List<FenceOffer> offers))
                save.fenceOffers = new List<FenceOffer>(offers);

            result.Add(save);
        }

        return result;
    }

    /// <summary>
    /// 생성자에서 호출된다. 저장된 상태를 되돌린다. 지난 갱신을 반영하는 일(재고 새로고침)은
    /// 상인 데이터(간격)가 로드된 뒤 첫 Tick의 ProcessDueRestocks가 처리한다.
    /// </summary>
    void ImportRestockState(List<TraderRestockSave> saved)
    {
        if (saved == null) return;

        foreach (TraderRestockSave save in saved)
        {
            if (save == null) continue;

            if (save.nextRestockUtcTicks > 0)
                _nextRestockUtcTicks[save.traderId] = save.nextRestockUtcTicks;

            if (save.stocks != null && save.stocks.Count > 0)
                _traderItemStock[save.traderId] = GameManager.FromDictionary<int, int>(save.stocks);

            if (save.purchases != null && save.purchases.Count > 0)
                _traderItemPurchasedTotal[save.traderId] = GameManager.FromDictionary<int, int>(save.purchases);

            if (save.fenceOffers != null && save.fenceOffers.Count > 0)
                _fenceOffers[save.traderId] = new List<FenceOffer>(save.fenceOffers);
        }
    }
    #endregion
}