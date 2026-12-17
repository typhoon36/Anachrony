using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class GameData
{
    public int saveVersion = SaveManager.CURRENT_SAVE_VERSION;

    public string Name;
    public Define.Faction PlayerFaction;

    public float Exp;
    public float TotalExp;

    public int Level;
    public int Hp;
    public int MaxHp;

    public int STR;
    public int MoveSpeed;

    /// <summary>
    /// 스킬 진행도
    /// !---- Dictionary를 6.3 이후 NonSerialized로 선언해야 JsonUtility가 직렬화하지 않음.
    /// </summary>
    [NonSerialized] public Dictionary<int, SkillProgress> SkillProgress = new Dictionary<int, SkillProgress>();

    public List<DataDictionary<int, SkillProgress>> SkillProgressData = new List<DataDictionary<int, SkillProgress>>();

    #region 스킬 성장 (사용량 기반)
    public float StrSkillExp;
    public int StrSkillLevel;
    public float EnduranceSkillExp;
    public int EnduranceSkillLevel;
    public float VitalitySkillExp;
    public int VitalitySkillLevel;
    public float MetabolismSkillExp;
    public int MetabolismSkillLevel;
    public float AttentionSkillExp;
    public int AttentionSkillLevel;
    #endregion

    #region add Health
    public int Thirst;
    public int MaxThirst;
    public int Hunger;
    public int MaxHunger;
    #endregion

    public int Stamina;
    public int MaxStamina;

    public int Gold;

    public LifetimeStats LifetimeStats = new LifetimeStats();

    [NonSerialized]
    public Dictionary<Define.Currency, int> Wallet
        = new Dictionary<Define.Currency, int>();
    public List<DataDictionary<Define.Currency, int>> WalletData
        = new List<DataDictionary<Define.Currency, int>>();

    public bool hasReceivedStarterKit = false;

    public Vector3 CurrentPos = Vector3.zero;

    [NonSerialized]
    public Dictionary<Define.BodyPart, BodyPartHealth> BodyParts
        = new Dictionary<Define.BodyPart, BodyPartHealth>();

    public List<DataDictionary<Define.BodyPart, BodyPartHealth>> BodyPartsData =
        new List<DataDictionary<Define.BodyPart, BodyPartHealth>>();

    // 캐릭터 기본 부위
    [NonSerialized]
    public Dictionary<Define.DefaultPart, SkinnedData> DefaultPart
        = new Dictionary<Define.DefaultPart, SkinnedData>();

    // Scene 퀵슬롯
    [NonSerialized]
    public Dictionary<int, ItemData> QuickSlotList
        = new Dictionary<int, ItemData>();

    // 현재 장착한 장비
    [NonSerialized]
    public Dictionary<Define.ArmorType, ArmorItemData> CurrentArmor
        = new Dictionary<Define.ArmorType, ArmorItemData>();

    // 현재 인벤토리 아이템
    [NonSerialized]
    public Dictionary<int, ItemData> InvenItem =
        new Dictionary<int, ItemData>();

    // 퀘스트 아이템 전용 창고
    [NonSerialized]
    public Dictionary<int, ItemData> QuestStorageItem = new Dictionary<int, ItemData>();

    // 파우치 (보안 컨테이너: ArmorType.SecureContainer 슬롯 장착 아이템 내용물, 사망해도 유지)
    [NonSerialized]
    public Dictionary<int, ItemData> PouchItem = new Dictionary<int, ItemData>();

    // 전술조끼(Rig/Vest) 내용물. PouchItem과 동일 패턴(런타임 전용, 씬 전환 간 유지 목적).
    // 저장은 InventoryPersistence가 타입별 리스트(Use/Weapon/Armor + ExtraItemSave)로 변환한다.
    [NonSerialized]
    public Dictionary<int, ItemData> RigItem = new Dictionary<int, ItemData>();

    // 주머니(Pocket) 내용물. 위와 동일한 런타임 전용 패턴.
    [NonSerialized]
    public Dictionary<int, ItemData> PocketItem = new Dictionary<int, ItemData>();

    // 배낭(Backpack) 내용물. 사망 시 손실 대상(RiskContainers)이지만, 개별 아이템이 보험 가입돼 있으면
    // 원작처럼 회수 대기열로 들어가야 하므로(위키: 컨테이너 자체가 아니라 "기어 타입" 아이템은
    // 어디에 들어있든 개별 보험 가능) 보험 화면 스캔 대상에 필요.
    [NonSerialized]
    public Dictionary<int, ItemData> BackpackItem = new Dictionary<int, ItemData>();

    // 상인별 우호도 (traderId -> 누적 수치). GetTraderLoyaltyLevel()에서 1~3 레벨로 변환.
    [NonSerialized]
    public Dictionary<int, float> TraderLoyalty = new Dictionary<int, float>();

    public List<DataDictionary<int, float>> TraderLoyaltyData =
        new List<DataDictionary<int, float>>();

    // 상인별 누적 거래량(구매+판매 총액, RUB 환산 아님 - 통화별 액면가 그대로 누적).
    // 로열티 레벨업이 "캐릭터 레벨 + 평판 + 해당 상인 누적 지출액" 3조건을
    // 동시에 요구하므로, 이 값이 더 이상 UI 표시 전용이 아니라 GetTraderLoyaltyLevel()의 게이팅
    // 조건으로도 쓰인다. 진행에 영향을 주는 값이 됐으므로 세이브 대상으로 전환함(과거엔 NonSerialized
    // 런타임 전용 필드였음 - 재접속하면 초기화되는 버그가 있었음).
    [NonSerialized]
    public Dictionary<int, long> TraderTradeVolume = new Dictionary<int, long>();

    public List<DataDictionary<int, long>> TraderTradeVolumeData =
        new List<DataDictionary<int, long>>();

    #region 인벤 Save 용도 
    [NonSerialized]
    public Dictionary<int, UseItemData> InvenUseItem = new Dictionary<int, UseItemData>();
    [NonSerialized]
    public Dictionary<int, WeaponItemData> InvenWeaponItem = new Dictionary<int, WeaponItemData>();
    [NonSerialized]
    public Dictionary<int, ArmorItemData> InvenArmorItem = new Dictionary<int, ArmorItemData>();
    #endregion

    #region 파우치/리그/주머니 Save 용도 (InvenItem과 동일 패턴 - 타입별 분할 스크래치 딕셔너리)
    [NonSerialized]
    public Dictionary<int, UseItemData> PouchUseItem = new Dictionary<int, UseItemData>();
    [NonSerialized]
    public Dictionary<int, WeaponItemData> PouchWeaponItem = new Dictionary<int, WeaponItemData>();
    [NonSerialized]
    public Dictionary<int, ArmorItemData> PouchArmorItem = new Dictionary<int, ArmorItemData>();

    [NonSerialized]
    public Dictionary<int, UseItemData> RigUseItem = new Dictionary<int, UseItemData>();
    [NonSerialized]
    public Dictionary<int, WeaponItemData> RigWeaponItem = new Dictionary<int, WeaponItemData>();
    [NonSerialized]
    public Dictionary<int, ArmorItemData> RigArmorItem = new Dictionary<int, ArmorItemData>();

    [NonSerialized]
    public Dictionary<int, UseItemData> PocketUseItem = new Dictionary<int, UseItemData>();
    [NonSerialized]
    public Dictionary<int, WeaponItemData> PocketWeaponItem = new Dictionary<int, WeaponItemData>();
    [NonSerialized]
    public Dictionary<int, ArmorItemData> PocketArmorItem = new Dictionary<int, ArmorItemData>();

    [NonSerialized]
    public Dictionary<int, UseItemData> BackpackUseItem = new Dictionary<int, UseItemData>();
    [NonSerialized]
    public Dictionary<int, WeaponItemData> BackpackWeaponItem = new Dictionary<int, WeaponItemData>();
    [NonSerialized]
    public Dictionary<int, ArmorItemData> BackpackArmorItem = new Dictionary<int, ArmorItemData>();
    #endregion

    #region 퀘스트 창고 Save 용도
    [NonSerialized]
    public Dictionary<int, UseItemData> QuestStorageUseItem = new Dictionary<int, UseItemData>();
    [NonSerialized]
    public Dictionary<int, WeaponItemData> QuestStorageWeaponItem = new Dictionary<int, WeaponItemData>();
    [NonSerialized]
    public Dictionary<int, ArmorItemData> QuestStorageArmorItem = new Dictionary<int, ArmorItemData>();
    #endregion

    #region Dictionary 세이브
    public List<DataDictionary<Define.DefaultPart, SkinnedData>> DefaultPartData =
        new List<DataDictionary<Define.DefaultPart, SkinnedData>>();

    public List<DataDictionary<int, ItemData>> QuickSlotListData =
        new List<DataDictionary<int, ItemData>>();

    // 퀵슬롯 배정 저장용: 슬롯 번호 → 아이템 ID.
    // ItemData는 abstract라 JsonUtility(다형성 미지원)로는 아이템 본체가 복원되지 않는다.
    // 그래서 ID만 저장하고, 로드 후 인벤토리의 실제 아이템에 다시 연결한다. (GameStateRestorer.RestoreQuickSlots)
    public List<DataDictionary<int, int>> QuickSlotItemIdData =
        new List<DataDictionary<int, int>>();

    public List<DataDictionary<Define.ArmorType, ArmorItemData>> CurrentArmorData =
        new List<DataDictionary<Define.ArmorType, ArmorItemData>>();

    public List<DataDictionary<int, UseItemData>> InvenUseItemData =
        new List<DataDictionary<int, UseItemData>>();

    public List<DataDictionary<int, WeaponItemData>> InvenWeaponItemData =
        new List<DataDictionary<int, WeaponItemData>>();

    public List<DataDictionary<int, ArmorItemData>> InvenArmorItemData =
        new List<DataDictionary<int, ArmorItemData>>();

    public List<DataDictionary<int, UseItemData>> QuestStorageUseItemData =
        new List<DataDictionary<int, UseItemData>>();

    public List<DataDictionary<int, WeaponItemData>> QuestStorageWeaponItemData =
        new List<DataDictionary<int, WeaponItemData>>();

    public List<DataDictionary<int, ArmorItemData>> QuestStorageArmorItemData =
        new List<DataDictionary<int, ArmorItemData>>();

    // 보안 컨테이너 세이브용
    public List<DataDictionary<int, UseItemData>> PouchUseItemData =
        new List<DataDictionary<int, UseItemData>>();
    public List<DataDictionary<int, WeaponItemData>> PouchWeaponItemData =
        new List<DataDictionary<int, WeaponItemData>>();
    public List<DataDictionary<int, ArmorItemData>> PouchArmorItemData =
        new List<DataDictionary<int, ArmorItemData>>();

    // 전술조끼(Rig) 세이브용
    public List<DataDictionary<int, UseItemData>> RigUseItemData =
        new List<DataDictionary<int, UseItemData>>();
    public List<DataDictionary<int, WeaponItemData>> RigWeaponItemData =
        new List<DataDictionary<int, WeaponItemData>>();
    public List<DataDictionary<int, ArmorItemData>> RigArmorItemData =
        new List<DataDictionary<int, ArmorItemData>>();

    // 주머니(Pocket) 세이브용
    public List<DataDictionary<int, UseItemData>> PocketUseItemData =
        new List<DataDictionary<int, UseItemData>>();
    public List<DataDictionary<int, WeaponItemData>> PocketWeaponItemData =
        new List<DataDictionary<int, WeaponItemData>>();
    public List<DataDictionary<int, ArmorItemData>> PocketArmorItemData =
        new List<DataDictionary<int, ArmorItemData>>();

    // 배낭(Backpack) 세이브용
    public List<DataDictionary<int, UseItemData>> BackpackUseItemData =
        new List<DataDictionary<int, UseItemData>>();
    public List<DataDictionary<int, WeaponItemData>> BackpackWeaponItemData =
        new List<DataDictionary<int, WeaponItemData>>();
    public List<DataDictionary<int, ArmorItemData>> BackpackArmorItemData =
        new List<DataDictionary<int, ArmorItemData>>();
    #endregion

    #region 탄약/탄창/열쇠/잡템 Save 용도 (저장소별 1개씩. 구버전 세이브엔 없어도 기본값 유지)
    public ExtraItemSave InvenExtra = new ExtraItemSave();
    public ExtraItemSave QuestStorageExtra = new ExtraItemSave();
    public ExtraItemSave PouchExtra = new ExtraItemSave();
    public ExtraItemSave RigExtra = new ExtraItemSave();
    public ExtraItemSave PocketExtra = new ExtraItemSave();
    public ExtraItemSave BackpackExtra = new ExtraItemSave();
    #endregion

    // 현재 무기 (주무기 1)
    public WeaponItemData CurrentWeapon;

    // 주무기 2 (보험 화면 "주무기 2" 칸 대응).
    public WeaponItemData SecondaryWeapon;

    // 권총(권총집). CurrentWeapon/SecondaryWeapon과 동일 패턴으로 별도 필드로 분리 관리.
    // (근접무기/칼집은 요구사항상 여전히 미지원 - 필드 추가하지 않음)
    public WeaponItemData PistolWeapon;

    // 현재 퀘스트
    public List<QuestData> CurrentQuest = new List<QuestData>();

    // 클리어한 퀘스트
    public List<QuestData> ClearQuest = new List<QuestData>();


    // 보험 회수 대기열 (사망 시 보험 가입된 아이템이 여기 저장됨, 시간 경과 후 메신저에서 수령 가능 상태로 전환)
    public List<InsuranceEntry> InsuranceQueue = new List<InsuranceEntry>();

    // 반환 시각이 도래해 메신저 우편함에서 대기 중인(아직 플레이어가 "받기"를 누르지 않은) 아이템들
    public List<InsuranceEntry> InsuranceMailbox = new List<InsuranceEntry>();

    // 완료된 퀘스트의 대사+보상이 지급되지 않은 채 대기 중인 메신저 우편함 (QuestMailService)
    public List<QuestMailEntry> QuestMailbox = new List<QuestMailEntry>();

    // 스캐브런 재입장 쿨다운 종료 시각(Ticks). 0이면 즉시 가능.
    public long ScavCooldownEndTicks = 0;

    // 상인별 재고 새로고침 상태: 다음 갱신 시각(UTC Ticks) + 남은 재고 + Fence 진열 + 누적 구매 횟수.
    // 시각을 "절대 시각"으로 저장하므로 게임을 꺼 둔 시간도 흐른 것으로 계산된다. (TraderService.ExportRestockState / ImportRestockState)
    // 구버전 세이브엔 없어도 빈 목록으로 시작한다.
    public List<TraderRestockSave> TraderRestockData = new List<TraderRestockSave>();

    // 스캐브 카르마(Fence 평판). -1(최악) ~ +1(최고), 0이 중립 시작값.
    // 스캐브로 PMC를 죽이거나 PMC로 스캐브(민간인)를 죽이면 하락, 스캐브런 추출 성공 시 소폭 회복.
    // ScavService의 로드아웃 품질/쿨다운 계산에 사용된다.
    public float FenceReputation = 0f;
}

/// <summary>
/// 상인 1명의 재고 새로고침 저장 묶음. JsonUtility는 Dictionary를 못 쓰므로 DataDictionary 리스트로 담는다.
/// </summary>
[Serializable]
public class TraderRestockSave
{
    public int traderId;
    public long nextRestockUtcTicks;                                                      // 0이면 일정 없음(다음에 새로 잡는다)
    public List<DataDictionary<int, int>> stocks = new List<DataDictionary<int, int>>();      // itemId -> 남은 재고
    public List<DataDictionary<int, int>> purchases = new List<DataDictionary<int, int>>();   // itemId -> 누적 구매 횟수
    public List<TraderService.FenceOffer> fenceOffers = new List<TraderService.FenceOffer>(); // Fence 진열 목록
}

/// <summary>
/// 저장소 1개의 탄약/탄창/열쇠/잡템 직렬화 묶음.
/// JsonUtility는 다형성을 못 쓰므로 구체 타입별 리스트로 나눠 담는다.
/// </summary>
[Serializable]
public class ExtraItemSave
{
    public List<DataDictionary<int, AmmoItemData>> Ammo = new List<DataDictionary<int, AmmoItemData>>();
    public List<DataDictionary<int, MagazineItemData>> Magazine = new List<DataDictionary<int, MagazineItemData>>();
    public List<DataDictionary<int, KeyItemData>> Key = new List<DataDictionary<int, KeyItemData>>();
    public List<DataDictionary<int, JunkItemData>> Junk = new List<DataDictionary<int, JunkItemData>>();
}