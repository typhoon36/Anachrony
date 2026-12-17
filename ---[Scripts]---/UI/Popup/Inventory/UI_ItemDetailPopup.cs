using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/*
 * UI_ItemDetailPopup - 우클릭 시 뜨는 "아이템 상세 설명" 모달
 * 
 * [아이템 이미지] 
 *  아이콘으로 한 이유 
 *  - 아이템이 회전하는 3D 모델일시 따로 비추는 카메라가 필요하기에 용량 비용이 큼
 */
public class UI_ItemDetailPopup : UI_Popup
{
    enum Gameobjects
    {
        ActionGrid, StatListLeft, StatListRight,
        WeaponSlotList, WeaponGaugeList, CompatibleAmmoList,
    }

    enum Images { ItemImage }

    enum Texts
    {
        BreadCrumbText,
        WeightText,
        ItemNameText,
        ItemDescText,
    }

    enum Buttons
    {
        CloseButton,
        EquipButton,
        InsureButton,
        UnloadAmmoButton,
        LoadAmmoButton,
        PinButton,
        LockButton,
        DiscardButton,
    }

    [SerializeField] GameObject statRowPrefab;          // 기존 텍스트 행
    [SerializeField] GameObject statRowHighlightPrefab; // 강조 행 (기존)
    [SerializeField] GameObject statBarPrefab;          // 새로 추가: 게이지형 스탯 행 (무기 전용)


    ItemData currentItem; // 현재 팝업에 열려있는 아이템
    bool _openRequested;  // Open이 Init보다 먼저 불렸는지(첫 생성 직후 호출) 구분

    public override bool Init()
    {
        if (base.Init() == false) return false;

        popupType = Define.Popup.ItemDetail;

        BindObject(typeof(Gameobjects));
        BindImage(typeof(Images));
        BindText(typeof(Texts));
        BindButton(typeof(Buttons));

        GetButton((int)Buttons.CloseButton).onClick.AddListener(OnClickCloseButton);

        // 모든 버튼 리스너 바인딩
        GetButton((int)Buttons.EquipButton).onClick.AddListener(OnClickEquipButton);
        GetButton((int)Buttons.InsureButton).onClick.AddListener(OnClickInsureButton);
        GetButton((int)Buttons.UnloadAmmoButton).onClick.AddListener(OnClickUnloadAmmoButton);
        GetButton((int)Buttons.LoadAmmoButton).onClick.AddListener(OnClickLoadAmmoButton);
        GetButton((int)Buttons.PinButton).onClick.AddListener(OnClickPinButton);
        GetButton((int)Buttons.LockButton).onClick.AddListener(OnClickLockButton);
        GetButton((int)Buttons.DiscardButton).onClick.AddListener(OnClickDiscardButton);

        // 브레드크럼 클릭 → 스태시 검색/필터에 해당 카테고리 반영 후 상세 팝업 닫기.
        // 프리팹에 Button 컴포넌트가 없을 수 있으므로 런타임에 부착(프리팹 수정 불필요).
        GameObject breadCrumbGO = GetText((int)Texts.BreadCrumbText).gameObject;
        Button breadCrumbButton = breadCrumbGO.GetComponent<Button>();
        if (breadCrumbButton == null) breadCrumbButton = breadCrumbGO.AddComponent<Button>();
        breadCrumbButton.onClick.AddListener(OnClickBreadCrumb);

        // 플레이 씬처럼 미리 만들어 둔 인스턴스만 숨긴다. 열기 요청으로 막 생성된 경우에는 닫으면 안 된다.
        if (_openRequested == false)
            Managers.UI.ClosePopupUI(this);

        return true;
    }

    // 카테고리 경로의 마지막 세그먼트, 없으면 itemType으로 스태시를 필터링.
    void OnClickBreadCrumb()
    {
        if (currentItem == null || UI_InvenPopup.Instance == null) return;

        UI_InvenPopup.Instance.FilterStashByCategory(currentItem.itemType);
        Managers.UI.ClosePopupUI(this);
    }

    public void Open(ItemData item, bool previewOnly = false)
    {
        if (item.IsNull() == true)
        {
            Debug.Log("아이템 정보가 없습니다.");
            return;
        }

        // ShowPopupUI 직후에는 Start()(→Init)가 아직 실행되지 않아 바인딩이 비어 있다. 직접 초기화한다.
        _openRequested = true;
        if (_init == false) Init();

        currentItem = item;
        RefreshUI(item);
        GetObject((int)Gameobjects.ActionGrid).SetActive(!previewOnly); // 상점 미리보기: 장착/버리기/보험 숨김
        Managers.UI.OnPopupUI(this);
    }

    void OnClickCloseButton() { Managers.UI.ClosePopupUI(this); }

    // FIR/커스텀 태그를 이름 앞에 붙여 표시. (호버 툴팁 UI_ItemTooltipPopup에도 동일 규칙 적용)
    static string BuildDisplayName(ItemData item) => ItemNameUtil.Build(item);

    void RefreshUI(ItemData item)
    {
        // 저장
        currentItem = item;

        GetImage((int)Images.ItemImage).sprite = item.itemIcon;
        GetText((int)Texts.WeightText).text = $"{item.weight:F3} kg";

        GetObject((int)Gameobjects.ActionGrid).SetActive(true);
        GetText((int)Texts.BreadCrumbText).text = string.IsNullOrEmpty(item.categoryPath) ? item.itemType.ToString() : item.categoryPath;
        GetText((int)Texts.ItemNameText).text = BuildDisplayName(item);
        GetText((int)Texts.ItemDescText).text = Loc.Get(item.itemDesc);

        RefreshActionButtons(item);
        BuildStatRows(item);
        BuildWeaponPanel(item as WeaponItemData);
    }

    void RefreshActionButtons(ItemData item)
    {
        bool isWeapon = item is WeaponItemData;
        bool isMagazine = item is MagazineItemData;
        bool isEquipment = item is EquipmentData;

        GetButton((int)Buttons.EquipButton).gameObject.SetActive(isEquipment);

        GetButton((int)Buttons.InsureButton).gameObject.SetActive(isEquipment);
        GetButton((int)Buttons.InsureButton).interactable = isEquipment && !item.isInsured;

        GetButton((int)Buttons.UnloadAmmoButton).gameObject.SetActive(isMagazine);
        GetButton((int)Buttons.UnloadAmmoButton).interactable = isMagazine && !(item as MagazineItemData).IsEmpty;

        GetButton((int)Buttons.LoadAmmoButton).gameObject.SetActive(isMagazine);
        GetButton((int)Buttons.LoadAmmoButton).interactable = isMagazine && !(item as MagazineItemData).IsFull;

        GetButton((int)Buttons.DiscardButton).interactable = !item.isQuestItem && !item.isLocked;

        // 즐겨찾기/고정/잠금: 항상 활성화, 토글 상태는 버튼 색으로 표시
        GetButton((int)Buttons.PinButton).interactable = true;
        GetButton((int)Buttons.LockButton).interactable = true;
        RefreshToggleButtonVisuals(item);
    }

    static readonly Color ToggleOnColor = new Color(1f, 0.85f, 0.2f);
    static readonly Color ToggleOffColor = Color.white;

    void RefreshToggleButtonVisuals(ItemData item)
    {
        SetToggleColor(Buttons.PinButton, item.isPinned);
        SetToggleColor(Buttons.LockButton, item.isLocked);
    }

    void SetToggleColor(Buttons button, bool isOn)
    {
        Image img = GetButton((int)button).targetGraphic as Image;
        if (img != null) img.color = isOn ? ToggleOnColor : ToggleOffColor;
    }

    // 버튼 핸들러들 (실제 매니저 연결 구현)
    void OnClickEquipButton()
    {
        if (currentItem == null) return;
        if (!(currentItem is EquipmentData))
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("장착할 수 없는 아이템입니다.", Color.yellow);
            return;
        }

        if (UI_InvenPopup.Instance == null)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("인벤토리 창을 열어 아이템을 장착하세요.", Color.yellow);
            return;
        }

        // 인벤토리 UI에서 해당 아이템이 위치한 컨테이너/그리드 아이템을 찾아 장착 호출
        if (TryFindGridItem(currentItem, out UI_GridContainer srcContainer, out UI_GridItem srcGridItem))
        {
            UI_InvenPopup.Instance.EquipItem(currentItem, srcContainer, srcGridItem);
            Managers.UI.ClosePopupUI(this);
        }
        else
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("인벤토리에서 해당 아이템을 찾을 수 없습니다. 인벤토리 창을 열고 다시 시도하세요.", Color.yellow);
        }
    }

    void OnClickInsureButton()
    {
        if (currentItem == null) return;
        if (!(currentItem is EquipmentData))
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("보험에 가입할 수 없는 아이템입니다.", Color.yellow);
            return;
        }

        if (currentItem.isInsured)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("이미 보험에 가입된 아이템입니다.", Color.yellow);
            return;
        }

        List<TraderData> traders = FilterTraders(t => t.canInsure);
        if (traders.Count == 0)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("보험 가입이 가능한 상인이 없습니다.", Color.yellow);
            return;
        }

        UI_InsurancePopup popup = Managers.UI.ShowPopupUI<UI_InsurancePopup>();
        popup?.Open(currentItem, traders, () => RefreshUI(currentItem));
    }

    void OnClickUnloadAmmoButton()
    {
        if (currentItem == null) return;
        if (currentItem is MagazineItemData mag)
        {
            if (mag.IsEmpty)
            {
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("이미 비어있는 탄창입니다.", Color.yellow);
                return;
            }

            // 같은 구경 탄약 스택이 인벤토리에 있으면 더하고, 없으면 안내(자동 생성 불가)
            AmmoItemData targetAmmo = FindAmmoStack(mag, requireAvailableAmmo: false);

            if (targetAmmo != null)
            {
                int transfer = mag.currentAmmoCount;
                targetAmmo.itemCount += transfer;
                mag.currentAmmoCount = 0;
                Managers.Game.SaveGame();
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("탄약을 인벤토리로 이동했습니다.", Color.white);
                RefreshUI(currentItem);
            }
            else
            {
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo
                    (Loc.Get("인벤토리에 같은 구경의 탄약 스택이 없어 자동으로 생성할 수 없습니다. 인벤토리에 공간을 만들거나 직접 장전하세요."), Color.yellow);
            }
        }
    }


    void OnClickLoadAmmoButton()
    {
        if (currentItem == null) return;
        if (currentItem is MagazineItemData mag)
        {
            if (mag.IsFull)
            {
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("이미 가득 찬 탄창입니다.", Color.yellow);
                return;
            }

            // 인벤토리에서 동일 구경의 남은 탄약을 찾아 자동 장전 시도
            AmmoItemData found = FindAmmoStack(mag, requireAvailableAmmo: true);

            if (found == null)
            {
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("장전할 탄약이 없습니다.", Color.yellow);
                return;
            }

            int space = mag.capacity - mag.currentAmmoCount;
            int toLoad = Mathf.Min(space, found.itemCount);
            mag.currentAmmoCount += toLoad;
            found.itemCount -= toLoad;

            if (found.itemCount <= 0)
                Managers.Game.RemoveInvenItem(found);

            Managers.Game.SaveGame();

            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(Loc.Format("탄약 {0}개 장전했습니다.", toLoad), Color.white);
            RefreshUI(currentItem);
        }
    }

    /// <summary>
    /// 현재 탄창의 구경과 일치하는 인벤토리 탄약 스택을 찾는다.
    /// 장전할 때는 남은 수량이 있는 스택만 반환한다.
    /// </summary>
    AmmoItemData FindAmmoStack(MagazineItemData magazine, bool requireAvailableAmmo)
    {
        foreach (var item in Managers.Game.InvenItem.Values)
        {
            if (item is AmmoItemData ammo
                && ammo.caliber == magazine.caliber
                && (!requireAvailableAmmo || ammo.itemCount > 0))
            {
                return ammo;
            }
        }

        return null;
    }

    void OnClickPinButton()
    {
        if (currentItem == null) return;
        currentItem.isPinned = !currentItem.isPinned;
        Managers.Game.SaveGame();
        RefreshToggleButtonVisuals(currentItem);
        Managers.UI.MakeSubItem<UI_Guide>().SetInfo(currentItem.isPinned ?
            Loc.Get("인벤토리 상단에 고정했습니다.") : Loc.Get("고정을 해제했습니다."), Color.white);
    }

    void OnClickLockButton()
    {
        if (currentItem == null) return;
        currentItem.isLocked = !currentItem.isLocked;
        Managers.Game.SaveGame();
        RefreshToggleButtonVisuals(currentItem);
        RefreshActionButtons(currentItem); // 잠금 시 버리기 버튼 비활성화 반영
        Managers.UI.MakeSubItem<UI_Guide>().SetInfo(currentItem.isLocked ? Loc.Get("잠금 설정: 실수로 버릴 수 없습니다.") : Loc.Get("잠금을 해제했습니다."), Color.white);
    }

    void OnClickDiscardButton()
    {
        if (currentItem == null) return;
        if (currentItem.isQuestItem)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("퀘스트 아이템은 버릴 수 없습니다.", Color.yellow);
            return;
        }
        if (currentItem.isLocked)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("잠긴 아이템입니다.", Color.yellow);
            return;
        }

        Managers.UI.MakeSubItem<UI_Guide>().SetInfo(Loc.Format("버리기: {0} (인벤토리에서 직접 삭제 필요)",
            Loc.Get(currentItem.itemName)), Color.white);
        Managers.UI.ClosePopupUI(this);
    }

    // ── 유틸/헬퍼 ───────────────────────────────────────────────────────────
    List<TraderData> FilterTraders(System.Func<TraderData, bool> predicate)
    {
        var all = Managers.Data.Traders;
        List<TraderData> result = new List<TraderData>();
        foreach (var t in all)
            if (predicate(t)) result.Add(t);
        return result;
    }


    bool TryFindGridItem(ItemData item, out UI_GridContainer container, out UI_GridItem gridItem)
    {
        container = null;
        gridItem = null;

        foreach (UI_GridContainer c in UI_GridContainer.PlayerCarriedContainers)
        {
            if (c == null) continue;

            UI_GridItem gi = c.FindGridItem(item);
            if (gi != null)
            {
                container = c;
                gridItem = gi;
                return true;
            }
        }

        return false;
    }

    void ClearStatRows()
    {
        DetachAndDestroyChildren(GetObject((int)Gameobjects.StatListLeft).transform);
        DetachAndDestroyChildren(GetObject((int)Gameobjects.StatListRight).transform);
    }

    // Destroy()는 현재 Update가 끝난 뒤에야 실제로 지워진다(Unity 공식 문서).
    // 그 사이에 새 행을 만들고 레이아웃을 계산하면 지워질 이전 행까지 함께 계산돼 행이 겹치거나 밀린다.
    // 그래서 먼저 부모에서 떼어 레이아웃 계산 대상에서 빼고 나서 파괴한다.
    static void DetachAndDestroyChildren(Transform parent)
    {
        if (parent == null) return;

        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Transform child = parent.GetChild(i);
            child.gameObject.SetActive(false);
            child.SetParent(null, false);
            Destroy(child.gameObject);
        }
    }

    // StatListLeft/Right의 VerticalLayoutGroup이 Force Expand Height=true라 행 개수·글자 줄 수에 따라
    // 행 높이가 억지로 늘고 줄어 겹쳐 보였다. 행은 자기 높이만 쓰고 위에서부터 쌓이게 고정한다.
    void ConfigureStatLists()
    {
        foreach (Gameobjects g in new[] { Gameobjects.StatListLeft, Gameobjects.StatListRight })
        {
            VerticalLayoutGroup vlg = GetObject((int)g).GetComponent<VerticalLayoutGroup>();
            if (vlg == null) continue;

            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
        }
    }

    // 행을 다 만든 뒤 한 번, 그리고 한 프레임 뒤 한 번 더 부모까지 레이아웃을 다시 계산한다.
    // (팝업이 막 열린 프레임에는 부모 폭이 아직 확정되지 않아 줄바꿈 높이가 틀리게 계산될 수 있다)
    void RebuildStatLayout()
    {
        Canvas.ForceUpdateCanvases();

        foreach (Gameobjects g in new[] { Gameobjects.StatListLeft, Gameobjects.StatListRight })
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)GetObject((int)g).transform);
        }

        if (gameObject.activeInHierarchy)
        {
            if (_statLayoutRoutine != null) StopCoroutine(_statLayoutRoutine);
            _statLayoutRoutine = StartCoroutine(CoRebuildStatLayoutNextFrame());
        }
    }

    Coroutine _statLayoutRoutine;

    System.Collections.IEnumerator CoRebuildStatLayoutNextFrame()
    {
        yield return null;

        Canvas.ForceUpdateCanvases();

        foreach (Gameobjects g in new[] { Gameobjects.StatListLeft, Gameobjects.StatListRight })
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)GetObject((int)g).transform);
        }

        _statLayoutRoutine = null;
    }

    // ── 무기 전용 패널 ──────────────────────────────────────────────────────
    // weapon == null(무기가 아니거나 미확인 상태)이면 3개 섹션을 통째로 숨긴다.
    void BuildWeaponPanel(WeaponItemData weapon)
    {
        GameObject slotListGO = GetObject((int)Gameobjects.WeaponSlotList);
        GameObject gaugeListGO = GetObject((int)Gameobjects.WeaponGaugeList);
        GameObject ammoListGO = GetObject((int)Gameobjects.CompatibleAmmoList);

        bool show = weapon != null;
        slotListGO?.SetActive(show);
        gaugeListGO?.SetActive(show);
        ammoListGO?.SetActive(show);

        if (!show) return;

        BuildWeaponGauges(weapon, gaugeListGO);
        BuildCompatibleAmmoList(weapon, ammoListGO);
    }


    // 2) 인체공학 / 반동 게이지 - statBarPrefab(LabelText/BarRoot/Fill/ValueText) 재사용
    void BuildWeaponGauges(WeaponItemData weapon, GameObject parent)
    {
        if (parent == null || statBarPrefab == null) return;
        parent.transform.DestroyAllChildren();

        // 인체공학/반동은 상한이 없는 보정치 합산값이라, 게이지 표시를 위해 임의의 스케일 기준을 둔다.
        // (실제 시트에 캐릭터 기본 스탯 대비 % 산출 로직이 추가되면 이 상수는 교체 필요)
        const float ErgonomicsGaugeMax = 100f;
        const float RecoilGaugeMax = 200f; // %

        // 현재 장착 중인 무기(자기 자신 제외)와 비교 마커 표시 - "장착 전/후" 비교와 동일한 역할.
        WeaponItemData equipped = (Managers.Game.CurrentWeapon != null && Managers.Game.CurrentWeapon != weapon)
            ? Managers.Game.CurrentWeapon : null;

        AddGaugeRow(parent.transform, Loc.Get("인체공학"), weapon.baseErgonomics, ErgonomicsGaugeMax, weapon.baseErgonomics.ToString("F0"),
            equipped != null ? equipped.baseErgonomics : (float?)null);
        AddGaugeRow(parent.transform, Loc.Get("반동"), weapon.baseRecoilModifierPercent, RecoilGaugeMax, $"{weapon.baseRecoilModifierPercent:F0}%",
            equipped != null ? equipped.baseRecoilModifierPercent : (float?)null);
    }

    void AddGaugeRow(Transform parent, string label, float value, float maxForGauge, string valueText, float? compareValue = null)
    {
        GameObject go = Instantiate(statBarPrefab, parent);
        go.transform.Find("LabelText").GetComponent<TextMeshProUGUI>().text = label;
        go.transform.Find("ValueText").GetComponent<TextMeshProUGUI>().text = valueText;

        Transform barRoot = go.transform.Find("BarRoot");
        RectTransform fill = barRoot.Find("Fill").GetComponent<RectTransform>();
        float ratio = Mathf.Clamp01(value / maxForGauge);
        fill.anchorMax = new Vector2(ratio, 1f);

        if (compareValue.HasValue)
            AddGaugeCompareMarker(barRoot, Mathf.Clamp01(compareValue.Value / maxForGauge));
    }

    // 현재 장착 중인 무기의 값을 게이지 위에 얇은 세로선으로 표시(비교 마커).
    // 프리팹 수정 없이 BarRoot 위에 런타임으로만 얹는다.
    void AddGaugeCompareMarker(Transform barRoot, float ratio)
    {
        GameObject marker = new GameObject("EquippedMarker", typeof(RectTransform), typeof(Image));
        marker.transform.SetParent(barRoot, false);
        RectTransform mrt = marker.GetComponent<RectTransform>();
        mrt.anchorMin = new Vector2(ratio, 0f);
        mrt.anchorMax = new Vector2(ratio, 1f);
        mrt.pivot = new Vector2(0.5f, 0.5f);
        mrt.sizeDelta = new Vector2(2f, 0f);
        mrt.anchoredPosition = Vector2.zero;
        marker.GetComponent<Image>().color = Color.white;
    }

    // 3) 같은 구경(caliber) 탄약 목록 - statRowPrefab(LabelText/ValueText) 재사용
    void BuildCompatibleAmmoList(WeaponItemData weapon, GameObject parent)
    {
        if (parent == null || statRowPrefab == null) return;
        parent.transform.DestroyAllChildren();

        if (string.IsNullOrEmpty(weapon.caliber) || Managers.Data.Item == null) return;

        IEnumerable<AmmoItemData> ammoList = Managers.Data.Item.Values
            .OfType<AmmoItemData>()
            .Where(a => a.caliber == weapon.caliber);

        foreach (AmmoItemData ammo in ammoList)
        {
            GameObject go = Instantiate(statRowPrefab, parent.transform);
            go.transform.Find("LabelText").GetComponent<TextMeshProUGUI>().text = Loc.Get(ammo.itemName);
            go.transform.Find("ValueText").GetComponent<TextMeshProUGUI>().text = Loc.Format("피해 {0} / 관통 {1}", ammo.damage, ammo.penetration);
        }
    }

    struct StatRow
    {
        public string label, value;
        public bool highlight;
        public bool rightColumn;
        public StatRow(string label, string value, bool highlight = false, bool rightColumn = false)
        {
            this.label = label;
            this.value = value;
            this.highlight = highlight;
            this.rightColumn = rightColumn;
        }
    }

    // 장착중인 동일 부위/슬롯 아이템과의 수치 비교를 " (장착중 38, +7)" 형태로 반환.
    // equipped가 없거나 값이 같으면 빈 문자열(표시 안 함). higherIsBetter=false면 색상 판정만 반전(낮을수록 좋은 스탯용).
    static string CompareSuffix(float mine, float? equipped, bool higherIsBetter = true)
    {
        if (!equipped.HasValue) return "";
        float diff = mine - equipped.Value;
        if (Mathf.Abs(diff) < 0.0001f) return "";

        bool better = higherIsBetter ? diff > 0 : diff < 0;
        string color = better ? "#4CAF50" : "#E05B5B";
        string sign = diff > 0 ? "+" : "";
        return " (" + Loc.Format("장착중 {0}", equipped.Value.ToString("F0")) + $", <color={color}>{sign}{diff:F0}</color>)";
    }

    void BuildStatRows(ItemData item)
    {
        ClearStatRows();
        List<StatRow> rows = new List<StatRow>();

        switch (item)
        {
            case MagazineItemData mag:
                if (!string.IsNullOrEmpty(mag.sizeModText))
                    rows.Add(new StatRow(Loc.Get("크기 변경"), mag.sizeModText));
                if (!string.IsNullOrEmpty(mag.malfunctionChanceText))
                    rows.Add(new StatRow(Loc.Get("급탄 불량 확률"), mag.malfunctionChanceText, rightColumn: true));
                rows.Add(new StatRow(Loc.Get("레이드 도중 개조 가능 여부"), mag.moddableInRaid ? Loc.Get("네") : Loc.Get("아니오")));

                if (mag.ergonomicsModifier != 0)
                    rows.Add(new StatRow(Loc.Get("인체 공학"), mag.ergonomicsModifier.ToString()));

                if (mag.compatibleItemNames != null && mag.compatibleItemNames.Count > 0)
                    rows.Add(new StatRow(Loc.Get("호환 가능한 물품"), Loc.Format("{0}개 ▾", mag.compatibleItemNames.Count), rightColumn: true));

                rows.Add(new StatRow(Loc.Get("장탄 수"), mag.capacity.ToString()));
                break;

            case ArmorItemData armor:
                // 같은 부위에 이미 장착된 방어구(자기 자신 제외)와 비교 - "장착중 항목과 비교"에 대응.
                ArmorItemData equippedArmor = (Managers.Game.CurrentArmor.TryGetValue(armor.armorType, out ArmorItemData eqArmor) && eqArmor != armor)
                    ? eqArmor : null;

                if (armor.armorClass > 0)
                    rows.Add(new StatRow(Loc.Get("방어등급"), armor.armorClass + CompareSuffix(armor.armorClass, equippedArmor?.armorClass)));

                // 파츠(부위)가 여러 개면 부위별로 내구도를 나눠 보여준다 - 단일 요약치로는 "어느 파츠가 닳았는지" 알 수 없기 때문.
                if (armor.coveredParts.Count > 1)
                {
                    foreach (Define.BodyPart part in armor.coveredParts)
                    {
                        int cur = armor.GetPartDurability(part);
                        int? eqCur = equippedArmor != null && equippedArmor.coveredParts.Contains(part)
                            ? equippedArmor.GetPartDurability(part) : (int?)null;
                        rows.Add(new StatRow(Loc.Format("내구도({0})", part), $"{cur} / {armor.maxDurability}" + CompareSuffix(cur, eqCur), rightColumn: true));
                    }
                }
                else
                {
                    int cur = armor.MinPartDurability();
                    int? eqCur = equippedArmor?.MinPartDurability();
                    rows.Add(new StatRow(Loc.Get("내구도"), $"{cur} / {armor.maxDurability}" + CompareSuffix(cur, eqCur), rightColumn: true));
                }
                if (armor.moveSpeed != 0)
                    rows.Add(new StatRow(Loc.Get("이동속도"), armor.moveSpeed + "%" + CompareSuffix(armor.moveSpeed, equippedArmor?.moveSpeed)));
                // 보호 부위는 텍스트 나열 대신 아래 BuildArmorCoverageDiagram()이 시각 다이어그램으로 렌더링
                break;

            case WeaponItemData weapon:
                // 현재 장착 중인 무기(자기 자신 제외)와 비교. 인체공학/반동 비교는 BuildWeaponGauges의 게이지 마커로 별도 표시.
                WeaponItemData equippedWeapon = (Managers.Game.CurrentWeapon != null && Managers.Game.CurrentWeapon != weapon)
                    ? Managers.Game.CurrentWeapon : null;

                rows.Add(new StatRow(Loc.Get("무기 종류"), weapon.weaponType.ToString()));
                if (!string.IsNullOrEmpty(weapon.caliber))
                    rows.Add(new StatRow(Loc.Get("구경"), weapon.caliber, rightColumn: true));
                rows.Add(new StatRow(Loc.Get("내구도"), $"{weapon.durability} / {weapon.maxDurability}" + CompareSuffix(weapon.durability, equippedWeapon?.durability)));
                break;

            case AmmoItemData ammo:
                rows.Add(new StatRow(Loc.Get("구경"), ammo.caliber));
                rows.Add(new StatRow(Loc.Get("피해량"), ammo.damage.ToString(), rightColumn: true));
                rows.Add(new StatRow(Loc.Get("관통력"), ammo.penetration.ToString()));
                rows.Add(new StatRow(Loc.Get("방어구손상"), ammo.armorDamage.ToString(), rightColumn: true));
                if (ammo.bleedChance > 0)
                    rows.Add(new StatRow(Loc.Get("출혈 확률"), $"{ammo.bleedChance:P0}"));
                if (ammo.heavyBleedChance > 0)
                    rows.Add(new StatRow(Loc.Get("과출혈 확률"), $"{ammo.heavyBleedChance:P0}", rightColumn: true));
                break;

            case UseItemData use:
                rows.Add(new StatRow(Loc.Get("종류")
                    , Loc.Get(use.useType.ToString())));
                if (use.maxUseValue > 0)
                    rows.Add(new StatRow(Loc.Get("용량"), $"{use.currentValue} / {use.maxUseValue}", rightColumn: true));
                break;
        }

        if (!item.canDiscardInRaid)
            rows.Add(new StatRow(Loc.Get("레이드 도중"), Loc.Get("버릴 수 없음")));

        // 사용처 역참조 - 퀘스트/생산/바터 재료로 필요한 곳. 항목마다 좌/우 번갈아 배치.
        List<string> usageLines = ItemUsageLookup.GetUsageLines(item.id);
        for (int i = 0; i < usageLines.Count; i++)
            rows.Add(new StatRow(i == 0 ? Loc.Get("사용처") : "", usageLines[i]));   // 좁은 오른쪽 열에서 잘리지 않게 항상 전체 폭

        RenderStatRows(item, rows);
    }

    /// <summary>
    /// 구성된 스탯 행을 UI에 표시하고, 방어구에는 부위 커버리지 다이어그램을 추가한다.
    /// </summary>
    void RenderStatRows(ItemData item, List<StatRow> rows)
    {
        ConfigureStatLists();

        foreach (var row in rows)
        {
            Transform parent = (row.rightColumn
                ? GetObject((int)Gameobjects.StatListRight)
                : GetObject((int)Gameobjects.StatListLeft)).transform;

            GameObject prefab = row.highlight ? statRowHighlightPrefab : statRowPrefab;
            GameObject go = Instantiate(prefab, parent);
            go.transform.Find("LabelText").GetComponent<TextMeshProUGUI>().text = row.label;
            TextMeshProUGUI valueText = go.transform.Find("ValueText").GetComponent<TextMeshProUGUI>();
            valueText.text = row.value;
            valueText.textWrappingMode = TextWrappingModes.Normal;
            valueText.overflowMode = TextOverflowModes.Overflow;
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)go.transform);
        }

        // 방어구 부위 커버리지 다이어그램 - 프리팹 수정 없이 런타임 생성, StatListLeft 맨 위에 삽입
        if (item is ArmorItemData armorForDiagram)
        {
            GameObject diagram = BuildArmorCoverageDiagram(armorForDiagram, GetObject((int)Gameobjects.StatListLeft).transform);
            diagram.transform.SetAsFirstSibling();
        }

        RebuildStatLayout();
    }

    // ── 방어구 커버리지 다이어그램 (런타임 UI 생성, 프리팹 의존 없음) ─────────────
    static readonly (Define.BodyPart part, string label)[] ArmorDiagramParts =
    {
        (Define.BodyPart.Head, "머리"),
        (Define.BodyPart.Thorax, "가슴"),
        (Define.BodyPart.Stomach, "복부"),
        (Define.BodyPart.LeftArm, "좌팔"),
        (Define.BodyPart.RightArm, "우팔"),
        (Define.BodyPart.LeftLeg, "좌다리"),
        (Define.BodyPart.RightLeg, "우다리"),
    };

    static readonly Color CoveredColor = new Color(0.25f, 0.7f, 0.3f);
    static readonly Color UncoveredColor = new Color(0.25f, 0.25f, 0.25f, 0.6f);

    GameObject BuildArmorCoverageDiagram(ArmorItemData armor, Transform parent)
    {
        GameObject diagram = new GameObject("ArmorCoverageDiagram", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        diagram.transform.SetParent(parent, false);

        HorizontalLayoutGroup layout = diagram.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = 4f;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.padding = new RectOffset(0, 0, 4, 4);

        LayoutElement rootLE = diagram.GetComponent<LayoutElement>();
        rootLE.minHeight = 40f;

        foreach (var (part, label) in ArmorDiagramParts)
        {
            bool covered = armor.coveredParts != null && armor.coveredParts.Contains(part);
            AddCoverageChip(diagram.transform, Loc.Get(label), covered);
        }

        return diagram;
    }

    void AddCoverageChip(Transform parent, string label, bool covered)
    {
        GameObject chip = new GameObject($"Chip_{label}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        chip.transform.SetParent(parent, false);

        LayoutElement le = chip.GetComponent<LayoutElement>();
        le.preferredWidth = 52f;
        le.preferredHeight = 36f;

        chip.GetComponent<Image>().color = covered ? CoveredColor : UncoveredColor;

        GameObject textGO = new GameObject("Label", typeof(RectTransform));
        textGO.transform.SetParent(chip.transform, false);
        RectTransform trt = textGO.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = textGO.AddComponent<TextMeshProUGUI>();
        TextMeshProUGUI fontSource = GetText((int)Texts.ItemDescText);
        if (fontSource != null && fontSource.font != null) tmp.font = fontSource.font;
        tmp.text = label;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 12f;
        tmp.fontSizeMax = 20f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = covered ? Color.white : new Color(0.7f, 0.7f, 0.7f);
    }
}