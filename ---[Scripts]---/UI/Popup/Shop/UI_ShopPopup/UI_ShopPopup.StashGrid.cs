using UnityEngine;

/*
 * File: UI_ShopPopup.StashGrid.cs
 * Desc: UI_ShopPopup의 우측 플레이어 스태시 그리드 — 휴대 그리드 등록/해제
 */
public partial class UI_ShopPopup
{
    #region === Stash Grid ===
    bool _shopStashActive;   // 스태시 그리드를 휴대 그리드로 등록해 둔 동안(= 상점 세션 중) true
    /// <summary>
    /// 상점 세션에서 플레이어 스태시 그리드를 휴대 그리드로 등록하고 저장된 아이템을 복원한다.
    /// </summary>
    void PrepareShopStashGrid()
    {
        UI_GridContainer stashContainer = GetStashContainer();
        if (stashContainer == null) return;

        // 인벤토리(스태시 화면)에서 옮기거나 정리한 내용이 아직 데이터에 저장되지 않았을 수 있으므로
        // 상점이 스태시를 복원하기 전에 먼저 저장한다.
        UI_InvenPopup inven = UI_InvenPopup.Instance;
        if (inven.IsNull() == false) inven.SaveAllToData();

        if (!UI_GridContainer.PlayerCarriedContainers.Contains(stashContainer))
            UI_GridContainer.PlayerCarriedContainers.Add(stashContainer);

        _shopStashActive = true;   // 이제부터 Ctrl+클릭은 UI_InvenPopup 대신 이 상점이 처리한다(TryHandleQuickMove)

        stashContainer.ClearAll();
        foreach (var item in Managers.Game.InvenItem.Values)
        {
            if (item != null)
                stashContainer.TryAdd(item);
        }
    }

    /// <summary>
    /// 상점 세션이 끝나거나 퀘스트 탭으로 넘어갈 때 플레이어 스태시 그리드의 휴대 그리드 등록을 해제한다.
    /// </summary>
    void UnregisterShopStashGrid()
    {
        _shopStashActive = false;

        UI_GridContainer stashContainer = GetStashContainer();
        if (stashContainer != null && UI_GridContainer.PlayerCarriedContainers.Contains(stashContainer))
        {
            UI_GridContainer.PlayerCarriedContainers.Remove(stashContainer);
        }
    }

    // 상점의 스태시 그리드는 인벤토리 팝업 스태시의 UI 사본이다. 구매/판매는 사본에서 일어나므로,
    // 닫기 경로(나가기 버튼, 하단 메뉴, 뒤로 버튼, 씬 전환 등)와 상관없이 결과가 유지되도록
    // 거래가 일어난 즉시 인벤토리 팝업의 스태시 그리드에도 같은 변경을 반영한다.
    static void SyncInvenStash(ItemData item, bool added)
    {
        UI_InvenPopup inven = UI_InvenPopup.Instance;
        if (inven.IsNull() == true) return;

        if (added) inven.SyncStashAdd(item);
        else inven.SyncStashRemove(item);
    }

    UI_GridContainer GetStashContainer()
    {
        GameObject stashGridGo = GetObject((int)Gameobjects.PlayerStashGrid);
        if (stashGridGo == null) return null;

        return stashGridGo.GetComponent<UI_GridContainer>();
    }
    #endregion
}