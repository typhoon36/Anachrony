using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

/* 
 * File : DropTable
 * Desc : 드롭 테이블을 기준으로 아이템 보상 수량을 판정합니다.
*/
public sealed class DropTableService
{
    /// <summary>
    /// 드롭 목록에서 아이템을 무작위로 판정합니다.
    /// </summary>
    /// <param name="dropItems">판정할 드롭 목록입니다.</param>
    /// <returns>판정에 성공한 아이템 ID와 수량 목록입니다.</returns>
    public List<(int itemId, int count)> Roll(IReadOnlyList<DropItemData> dropItems)
    {
        List<(int itemId, int count)> result = new List<(int itemId, int count)>();

        if (dropItems == null) return result;


        foreach (DropItemData entry in dropItems)
        {
            if (entry == null) continue;

            if (Random.value > entry.chance) continue;


            int minCount = Mathf.Max(0, entry.minCount);

            int maxCount = Mathf.Max(minCount, entry.maxCount);

            int count = Random.Range(minCount, maxCount + 1);

            if (count <= 0) continue;

            // '|'로 여러 ID를 적었다면 그중 하나를 균등 확률로 고른다.
            int itemId = entry.itemIds != null && entry.itemIds.Length > 0
                ? entry.itemIds[Random.Range(0, entry.itemIds.Length)]
                : entry.itemId;

            if (itemId <= 0) continue;

            result.Add((itemId, count));
        }

        // 모든 행이 빗나가 빈 시체/상자가 되는 것을 막는다: 최소 1줄은 chance 가중치로 보장.
        if (result.Count == 0) RollGuaranteed(dropItems, result);

        return result;
    }

    static void RollGuaranteed(IReadOnlyList<DropItemData> dropItems, List<(int itemId, int count)> result)
    {
        float total = 0f;
        foreach (DropItemData e in dropItems)
            if (e != null && e.chance > 0f) total += e.chance;
        if (total <= 0f) return;

        float pick = Random.value * total;
        foreach (DropItemData e in dropItems)
        {
            if (e == null || e.chance <= 0f) continue;
            pick -= e.chance;
            if (pick > 0f) continue;

            int itemId = e.itemIds != null && e.itemIds.Length > 0
                ? e.itemIds[Random.Range(0, e.itemIds.Length)]
                : e.itemId;
            if (itemId <= 0) return;

            int minCount = Mathf.Max(1, e.minCount);
            int maxCount = Mathf.Max(minCount, e.maxCount);
            result.Add((itemId, Random.Range(minCount, maxCount + 1)));
            return;
        }
    }
}