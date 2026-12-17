using System;
using System.Collections.Generic;
using UnityEngine;

// 보험 회수 큐 항목. 세이브 대상이므로 [Serializable].
[Serializable]
public class InsuranceEntry
{
    // ItemData는 abstract이므로 하위 타입 정보를 보존하려면 [SerializeReference]가 필요하다.
    [SerializeReference]
    public ItemData item;

    public int traderId;          // 보험을 걸어준 상인 ID (메신저 표시용)
    public long returnTimeTicks;  // DateTime.UtcNow.Ticks 기준 반환(=메신저 도착) 시각
    public long expireTimeTicks;  // 메신저 도착 후 이 시각까지 못 받으면 영구 소실. 0이면 아직 계산 전(Queue 상태).
}

// 보험 아이템 회수 서비스.
// 사망 시 isInsured 아이템을 Enqueue()하고, 로비에서 Tick()하며 반환 시각이 도래한 아이템을
// Mailbox로 옮긴다. Mailbox에 있는 동안은 인벤토리로 들어가지 않고, 플레이어가
// UI_RewardReceivedPopup에서 실제로 옮겨야 ConfirmCollected()로 제거된다.
// Mailbox 도착 후 expireTimeTicks 안에 받지 않으면 Tick()에서 영구 소실 처리한다.
public class InsuranceService
{
    // 기본 대기 시간 (초). 300초 = 5분.
    public const float DEFAULT_RETURN_DELAY_SEC = 300f;

    // 기본 수령 기한 (초). 테스트 편의상 1시간.
    public const float DEFAULT_MAILBOX_EXPIRE_SEC = 3600f;

    // 상인 데이터는 정적이므로 한 번만 로드해서 재사용한다.

    List<InsuranceEntry> _queue;   // 아직 반환 시각이 안 된 것들 (대기 중)
    List<InsuranceEntry> _mailbox; // 반환 시각 도래, 메신저에서 수령 대기 중

    public InsuranceService(List<InsuranceEntry> savedQueue, List<InsuranceEntry> savedMailbox = null)
    {
        _queue = savedQueue ?? new List<InsuranceEntry>();
        _mailbox = savedMailbox ?? new List<InsuranceEntry>();

        PurgeInvalidEntries(_queue);
        PurgeInvalidEntries(_mailbox);
    }

    public List<InsuranceEntry> Queue => _queue;
    public List<InsuranceEntry> Mailbox => _mailbox;

    public int PendingCount => _queue.Count;
    public int MailboxCount => _mailbox.Count;

    /// <summary>
    /// 손상되었거나 아이템 정보가 없는 항목을 제거합니다.
    /// </summary>
    static void PurgeInvalidEntries(List<InsuranceEntry> entries)
    {
        entries.RemoveAll(entry => entry == null || entry.item == null);
    }

    // 특정 큐 항목의 남은 반환 시간(초). 이미 도착했으면 0.
    public float GetRemainingSec(InsuranceEntry entry)
    {
        if (entry == null) return 0f;
        long remainTicks = entry.returnTimeTicks - DateTime.UtcNow.Ticks;
        if (remainTicks <= 0) return 0f;
        return (float)TimeSpan.FromTicks(remainTicks).TotalSeconds;
    }

    // Mailbox 항목의 수령 만료까지 남은 시간(초). 아직 도착 전(expireTimeTicks == 0)이면 -1.
    public float GetExpireRemainingSec(InsuranceEntry entry)
    {
        if (entry == null || entry.expireTimeTicks == 0) return -1f;
        long remainTicks = entry.expireTimeTicks - DateTime.UtcNow.Ticks;
        if (remainTicks <= 0) return 0f;
        return (float)TimeSpan.FromTicks(remainTicks).TotalSeconds;
    }

    // 사망 시 호출: 보험이 걸린 아이템을 큐에 등록한다.
    // 등록된 아이템의 isInsured는 false로 리셋 (다음 레이드에서 다시 보험을 걸어야 함).
    // delaySec을 명시하지 않으면(기본 -1) 상인의 insuranceReturnDelaySec을 사용한다
    // (0 이하면 DEFAULT_RETURN_DELAY_SEC로 폴백).
    public void Enqueue(ItemData item, float delaySec = -1f)
    {
        if (item == null || !item.isInsured) return;

        if (delaySec < 0f)
        {
            TraderData trader = ResolveTrader(item.insuredTraderId);

            delaySec = trader != null && trader.insuranceReturnDelaySec > 0f
                ? trader.insuranceReturnDelaySec
                : DEFAULT_RETURN_DELAY_SEC;
        }

        ItemData clone = item.ItemClone(); // 원본이 파기되므로 복사본 저장
        if (clone == null) return;

        // 무기: 보험 가입한 탄창만 함께 돌아온다. 미가입 탄창은 제거, 반환되는 탄창은 보험 상태 해제.
        if (clone is WeaponItemData cw)
        {
            cw.SetAttachedMag(ResolveReturnedMag(cw.AttachedMag));
            cw.SetTubeMag(ResolveReturnedMag(cw.TubeMag));
        }

        InsuranceEntry entry = new InsuranceEntry
        {
            item = clone,
            traderId = item.insuredTraderId,
            returnTimeTicks = DateTime.UtcNow.AddSeconds(delaySec).Ticks,
            expireTimeTicks = 0, // 아직 도착 전 - Tick()에서 도착할 때 계산
        };

        _queue.Add(entry);

        // 원본의 보험 상태 초기화 (다시 가입해야 함)
        item.isInsured = false;
        item.insuredTraderId = -1;
    }

    static MagazineItemData ResolveReturnedMag(MagazineItemData mag)
    {
        if (mag == null || !mag.isInsured) return null;
        mag.isInsured = false;
        mag.insuredTraderId = -1;
        return mag;
    }

    /// <summary>
    /// 상인 ID에 해당하는 TraderData를 반환합니다. 데이터는 최초 1회만 로드합니다.
    /// </summary>
    TraderData ResolveTrader(int traderId)
    {
        return Managers.Data.GetTrader(traderId);
    }

    // 로비/스태시 씬에서 매 프레임 호출.
    // 1) 반환 시각이 도래한 아이템을 Queue -> Mailbox로 옮기고 수령 만료 시각을 계산한다.
    // 2) Mailbox에서 수령 만료 시각이 지난 아이템은 영구 소실 처리(제거 + 알림)한다.
    public void Tick()
    {
        long now = DateTime.UtcNow.Ticks;
        bool changed = false;

        // 1) Queue -> Mailbox 이동
        for (int i = _queue.Count - 1; i >= 0; i--)
        {
            InsuranceEntry entry = _queue[i];

            if (entry == null || entry.item == null)
            {
                _queue.RemoveAt(i);
                changed = true;
                continue;
            }

            if (now < entry.returnTimeTicks) continue;

            _queue.RemoveAt(i);

            TraderData trader = ResolveTrader(entry.traderId);
            float expireSec = (trader != null && trader.insuranceMailboxExpireSec > 0f)
                ? trader.insuranceMailboxExpireSec
                : DEFAULT_MAILBOX_EXPIRE_SEC;
            entry.expireTimeTicks = DateTime.UtcNow.AddSeconds(expireSec).Ticks;

            _mailbox.Add(entry);
            changed = true;

            string traderName = trader != null ? Loc.Get(trader.traderName) : Loc.Get("상인");
            string msg = Loc.Format("[메신저] {0}: \"{1}\" 보험 반환이 도착했습니다.", traderName, Loc.Get(entry.item.itemName));
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(msg, new Color(0.3f, 0.9f, 0.4f));
            Debug.Log(msg);
        }

        // 2) Mailbox 수령 만료 처리 (영구 소실)
        for (int i = _mailbox.Count - 1; i >= 0; i--)
        {
            InsuranceEntry entry = _mailbox[i];

            if (entry == null || entry.item == null)
            {
                _mailbox.RemoveAt(i);
                changed = true;
                continue;
            }

            if (entry.expireTimeTicks == 0 || now < entry.expireTimeTicks) continue;

            _mailbox.RemoveAt(i);
            changed = true;

            string msg = Loc.Format("[메신저] \"{0}\"의 수령 기한이 지나 소실되었습니다.", Loc.Get(entry.item.itemName));
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(msg, Color.red);
            Debug.Log(msg);
        }

        // 상태가 바뀌었으면 즉시 세이브 (이동/소실 유실 방지)
        if (changed)
            Managers.Game.SaveGame();
    }

    // 메신저 UI에서 "받기" 버튼 클릭 시 호출. 펼쳐보기만 하며 Mailbox/데이터는 건드리지 않는다.
    // entry가 이미 사라졌거나 잘못됐으면 null.
    public ItemData Peek(InsuranceEntry entry)
    {
        if (entry == null || !_mailbox.Contains(entry)) return null;
        return entry.item;
    }

    // UI_RewardReceivedPopup에서 이 아이템이 실제로 플레이어 컨테이너에 들어갔을 때만 호출된다.
    // 그제서야 Mailbox에서 완전히 제거 - 안 옮기고 팝업을 닫으면 계속 우편함에 남는다.
    public void ConfirmCollected(InsuranceEntry entry)
    {
        if (entry == null) return;

        _mailbox.Remove(entry);
        Managers.Game.SaveGame();
    }

    public string GetTraderName(int traderId)
    {
        TraderData trader = ResolveTrader(traderId);
        return trader != null ? Loc.Get(trader.traderName) : Loc.Get("상인");
    }
}