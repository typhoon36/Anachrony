using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

/* 
 * File: UI_QuickSlot.cs
 * Desc : 퀵슬롯 UI 컴포넌트
 */
public class UI_QuickSlot : MonoBehaviour, IGridDropTarget, IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
{
    public int key;
    [SerializeField] Image icon;
    [SerializeField] TextMeshProUGUI keyText;

    [SerializeField] TextMeshProUGUI nameText;
    [SerializeField] TextMeshProUGUI countText;
    [SerializeField] GameObject selectedOutline;

    [Header("Weapon Slot")]
    [Tooltip("1~2번 슬롯은 무기 전용으로 예약.")]
    [SerializeField] bool isWeaponSlotReserved;

    [Header("Use Progress")]
    [SerializeField] Image progressFill;

    ItemData _item;
    bool _isWeaponSlot;
    WeaponItemData _shownWeapon;   // 무기 슬롯이 현재 표시 중인 장착 무기 (변경 감지용)
    int _shownCount = -1;          // 아이템 슬롯이 현재 표시 중인 개수 (변경 감지용)
    bool _isShowingProgress;

    // 퀵슬롯끼리 순서 변경 / 드래그로 배정 해제 지원용.
    // 실제 아이템은 그리드 인벤토리에 그대로 있고, 퀵슬롯은 단축키 참조만 갖고 있으므로
    // 드래그 시에도 아이템을 옮기는 게 아니라 "어느 키에 배정돼 있는지"만 바꾸면 됨.
    static UI_QuickSlot _draggingSlot;
    static readonly List<RaycastResult> _raycastBuffer = new List<RaycastResult>();

    // 켜져 있는 모든 퀵슬롯 (인게임 퀵바 + 인벤 퀵바 동기화용)
    static readonly List<UI_QuickSlot> _instances = new List<UI_QuickSlot>();

    // 지금 손에 든 무기의 퀵슬롯 번호(1~3). 0이면 맨손/레이드 밖.
    // static으로 둬서 인게임 퀵바와 인벤 퀵바가 같은 선택 표시를 공유한다.
    static int _activeWeaponKey;


    void Awake()
    {
        keyText.text = key.ToString();
        if (selectedOutline != null) selectedOutline.SetActive(false);
        if (progressFill != null)
            progressFill.gameObject.SetActive(false);

        if (_item == null && _isWeaponSlot == false)
            ShowEmpty();   // 등록 전에는 이미지/이름/개수를 숨김 (이미 채워진 슬롯은 건드리지 않음)

        UI_GridContainer.OnItemRemovedGlobal += OnItemRemovedElsewhere;
    }

    void OnEnable()
    {
        MedicalService.OnProgress += OnMedicalProgress;
        MedicalService.OnCanceled += OnMedicalCanceled;
        MedicalService.OnCompleted += OnMedicalCompleted;

        if (_instances.Contains(this) == false) _instances.Add(this);
        RestoreFromList();   // 켜질 때마다 저장된 배정을 반영
    }

    void OnDisable()
    {
        MedicalService.OnProgress -= OnMedicalProgress;
        MedicalService.OnCanceled -= OnMedicalCanceled;
        MedicalService.OnCompleted -= OnMedicalCompleted;

        _instances.Remove(this);
        _isShowingProgress = false;
    }

    void OnDestroy()
    {
        UI_GridContainer.OnItemRemovedGlobal -= OnItemRemovedElsewhere;
    }

    // 켜져 있는 동안(인벤 팝업이 열려 있거나 HUD가 보이는 동안) 데이터가 바뀌면 바로 반영한다.
    // 장착/교체/해제나 퀵슬롯 등록이 어떤 경로로 일어나도(드래그, 컨텍스트 메뉴, 세이브 복원 등) 놓치지 않기 위함.
    // 비교만 하고 달라졌을 때만 갱신하므로 비용은 거의 없다.
    void Update()
    {
        if (Managers.Game == null) return;

        if (isWeaponSlotReserved)
        {
            if (PeekEquippedWeapon(key) != _shownWeapon) ApplyEquippedWeapon();
            return;
        }

        var list = Managers.Game.QuickSlotList;
        ItemData assigned = null;
        if (list != null) list.TryGetValue(key, out assigned);

        if (assigned != _item)
        {
            RestoreFromList();   // 다른 곳에서 등록/해제됨
        }
        else if (_item != null && _item.itemCount != _shownCount)
        {
            SetUseItem(_item);   // 개수 변화(사용/합치기) 반영
        }
    }

    public bool CanAccept(ItemData item) => !isWeaponSlotReserved && !_isWeaponSlot && item is UseItemData u && u.CanQuickSlot
                                            && !IsRegisteredInOtherSlot(item);

    // 같은 아이템이 이미 다른 퀵슬롯에 등록돼 있는지 (한 아이템은 퀵슬롯 하나에만 등록 가능)
    bool IsRegisteredInOtherSlot(ItemData item)
    {
        var list = Managers.Game.QuickSlotList;
        if (item == null || list == null) return false;

        foreach (var kv in list)
            if (kv.Key != key && ReferenceEquals(kv.Value, item)) return true;

        return false;
    }

    public void OnGridItemDropped(UI_GridItem gridItem)
    {
        if (isWeaponSlotReserved) return;

        if (IsRegisteredInOtherSlot(gridItem.Item))
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("이미 다른 퀵슬롯에 등록된 아이템입니다.", Color.red);
            return;
        }

        SetUseItem(gridItem.Item);
        Managers.Game.QuickSlotList[key] = _item;
        RefreshAll();
    }

    public void SetUseItem(ItemData item)
    {
        if (isWeaponSlotReserved) return;

        _item = item;
        _isWeaponSlot = false;
        _shownCount = item.itemCount;

        icon.sprite = item.itemIcon;
        icon.color = Color.white;
        icon.enabled = true;

        if (nameText != null) nameText.text = Loc.Get(item.itemName);
        if (countText != null)
        {
            bool showCount = item.itemMaxCount > 1;
            countText.gameObject.SetActive(showCount);
            if (showCount) countText.text = $"{item.itemCount}/{item.itemMaxCount}";
        }
        if (selectedOutline != null) selectedOutline.SetActive(false);
    }

    // 1~3번 슬롯이 보여줄 장착 무기. 데이터 원본은 인벤 장착 슬롯(UI_WeaponSlot)과 같은 Managers.Game 값이다.
    // 순서는 PlayerController.GetEquippedWeaponData와 동일: 1=주무기1, 2=주무기2, 3=권총
    static WeaponItemData PeekEquippedWeapon(int slotKey)
    {
        if (Managers.Game == null) return null;

        WeaponItemData weapon;
        switch (slotKey)
        {
            case 1: weapon = Managers.Game.CurrentWeapon; break;
            case 2: weapon = Managers.Game.SecondaryWeapon; break;
            case 3: weapon = Managers.Game.PistolWeapon; break;
            default: return null;
        }

        return (weapon.IsNull() || weapon.id == 0) ? null : weapon;
    }

    static WeaponItemData GetEquippedWeapon(int slotKey)
    {
        WeaponItemData weapon = PeekEquippedWeapon(slotKey);
        if (weapon != null) weapon.RestoreAssets();   // 세이브 복원 직후라면 아이콘이 비어 있을 수 있음
        return weapon;
    }

    // 무기 전용 슬롯(1~3번)에 장착한 무기를 표시한다. 장착한 게 없으면 빈 슬롯으로 되돌린다.
    void ApplyEquippedWeapon()
    {
        WeaponItemData weapon = GetEquippedWeapon(key);
        _item = null;
        _shownWeapon = weapon;

        if (weapon == null)
        {
            _isWeaponSlot = false;
            ShowEmpty();
            if (selectedOutline != null) selectedOutline.SetActive(false);
            return;
        }

        _isWeaponSlot = true;

        if (icon != null)
        {
            icon.sprite = weapon.itemIcon;
            icon.color = Color.white;
            icon.enabled = weapon.itemIcon != null;
        }

        if (nameText != null) nameText.text = Loc.Get(weapon.itemName);
        if (countText != null) countText.gameObject.SetActive(false);
        if (selectedOutline != null) selectedOutline.SetActive(_activeWeaponKey == key);
    }

    /// <summary>
    /// 지금 들고 있는 무기의 퀵슬롯 번호(1~3)를 알린다. 0이면 맨손.
    /// 인게임 퀵바와 인벤 퀵바의 선택 표시를 함께 갱신한다.
    /// </summary>
    public static void SetActiveWeaponKey(int slotKey)
    {
        _activeWeaponKey = slotKey;
        RefreshAll();
    }

    public void SetSelected(bool isSelected)
    {
        if (selectedOutline != null)
        {
            selectedOutline.SetActive(isSelected);
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (isWeaponSlotReserved || _item == null) return;

        _draggingSlot = this;
        UI_DragSlot.instance?.DragSetImage(icon);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (_draggingSlot != this) return;

    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (_draggingSlot != this) return;
        UI_DragSlot.instance?.SetColor(0);
        _draggingSlot = null;

        // OnDrop이 다른 퀵슬롯에서 이미 스왑을 처리했으면 여기선 더 할 일 없음.
        // 퀵슬롯이 아닌 곳(그리드 인벤토리 등)에 놓였으면 "배정 해제"로 취급.
        EventSystem.current.RaycastAll(eventData, _raycastBuffer);
        foreach (RaycastResult r in _raycastBuffer)
        {
            if (r.gameObject.GetComponentInParent<UI_QuickSlot>() != null) return; // 퀵슬롯 위 = OnDrop에서 처리됨
            if (r.gameObject.GetComponentInParent<UI_GridContainer>() != null)
            {
                Clear();
                RefreshAll();
                return;
            }
        }
        // 그 외(허공 등)에 놓은 경우는 원래대로 유지(회귀 없음 - 기존 실수 클릭 방지 관례와 동일).
    }

    // 다른 퀵슬롯을 드래그해 이 슬롯 위에 놓았을 때 - 두 슬롯의 배정을 서로 교체.
    public void OnDrop(PointerEventData eventData)
    {
        if (_draggingSlot == null || _draggingSlot == this) return;
        if (isWeaponSlotReserved || _draggingSlot.isWeaponSlotReserved) return; // 무기 전용 슬롯은 교체 대상 아님

        ItemData otherItem = _draggingSlot._item;
        ItemData myItem = _item;

        if (myItem != null) _draggingSlot.SetUseItem(myItem); else _draggingSlot.Clear();
        if (otherItem != null) SetUseItem(otherItem); else Clear();

        if (myItem != null) Managers.Game.QuickSlotList[_draggingSlot.key] = myItem; else Managers.Game.QuickSlotList.Remove(_draggingSlot.key);
        if (otherItem != null) Managers.Game.QuickSlotList[key] = otherItem; else Managers.Game.QuickSlotList.Remove(key);
        RefreshAll();
    }

    // ── 치료 아이템 진행 표시 ──────────────────────────────────────
    void OnMedicalProgress(float progress)
    {
        if (Managers.Game.Medical.PendingItem != _item) return;

        _isShowingProgress = true;
        if (progressFill != null)
        {
            progressFill.gameObject.SetActive(true);
            progressFill.fillAmount = progress;
        }
    }


    void OnMedicalCanceled()
    {
        if (!_isShowingProgress) return;

        HideProgress();
    }

    void OnMedicalCompleted(UseItemData.UseResult result)
    {
        if (!_isShowingProgress) return;

        HideProgress();
    }

    void HideProgress()
    {
        _isShowingProgress = false;

        if (progressFill != null)
        {
            progressFill.fillAmount = 0f;
            progressFill.gameObject.SetActive(false);
        }
    }

    void OnItemRemovedElsewhere(ItemData removed)
    {
        if (_item == removed) Clear();
    }

    public void Clear()
    {
        // 무기 전용 슬롯은 아이템 소모/제거 로직 대상이 아님
        if (isWeaponSlotReserved) return;

        _item = null;
        _isWeaponSlot = false;
        Managers.Game.QuickSlotList.Remove(key);

        ShowEmpty();
        if (selectedOutline != null) selectedOutline.SetActive(false);


        HideProgress();
    }

    // 비어있는 슬롯 표시: 이미지는 끄고 이름/개수는 비움
    void ShowEmpty()
    {
        _shownCount = -1;

        if (icon != null)
        {
            icon.sprite = null;
            icon.enabled = false;
        }

        if (nameText != null) nameText.text = string.Empty;
        if (countText != null) countText.gameObject.SetActive(false);
    }

    /// <summary>
    /// 이 슬롯을 최신 데이터로 맞춘다.
    /// 무기 전용 슬롯(1~3번)은 장착한 무기를, 나머지는 저장된 퀵슬롯 배정(QuickSlotList)을 반영한다.
    /// 등록된 게 없으면 비어있는 표시로 되돌린다.
    /// </summary>
    public void RestoreFromList()
    {
        if (Managers.Game == null) return;

        // 무기 전용 슬롯은 아이템 배정(QuickSlotList)이 아니라 "장착한 무기"를 보여준다.
        if (isWeaponSlotReserved)
        {
            ApplyEquippedWeapon();
            return;
        }

        if (_isWeaponSlot) return;

        var list = Managers.Game.QuickSlotList;
        if (list != null && list.TryGetValue(key, out ItemData saved) && saved != null)
        {
            SetUseItem(saved);
        }
        else
        {
            _item = null;
            ShowEmpty();
        }
    }

    /// <summary>
    /// 켜져 있는 모든 퀵슬롯을 QuickSlotList 기준으로 다시 맞춘다.
    /// </summary>
    public static void RefreshAll()
    {
        for (int i = 0; i < _instances.Count; i++)
            _instances[i].RestoreFromList();
    }
}