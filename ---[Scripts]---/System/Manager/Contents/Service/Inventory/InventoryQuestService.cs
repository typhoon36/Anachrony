using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 퀘스트 제출 아이템과 열쇠를 다루는 기능(보유 수량 집계, 차감, 열쇠 조회/사용)을 담당한다.
/// - 검색 대상은 "퀘스트 인벤토리 그리드(QuestItemContainers)"와 "퀘스트 창고(GameData.QuestStorageItem)"이다.
/// - 열쇠는 플레이어가 지닌 모든 그리드(PlayerCarriedContainers)도 함께 검색한다.
/// </summary>
public class InventoryQuestService
{
    readonly GameData _gameData;

    public InventoryQuestService(GameData gameData)
    {
        _gameData = gameData;
    }

    #region 판정 헬퍼

    /// <summary>itemId가 같고, requireFoundInRaid이면 레이드 획득품(FIR)까지 만족하는지.</summary>
    static bool Matches(ItemData item, int itemId, bool requireFoundInRaid)
    {
        return item != null
            && item.id == itemId
            && (!requireFoundInRaid || item.isFoundInRaid);
    }

    /// <summary>스택 수량. 수량 필드가 0 이하여도 최소 1개로 취급한다.</summary>
    static int StackOf(ItemData item) => Mathf.Max(1, item.itemCount);

    /// <summary>해당 문을 열 수 있고 사용 횟수가 남아있는 열쇠인지.</summary>
    static bool IsUsableKey(ItemData item, string doorId)
    {
        return item is KeyItemData key
            && key.targetDoorId == doorId
            && key.currentUses > 0;
    }

    #endregion

    #region 수량 집계

    /// <summary>
    /// 플레이어가 보유한 아이템 수량을 퀘스트 인벤토리와 퀘스트 창고에서 합산합니다.
    /// </summary>
    public int CountItemAcrossPlayer(int itemId, bool requireFoundInRaid = false)
    {
        int total = 0;

        foreach (UI_GridContainer container in UI_GridContainer.QuestItemContainers)
        {
            if (container == null) continue;

            foreach (UI_GridItem gridItem in container.GetPlacedItems())
            {
                if (gridItem == null) continue;

                ItemData item = gridItem.Item;
                if (Matches(item, itemId, requireFoundInRaid)) total += StackOf(item);
            }
        }

        if (_gameData.QuestStorageItem != null)
        {
            foreach (ItemData item in _gameData.QuestStorageItem.Values)
            {
                if (Matches(item, itemId, requireFoundInRaid)) total += StackOf(item);
            }
        }

        // 퀘스트 전용 아이템(8011 등) 외의 일반 아이템은 스태시/소지 그리드에서 센다.
        return total + CountInNormalStorage(itemId, requireFoundInRaid);
    }

    /// <summary>일반 보관 그리드(스태시·파우치·조끼·주머니·배낭)의 수량. 인벤 팝업이 없으면 GameData로 센다.</summary>
    int CountInNormalStorage(int itemId, bool requireFoundInRaid)
    {
        int total = 0;
        List<UI_GridContainer> live = new List<UI_GridContainer>(UI_InvenPopup.GetStorageGridsForQuest());

        if (live.Count > 0)
        {
            foreach (UI_GridContainer container in live)
            {
                foreach (UI_GridItem gridItem in container.GetPlacedItems())
                {
                    if (gridItem != null && Matches(gridItem.Item, itemId, requireFoundInRaid))
                        total += StackOf(gridItem.Item);
                }
            }
            return total;
        }

        foreach (Dictionary<int, ItemData> dict in NormalStorageDictionaries())
        {
            foreach (ItemData item in dict.Values)
            {
                if (Matches(item, itemId, requireFoundInRaid)) total += StackOf(item);
            }
        }

        return total;
    }

    IEnumerable<Dictionary<int, ItemData>> NormalStorageDictionaries()
    {
        if (_gameData.InvenItem != null) yield return _gameData.InvenItem;       // 스태시
        if (_gameData.PouchItem != null) yield return _gameData.PouchItem;
        if (_gameData.RigItem != null) yield return _gameData.RigItem;
        if (_gameData.PocketItem != null) yield return _gameData.PocketItem;
        if (_gameData.BackpackItem != null) yield return _gameData.BackpackItem;
    }

    #endregion

    #region 열쇠

    /// <summary>
    /// 지정된 문에 사용할 수 있는 열쇠를 플레이어 보유 영역에서 조회합니다.
    /// </summary>
    /// <param name="doorId">열쇠가 사용할 수 있는 문 ID입니다.</param>
    /// <returns>사용 가능한 열쇠가 있으면 반환하고, 없으면 null을 반환합니다.</returns>
    public KeyItemData FindKeyForDoor(string doorId)
    {
        if (string.IsNullOrEmpty(doorId)) return null;

        foreach (UI_GridContainer container in UI_GridContainer.PlayerCarriedContainers)
        {
            if (container == null) continue;

            foreach (UI_GridItem gridItem in container.GetPlacedItems())
            {
                if (gridItem != null && IsUsableKey(gridItem.Item, doorId))
                    return (KeyItemData)gridItem.Item;
            }
        }

        if (_gameData.QuestStorageItem == null) return null;

        foreach (ItemData item in _gameData.QuestStorageItem.Values)
        {
            if (IsUsableKey(item, doorId)) return (KeyItemData)item;
        }

        return null;
    }

    /// <summary>
    /// 열쇠 사용 횟수를 1회 차감합니다.
    /// 사용 횟수가 모두 소진되면 인벤토리에서 열쇠를 제거합니다.
    /// </summary>
    /// <param name="key">사용할 열쇠입니다.</param>
    /// <returns>열쇠 사용에 성공했으면 true를 반환합니다.</returns>
    public bool ConsumeKeyCharge(KeyItemData key)
    {
        if (key == null) return false;
        if (!key.TryUseKey()) return false;

        // 무제한 열쇠이거나 아직 횟수가 남아있으면 제거하지 않는다.
        if (key.maxUses <= 0 || key.currentUses > 0) return true;

        // 소진됨 → 그리드에서 먼저 찾아 제거하고, 없으면 퀘스트 창고에서 제거한다.
        if (!RemoveKeyFromCarriedGrid(key)) RemoveKeyFromQuestStorage(key);

        return true;
    }

    /// <summary>플레이어가 지닌 그리드에서 해당 열쇠를 찾아 제거한다. 제거했으면 true.</summary>
    static bool RemoveKeyFromCarriedGrid(KeyItemData key)
    {
        foreach (UI_GridContainer container in UI_GridContainer.PlayerCarriedContainers)
        {
            if (container == null) continue;

            UI_GridItem gridItem = container.FindGridItem(key);
            if (gridItem == null) continue;

            container.RemoveItem(gridItem);
            return true;
        }

        return false;
    }

    /// <summary>퀘스트 창고에서 해당 열쇠(같은 인스턴스) 1개를 제거한다.</summary>
    void RemoveKeyFromQuestStorage(KeyItemData key)
    {
        if (_gameData.QuestStorageItem == null) return;

        foreach (KeyValuePair<int, ItemData> pair in _gameData.QuestStorageItem)
        {
            if (!ReferenceEquals(pair.Value, key)) continue;

            _gameData.QuestStorageItem.Remove(pair.Key); // 순회를 즉시 끝내므로 안전하다.
            return;
        }
    }

    #endregion

    #region 차감

    /// <summary>
    /// 플레이어가 보유한 아이템을 퀘스트 인벤토리와 퀘스트 창고에서 차감합니다.
    /// 수량이 부족하면 아무것도 차감하지 않고 false를 반환합니다.
    /// </summary>
    public bool TryConsumeItemAcrossPlayer(int itemId, int count, bool requireFoundInRaid = false)
    {
        if (itemId <= 0 || count <= 0) return false;
        if (CountItemAcrossPlayer(itemId, requireFoundInRaid) < count) return false;

        int remaining = count;

        ConsumeFromGrids(UI_GridContainer.QuestItemContainers, itemId, requireFoundInRaid, ref remaining);

        if (remaining > 0 && _gameData.QuestStorageItem != null)
            ConsumeFromQuestStorage(itemId, requireFoundInRaid, ref remaining);

        if (remaining > 0) ConsumeFromNormalStorage(itemId, requireFoundInRaid, ref remaining);

        return remaining <= 0;
    }

    /// <summary>일반 보관 그리드에서 차감한다. 라이브 그리드가 있으면 그리드에서, 없으면 GameData에서.</summary>
    void ConsumeFromNormalStorage(int itemId, bool requireFoundInRaid, ref int remaining)
    {
        List<UI_GridContainer> live = new List<UI_GridContainer>(UI_InvenPopup.GetStorageGridsForQuest());

        if (live.Count > 0)
        {
            ConsumeFromGrids(live, itemId, requireFoundInRaid, ref remaining);
            UI_InvenPopup.SaveStorageNow(); // 그리드 변경을 GameData에 반영 (다음 저장/복원에서 되살아나지 않게)
            return;
        }

        foreach (Dictionary<int, ItemData> dict in NormalStorageDictionaries())
        {
            if (remaining <= 0) break;
            ConsumeFromDictionary(dict, itemId, requireFoundInRaid, ref remaining);
        }
    }

    /// <summary>그리드 목록에서 remaining만큼 차감한다. (스택이 비면 슬롯을 제거)</summary>
    static void ConsumeFromGrids(IEnumerable<UI_GridContainer> containers, int itemId, bool requireFoundInRaid, ref int remaining)
    {
        foreach (UI_GridContainer container in containers)
        {
            if (container == null || remaining <= 0) continue;

            // 순회 중 RemoveItem으로 원본 컬렉션이 바뀌므로 복사본을 돈다.
            foreach (UI_GridItem gridItem in new List<UI_GridItem>(container.GetPlacedItems()))
            {
                if (remaining <= 0) break;
                if (gridItem == null) continue;

                ItemData item = gridItem.Item;
                if (!Matches(item, itemId, requireFoundInRaid)) continue;

                int stack = StackOf(item);

                if (stack <= remaining)
                {
                    remaining -= stack;
                    container.RemoveItem(gridItem);
                }
                else
                {
                    item.itemCount = stack - remaining;
                    gridItem.RefreshUI();
                    remaining = 0;
                }
            }
        }
    }

    /// <summary>퀘스트 창고에서 remaining만큼 차감한다. (스택이 비면 항목을 제거)</summary>
    void ConsumeFromQuestStorage(int itemId, bool requireFoundInRaid, ref int remaining)
        => ConsumeFromDictionary(_gameData.QuestStorageItem, itemId, requireFoundInRaid, ref remaining);

    /// <summary>GameData 딕셔너리에서 remaining만큼 차감한다. (스택이 비면 항목을 제거)</summary>
    static void ConsumeFromDictionary(Dictionary<int, ItemData> storage, int itemId, bool requireFoundInRaid, ref int remaining)
    {
        List<int> removeKeys = new List<int>();

        foreach (KeyValuePair<int, ItemData> pair in storage)
        {
            if (remaining <= 0) break;

            ItemData item = pair.Value;
            if (!Matches(item, itemId, requireFoundInRaid)) continue;

            int stack = StackOf(item);

            if (stack <= remaining)
            {
                remaining -= stack;
                removeKeys.Add(pair.Key);
            }
            else
            {
                item.itemCount = stack - remaining;
                remaining = 0;
            }
        }

        foreach (int key in removeKeys)
            storage.Remove(key);
    }

    /// <summary>
    /// 여러 퀘스트 제출 아이템을 모두 검증한 뒤 한 번에 차감합니다.
    /// 하나라도 부족하면 어떤 아이템도 차감하지 않습니다.
    /// </summary>
    public bool TryConsumeQuestItems(IReadOnlyList<QuestTargetData> targets)
    {
        if (targets == null) return true;

        // 아이템 ID별 총 필요 수량 / 그중 레이드 획득품(FIR) 필요 수량
        Dictionary<int, int> totalRequirements = new Dictionary<int, int>();
        Dictionary<int, int> firRequirements = new Dictionary<int, int>();
        CollectRequirements(targets, totalRequirements, firRequirements);

        // 1) 전부 보유 중인지 먼저 검증 (하나라도 부족하면 차감 없이 종료)
        if (!HasAllRequirements(totalRequirements, firRequirements)) return false;

        // 2) FIR 필요분을 먼저 차감한다. (일반 아이템이 FIR 아이템을 먼저 소모하지 않도록)
        foreach (KeyValuePair<int, int> fir in firRequirements)
        {
            if (!TryConsumeItemAcrossPlayer(fir.Key, fir.Value, requireFoundInRaid: true))
                return false;
        }

        // 3) 나머지(일반) 필요분을 차감한다.
        foreach (KeyValuePair<int, int> total in totalRequirements)
        {
            firRequirements.TryGetValue(total.Key, out int firCount);

            int normalCount = total.Value - firCount;
            if (normalCount <= 0) continue;

            if (!TryConsumeItemAcrossPlayer(total.Key, normalCount)) return false;
        }

        return true;
    }

    /// <summary>제출형(HandOverItem) 목표만 골라 아이템별 필요 수량을 누적한다.</summary>
    static void CollectRequirements(IReadOnlyList<QuestTargetData> targets,
        Dictionary<int, int> totalRequirements, Dictionary<int, int> firRequirements)
    {
        foreach (QuestTargetData target in targets)
        {
            if (target == null || target.targetType != Define.QuestType.HandOverItem) continue;
            if (target.targetCount <= 0) continue;

            AddCount(totalRequirements, target.targetId, target.targetCount);

            if (target.requireFoundInRaid)
                AddCount(firRequirements, target.targetId, target.targetCount);
        }
    }

    /// <summary>딕셔너리의 key 항목에 count를 더한다. (없으면 새로 만든다)</summary>
    static void AddCount(Dictionary<int, int> dict, int key, int count)
    {
        dict.TryGetValue(key, out int current);
        dict[key] = current + count;
    }

    /// <summary>총 수량과 FIR 수량을 모두 만족하는지 검사한다.</summary>
    bool HasAllRequirements(Dictionary<int, int> totalRequirements, Dictionary<int, int> firRequirements)
    {
        foreach (KeyValuePair<int, int> requirement in totalRequirements)
        {
            int itemId = requirement.Key;

            if (CountItemAcrossPlayer(itemId) < requirement.Value) return false;

            firRequirements.TryGetValue(itemId, out int requiredFirCount);

            if (requiredFirCount > 0 &&
                CountItemAcrossPlayer(itemId, requireFoundInRaid: true) < requiredFirCount)
                return false;
        }

        return true;
    }

    #endregion
}