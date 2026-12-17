using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/*
 * File: UI_ArmorSlot.cs
 * Desc : 방어구 슬롯
 */
public class UI_ArmorSlot : UI_ItemDragSlot, IGridDropTarget
{
    public Define.ArmorType armorType = Define.ArmorType.Unknown;
    public ArmorItemData armorItem;
    [SerializeField] UI_ItemBadge _badge;   // 보험/인레이드 배지
    enum NameTexts { ItemNameText, }
    public bool CanAccept(ItemData item)
      => (item is ArmorItemData a && a.armorType == armorType && !ArmorEquipRules.HasConflict(a))
      || CanStoreInEquipped(item);

    // 장착 중인 조끼/배낭/파우치 아이콘 위에 일반 아이템을 놓으면 그 안의 빈 칸에 넣는다.
    UI_GridContainer GetEquippedGrid(ItemData item)
    {
        if (item == null || armorItem == null || !armorItem.HasContainer || item == armorItem) return null;
        if (item is ArmorItemData same && same.armorType == armorType) return null;   // 같은 종류 방어구는 장착/교체 규칙이 담당
        return UI_InvenPopup.Instance != null ? UI_InvenPopup.Instance.GetEquipmentGrid(armorType) : null;
    }

    bool CanStoreInEquipped(ItemData item)
    {
        UI_GridContainer grid = GetEquippedGrid(item);
        return grid != null && grid.HasSpaceFor(item);
    }

    public override void SetInfo()
    {
        base.SetInfo();
        BindText(typeof(NameTexts));

        if (Managers.Game.CurrentArmor.TryGetValue(armorType, out armorItem) == true)
        {
            base.AddItem(armorItem);
            AddArmor(armorItem);
        }

        RefreshNameText();
    }

    public void OnGridItemDropped(UI_GridItem gridItem)
    {
        UI_GridContainer equippedGrid = GetEquippedGrid(gridItem.Item);
        if (equippedGrid != null)
        {
            StoreInEquippedGrid(gridItem, equippedGrid);
            return;
        }

        ArmorItemData incoming = gridItem.Item as ArmorItemData;

        // Alt+클릭/더블클릭/메뉴 장착은 CanAccept를 거치지 않으므로 여기서도 막는다. (방탄 리그 <-> 방탄복)
        if (ArmorEquipRules.HasConflict(incoming))
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(Loc.Get(ArmorEquipRules.ConflictMessage), Color.yellow);
            return;
        }

        ItemData prevItem = item;

        UI_GridContainer srcContainer = gridItem.Container;
        Vector2Int pos =
            srcContainer._placed.TryGetValue(gridItem, out var p) ? p : Vector2Int.zero;

        gridItem.RestoreRotationForRemoval();
        bool rotated = gridItem.IsRotated;

        // 먼저 칸을 비우고 기존 방어구를 그 자리(또는 빈 칸)에 돌려놓는다. 자리가 없으면 교체를 취소한다.
        // (예전엔 AddItem 실패를 무시해서 크기가 다른 조끼/배낭을 교체하면 기존 장비가 사라질 수 있었다)
        srcContainer.RemoveItem(gridItem);

        if (prevItem.IsNull() == false
            && !(srcContainer.AddItem(prevItem, pos.x, pos.y) || srcContainer.TryAdd(prevItem)))
        {
            srcContainer.AddItem(incoming, pos.x, pos.y, rotated); // 롤백
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(Loc.Get("교체할 공간이 없습니다."), Color.red);
            return;
        }

        AddItem(incoming);
    }
    void StoreInEquippedGrid(UI_GridItem gridItem, UI_GridContainer grid)
    {
        UI_GridContainer source = gridItem.Container;
        if (source == null || source == grid) return;   // 이미 그 안에 있으면 할 일 없음(원위치 복귀)

        ItemData moving = gridItem.Item;
        if (!grid.HasSpaceFor(moving))
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(Loc.Get("공간이 없습니다."), Color.red);
            return;
        }

        // 컨테이너 간 이동(MoveWholeItem)과 같은 순서: 원본 제거 -> 대상 추가. 제거 이벤트가 새 배치를 지우지 않게 한다.
        gridItem.RestoreRotationForRemoval();
        Vector2Int origin = source._placed.TryGetValue(gridItem, out Vector2Int p) ? p : Vector2Int.zero;
        bool originRotated = gridItem.IsRotated;
        source.RemoveItem(gridItem);

        if (!grid.TryAdd(moving))
        {
            source.AddItem(moving, origin.x, origin.y, originRotated);   // 롤백
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(Loc.Get("공간이 없습니다."), Color.red);
            return;
        }

        if (source.IsLootSource && !grid.IsLootSource)
            UI_GridItem.NotifyLooted(moving);
    }

    /// <summary>
    /// 방어구 교체
    /// </summary>
    /// <param name="itemSlot"></param>
    public void ChangeArmor(UI_ItemSlot itemSlot)
    {
        ChangeSlot(itemSlot);
    }

    public override void AddItem(ItemData _item, int count = 1)
    {
        base.AddItem(_item, count);

        armorItem = _item as ArmorItemData;

        // 장착 중인 장비가 있다면 비활성화
        if (Managers.Game.CurrentArmor.ContainsKey(armorType) == true)
        {
            // 현재 장착한 장비 가져오기
            ArmorItemData currentArmor = Managers.Game.CurrentArmor[armorType];

            // 플레이어가 현재 입고 있는 장비 오브젝트 비활성화
            EquipmentActive(currentArmor, false);
            Managers.Game.RefreshArmor(currentArmor, false);
        }

        // 방어구 장착
        AddArmor(armorItem);

        RefreshNameText();

        // [버그 수정] Rig/Backpack/SecureContainer는 장착한 아이템의 크기에 맞춰
        // 중앙 그리드를 리사이즈해야 함 (기존엔 이 호출이 아예 없었음).
        UI_InvenPopup.Instance?.OnArmorSlotChanged(armorType, armorItem);
    }

    protected override void OnClickSlot(PointerEventData eventData)
    {
        if (item.IsNull() == true || UI_DragSlot.instance.dragSlotItem.IsNull() == false) return;

        // 장착된 방어구 슬롯을 우클릭하면 컨텍스트 메뉴가 뜬다.
        if (eventData.button == PointerEventData.InputButton.Right && !Input.GetKey(KeyCode.LeftAlt))
        {
            UI_ItemContextMenu.OpenFor(new UI_ItemContextMenu.ItemContextInfo
            {
                item = item,
                armorSlot = this,
            }, eventData.position);
            return;
        }

        // 장비 해제(Alt 또는 Ctrl + 좌클릭 - 타르코프 빠른 이동)
        if ((Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            && eventData.button == PointerEventData.InputButton.Left)
        {
            bool moved = UI_InvenPopup.Instance != null
                && UI_InvenPopup.Instance.TryUnequipToCarried(item, this, null);

            if (!moved)
            {
                string message = Managers.Scene.CurrentScene != null
                    && Managers.Scene.CurrentScene.SceneType == Define.Scene.Stash
                    ? Loc.Get("스태시에 공간이 없습니다.")
                    : Loc.Get("인벤토리에 공간이 없습니다.");
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo(message, Color.red);
            }
        }
    }

    protected override void OnEndDragSlot(PointerEventData eventData)
    {
        if (item.IsNull() == false && UI_DragSlot.instance.dragSlotItem == this)
        {
            bool moved =
                UI_InvenPopup.Instance != null && UI_InvenPopup.Instance.TryUnequipToCarried(item, this, null);

            if (moved == false)
            {
                string message = Managers.Scene.CurrentScene != null
                    && Managers.Scene.CurrentScene.SceneType == Define.Scene.Stash
                    ? Loc.Get("스태시에 공간이 없습니다.")
                    : Loc.Get("인벤토리에 공간이 없습니다.");
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo(message, Color.red);
            }
        }

        base.OnEndDragSlot(eventData);
    }

    /// <summary>
    ///  장비 장착
    /// </summary>
    /// <param name="armorItem"></param>
    void AddArmor(ArmorItemData armorItem)
    {
        // 장비 장착 진행
        if (Managers.Game.CurrentArmor.ContainsKey(armorType) == false)
        {
            Managers.Game.CurrentArmor.Add(armorType, armorItem);
        }
        else
        {
            Managers.Game.CurrentArmor[armorType] = armorItem;
        }

        // 장비 오브젝트 활성화
        EquipmentActive(armorItem, true);

        // 스탯 적용
        Managers.Game.RefreshArmor(armorItem, true);
    }

    // 캐릭터 장비 파츠 활성화 여부
    void EquipmentActive(ArmorItemData armor, bool isActive)
    {
        if (armor.charEquipment.IsNull() == false)
        {
            foreach (GameObject obj in armor.charEquipment)
            {
                obj.SetActive(isActive);
            }

            return;
        }
    }

    /// <summary>
    /// 현재 Managers.Game.CurrentArmor 데이터 기준으로 슬롯을 다시 그린다.
    /// ClearSlot()과 달리 CurrentArmor를 건드리지 않는다. (스캐브 로드아웃 교체/복구용)
    /// </summary>
    public void ReloadFromData()
    {
        if (armorItem.IsNull() == false)
        {
            EquipmentActive(armorItem, false);
            Managers.Game.RefreshArmor(armorItem, false);
        }
        base.ClearSlot();
        armorItem = null;

        if (Managers.Game.CurrentArmor.TryGetValue(armorType, out ArmorItemData a) && a.IsNull() == false)
        {
            base.AddItem(a);
            armorItem = a;
            EquipmentActive(a, true);
            Managers.Game.RefreshArmor(a, true);
        }
        RefreshNameText();
    }

    public override void ClearSlot()
    {
        base.ClearSlot();
        RefreshNameText();

        // 빈 슬롯에서 호출돼도 NRE가 나지 않도록 가드
        if (armorItem.IsNull() == false)
        {
            EquipmentActive(armorItem, false);
            Managers.Game.RefreshArmor(armorItem, false);
        }
        armorItem = null;
        Managers.Game.CurrentArmor.Remove(armorType);

        // 해제 시 기본 크기로 축소 (장착 시와 동일한 경로로 처리)
        UI_InvenPopup.Instance?.OnArmorSlotChanged(armorType, null);
    }

    /// 장착 중이면 아이템 이름, 비어있으면 빈 문자열
    void RefreshNameText()
    {
        TextMeshProUGUI nameText = GetText(typeof(NameTexts), (int)NameTexts.ItemNameText);
        if (nameText.IsNull() == true) return;

        nameText.text = item.IsNull() ? "" : ItemNameUtil.Build(item);
        _badge?.Refresh(item);
    }
}