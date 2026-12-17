using System.Collections.Generic;
using UnityEngine;

public enum RaidState
{
    None,
    InRaid,
    Extracted,
    Failed,
    Mia,        // 레이드 제한시간 초과로 강제 사망 처리 (OnPlayerDown(isTimeout: true))
    Abandoned,  // 탈출/사망 없이 플레이어가 스스로 레이드를 포기 (OnAbandonRaid())
}

// 이번 레이드가 PMC(본캐)인지 Scav인지 구분.
// Scav는 별도 랜덤 로드아웃으로 입장
public enum RaidMode
{
    Pmc,
    Scav,
}

public static class MissionManager
{
    // 상태는 RaidSession(GameManager.Raid)이 보관한다. 이 클래스는 기존 호출부를 위한 진입점이다.
    static RaidSession Session => Managers.Game.Raid;

    public static RaidState State
    {
        get => Session.State;
        set => Session.SetState(value);
    }

    public static RaidMode Mode => Session.Mode;


    // 사망/실종 후 체력(모든 부위 30%)을 한 번만 적용한다.
    // 레이드 종료 팝업의 치료 화면과 OnPlayerDown 둘 다 호출하므로, 치료 화면에서 치료한 결과를
    // OnPlayerDown이 다시 30%로 덮어쓰지 않게 한다.
    static bool _postDeathHealthApplied;

    public static void EnsurePostDeathHealth()
    {
        if (_postDeathHealthApplied == true) return;
    }

    public const float DEFAULT_RAID_TIME_LIMIT_SEC = RaidSession.DEFAULT_TIME_LIMIT_SEC;
    public static float RaidTimeLimitSec => Session.TimeLimitSec;

    // 남은 시간(초). 레이드 중이 아니면 0.
    public static float TimeRemaining
        => Session.IsInRaid ? Mathf.Max(0f, Session.TimeLimitSec - Session.Record.ElapsedTime) : 0f;

    // 레이드 제한시간을 넘겼는지
    public static bool IsTimeExpired
        => Session.IsInRaid && Session.Record.ElapsedTime >= Session.TimeLimitSec;

    public static void StartRaid()
    {
        Managers.Game.CurrentPos = Vector3.zero;
        _postDeathHealthApplied = false;
        Session.Begin(RaidMode.Pmc);
        SnapshotBroughtIn();
    }

    public static bool StartScavRaid()
    {
        if (!Managers.Game.Scav.IsAvailable) return false;

        Managers.Game.Scav.BeginScavRaid();

        Managers.Game.CurrentPos = Vector3.zero;
        _postDeathHealthApplied = false;
        Session.Begin(RaidMode.Scav);

        return true;
    }

    public static void OnExtractSuccess()
    {
        if (State != RaidState.InRaid) return;

        int killCount = RaidStats.KillCount;
        float elapsed = RaidStats.ElapsedTime;
        int expGained = RaidStats.ExpGained;
        int goldGained = RaidStats.GoldGained;

        State = RaidState.Extracted;
        Managers.Game.ClearRaidWorld();   // 팝업이 떠 있는 동안 몬스터가 스폰/공격하지 못하게 정리
        QuestManager.NotifyExtractSuccess();
        QuestManager.NotifyRaidEnded(RaidState.Extracted);

        // 이번 레이드에서 킬 없이 빠져나감. 그 외엔 "생존"
        var outcome = killCount > 0 ? LifetimeStats.RaidOutcome.Survived : LifetimeStats.RaidOutcome.RanThrough;
        Managers.Game.LifetimeStats.RecordRaidEnd(outcome, elapsed, killCount);
        Managers.Game.LifetimeStats.AbsorbRaidStats();

        // 퀘스트 아이템 스태시 창고로 안전하게 병합
        int startIndex = 0;
        if (Managers.Game.QuestStorageItem.Count > 0)
        {
            foreach (var key in Managers.Game.QuestStorageItem.Keys)
                if (key >= startIndex) startIndex = key + 1;
        }

        foreach (var c in UI_GridContainer.QuestItemContainers)
        {
            // isRiskContainer가 켜진 퀘스트 그리드(QuestItemRaidGrid)는 레이드 중 퀘스트 아이템 전용 창고
            // (QuestItemStorageGrid)로 옮기지 않은 아이템을 탈출 시 삭제한다. 창고 그리드의 내용만 보존한다.
            if (c.IsRiskContainer)
            {
                c.ClearAll();
                continue;
            }

            foreach (var gi in c.GetPlacedItems())
            {
                if (gi != null && gi.Item != null)
                {
                    Managers.Game.QuestStorageItem[startIndex++] = gi.Item;
                }
            }
            c.ClearAll();
        }

        void FinalizeExtract()
        {
            ClearBroughtInFir();
            if (Mode == RaidMode.Scav)
            {
                Managers.Game.Scav.EndScavRaid(true);   // 탈출 성공: 소지품을 스태시로 이관
                Managers.Game.FenceReputation += GameManager.FENCE_REP_BONUS_SCAV_EXTRACT;
            }

            Managers.Game.SaveGame();
            Managers.Scene.LoadScene(Define.Scene.Title);
        }

        UI_RaidDeathPopup popup = Managers.UI.ShowPopupUI<UI_RaidDeathPopup>();
        if (popup != null)
            popup.SetInfoExtracted(Managers.Game.Name, RaidStats.ElapsedTime, RaidStats.ExpGained, () => FinalizeExtract());
        else
            FinalizeExtract();
    }

    /// <summary>
    /// 사망/시간초과 시 손실 요약 팝업(UI_RaidDeathPopup)을 띄웁니다.
    /// 확인/리스폰 버튼을 누르면 OnPlayerDown()이 실제 손실 처리를 수행합니다.
    /// 팝업을 만들 수 없으면 바로 OnPlayerDown()을 실행합니다.
    /// (탈출 성공 시 팝업을 띄우는 OnExtractSuccess()와 짝을 이루는 진입점)
    /// </summary>
    public static void ShowDeathSummary(string playerName, string killerName, bool isTimeout)
    {
        System.Action onConfirm = () => OnPlayerDown(isTimeout);

        UI_RaidDeathPopup popup = Managers.UI.ShowPopupUI<UI_RaidDeathPopup>();

        if (popup.IsNull() == false)
        {
            popup.SetInfoDeath(playerName, killerName,
                RaidStats.ElapsedTime, RaidStats.ExpGained,
                onConfirm, isTimeout);
        }
        else
        {
            onConfirm();
        }
    }

    // ShowDeathSummary()의 확인/리스폰 버튼 콜백으로 호출한다.
    // 실제 아이템 제거/보험 등록/저장/씬 전환을 수행한다.
    // 손실 요약은 팝업이 고정 문구로 보여주므로 별도 스냅샷은 만들지 않는다.
    // isTimeout=true면 MIA(레이드 제한시간 초과로 강제 사망 처리), false면 KIA(사살당함).
    // 손실 처리(장비 파기/보험 등록) 로직은 두 경우가 완전히 동일해서 이 메서드 하나를 공유한다.
    public static void OnPlayerDown(bool isTimeout = false)
    {
        // 이미 종료 처리된 레이드(팝업 확인 버튼 중복 클릭 등)는 무시한다.
        if (State != RaidState.InRaid) return;

        // State를 바꾸기 전에 스냅샷 (OnExtractSuccess()와 동일한 이유)
        float elapsed = RaidStats.ElapsedTime;
        int killCount = RaidStats.KillCount;

        State = isTimeout ? RaidState.Mia : RaidState.Failed;
        QuestManager.NotifyRaidEnded(State);

        Managers.Game.LifetimeStats.RecordRaidEnd(
            isTimeout ? LifetimeStats.RaidOutcome.Mia : LifetimeStats.RaidOutcome.Kia,
            elapsed, killCount);
        Managers.Game.LifetimeStats.AbsorbRaidStats();

        // 스캐브런 사망: 스캐브 로드아웃(CurrentWeapon/CurrentArmor에 임시로 들어간 랜덤 장비)은
        // 애초에 보험 대상이 아니고 파기돼도 상관없는 소모품이므로, 아래 파기 로직을 그대로 태워도 안전하다.
        // (isInsured가 false라 Insurance.Enqueue는 전부 no-op) - 다만 사망 후에는 백업해둔 PMC 장비를
        // 복구하고 쿨다운을 시작해야 하므로 맨 끝에서 EndScavRaid()를 호출한다.

        // 장비/백팩 손실 처리 (보험 가입 아이템은 회수 대기열로, 나머지는 파기. 시큐어 컨테이너는 보존)
        ClearBroughtInFir();   // 보험 반환 등 이후 경로에서도 입고 들어간 장비의 FIR은 이미 해제된 상태
        ApplyRaidLoss();


        if (Mode == RaidMode.Scav)
        {
            Managers.Game.Scav.EndScavRaid();

            // 탈출 실패(사망/시간초과) 카르마 감소. 세터가 -1~1로 Clamp.
            Managers.Game.FenceReputation += TraderService.FENCE_REP_PENALTY_SCAV_DEATH;
        }

        // 사망/실종/포기 후에는 모든 부위가 30% 체력으로 돌아온다. (치료 화면에서 이미 적용했다면 건너뜀)
        if (Mode != RaidMode.Scav)
        {
            EnsurePostDeathHealth();
        }

        _postDeathHealthApplied = false; // 다음 레이드를 위해 초기화

        Managers.Game.SaveGame();
        Managers.Scene.LoadScene(Define.Scene.Stash);
    }


    public static void OnAbandonRaid()
    {
        if (State != RaidState.InRaid) return;

        float elapsed = RaidStats.ElapsedTime;
        int killCount = RaidStats.KillCount;

        State = RaidState.Abandoned;
        QuestManager.NotifyRaidEnded(RaidState.Abandoned);

        Managers.Game.LifetimeStats.RecordRaidEnd(LifetimeStats.RaidOutcome.Abandoned, elapsed, killCount);
        Managers.Game.LifetimeStats.AbsorbRaidStats();

        // OnPlayerDown()과 같은 손실 처리 (포기도 장비를 잃는다)
        ClearBroughtInFir();   // 보험 반환 등 이후 경로에서도 입고 들어간 장비의 FIR은 이미 해제된 상태
        ApplyRaidLoss();


        if (Mode == RaidMode.Scav)
            Managers.Game.Scav.EndScavRaid();

        // 사망/실종/포기 후에는 모든 부위가 30% 체력으로 돌아온다. (치료 화면에서 이미 적용했다면 건너뜀)
        if (Mode != RaidMode.Scav)
        {
            EnsurePostDeathHealth();
        }

        _postDeathHealthApplied = false; // 다음 레이드를 위해 초기화


        Managers.Game.SaveGame();
        Managers.Scene.LoadScene(Define.Scene.Stash);
    }

    // 레이드 실패(사망/시간초과)와 포기 때 공통으로 하는 손실 처리.
    // 보험 가입 아이템은 회수 대기열로 보내고, 가입 안 한 아이템은 그대로 파기한다.
    // 시큐어 컨테이너(UI_GridContainer.SecureContainers, CurrentArmor의 SecureContainer)는 처리하지 않으므로 보존된다.
    // 스캐브런이면 임시 스캐브 장비는 isInsured가 false라 Enqueue가 no-op이며, 복구는 호출한 쪽에서 EndScavRaid()로 한다.
    static void ApplyRaidLoss()
    {
        // 백팩 등 위험 컨테이너 (방어적으로 시큐어 컨테이너는 건너뜀 - Awake 경고 참고)
        foreach (var c in UI_GridContainer.RiskContainers)
        {
            if (c.IsSecureContainer) continue;
            EnqueueInsuredItems(c);
            c.ClearAll();
        }

        // 레이드 중 얻은 퀘스트 아이템 (보통 보험 대상이 아니지만 안전장치)
        foreach (var c in UI_GridContainer.QuestItemContainers)
        {
            EnqueueInsuredItems(c);
            c.ClearAll();
        }

        // 장착 중인 무기 (근접무기는 필드 자체가 없어 대상 아님)
        EnqueueIfInsured(Managers.Game.CurrentWeapon);
        Managers.Game.CurrentWeapon = null;

        EnqueueIfInsured(Managers.Game.SecondaryWeapon);
        Managers.Game.SecondaryWeapon = null;

        EnqueueIfInsured(Managers.Game.PistolWeapon);
        Managers.Game.PistolWeapon = null;

        // 장착 중인 방어구 (보안 컨테이너 파우치는 내용물뿐 아니라 컨테이너 자체도 보존)
        var keys = new List<Define.ArmorType>(Managers.Game.CurrentArmor.Keys);
        foreach (var key in keys)
        {
            if (key == Define.ArmorType.SecureContainer) continue;
            EnqueueIfInsured(Managers.Game.CurrentArmor[key]);
            Managers.Game.CurrentArmor[key] = null;
        }
    }

    #region 입고 들어간 장비 FIR 해제 (PMC)
    // 타르코프식: 레이드에 가져간 장비는 레이드를 마치고 스태시로 돌아오면 FIR이 아니다.
    // 레이드 중 새로 얻은 아이템의 FIR은 유지된다. (FIR 퀘스트 제출 판정 유지)
    // 주의: 세이브 복원 과정에서 ItemData 참조가 바뀌면 이 집합이 맞지 않는다.
    static readonly HashSet<ItemData> _broughtIn = new HashSet<ItemData>();

    static IEnumerable<ItemData> EnumerateCarriedItems()
    {
        var g = Managers.Game;
        if (g.CurrentWeapon != null) yield return g.CurrentWeapon;
        if (g.SecondaryWeapon != null) yield return g.SecondaryWeapon;
        if (g.PistolWeapon != null) yield return g.PistolWeapon;
        foreach (var a in g.CurrentArmor.Values)
            if (a != null) yield return a;

        var bags = new[] { g.RigItem, g.PocketItem, g.BackpackItem, g.PouchItem };
        foreach (var bag in bags)
        {
            if (bag == null) continue;
            foreach (var it in bag.Values)
                if (it != null) yield return it;
        }
    }

    // 데이터 딕셔너리 + 실제 그리드(런타임 기준) + 무기에 꽂힌 탄창까지 전부 순회한다.
    // (그리드/슬롯 동기화로 ItemData가 복제되어도 broughtInRaid 플래그는 복제본에 따라간다)
    static void ForEachRaidItem(System.Action<ItemData> action)
    {
        void Visit(ItemData it)
        {
            if (it == null) return;
            action(it);
            if (it is WeaponItemData w)
            {
                if (w.AttachedMag != null) action(w.AttachedMag);
                if (w.TubeMag != null) action(w.TubeMag);
            }
        }

        foreach (var it in EnumerateCarriedItems()) Visit(it);

        foreach (var c in UI_GridContainer.RiskContainers)
        {
            if (c == null) continue;
            foreach (var gi in c.GetPlacedItems())
                if (gi != null) Visit(gi.Item);
        }
    }

    static void SnapshotBroughtIn()
    {
        _broughtIn.Clear();
        foreach (var it in EnumerateCarriedItems()) _broughtIn.Add(it);

        ForEachRaidItem(it => it.broughtInRaid = true);
    }

    static void ClearBroughtInFir()
    {
        if (Mode != RaidMode.Scav)
        {
            foreach (var it in _broughtIn) it.isFoundInRaid = false;   // 스캐브 수확물은 FIR 유지
            ForEachRaidItem(it =>
            {
                if (it.broughtInRaid) it.isFoundInRaid = false;        // 복제된 참조도 플래그로 잡는다
            });
        }
        ForEachRaidItem(it => it.broughtInRaid = false);
        _broughtIn.Clear();
    }
    #endregion

    static void EnqueueInsuredItems(UI_GridContainer container)
    {
        foreach (var gi in container.GetPlacedItems())
        {
            if (gi != null && gi.Item != null)
                EnqueueIfInsured(gi.Item);
        }
    }

    static void EnqueueIfInsured(ItemData item)
    {
        if (item == null) return;

        // 무기 본체는 미가입이어도 가입해 둔 탄창은 따로 회수한다.
        if (item is WeaponItemData w && !w.isInsured)
        {
            if (w.AttachedMag != null && w.AttachedMag.isInsured) Managers.Game.Insurance?.Enqueue(w.AttachedMag);
            if (w.TubeMag != null && w.TubeMag.isInsured) Managers.Game.Insurance?.Enqueue(w.TubeMag);
            return;
        }

        if (item.isInsured)
            Managers.Game.Insurance?.Enqueue(item);
    }
}