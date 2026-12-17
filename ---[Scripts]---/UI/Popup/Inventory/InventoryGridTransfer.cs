using System;
using System.Collections.Generic;
using UnityEngine;

/*
 * 인벤토리 그리드 아이템 이동 유틸리티
 * - 전달된 순서대로 그리드를 확인해 아이템을 처음 배치할 수 있는 곳에 추가한다.
 * 설계 포인트: 그리드 후보의 순서가 배치 우선순위가 된다.
 */
public static class InventoryGridTransfer
{
    public enum QuickMoveResult
    {
        Handled,
        StashFull,
    }

    /// <summary>
    /// 우클릭 빠른 이동을 처리한다. 루팅/스태시 이동은 직접 수행하고, 소모품 사용과 장착은 호출자에게 위임한다.
    /// </summary>
    /// <param name="item">이동 또는 처리할 아이템.</param>
    /// <param name="source">아이템이 놓인 원본 그리드.</param>
    /// <param name="lootGrid">현재 루팅 중인 그리드.</param>
    /// <param name="stashGrid">플레이어 스태시 그리드.</param>
    /// <param name="equipItem">장착 처리를 수행하는 콜백.</param>
    /// <param name="useItem">소모품 사용을 수행하는 콜백.</param>
    /// <param name="saveInventory">스태시 아이템 이동 후 저장하는 콜백.</param>
    /// <returns>처리 결과.</returns>
    public static QuickMoveResult HandleQuickMove(
        ItemData item,
        UI_GridContainer source,
        UI_GridContainer lootGrid,
        UI_GridContainer stashGrid,
        Action<ItemData, UI_GridContainer, UI_GridItem> equipItem,
        Action<UseItemData, UI_GridContainer> useItem,
        Action saveInventory,
        Func<ItemData, bool> storeLoot = null)   // 루팅 아이템 보관 방식 (레이드: 소지 그리드)
    {
        if (source == lootGrid)
        {
            bool stored = storeLoot != null ? storeLoot(item) : (stashGrid != null && stashGrid.TryAdd(item));
            if (stored)
            {
                UI_GridItem.NotifyLooted(item);
                RemoveFromContainer(lootGrid, item);
                saveInventory();
                return QuickMoveResult.Handled;
            }
            return QuickMoveResult.StashFull;
        }

        if (source == stashGrid)
        {
            if (lootGrid != null && lootGrid.TryAdd(item))
                RemoveFromContainer(stashGrid, item);

            return QuickMoveResult.Handled;
        }

        if (item is UseItemData consumable)
            useItem(consumable, source);
        else
            equipItem(item, source, source.FindGridItem(item));

        return QuickMoveResult.Handled;
    }

    /// <summary>
    /// 후보 그리드를 순서대로 확인해 아이템을 배치할 수 있는 첫 번째 그리드에 추가한다.
    /// </summary>
    /// <param name="item">이동할 아이템.</param>
    /// <param name="candidates">우선순위 순서대로 검사할 그리드들.</param>
    /// <returns>배치에 성공하면 true, 모든 후보에서 실패하면 false.</returns>
    public static bool TryAddToFirstAvailable(ItemData item, params UI_GridContainer[] candidates)
    {
        if (item.IsNull() == true || candidates == null) return false;

        foreach (UI_GridContainer container in candidates)
        {
            if (container.IsNull() == true || !container.TryAdd(item)) continue;

            return true;
        }

        return false;
    }

    /// <summary>
    /// 지정된 아이템을 컨테이너에서 제거한다.
    /// </summary>
    /// <param name="container">아이템이 들어 있는 그리드.</param>
    /// <param name="item">제거할 아이템.</param>
    public static void RemoveFromContainer(UI_GridContainer container, ItemData item)
    {
        if (container == null) return;
        container.RemoveItem(container.FindGridItem(item));
    }

    /// <summary>
    /// 원본 그리드의 아이템을 지정된 대상 그리드 순서대로 옮긴다.
    /// 어디에도 배치하지 못한 아이템은 경고를 출력한다.
    /// </summary>
    /// <param name="source">원본 그리드.</param>
    /// <param name="destinations">대상 그리드들.</param>
    public static void EvacuateGridItems(UI_GridContainer source, params UI_GridContainer[] destinations)
    {
        if (source == null || destinations == null) return;

        List<ItemData> items = new List<ItemData>();
        foreach (UI_GridItem gridItem in source.GetPlacedItems())
        {
            if (gridItem?.Item != null)
                items.Add(gridItem.Item);
        }

        foreach (ItemData item in items)
        {
            bool moved = false;

            foreach (UI_GridContainer destination in destinations)
            {
                if (destination == null || destination == source || !destination.TryAdd(item))
                    continue;

                moved = true;
                break;
            }

            if (!moved)
            {
                Debug.LogWarning($"[InventoryGridTransfer] 그리드 공간 부족으로 아이템 이동 실패: {item.itemName}");
            }
        }
    }

    /// <summary>
    /// 장착 장비에 맞춰 내부 그리드를 갱신하고, 기존 아이템을 전달된 대상 그리드로 옮긴다.
    /// </summary>
    /// <param name="grid">크기를 갱신할 장비 내부 그리드.</param>
    /// <param name="equipment">장착 장비. null이면 그리드를 비활성 크기로 되돌린다.</param>
    /// <param name="defaultCols">장비 열 수가 지정되지 않았을 때 사용할 기본 열 수.</param>
    /// <param name="defaultRows">장비 행 수가 지정되지 않았을 때 사용할 기본 행 수.</param>
    /// <param name="destinations">기존 아이템을 옮길 대상 그리드들.</param>
    public static void ConfigureEquipmentGrid(UI_GridContainer grid, ArmorItemData equipment,
        int defaultCols, int defaultRows, params UI_GridContainer[] destinations)
    {
        if (grid == null) return;

        EvacuateGridItems(grid, destinations);
        ResizeEquipmentGrid(grid, equipment, defaultCols, defaultRows);
    }

    // 내용물 이동은 호출자가 이미 끝낸 상태에서 그리드 크기/활성만 맞춘다.
    static void ResizeEquipmentGrid(UI_GridContainer grid, ArmorItemData equipment, int defaultCols, int defaultRows)
    {
        if (grid == null) return;

        // 내용물은 이미 장비(Contents)로 옮겨졌다. 화면 뷰만 이벤트 없이 지워서
        // 전역 제거 이벤트(퀘스트/무게/루팅 목록)로 데이터가 사라지지 않게 한다.
        grid.ClearAllSilently();
        Managers.Game.Inventory?.MarkWeightDirty();

        if (equipment == null)
        {
            grid.Resize(0, 0);
            grid.gameObject.SetActive(false);   // 미착용이면 행 자체를 숨김 (레이아웃에서도 제외됨)
            return;
        }

        grid.gameObject.SetActive(true);        // 크기를 맞추기 전에 먼저 켬 (Awake/OnEnable 선행)

        int cols = equipment.containerCols > 0 ? equipment.containerCols : defaultCols;
        int rows = equipment.containerRows > 0 ? equipment.containerRows : defaultRows;
        grid.SetBlocks(equipment.ParseLayout());   // 레이아웃이 없으면 null -> 균일 격자
        grid.Resize(cols, rows);
    }


    /// <summary>
    /// 장비 교체 시 이전 장비의 내용물을 그 장비(previous.contents)에 돌려주고,
    /// 새 장비의 내용물을 그리드에 펼친다. 방어구처럼 담을 수 없는 아이템은 destinations로 대피시킨다.
    /// </summary>
    public static void ConfigureEquipmentGrid(UI_GridContainer grid, ArmorItemData equipment,
        int defaultCols, int defaultRows, ArmorItemData previous, params UI_GridContainer[] destinations)
    {
        if (grid == null) return;

        if (previous != null)
        {
            previous.Contents.Clear();
            List<ItemData> leftovers = new List<ItemData>();
            foreach (UI_GridItem gi in grid.GetPlacedItems())
            {
                if (gi?.Item == null) continue;
                if (grid._placed.TryGetValue(gi, out Vector2Int cell))
                {
                    gi.Item.gridPlaced = true;
                    gi.Item.gridCol = cell.x;
                    gi.Item.gridRow = cell.y;
                    gi.Item.gridRotated = gi.IsRotated;
                }
                if (!previous.Contents.Add(gi.Item)) leftovers.Add(gi.Item);
            }

            foreach (ItemData item in leftovers)
            {
                foreach (UI_GridContainer d in destinations)
                    if (d != null && d != grid && d.TryAdd(item)) break;
            }
        }
        else
        {
            EvacuateGridItems(grid, destinations);
        }

        ResizeEquipmentGrid(grid, equipment, defaultCols, defaultRows);   // 위에서 이미 비웠으므로 대피(Evacuate) 없이 크기만 맞춘다

        if (equipment == null || equipment.Contents.Count == 0) return;

        List<ItemData> stored = equipment.Contents.ToList();
        foreach (ItemData item in stored) item.RestoreAssets();
        InventoryGridPersistence.PlaceAll(grid, stored);
        equipment.Contents.Clear();   // 장착 중엔 그리드가 단일 저장소 (중복 방지)
    }
}