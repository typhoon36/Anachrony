using System.Collections.Generic;
using Scripts.UI.SubItem;
using UnityEngine;

/*
 * 정적 루팅 컨테이너 ( 월드 오브젝트 루팅).
 */
[DisallowMultipleComponent]
public class WorldContainer : MonoBehaviour, IInteractable, IInteractLabel
{
    [Header("Container Info")]
    [SerializeField] string _containerName = "상자";
    [SerializeField] int _dropTableId;

    [Header("Timing")]
    [SerializeField, Min(0f)] float _searchDuration = 2f;

    // 잠긴 캐비닛/금고용. 비어있으면(기본값) 기존과 동일하게 열쇠 없이 열린다.
    [Header("Lock (선택)")]
    [SerializeField] string _requireDoorId = "";

    List<ItemData> _lootItems;
    bool _isGenerated;
    bool _isUnlocked;


    /// <summary>
    /// 스포너가 상자를 만든 직후 호출한다. 이름과 드롭 테이블을 지정하고 루팅 상태를 초기화한다.
    /// (프리팹에 직접 배치한 상자는 호출 없이 인스펙터 값을 그대로 쓴다)
    /// </summary>
    public void Setup(string containerName, int dropTableId)
    {
        if (!string.IsNullOrEmpty(containerName)) _containerName = containerName;
        _dropTableId = dropTableId;

        // 이미 한 번 열린 뒤에 Setup이 다시 불려도 새 테이블로 다시 굴리도록 초기화
        _isGenerated = false;
        _lootItems = null;
    }

    public string InteractionVerb => Loc.Get("검색");
    public string InteractionTargetName => null;

    void OnEnable() => UI_GridContainer.OnItemRemovedGlobal += HandleItemRemovedFromAnyGrid;


    void OnDisable() => UI_GridContainer.OnItemRemovedGlobal -= HandleItemRemovedFromAnyGrid;
    void HandleItemRemovedFromAnyGrid(ItemData item) => _lootItems?.Remove(item);

    void GenerateLootIfNeeded()
    {
        if (_isGenerated) return;
        _isGenerated = true;
        _lootItems = new List<ItemData>();

        // 드롭 테이블에서 아이템을 가져와서 _lootItems에 추가
        foreach (var (itemId, count) in Managers.Data.RollDrop(_dropTableId))
        {
            ItemData item = Managers.Data.CallItem(itemId);
            if (item.IsNull() == true) continue;

            item.itemCount = count;
            _lootItems.Add(item);
        }
    }

    // 잠금 조건 검사. 문 없음(빈 문자열)이거나 이미 이번 세션에 열쇠로 연 적이 있으면 통과.
    bool TryUnlock()
    {
        if (string.IsNullOrEmpty(_requireDoorId) || _isUnlocked) return true;

        KeyItemData key = Managers.Game.Inventory.FindKeyForDoor(_requireDoorId);
        if (key == null)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("열쇠가 맞지않습니다.", Color.red);
            return false;
        }

        Managers.Game.Inventory.ConsumeKeyCharge(key);
        _isUnlocked = true;
        return true;
    }

    public void Interact(GameObject interactor)
    {
        if (!TryUnlock()) return;

        GenerateLootIfNeeded();

        var invenPopup = Managers.UI.ShowPopupUI<UI_InvenPopup>();
        if (invenPopup == null) return;

        // 컨테이너 1개(팝업 안에서 _searchDuration만큼 수색 대기 후 즉시 픽업 가능)로 감싸서 OpenLoot에 전달한다.
        var single = new LootContainer(_containerName, _searchDuration, _lootItems);

        // 상자: 컨테이너 1개 고정이라 스크롤이 필요 없는 고정 패널로 표시
        invenPopup.OpenLoot(_containerName, null, new List<LootContainer> { single }, isCorpse: false);
        Managers.Game.IsInteract = true;
    }
}