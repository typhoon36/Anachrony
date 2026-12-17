using System.Collections.Generic;
using UnityEngine;

// 로드된 테이블에서 데이터를 꺼내는 조회 API.
public partial class DataManager
{
    #region === 단건 조회 ===
    /// <summary>
    /// 아이템 ID를 기준으로 복제된 아이템 데이터를 반환합니다.
    /// </summary>
    /// <param name="itemId">조회할 아이템 ID입니다.</param>
    /// <returns>복제된 아이템 데이터입니다.</returns>
    public ItemData CallItem(int itemId)
    {
        if (TryGetItem(itemId, out ItemData itemData) == false)
        {
            Debug.LogWarning($"[DataManager] Item 데이터를 찾을 수 없습니다: {itemId}");

            return null;
        }

        return itemData.ItemClone();
    }

    /// <summary>
    /// 아이템 원본 데이터를 조회합니다.
    /// </summary>
    /// <param name="itemId">조회할 아이템 ID입니다.</param>
    /// <param name="itemData">조회된 아이템 데이터입니다.</param>
    /// <returns>아이템이 존재하면 true를 반환합니다.</returns>
    public bool TryGetItem(int itemId, out ItemData itemData)
        => TryGetValid(Item, itemId, out itemData);

    /// <summary>
    /// 레벨 데이터를 조회합니다.
    /// </summary>
    /// <param name="level">조회할 레벨입니다.</param>
    /// <param name="levelData">조회된 레벨 데이터입니다.</param>
    /// <returns>레벨 데이터가 존재하면 true를 반환합니다.</returns>
    public bool TryGetLevel(int level, out LevelData levelData)
        => TryGetValid(Level, level, out levelData);

    /// <summary>
    /// 스킬 데이터를 조회합니다.
    /// </summary>
    /// <param name="skillId">조회할 스킬 ID입니다.</param>
    /// <param name="skillData">조회된 스킬 데이터입니다.</param>
    /// <returns>스킬 데이터가 존재하면 true를 반환합니다.</returns>
    public bool TryGetSkill(int skillId, out SkillData skillData)
        => TryGetValid(Skill, skillId, out skillData);

    /// <summary>
    /// 퀘스트 데이터를 조회합니다.
    /// </summary>
    /// <param name="questId">조회할 퀘스트 ID입니다.</param>
    /// <param name="questData">조회된 퀘스트 데이터입니다.</param>
    /// <returns>퀘스트가 존재하면 true를 반환합니다.</returns>
    public bool TryGetQuest(int questId, out QuestData questData)
        => TryGetValid(Quest, questId, out questData);

    /// <summary>
    /// 맵 데이터를 조회합니다.
    /// </summary>
    /// <param name="mapId">조회할 맵 ID입니다.</param>
    /// <param name="mapData">조회된 맵 데이터입니다.</param>
    /// <returns>맵 데이터가 존재하면 true를 반환합니다.</returns>
    public bool TryGetMap(int mapId, out MapData mapData)
        => TryGetValid(Map, mapId, out mapData);

    /// <summary>
    /// 드롭 테이블을 조회합니다.
    /// </summary>
    /// <param name="dropTableId">조회할 드롭 테이블 ID입니다.</param>
    /// <param name="dropItems">조회된 드롭 목록입니다.</param>
    /// <returns>드롭 테이블이 존재하면 true를 반환합니다.</returns>
    public bool TryGetDropTable(int dropTableId, out IReadOnlyList<DropItemData> dropItems)
        => TryGetReadOnlyList(DropItem, dropTableId, out dropItems);

    /// <summary>
    /// 상점의 판매 아이템 목록을 조회합니다.
    /// </summary>
    public bool TryGetShopItems(int traderId, out IReadOnlyList<int> itemIds)
        => TryGetReadOnlyList(Shop, traderId, out itemIds);
    #endregion

    #region === 열거 ===
    /// <summary>
    /// 로드된 모든 아이템 데이터를 열거합니다.
    /// </summary>
    /// <returns>아이템 데이터 열거자입니다.</returns>
    public IEnumerable<ItemData> GetAllItems() => EnumerateValid(Item);

    /// <summary>
    /// 로드된 모든 맵 데이터를 열거.
    /// </summary>
    public IEnumerable<MapData> GetAllMaps() => EnumerateValid(Map);
    #endregion

    #region === 드롭 판정 ===
    /// <summary>
    /// 드롭 테이블을 기준으로 아이템 보상을 판정합니다.
    /// </summary>
    /// <param name="dropTableId">판정할 드롭 테이블 ID입니다.</param>
    /// <returns>판정에 성공한 아이템 ID와 수량 목록입니다.</returns>
    public List<(int itemId, int count)> RollDrop(int dropTableId)
    {
        if (TryGetDropTable(dropTableId,
                out IReadOnlyList<DropItemData> dropItems) == false)
        {
            return new List<(int itemId, int count)>();
        }

        List<(int itemId, int count)> rolled = _dropTableService.Roll(dropItems);

        // 맵에 설치된 QuestItemPickup으로만 얻을 수 있는 아이템은 상자/시체 드롭에서 제외한다.
        rolled.RemoveAll(r => WorldPlacedOnlyItemIds.Contains(r.itemId));
        return rolled;
    }

    // 맵에 설치된 QuestItemPickup으로만 얻고, 퀘스트 전용 그리드에 보관되는 아이템 ID.
    // (JunkItemData 중 8011 크스 맥주 병만 해당. 다른 잡템은 상자에서 나오는 일반 아이템이다.)
    public static readonly HashSet<int> WorldPlacedOnlyItemIds = new HashSet<int> { 8011 };
    #endregion

    #region === 조회 공통 헬퍼 ===
    // 테이블이 없거나 값이 null이면 false. TryGet 계열의 공통 처리를 한 곳에 모았다.
    static bool TryGetValid<T>(IReadOnlyDictionary<int, T> table, int id, out T value) where T : class
    {
        value = null;

        if (table == null)
        {
            return false;
        }

        return table.TryGetValue(id, out value) && value != null;
    }

    // List<T> 값을 IReadOnlyList<T>로 돌려준다. (외부에서 목록을 수정하지 못하게 한다)
    static bool TryGetReadOnlyList<T>(IReadOnlyDictionary<int, List<T>> table, int id, out IReadOnlyList<T> list)
    {
        list = null;

        if (table == null)
        {
            return false;
        }

        if (table.TryGetValue(id, out List<T> mutableList) == false || mutableList == null)
        {
            return false;
        }

        list = mutableList;

        return true;
    }

    static IEnumerable<T> EnumerateValid<T>(IReadOnlyDictionary<int, T> table) where T : class
    {
        if (table == null)
        {
            yield break;
        }

        foreach (T value in table.Values)
        {
            if (value != null)
            {
                yield return value;
            }
        }
    }
    #endregion
}