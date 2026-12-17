using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 저장 직전에 GameManager의 런타임 상태를 GameData에 반영합니다.
/// 파일 입출력은 하지 않고, 상태 변환만 담당합니다.
/// </summary>
public static class GameStateSnapshotBuilder
{
    /// <summary>
    /// GameManager의 현재 상태를 game.SaveData에 반영합니다.
    /// </summary>
    public static void Apply(GameManager game)
    {
        if (game == null)
        {
            return;
        }

        GameData data = game.SaveData;

        ApplyPlayerPosition(game);
        ApplyLifetimeStats(data);
        ApplyDictionaries(game, data);

        game.Inventory.ToInvenItem();

        ApplyMailAndScav(game, data);
    }

    /// <summary>
    /// 게임 씬에 있을 때만 플레이어 위치를 기록합니다.
    /// </summary>
    static void ApplyPlayerPosition(GameManager game)
    {
        if (Managers.Scene.CurrentScene.SceneType != Define.Scene.Game) return;

        GameObject player = game.GetPlayer();

        if (player == null) return;

        game.CurrentPos = player.transform.position;
    }

    /// <summary>
    /// 최초 저장이면 생성일을 1회만 기록하고, 매 저장마다 마지막 플레이 시각을 갱신합니다.
    /// </summary>
    static void ApplyLifetimeStats(GameData data)
    {
        data.LifetimeStats.EnsureCreatedTimestamp();
        data.LifetimeStats.TouchLastPlayed();
    }

    /// <summary>
    /// JsonUtility가 직렬화하지 못하는 Dictionary를 List로 변환해 GameData에 담습니다.
    /// </summary>
    static void ApplyDictionaries(GameManager game, GameData data)
    {
        data.DefaultPartData =
            GameManager.ToDictionary<Define.DefaultPart, SkinnedData>(game.DefaultPart);

        data.QuickSlotListData =
            GameManager.ToDictionary<int, ItemData>(game.QuickSlotList);

        // 퀵슬롯은 슬롯 번호 → 아이템 ID만 따로 저장한다. (복원은 GameStateRestorer.RestoreQuickSlots)
        Dictionary<int, int> quickSlotIds = new Dictionary<int, int>();
        foreach (KeyValuePair<int, ItemData> pair in game.QuickSlotList)
        {
            if (pair.Value.IsNull() == false) quickSlotIds[pair.Key] = pair.Value.id;
        }
        data.QuickSlotItemIdData = GameManager.ToDictionary<int, int>(quickSlotIds);

        data.CurrentArmorData =
            GameManager.ToDictionary<Define.ArmorType, ArmorItemData>(game.CurrentArmor);

        data.BodyPartsData =
            GameManager.ToDictionary<Define.BodyPart, BodyPartHealth>(data.BodyParts);

        data.TraderLoyaltyData =
            GameManager.ToDictionary<int, float>(game.TraderLoyalty);

        data.TraderTradeVolumeData =
            GameManager.ToDictionary<int, long>(game.TraderTradeVolume);

        data.SkillProgressData =
            GameManager.ToDictionary<int, SkillProgress>(game.SkillProgress);

        data.WalletData =
            GameManager.ToDictionary<Define.Currency, int>(data.Wallet);

        // 상인 재고 새로고침 일정/재고 (게임을 꺼도 타이머가 이어지도록 절대 시각으로 저장)
        data.TraderRestockData =
            game.Trader?.ExportRestockState() ?? new List<TraderRestockSave>();
    }

    /// <summary>
    /// 보험, 퀘스트 우편함, 스캐브 쿨다운을 GameData에 반영합니다.
    /// </summary>
    static void ApplyMailAndScav(GameManager game, GameData data)
    {
        data.InsuranceQueue =
            game.Insurance?.Queue ?? new List<InsuranceEntry>();

        data.InsuranceMailbox =
            game.Insurance?.Mailbox ?? new List<InsuranceEntry>();

        data.QuestMailbox =
            game.QuestMail?.Mailbox ?? new List<QuestMailEntry>();

        data.ScavCooldownEndTicks =
            game.Scav?.CooldownEndTicks ?? 0;
    }
}