using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;

/*
/// 스캐브 전용 장비와 쿨다운을 관리합니다.
/// </summary>
/// <remarks>
/// 스캐브 장비는 PMC 장비와 분리된 임시 장비입니다.
/// 스캐브 레이드 시작 시 PMC 장비를 백업하고 랜덤 장비를 장착하며,
/// 레이드 종료 시 기존 PMC 장비를 복구합니다.
*/
[Serializable]
public class ScavService
{
    /// <summary>
    /// 스캐브 레이드 종료 후 기본 쿨다운 시간입니다.
    /// </summary>
    public const float DEFAULT_COOLDOWN_SEC = 900f;

    /// <summary>
    /// 쿨다운 종료 시각입니다.
    /// </summary>
    long _cooldownEndTicks;

    /// <summary>
    /// 스캐브 레이드 시작 전 PMC 무기 백업 데이터입니다.
    /// </summary>
    WeaponItemData _backupWeapon;

    /// <summary>
    /// 스캐브 레이드 시작 전 PMC 방어구 백업 데이터입니다.
    /// </summary>
    Dictionary<Define.ArmorType, ArmorItemData> _backupArmor;

    /// <summary>
    /// PMC 장비 백업 여부입니다.
    /// </summary>
    bool _hasBackup;

    // 스캐브 레이드 동안 PMC의 부무기/권총/퀵슬롯/소지 컨테이너 내용물 백업
    WeaponItemData _bkSecondary, _bkPistol;
    Dictionary<int, ItemData> _bkRig, _bkPocket, _bkBackpack, _bkPouch, _bkQuick;

    // 스캐브 레이드 동안 PMC의 허기/갈증/부위별 체력 백업 (스캐브 레이드가 PMC 수치를 깎지 않게 한다)
    int _bkHunger, _bkThirst, _bkMaxHunger, _bkMaxThirst;
    Dictionary<Define.BodyPart, BodyPartHealth> _bkBody;

    /// <summary>스캐브 로드아웃이 적용 중인지 (PMC 백업이 있는 동안 true)</summary>
    public bool IsScavLoadoutActive => _hasBackup;

    /// <summary>
    /// 추첨에 성공했는지 여부입니다. (데이터 미로드 상태의 빈 결과가 캐시되는 것을 막는다)
    /// </summary>
    bool _rolledOk;

    /// <summary>
    /// 맵 선택 화면에서 미리 추첨한 스캐브 무기입니다. 레이드 시작 시 그대로 지급됩니다.
    /// </summary>
    WeaponItemData _pendingWeapon;

    /// <summary>
    /// 맵 선택 화면에서 미리 추첨한 스캐브 방어구입니다. 레이드 시작 시 그대로 지급됩니다.
    /// </summary>
    Dictionary<Define.ArmorType, ArmorItemData> _pendingArmor;

    /// <summary>
    /// 스캐브 서비스를 생성합니다.
    /// </summary>
    /// <param name="savedCooldownEndTicks">
    /// 저장된 쿨다운 종료 시각입니다.
    /// </param>
    public ScavService(long savedCooldownEndTicks)
    {
        _cooldownEndTicks = savedCooldownEndTicks;
    }

    /// <summary>
    /// 쿨다운 종료 시각을 반환합니다.
    /// </summary>
    public long CooldownEndTicks
    {
        get
        {
            return _cooldownEndTicks;
        }
    }

    // 현재 스캐브 레이드에 입장할 수 있는지
    public bool IsAvailable
    {
        get
        {
            // UTC기준으로 계산
            return DateTime.UtcNow.Ticks >= _cooldownEndTicks;
        }
    }

    public float RemainingCooldownSec
    {
        get
        {
            long remain =
                _cooldownEndTicks -
                DateTime.UtcNow.Ticks;

            return remain <= 0
                ? 0f
                : (float)TimeSpan
                    .FromTicks(remain)
                    .TotalSeconds;
        }
    }

    /// <summary>
    /// 맵 선택 화면 미리보기용 스캐브 방어구입니다.
    /// 한 번 추첨하면 레이드를 시작할 때까지 같은 결과를 반환합니다.
    /// (보여준 장비 == 실제 지급 장비, 재진입 리롤 방지)
    /// </summary>
    public Dictionary<Define.ArmorType, ArmorItemData> PreviewArmor
    {
        get
        {
            EnsureRolled();
            return _pendingArmor;
        }
    }

    /// <summary>
    /// 아직 추첨하지 않았다면 스캐브 무기/방어구를 한 번 추첨합니다.
    /// </summary>
    void EnsureRolled()
    {
        // 이미 성공적으로 추첨했다면 그대로 사용한다.
        if (_pendingArmor != null && _rolledOk)
        {
            return;
        }

        _pendingWeapon =
            RollRandomWeapon();

        _pendingArmor =
            new Dictionary<Define.ArmorType, ArmorItemData>();

        bool anyRolled = false;

        foreach (Define.ArmorType type in
                 Enum.GetValues(typeof(Define.ArmorType)))
        {
            if (type == Define.ArmorType.Unknown ||
                type == Define.ArmorType.MaxCount ||
                type == Define.ArmorType.SecureContainer ||   // 스캐브는 보안 컨테이너가 없다
                type == Define.ArmorType.Chest)               // 스캐브는 방탄복을 착용하지 않는다
            {
                continue;
            }

            ArmorItemData rolled = RollRandomArmor(type);

            if (rolled != null)
            {
                _pendingArmor[type] = rolled;
                anyRolled = true;
            }
        }

        // 아이템 데이터가 아직 없으면 결과를 확정하지 않는다. (다음 호출 때 다시 추첨)
        _rolledOk = anyRolled;

        if (anyRolled == false)
        {
            Debug.LogWarning("[ScavService] 방어구 추첨 실패: 아이템 데이터가 로드되지 않았습니다.");
        }
    }

    /// <summary>
    /// 스캐브 레이드를 시작합니다.
    /// PMC 장비/소지품을 통째로 백업하고, 랜덤 스캐브 장비와 랜덤 소지품으로 교체합니다.
    /// </summary>
    public void BeginScavRaid()
    {
        GameManager g = Managers.Game;

        // 그리드가 런타임 기준 데이터이므로, 교체 전에 PMC 그리드 상태를 데이터로 먼저 확정한다.
        UI_InvenPopup.Instance?.SaveAllToData();

        _backupWeapon = g.CurrentWeapon;
        _bkSecondary = g.SecondaryWeapon;
        _bkPistol = g.PistolWeapon;
        _backupArmor = new Dictionary<Define.ArmorType, ArmorItemData>(g.CurrentArmor);
        _bkRig = g.RigItem;
        _bkPocket = g.PocketItem;
        _bkBackpack = g.BackpackItem;
        _bkPouch = g.PouchItem;
        _bkQuick = g.QuickSlotList;
        _hasBackup = true;

        BackupPmcVitals(g);   // PMC 허기/갈증/체력 보존 -> 스캐브는 만피로 시작

        EnsureRolled();

        g.CurrentWeapon = _pendingWeapon;
        g.SecondaryWeapon = null;
        g.PistolWeapon = null;
        g.CurrentArmor = _pendingArmor;

        g.RigItem = new Dictionary<int, ItemData>();
        g.PocketItem = new Dictionary<int, ItemData>();
        g.BackpackItem = new Dictionary<int, ItemData>();
        g.PouchItem = new Dictionary<int, ItemData>();   // 스캐브는 보안 컨테이너 없음
        g.QuickSlotList = new Dictionary<int, ItemData>();

        FillScavLoot(g);
        MarkScavGearFoundInRaid(g);   // 스캐브가 들고 있는 장비/소지품은 전부 인레이드

        // 다음 스캐브 런은 새로 추첨한다.
        _pendingWeapon = null;
        _pendingArmor = null;
        _rolledOk = false;

        // 풀링된 인벤 팝업의 슬롯/그리드를 새 데이터 기준으로 다시 그린다.
        UI_InvenPopup.Instance?.ReloadFromData();
        g.Inventory?.MarkWeightDirty();   // 장비/소지품 통째 교체 → 무게 캐시 무효화
    }

    /// <summary>
    /// 스캐브 레이드를 종료합니다.
    /// PMC 장비/소지품을 복구하고 쿨다운을 시작합니다.
    /// </summary>
    /// <param name="extracted">
    /// true(탈출 성공)면 스캐브가 들고 있던 소지품(조끼/주머니/배낭)을 복구 직전에 스태시로 옮깁니다.
    /// 스태시에 자리가 없는 아이템은 그 아이템만 제거됩니다. 사망/포기 시에는 전부 버려집니다.
    /// </param>
    public void EndScavRaid(bool extracted = false)
    {
        if (_hasBackup)
        {
            GameManager g = Managers.Game;
            UI_InvenPopup popup = UI_InvenPopup.Instance;

            // 1) 탈출 성공: 그리드의 현재 상태를 스캐브 딕셔너리로 확정한 뒤 소지품을 수집한다.
            //    (PMC 복구 전에 해야 PMC 데이터가 스캐브 그리드로 덮이지 않는다)
            List<ItemData> carried = new List<ItemData>();
            if (extracted)
            {
                popup?.SaveAllToData();
                CollectCarried(g.RigItem, carried);
                CollectCarried(g.PocketItem, carried);
                CollectCarried(g.BackpackItem, carried);

                // 착용 중인 무기/방어구도 함께 이관 (PMC 복구로 g.* 가 교체되기 전에 수집해야 한다)
                CollectEquipped(g.CurrentWeapon, carried);
                CollectEquipped(g.SecondaryWeapon, carried);
                CollectEquipped(g.PistolWeapon, carried);
                if (g.CurrentArmor != null)
                    foreach (ArmorItemData armor in g.CurrentArmor.Values)
                        CollectEquipped(armor, carried);
            }

            // 2) PMC 데이터 복구
            g.CurrentWeapon = _backupWeapon;
            g.SecondaryWeapon = _bkSecondary;
            g.PistolWeapon = _bkPistol;
            g.CurrentArmor = _backupArmor;
            g.RigItem = _bkRig;
            g.PocketItem = _bkPocket;
            g.BackpackItem = _bkBackpack;
            g.PouchItem = _bkPouch;
            g.QuickSlotList = _bkQuick;

            RestorePmcVitals(g);   // 스캐브 레이드에서 소모한 허기/갈증/체력은 PMC에 영향을 주지 않는다

            _hasBackup = false;   // ReloadFromData보다 먼저 (스캐브 파우치 0칸 처리 해제)
            _backupWeapon = null;
            _bkSecondary = null;
            _bkPistol = null;
            _backupArmor = null;
            _bkRig = _bkPocket = _bkBackpack = _bkPouch = _bkQuick = null;

            // 3) 그리드에 남은 스캐브 아이템은 저장 없이 버리고 PMC 장비/소지품을 다시 그린다.
            popup?.ReloadFromData();

            // 4) 소지품을 스태시로 이관 (자리 없으면 해당 아이템만 제거)
            if (extracted) MoveCarriedToStash(carried, popup);

            g.Inventory?.MarkWeightDirty();   // 장비/소지품 통째 교체 → 무게 캐시 무효화
        }

        float reputationFactor = Mathf.Lerp(1.3f, 0.7f, RepRatio);

        _cooldownEndTicks
            = DateTime.UtcNow.AddSeconds(DEFAULT_COOLDOWN_SEC * reputationFactor).Ticks;
    }

    void BackupPmcVitals(GameManager g)
    {
        StatsService s = g.Stats;
        HealthService h = g.Health;
        if (s == null) return;

        _bkHunger = s.Hunger; _bkMaxHunger = s.MaxHunger;
        _bkThirst = s.Thirst; _bkMaxThirst = s.MaxThirst;

        _bkBody = new Dictionary<Define.BodyPart, BodyPartHealth>();
        if (h != null)
        {
            for (int i = 0; i < (int)Define.BodyPart.MaxCount; i++)
            {
                BodyPartHealth p = h.GetPart((Define.BodyPart)i);
                _bkBody[(Define.BodyPart)i] = new BodyPartHealth
                {
                    part = p.part,
                    currentHp = p.currentHp,
                    maxHp = p.maxHp,
                    states = p.states,
                };
            }

            // 스캐브는 온전한 몸으로 시작
            for (int i = 0; i < (int)Define.BodyPart.MaxCount; i++)
            {
                BodyPartHealth p = h.GetPart((Define.BodyPart)i);
                p.currentHp = p.maxHp;
                p.states = Define.BodyState.None;
            }
        }

        s.Hunger = s.MaxHunger;
        s.Thirst = s.MaxThirst;
    }

    void RestorePmcVitals(GameManager g)
    {
        StatsService s = g.Stats;
        HealthService h = g.Health;

        if (s != null)
        {
            s.MaxHunger = _bkMaxHunger; s.Hunger = _bkHunger;
            s.MaxThirst = _bkMaxThirst; s.Thirst = _bkThirst;
        }

        if (h != null && _bkBody != null)
        {
            foreach (var kv in _bkBody)
            {
                BodyPartHealth p = h.GetPart(kv.Key);
                p.currentHp = kv.Value.currentHp;
                p.maxHp = kv.Value.maxHp;
                p.states = kv.Value.states;
            }
        }
        _bkBody = null;
    }

    // 비어있는 슬롯(null / id 0)은 제외하고 착용 장비를 목록에 추가한다.
    static void CollectEquipped(ItemData item, List<ItemData> into)
    {
        if (item == null || item.IsNull() || item.id == 0) return;
        if (into.Contains(item)) return;
        into.Add(item);
    }

    static void CollectCarried(Dictionary<int, ItemData> bag, List<ItemData> into)
    {
        if (bag == null) return;
        foreach (ItemData item in bag.Values)
            if (item != null) into.Add(item);
    }

    static void MoveCarriedToStash(List<ItemData> carried, UI_InvenPopup popup)
    {
        if (carried.Count == 0) return;

        int moved = 0, lost = 0;
        foreach (ItemData item in carried)
        {
            item.isFoundInRaid = true;   // 레이드에서 얻은 아이템(FIR)

            if (popup != null && popup.TryAddToStash(item)) moved++;
            else lost++;                 // 자리가 없으면 이 아이템만 사라진다.
        }

        // SaveGame()은 그리드에서 데이터를 끌어오지 않으므로 스태시 변경분을 데이터에 반영한다.
        popup?.SaveAllToData();

        Debug.Log($"[ScavService] 스캐브 전리품 스태시 이관: {moved}개 이동, {lost}개 공간 부족으로 제거");
    }

    // ── 스캐브 랜덤 소지품 (탄창/탄약/정크/소모품 모두 랜덤) ──
    static T RandomOf<T>(List<ItemData> all, Func<T, bool> filter = null) where T : ItemData
    {
        List<T> l = all.OfType<T>().Where(i => filter == null || filter(i)).ToList();
        return l.Count == 0 ? null : l[Random.Range(0, l.Count)].ItemClone() as T;
    }

    static void Put(Dictionary<int, ItemData> bag, ItemData item)
    {
        if (item != null) bag[bag.Count] = item;
    }

    // 스캐브 장착 장비와 소지품 전부에 인레이드(FIR) 표시를 한다.
    static void MarkScavGearFoundInRaid(GameManager g)
    {
        void Mark(ItemData item) { if (item != null && !item.IsNull() && item.id != 0) item.isFoundInRaid = true; }

        WeaponItemData w = g.CurrentWeapon;
        Mark(w);
        if (w != null) Mark(w.AttachedMag);
        Mark(g.SecondaryWeapon);
        Mark(g.PistolWeapon);

        if (g.CurrentArmor != null)
            foreach (ArmorItemData armor in g.CurrentArmor.Values) Mark(armor);

        foreach (var bag in new[] { g.RigItem, g.PocketItem, g.BackpackItem, g.PouchItem })
            if (bag != null)
                foreach (ItemData item in bag.Values) Mark(item);
    }

    void FillScavLoot(GameManager g)
    {
        List<ItemData> all = Managers.Data.GetAllItems().ToList();
        WeaponItemData w = g.CurrentWeapon;

        if (w != null)
        {
            AmmoItemData ammo = RandomOf<AmmoItemData>(all, a => a.caliber == w.caliber);

            if (ammo != null && w.SupportsMagazine)
            {
                // 구경 + CompatibleWeaponIds 모두 맞는 탄창만
                Func<MagazineItemData, bool> fit = m => m.caliber == w.caliber && m.IsCompatibleWith(w.id);

                MagazineItemData main = RandomOf(all, fit);
                if (main != null)
                {
                    main.LoadAmmo(ammo, main.capacity);
                    w.SetAttachedMag(main);
                }

                for (int i = Random.Range(0, 3); i > 0; i--)   // 조끼 예비 탄창 0~2개
                {
                    MagazineItemData spare = RandomOf(all, fit);
                    if (spare == null) break;
                    spare.LoadAmmo(ammo, Random.Range(1, spare.capacity + 1));
                    Put(g.RigItem, spare);
                }
            }
            else if (ammo != null)   // 샷건/리볼버: 낱탄
            {
                ammo.itemCount = Random.Range(6, 25);
                Put(g.RigItem, ammo);
            }
        }

        for (int i = Random.Range(1, 4); i > 0; i--)
            Put(g.PocketItem, RandomOf<JunkItemData>(all));
        if (Random.value < 0.5f)
            Put(g.PocketItem, RandomOf<UseItemData>(all));

        for (int i = Random.Range(1, 4); i > 0; i--)
            Put(g.BackpackItem, Random.value < 0.5f
                ? RandomOf<JunkItemData>(all)
                : (ItemData)RandomOf<UseItemData>(all));
    }

    /// <summary>
    /// Fence 평판을 0~1 범위로 변환한 값입니다.
    /// </summary>
    static float RepRatio
    {
        get
        {
            return GameManager.GetFenceRepRatio();
        }
    }

    /// <summary>
    /// 아이템 데이터에서 무기 하나를 무작위로 선택합니다.
    /// </summary>
    /// <returns>
    /// 복제된 무기 데이터입니다.
    /// 선택할 무기가 없으면 null입니다.
    /// </returns>
    WeaponItemData RollRandomWeapon()
    {
        List<WeaponItemData> pool =
            Managers.Data.GetAllItems().OfType<WeaponItemData>().ToList();

        if (pool.Count == 0) return null;

        pool = ApplyKarmaGearFilter(pool);

        WeaponItemData picked = pool[Random.Range(0, pool.Count)];

        return picked.ItemClone() as WeaponItemData;
    }

    /// <summary>
    /// 지정한 방어구 타입에서 방어구 하나를 무작위로 선택합니다.
    /// </summary>
    /// <param name="type">선택할 방어구 타입입니다.</param>
    /// <returns>
    /// 복제된 방어구 데이터입니다.
    /// 선택할 방어구가 없으면 null입니다.
    /// </returns>
    ArmorItemData RollRandomArmor(
        Define.ArmorType type)
    {
        List<ArmorItemData> pool =
            Managers.Data.GetAllItems().OfType<ArmorItemData>()
                .Where(armor => armor.armorType == type).ToList();

        if (pool.Count == 0) return null;

        pool = ApplyKarmaGearFilter(pool);

        ArmorItemData picked = pool[Random.Range(0, pool.Count)];

        return picked.ItemClone() as ArmorItemData;
    }

    /// <summary>
    /// 카르마에 따라 장비 선택 범위를 제한합니다.
    /// </summary>
    /// <typeparam name="T">아이템 데이터 타입입니다.</typeparam>
    /// <param name="pool">필터링할 장비 목록입니다.</param>
    /// <returns>카르마가 반영된 장비 목록입니다.</returns>
    static List<T> ApplyKarmaGearFilter<T>(List<T> pool) where T : ItemData
    {
        if (pool == null || pool.Count <= 1) return pool;

        List<T> sorted = pool.OrderBy(item => item.itemPrice).ToList();

        int allowedCount =
            Mathf.Clamp(Mathf.CeilToInt
            (sorted.Count * Mathf.Lerp(0.35f, 1f, RepRatio)), 1, sorted.Count);

        return sorted.Take(allowedCount).ToList();
    }
}