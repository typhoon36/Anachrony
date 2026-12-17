using Scripts.UI.SubItem;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/*
 * 인게임/스태시 공용 팝업, 장비/인벤/루팅/스태시를 모두 포함한다. 
 */
public class UI_InvenPopup : UI_Popup
{
    public static UI_InvenPopup Instance { get; set; }

    // 정보/스킬/임무는 독립 팝업이 아니라 이 팝업의 자식 패널이다.
    // 패널은 Init에서 한 번 만들고, 탭 전환은 CanvasGroup 알파로만 한다
    // (SetActive(false)를 쓰면 그리드 초기화가 늦어지고 코루틴이 끊긴다).
    enum CharacterPanel { None, Info, Skill, Quest }
    InventoryGridPersistence _inventoryPersistence;

    [Header("Equipment Slots")]
    public UI_ArmorSlot[] _armorSlots;
    [SerializeField] UI_WeaponSlot _weaponPrimary;
    [SerializeField] UI_WeaponSlot _weaponSecondary;
    [SerializeField] UI_WeaponSlot _weaponPistol;

    [Header("Health Tab Overlay")]
    [SerializeField] GameObject _gearSlotsRoot;   // 장비 탭: EquipmentPanel
    [SerializeField] GameObject _healthPanelRoot; // 건강 탭: HealthPanel

    [Header("Container Grids")]
    [SerializeField] UI_GridContainer _rigGrid;
    [SerializeField] UI_GridContainer _backpackGrid;
    [SerializeField] UI_GridContainer _pocketGrid;
    [SerializeField] UI_GridContainer _pouchGrid;

    [Header("Loot Panel")]
    [SerializeField] GameObject _lootPanel;
    [SerializeField] UI_GridContainer _lootGridPanel;
    [SerializeField] TextMeshProUGUI _lootTargetName;

    [Header("Stash")]
    [SerializeField] GameObject _stashScrollView;
    [SerializeField] UI_GridContainer _playerStashGrid;
    // 스태시 스크롤뷰 바로 위, 골드/유로/달러 표시 바. _stashScrollView와 항상 같은 타이밍에
    // 켜고 꺼야 하므로 직접 SetActive하지 말고 반드시 SetStashScrollViewActive()를 통해서만 제어한다.
    [SerializeField] UI_StashCurrencyBar _stashCurrencyBar;

    [Header("Stash Toolbar")]
    [SerializeField] UI_StashGridToolbar _stashToolbar;

    // 루팅 중인 컨테이너 패널들(상자/시체의 서브 컨테이너 1개당 UI_LootContainerPanel 1개).
    // LootPanel 안의 런타임 스크롤뷰(Content) 밑에 생성된다.
    RectTransform _lootContentRoot;
    readonly List<UI_LootContainerPanel> _lootPanels = new List<UI_LootContainerPanel>();


    // 인게임/스태시 공용 탭바(정보/장비/건강/스킬/임무).
    // 스태시 씬에서는 UI_StashScene 자체 탭바와 중복되므로
    // UI_CharacterTabBar.Create() 내부에서 자동으로 비활성화된다.
    UI_CharacterTabBar _tabBar;

    [Header("Background")]
    [SerializeField] Image _background;
    [SerializeField, Range(0f, 1f)] float _ingameBackgroundAlpha = 0.5f;

    [Header("Character Hub Panels (런타임 생성)")]
    [SerializeField] Color _panelHostColor = new Color(0.05f, 0.05f, 0.06f, 1f);
    [SerializeField] UI_HealthSummary[] _healthSummaries;
    public override bool Init()
    {
        if (base.Init() == false) return false;

        Instance = this;

        popupType = Define.Popup.Inventory;

        SetLootVisible(false);
        // 스태시 스크롤뷰: 스태시 씬(장비 탭)에서는 상시 노출, 그 외(레이드 중)엔 루팅 시에만 같이 노출
        ApplySceneState();

        // 아이템 호버/우클릭 이벤트 구독
        GearPopupEvents.OnItemHover = OnItemHover;
        GearPopupEvents.OnItemRightClick = OnItemRightClick;
        GearPopupEvents.OnItemQuickMove = OnItemQuickMove;

        _inventoryPersistence
            = new InventoryGridPersistence(_playerStashGrid, _pouchGrid, _rigGrid, _pocketGrid, _backpackGrid);

        _inventoryPersistence.RestoreStash();

        //  Rig/Backpack/Pouch 그리드는 장착된 장비 크기로 Resize()된 뒤에야
        // TryAdd가 성공한다. UI_ArmorSlot의 초기화 순서에 기대지 않고 여기서 저장된
        // CurrentArmor 기준으로 먼저 명시적으로 리사이즈한 다음 내용물을 복원한다.
        Managers.Game.CurrentArmor.TryGetValue(Define.ArmorType.Vest, out ArmorItemData savedRig);
        OnRigEquipped(savedRig);
        Managers.Game.CurrentArmor.TryGetValue(Define.ArmorType.Backpack, out ArmorItemData savedBackpack);
        OnBackpackEquipped(savedBackpack);
        Managers.Game.CurrentArmor.TryGetValue(Define.ArmorType.SecureContainer, out ArmorItemData savedContainer);
        OnSecureContainerEquipped(savedContainer);

        _inventoryPersistence.RestoreCarriedGrids();
        _stashToolbar?.Init();

        // 정보/스킬/임무 패널은 탭바보다 먼저 만들어 탭바가 항상 맨 위(마지막 형제)에 오게 한다.
        BuildCharacterPanels();

        _tabBar = UI_CharacterTabBar.Create(transform);
        _tabBar.transform.SetAsLastSibling();

        Managers.UI.ClosePopupUI(this);
        return true;
    }

    // 레이드 중 Tab 키로 인벤토리를 열고 닫는다. UI_PlayScene.Update()가 호출한다.
    // 이 팝업은 Init() 끝에서 스스로 닫혀 풀로 반납(비활성)되기 때문에, 팝업 자체의 Update()에서
    // Tab을 읽으면 한 번 닫힌 뒤로는 키 입력을 받을 수 없다.
    public static void ToggleFromHotkey()
    {
        // 스태시에서는 인벤이 허브 화면 자체이므로 Tab으로 닫히면 안 된다.
        if (Managers.Scene.CurrentScene != null && Managers.Scene.CurrentScene.SceneType == Define.Scene.Stash) return;

        // 열려 있으면 닫기
        if (Managers.Game.isPopups[Define.Popup.Inventory])
        {
            if (Instance.IsNull() == false) Instance.TogglePopup();
            return;
        }

        // 닫혀 있으면 열기. CharacterHubRouter.OpenInven()과 같은 순서:
        // 생성 직후라면 Init()을 먼저 돌려 자체 닫힘을 끝낸 뒤 정식으로 연다.
        UI_InvenPopup inven = Managers.UI.ShowPopupUI<UI_InvenPopup>();
        if (inven.IsNull() == false) inven.Init();
        else inven = Instance;

        if (inven.IsNull()) return;

        inven.TogglePopup();   // isPopups=true, OnPopupUI, 장비 탭부터 시작
    }

    /// <summary>
    /// 현재 그리드 내용을 Managers.Game 데이터에 저장한다. (상점 등 다른 UI가 데이터를 읽기 전에 호출)
    /// </summary>
    public void SaveAllToData() => _inventoryPersistence?.SaveAll();

    /// <summary>
    /// 상점 등 다른 UI에서 스태시에 들어온 아이템을 이 팝업의 스태시 그리드에도 즉시 반영한다.
    /// 이 팝업은 닫혀 있어도(풀 반납) 그리드가 유지되고, 닫힐 때(OnDestroy) 그리드 내용으로 데이터를 덮어쓰므로
    /// 여기에 반영하지 않으면 구매한 아이템이 저장 데이터에서 사라진다.
    /// </summary>
    public void SyncStashAdd(ItemData item)
    {
        if (item == null || _playerStashGrid.IsNull()) return;
        if (_playerStashGrid.FindGridItem(item) != null) return;   // 이미 있으면 중복 추가 금지

        _playerStashGrid.TryAdd(item);
    }

    /// <summary>
    /// 상점에서 판매한 아이템을 이 팝업의 스태시 그리드에서도 즉시 제거한다. (판 아이템이 되살아나는 것 방지)
    /// </summary>
    public void SyncStashRemove(ItemData item)
    {
        if (item == null || _playerStashGrid.IsNull()) return;

        UI_GridItem gridItem = _playerStashGrid.FindGridItem(item);
        if (gridItem != null) _playerStashGrid.RemoveItem(gridItem);
    }

    /// <summary>
    /// 스태시 그리드를 Managers.Game.InvenItem 기준으로 다시 채운다.
    /// 상점에서 구매/판매한 결과가 팝업이 닫혀 있던 동안 이 그리드에 반영되지 않기 때문에 필요하다.
    /// </summary>
    public void RefreshStashItem(ItemData item)
    {
        if (item == null || _playerStashGrid.IsNull()) return;
        _playerStashGrid.FindGridItem(item)?.RefreshUI();
    }

    void OnDestroy()
    {
        _inventoryPersistence?.SaveAll();

        GearPopupEvents.OnItemHover = null;
        GearPopupEvents.OnItemRightClick = null;
        GearPopupEvents.OnItemQuickMove = null;
        UI_ContainerWindow.CloseAll();
    }

    /// <summary>컨테이너 창 등 외부에서 즉시 저장이 필요할 때 사용한다.</summary>
    public void SaveInventory() => _inventoryPersistence?.SaveAll();
    bool _openingLoot;   // OpenLoot() 중에는 TogglePopup()이 방금 켠 루팅 패널을 끄지 않게 한다.
    void TogglePopup()
    {
        bool isOpen = Managers.Game.isPopups[Define.Popup.Inventory];
        Managers.Game.isPopups[Define.Popup.Inventory] = !isOpen;

        if (!isOpen)
        {
            Managers.UI.OnPopupUI(this);
            // 스태시 씬이 아니면: 루팅 패널/스태시 스크롤 OFF
            bool isStashScene = Managers.Scene.CurrentScene != null && Managers.Scene.CurrentScene.SceneType == Define.Scene.Stash;
            if (!isStashScene)
            {
                if (!_openingLoot)
                {
                    SetLootVisible(false);
                    SetStashScrollViewActive(false);
                }

                // 인게임에서 Tab으로 여는 경우: 항상 장비 탭부터 시작
                // (정보/스킬/임무 패널은 함께 숨겨진다).
                OpenCharacterTab(UI_CharacterTabBar.Buttons.EquipTab);
            }
        }
        else
        {
            SetLootVisible(false);   // 루팅 패널 내용 저장 후 정리 (LootTargetText 포함)
            Managers.UI.ClosePopupUI(this);
            UI_ItemTooltip.Hide();
            UI_ContainerWindow.CloseAll();

            // 루팅이 끝났는데 IsInteract가 true로 남으면 이후 우클릭이 계속 "상호작용 이동"으로 처리된다.
            bool isStash = Managers.Scene.CurrentScene != null && Managers.Scene.CurrentScene.SceneType == Define.Scene.Stash;
            if (!isStash) Managers.Game.IsInteract = false;
        }
    }

    void ApplyBackground(bool isStashScene)
    {
        if (_background.IsNull() == true) return;

        _background.gameObject.SetActive(!isStashScene);
        if (isStashScene) return;

        Color c = _background.color;
        c.a = _ingameBackgroundAlpha;
        _background.color = c;
    }


    #region ── 루팅 시작/종료 ────────────────────────────────────────
    /// <summary>
    /// 상자를 열 때 호출.
    /// isCorpse == true  : 시체 - 현재는 일단 없음
    /// isCorpse == false : 상자 - 컨테이너 1개 고정이라 스크롤 없는 고정 패널(_lootPanel/_lootGridPanel) 사용
    /// </summary>
    public void OpenLoot(string targetName, List<LootEquipSlotData> equipped, List<LootContainer> containers, bool isCorpse)
    {
        // 방금 만들어진 팝업은 Start()(다음 프레임)에서야 Init()이 돌고, Init()은 끝에서 스스로 닫는다.
        // 그 전에 패널을 켜면 나중에 같이 꺼지므로, 먼저 Init()을 끝내 둔다. (ToggleFromHotkey와 같은 순서)
        Init();

        // 정보/스킬/임무 패널이 떠 있으면 루팅 화면을 가리므로 먼저 장비 탭으로 되돌린다.
        OpenCharacterTab(UI_CharacterTabBar.Buttons.EquipTab);

        SetLootVisible(!isCorpse);

        if (_lootTargetName.IsNull() == false)
        {
            // 컨테이너가 1개면 UI_LootContainerPanel의 TitleText가 이름을 보여주므로 바깥 이름표는 숨긴다.
            bool multi = !isCorpse && containers != null && containers.Count > 1;
            _lootTargetName.text = targetName;
            _lootTargetName.gameObject.SetActive(multi);
        }

        if (!isCorpse)
        {
            PopulateLootPanels(containers);
        }

        if (!Managers.Game.isPopups[Define.Popup.Inventory])
        {
            _openingLoot = true;
            try { TogglePopup(); }
            finally { _openingLoot = false; }
        }
    }

    /// <summary>
    /// 장착 중인 조끼/배낭/파우치의 실제 수납 그리드. (장비 슬롯에 아이템을 드롭해 넣을 때 사용)
    /// </summary>
    public UI_GridContainer GetEquipmentGrid(Define.ArmorType type) => type switch
    {
        Define.ArmorType.Vest => _rigGrid,
        Define.ArmorType.Backpack => _backpackGrid,
        Define.ArmorType.SecureContainer => _pouchGrid,
        _ => null,
    };

    /// <summary>
    /// 재장전 때 탄약/탄창을 찾을 수 있는 휴대 그리드 (주머니, 조끼(리그), 배낭, 시큐어 컨테이너).
    /// 이 그리드들은 프리팹에서 IsCarriedByPlayer가 꺼져 있고, 인벤토리가 닫히면 비활성이라
    /// UI_GridContainer.PlayerCarriedContainers에 없으므로 직접 노출한다.
    /// </summary>
    public IEnumerable<UI_GridContainer> GetRaidCarriedGrids()
    {
        if (_pocketGrid != null)
            yield return _pocketGrid;
        if (_rigGrid != null)
            yield return _rigGrid;
        if (_backpackGrid != null)
            yield return _backpackGrid;
        if (_pouchGrid != null)
            yield return _pouchGrid;
    }

    /// <summary>
    /// LootPanel(스크롤) 안에 컨테이너마다 UI_LootContainerPanel을 하나씩 생성한다.
    /// 각 패널은 수색 전에는 덮개가 씌워져 있고, 수색이 끝나면 내부 그리드가 열린다.
    /// </summary>
    void PopulateLootPanels(List<LootContainer> containers)
    {
        ReleaseLootPanels();

        // 예전 단일 LootGrid(자리표시자 방식)는 더 이상 쓰지 않는다.
        if (_lootGridPanel != null) _lootGridPanel.gameObject.SetActive(false);

        RectTransform root = EnsureLootContentRoot();
        if (root == null || containers == null) return;
        foreach (LootContainer container in containers)
        {
            if (container.IsNull() == true || container.Items == null) continue;

            UI_LootContainerPanel panel = Managers.UI.MakeSubItem<UI_LootContainerPanel>(root);
            if (panel == null) continue;

            panel.transform.localScale = Vector3.one;
            panel.transform.localPosition = Vector3.zero;

            // 프리팹 루트의 ContentSizeFitter는 부모 VerticalLayoutGroup(Content)과 높이를 두고 충돌하므로 끈다.
            ContentSizeFitter selfFitter = panel.GetComponent<ContentSizeFitter>();
            if (selfFitter != null) selfFitter.enabled = false;

            panel.Setup(container, OnLootPanelSearched);
            _lootPanels.Add(panel);
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(root);
        FitLootPanelHeight(root);
    }

    // 프리팹의 LootPanel은 높이가 400으로 고정이라 큰 컨테이너(시체/상자)가 일부만 보이고 스크롤해야 했다.
    // 내용 높이(수색 전 덮개 포함)에 맞춰 늘리되, 아래쪽 퀵슬롯을 가리지 않는 최대 높이까지만 키운다.
    const float LootPanelMinHeight = 400f;
    const float LootPanelBottomMargin = 160f;   // 화면 아래 퀵슬롯/하단바 영역

    void FitLootPanelHeight(RectTransform contentRoot)
    {
        if (_lootPanel == null || contentRoot == null) return;

        RectTransform panelRt = _lootPanel.transform as RectTransform;
        RectTransform popupRt = transform as RectTransform;
        if (panelRt == null || popupRt == null) return;

        float wanted = LayoutUtility.GetPreferredHeight(contentRoot) + 10f;   // LootScroll 여백(위아래 5)

        // 패널 상단이 팝업 위에서 내려온 거리: 상단 앵커(1,1)에 pivot(1,1)이면 -anchoredPosition.y
        float top = Mathf.Abs(panelRt.anchoredPosition.y);
        float maxHeight = Mathf.Max(LootPanelMinHeight, popupRt.rect.height - top - LootPanelBottomMargin);

        float height = Mathf.Clamp(wanted, LootPanelMinHeight, maxHeight);
        panelRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
    }

    // LootPanel 안에 세로 스크롤 영역(ScrollRect + Content)을 한 번만 만든다.
    RectTransform EnsureLootContentRoot()
    {
        if (_lootContentRoot != null) return _lootContentRoot;
        if (_lootPanel == null) return null;

        var scrollGo = new GameObject("LootScroll", typeof(RectTransform), typeof(RectMask2D), typeof(Image), typeof(ScrollRect));
        scrollGo.transform.SetParent(_lootPanel.transform, false);
        var scrollRt = (RectTransform)scrollGo.transform;
        scrollRt.anchorMin = Vector2.zero;
        scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = new Vector2(5f, 5f);
        scrollRt.offsetMax = new Vector2(-5f, -5f);
        scrollGo.GetComponent<Image>().color = Color.clear;   // 빈 곳에서도 휠 스크롤이 먹도록 레이캐스트만 받는다

        var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentGo.transform.SetParent(scrollGo.transform, false);
        var contentRt = (RectTransform)contentGo.transform;
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = Vector2.zero;

        var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 8f;
        vlg.childAlignment = TextAnchor.UpperLeft;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.content = contentRt;
        scroll.viewport = scrollRt;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;

        _lootContentRoot = contentRt;
        return _lootContentRoot;
    }

    // 루팅 패널 수색 완료: 경험치 지급 + 퀘스트 아이템은 전용 그리드로 이동
    void OnLootPanelSearched(UI_LootContainerPanel panel)
    {
        if (panel == null || panel.Data == null) return;

        Managers.Game.AddAttentionSkillExp(panel.Data.SearchDuration * 5f);

        UI_GridContainer grid = panel.InternalGrid;
        if (grid == null) return;

        foreach (UI_GridItem gi in new List<UI_GridItem>(grid.GetPlacedItems()))
        {
            if (gi == null || gi.IsLocked || gi.Item == null) continue;

            if (TryAddQuestItemToRaidGrid(gi.Item))
                grid.RemoveItem(gi);
        }
    }

    // 모든 루팅 패널을 정리한다. (내용물은 LootContainer에 저장되어 다시 열면 그대로 보인다)
    void ReleaseLootPanels()
    {
        foreach (UI_LootContainerPanel panel in _lootPanels)
        {
            if (panel != null)
            {
                panel.Release();
            }
        }
        _lootPanels.Clear();
    }

    // LootPanel을 켜고 끈다. LootTargetText(LootPanel 밖)는 끌 때만 함께 끄고, 켜는 건 OpenLoot가 결정한다.
    void SetLootVisible(bool visible)
    {
        if (!visible) ReleaseLootPanels();

        if (_lootPanel != null) _lootPanel.SetActive(visible);
        if (!visible && _lootTargetName != null) _lootTargetName.gameObject.SetActive(false);   // 켜는 건 OpenLoot가 결정
    }

    // 클릭한 그리드가 루팅 패널의 그리드면 그 그리드를, 아니면 null
    UI_GridContainer FindLootGrid(UI_GridContainer source)
    {
        foreach (UI_LootContainerPanel panel in _lootPanels)
        {
            if (panel != null && panel.InternalGrid == source) return source;
        }

        return null;
    }

    // 스태시 -> 루팅 이동 시 넣을 대상: 수색이 끝난 첫 번째 루팅 그리드
    UI_GridContainer GetFirstSearchedLootGrid()
    {
        foreach (UI_LootContainerPanel panel in _lootPanels)
        {
            if (panel != null && panel.IsSearched) return panel.InternalGrid;
        }
        return null;
    }

    /// <summary>
    /// 레이드 중 퀘스트 아이템을 전용 그리드에 우선 배치한다.
    /// 전용 그리드가 없거나 배치할 수 없으면 false를 반환해 일반 루팅 처리를 이어가게 한다.
    /// </summary>
    bool TryAddQuestItemToRaidGrid(ItemData item)
    {
        if (!item.isQuestItem || MissionManager.State != RaidState.InRaid)
            return false;

        UI_GridContainer questRaidGrid = _questPanel != null
            ? _questPanel.GetQuestItemRaidGrid() : null;
        return questRaidGrid != null && questRaidGrid.TryAdd(item);
    }

    public void CloseLoot()
    {
        SetLootVisible(false);

        bool isStashScene = Managers.Scene.CurrentScene != null && Managers.Scene.CurrentScene.SceneType == Define.Scene.Stash;
        if (!isStashScene) SetStashScrollViewActive(false);
    }

    // 스태시 스크롤뷰와 그 위 재화 바(_stashCurrencyBar)를 항상 같은 타이밍에 켜고 끈다.
    // 재화 바는 UI_StashCurrencyBar.OnEnable()에서 자동으로 최신 골드/유로/달러 값을 갱신한다.
    void SetStashScrollViewActive(bool active)
    {
        _stashScrollView?.SetActive(active);
        _stashCurrencyBar?.gameObject.SetActive(active);
        _stashToolbar?.gameObject.SetActive(active);
    }

    // 씬 진입마다 호출 (풀 재사용 시 Init()이 즉시 false라 이전 씬 상태가 남는다)
    public void ApplySceneState()
    {
        bool isStash = IsStashScene();
        ApplyBackground(isStash);
        SetLootVisible(false);
        SetStashScrollViewActive(isStash);
    }

    /// <summary>
    /// 스태시 그리드에 아이템을 넣는다. (스캐브 탈출 전리품 이관용, 자리 없으면 false)
    /// </summary>
    public bool TryAddToStash(ItemData item)
    {
        if (item == null || _playerStashGrid.IsNull()) return false;
        return _playerStashGrid.TryAdd(item);
    }

    /// <summary>
    /// 현재 데이터(Current*/Secondary/Pistol/Rig/Pocket/Backpack/Pouch)를 기준으로
    /// 장비 슬롯과 소지 그리드를 다시 그린다. 스캐브 로드아웃 교체/복구용.
    /// 주의: 여기서 SaveAll을 호출하면 이미 교체된 데이터를 그리드 내용으로 덮어쓰므로 호출하지 않는다.
    /// </summary>
    public void ReloadFromData()
    {
        foreach (UI_GridContainer g in new[] { _pouchGrid, _rigGrid, _pocketGrid, _backpackGrid })
        {
            g?.ClearAll();
        }

        if (_armorSlots != null)
        {
            foreach (UI_ArmorSlot s in _armorSlots)
            {
                s?.ReloadFromData();
            }
        }

        _weaponPrimary?.ReloadFromData();
        _weaponSecondary?.ReloadFromData();
        _weaponPistol?.ReloadFromData();

        // Init()과 같은 순서: 장비 크기로 리사이즈 → 내용물 복원
        Managers.Game.CurrentArmor.TryGetValue(Define.ArmorType.Vest, out ArmorItemData rig);
        OnRigEquipped(rig);
        Managers.Game.CurrentArmor.TryGetValue(Define.ArmorType.Backpack, out ArmorItemData bag);
        OnBackpackEquipped(bag);
        Managers.Game.CurrentArmor.TryGetValue(Define.ArmorType.SecureContainer, out ArmorItemData pouch);
        OnSecureContainerEquipped(pouch);

        // 보안 컨테이너가 없는 스캐브는 파우치 칸 자체를 없앤다. (기본 크기가 0이 아닐 수 있음)
        if (Managers.Game.Scav != null && Managers.Game.Scav.IsScavLoadoutActive)
            _pouchGrid?.Resize(0, 0);

        _inventoryPersistence?.RestoreCarriedGrids();
    }

    #endregion

    #region ── 장비 슬롯 연동 ─────────────────────────────────────────────────────────
    // 각 장비 그리드(조끼/배낭/파우치)가 지금 누구의 내용물을 보여주는지. 장비를 벗거나 바꿀 때 내용물을 그 장비에 돌려주는 데 쓴다.
    readonly Dictionary<Define.ArmorType, ArmorItemData> _gridOwner = new Dictionary<Define.ArmorType, ArmorItemData>();

    void ConfigureOwnedGrid(UI_GridContainer grid, Define.ArmorType type, ArmorItemData equipment, int defaultCols, int defaultRows)
    {
        _gridOwner.TryGetValue(type, out ArmorItemData previous);
        UI_ContainerWindow.CloseFor(equipment);   // 장착하면 그 가방의 내용물은 인벤토리 화면에 펼쳐진다
        InventoryGridTransfer.ConfigureEquipmentGrid(grid, equipment, defaultCols, defaultRows, previous,
            _pocketGrid, _playerStashGrid);
        _gridOwner[type] = equipment;
    }

    public void OnRigEquipped(ArmorItemData rig)
        => ConfigureOwnedGrid(_rigGrid, Define.ArmorType.Vest, rig, ArmorItemData.DefaultRigCols, ArmorItemData.DefaultRigRows);

    public void OnBackpackEquipped(ArmorItemData backpack)
        => ConfigureOwnedGrid(_backpackGrid, Define.ArmorType.Backpack, backpack, ArmorItemData.DefaultBackpackCols, ArmorItemData.DefaultBackpackRows);

    public void OnSecureContainerEquipped(ArmorItemData container)
        => ConfigureOwnedGrid(_pouchGrid, Define.ArmorType.SecureContainer, container, ArmorItemData.DefaultSecureContainerCols, ArmorItemData.DefaultSecureContainerRows);

    public void OnArmorSlotChanged(Define.ArmorType armorType, ArmorItemData equipped)
    {
        switch (armorType)
        {
            case Define.ArmorType.Vest: OnRigEquipped(equipped); break;
            case Define.ArmorType.Backpack: OnBackpackEquipped(equipped); break;
            case Define.ArmorType.SecureContainer: OnSecureContainerEquipped(equipped); break;
        }
    }
    #endregion

    #region ── 아이템 호버 → 정보 표시 ───────────────────────────────────────────────
    void OnItemHover(ItemData item, RectTransform source)
    {
        UI_ItemTooltip slotTip = UI_ItemTooltip.Instance;

        if (slotTip == null) return;

        if (item == null)
        {
            slotTip.OnSlotTip(false);
            return;
        }

        slotTip.OnSlotTip(true);
        if (source != null) slotTip.background.position = source.position;
        slotTip.RefreshUI(item);
    }
    #endregion

    #region ── Ctrl+좌클릭 → 빠른 이동 ───────────────────────────────────────────────
    // 스태시 씬: 소지 그리드/장비에서 클릭 -> 스태시, 스태시에서 클릭 -> 포켓/조끼/배낭/파우치 중 들어가는 첫 그리드(회전 포함).
    // 레이드: 기존 우클릭 경로(루팅/장착/사용)와 동일.
    void OnItemQuickMove(ItemData item, UI_GridContainer src)
    {
        if (item.IsNull() || src.IsNull()) return;

        // 상점이 열려 있으면 스태시 <-> 판매대 이동은 상점이 처리한다.
        if (UI_ShopPopup.TryHandleQuickMove(item, src)) return;

        if (!IsStashScene())
        {
            // 레이드: 루팅 패널이 열려 있고 소지 그리드(주머니/조끼/배낭)에서 Ctrl+클릭하면 루팅 컨테이너로 보낸다.
            UI_GridContainer lootDst = GetFirstSearchedLootGrid();
            if (lootDst != null && FindLootGrid(src) == null
                && (src == _pocketGrid || src == _rigGrid || src == _backpackGrid))
            {
                if (lootDst.TryAdd(item))
                {
                    InventoryGridTransfer.RemoveFromContainer(src, item);
                    _inventoryPersistence?.SaveAll();
                }
                else
                    Managers.UI.MakeSubItem<UI_Guide>().SetInfo("공간이 부족합니다!", Color.red);
                return;
            }

            OnItemRightClick(item, src);   // 루팅 그리드 -> 소지 그리드 / 장비 장착 / 소모품 사용
            return;
        }

        bool ok = src == _playerStashGrid
            ? InventoryGridTransfer.TryAddToFirstAvailable(item, _pocketGrid, _rigGrid, _backpackGrid, _pouchGrid)
            : _playerStashGrid != null && _playerStashGrid.TryAdd(item);

        if (ok)
        {
            InventoryGridTransfer.RemoveFromContainer(src, item);
            _inventoryPersistence?.SaveAll();
        }
        else
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(
                src == _playerStashGrid ? "인벤토리 공간이 부족합니다!" : "스태시 공간이 부족합니다!", Color.red);
        }
    }
    #endregion

    #region ── 우클릭 → 빠른 이동 ────────────────────────────────────────────────────
    void OnItemRightClick(ItemData item, UI_GridContainer sourceContainer)
    {
        // 루팅 패널이 여러 개일 수 있으므로, 클릭한 그리드가 루팅 그리드면 그것을 기준으로 처리한다.
        UI_GridContainer lootTarget = FindLootGrid(sourceContainer) ?? GetFirstSearchedLootGrid();

        InventoryGridTransfer.QuickMoveResult result = InventoryGridTransfer.HandleQuickMove(
            item,
            sourceContainer,
            lootTarget,
            _playerStashGrid,
            EquipItem,
            TryUseItem,
            () => _inventoryPersistence?.SaveAll(),
            TryStoreToCarried);   // 레이드: 주머니→조끼→배낭 / 스태시 씬: 스태시

        if (result == InventoryGridTransfer.QuickMoveResult.StashFull)
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(
                IsStashScene() ? "스태시 공간이 부족합니다!" : "공간이 부족합니다!", Color.red);
    }
    #endregion

    #region ── 캐릭터 허브 패널(정보/스킬/임무) ───────────────────────────────────────
    RectTransform _panelHost;
    Image _panelHostImage;
    UI_InfoPanel _infoPanel;
    UI_SkillPanel _skillPanel;
    UI_QuestTrackerPanel _questPanel;

    static bool IsStashScene()
    {
        return Managers.Scene.CurrentScene != null
            && Managers.Scene.CurrentScene.SceneType == Define.Scene.Stash;
    }

    /// <summary>
    /// 캐릭터 허브 패널의 호스트와 각 탭 패널을 생성한다.
    /// </summary>
    void BuildCharacterPanels()
    {
        if (_panelHost != null) return;

        CreateCharacterPanelHost();
        _skillPanel = CreateHostedPanel<UI_SkillPanel>();
        _questPanel = CreateHostedPanel<UI_QuestTrackerPanel>();
        CreateInfoPanel();
    }

    /// <summary>
    /// 캐릭터 탭 패널의 부모 오브젝트와 배경 이미지를 초기화한다.
    /// </summary>
    void CreateCharacterPanelHost()
    {
        GameObject hostGo = new GameObject("CharacterPanelHost", typeof(RectTransform), typeof(Image));
        hostGo.layer = gameObject.layer;

        _panelHost = hostGo.transform as RectTransform;
        _panelHost.SetParent(transform, false);
        FitToParent(_panelHost);

        _panelHostImage = hostGo.GetComponent<Image>();
        _panelHostImage.color = _panelHostColor;
        _panelHostImage.raycastTarget = true;
        _panelHostImage.enabled = false; // 패널이 보일 때만 인벤 화면을 덮는다
    }

    /// <summary>
    /// 프리팹으로 구성된 정보 패널을 생성하고 초기 상태로 숨긴다.
    /// </summary>
    void CreateInfoPanel()
    {
        GameObject infoGo = Managers.Resource.Instantiate("UI/SubItem/UI_InfoPanel", _panelHost);
        if (infoGo == null)
        {
            Debug.LogError("[UI_InvenPopup] UI_InfoPanel 프리팹을 찾을 수 없습니다.", this);
            return;
        }

        _infoPanel = infoGo.GetComponent<UI_InfoPanel>();
        PreparePanelRect(infoGo.transform as RectTransform);
        SetPanelVisible(infoGo, false);
    }

    /// <summary>
    /// 지정한 타입의 캐릭터 탭 패널을 생성하고 초기화한다.
    /// </summary>
    T CreateHostedPanel<T>() where T : UI_Base
    {
        T panel = Managers.UI.MakeSubItem<T>(_panelHost);
        if (panel == null) return null;

        panel.Init(); // Start()를 기다리지 않고 Bind를 먼저 끝낸다 (임무 패널의 레이드 그리드 접근용)
        PreparePanelRect(panel.transform as RectTransform);
        SetPanelVisible(panel.gameObject, false);
        return panel;
    }

    static void PreparePanelRect(RectTransform rt)
    {
        if (rt != null) FitToParent(rt);
    }

    static void FitToParent(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.localScale = Vector3.one;
        rt.localRotation = Quaternion.identity;
        rt.anchoredPosition = Vector2.zero;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static void SetPanelVisible(GameObject panel, bool visible)
    {
        if (panel == null) return;

        CanvasGroup group = panel.GetOrAddComponent<CanvasGroup>();
        group.alpha = visible ? 1f : 0f;
        group.interactable = visible;
        group.blocksRaycasts = visible;
    }

    /// <summary>
    /// 호스트가 탭바 아래(스태시에서는 하단바 위)만 차지하도록 오프셋을 맞춘다.
    /// 풀링으로 씬을 오가며 재사용되므로 탭을 열 때마다 호출한다.
    /// </summary>
    void ApplyPanelHostLayout()
    {
        if (_panelHost == null) return;

        float top = (_tabBar != null && _tabBar.TopLayoutApplied) ? UI_CharacterTabBar.BarHeight : 0f;
        float bottom = IsStashScene() ? UI_Popup.BottomBarHeight : 0f;

        _panelHost.offsetMin = new Vector2(0f, bottom);
        _panelHost.offsetMax = new Vector2(0f, -top);
    }

    void ShowCharacterPanel(CharacterPanel panel)
    {
        bool any = panel != CharacterPanel.None;

        if (_panelHostImage != null) _panelHostImage.enabled = any;
        if (any) ApplyPanelHostLayout();

        SetPanelVisible(_infoPanel != null ? _infoPanel.gameObject : null, panel == CharacterPanel.Info);
        SetPanelVisible(_skillPanel != null ? _skillPanel.gameObject : null, panel == CharacterPanel.Skill);
        SetPanelVisible(_questPanel != null ? _questPanel.gameObject : null, panel == CharacterPanel.Quest);

        if (_tabBar != null) _tabBar.transform.SetAsLastSibling();
    }

    /// <summary>
    /// 캐릭터 허브 탭 전환의 단일 진입점 (탭바 → CharacterHubRouter → 여기).
    /// 정보/스킬/임무는 패널을 켜고, 장비/건강은 패널을 모두 숨긴 뒤 기존 장비/건강 전환을 쓴다.
    /// </summary>
    public void OpenCharacterTab(UI_CharacterTabBar.Buttons tab)
    {
        switch (tab)
        {
            case UI_CharacterTabBar.Buttons.InfoTab:
                ShowCharacterPanel(CharacterPanel.Info);
                _infoPanel?.RefreshAll();
                break;

            case UI_CharacterTabBar.Buttons.SkillTab:
                ShowCharacterPanel(CharacterPanel.Skill);
                _skillPanel?.Refresh();
                break;

            case UI_CharacterTabBar.Buttons.QuestTab:
                ShowCharacterPanel(CharacterPanel.Quest);
                _questPanel?.Refresh();
                break;

            case UI_CharacterTabBar.Buttons.HealthTab:
                ShowCharacterPanel(CharacterPanel.None);
                SetGearSlotsVisible(false);
                break;

            case UI_CharacterTabBar.Buttons.EquipTab:
            default:
                ShowCharacterPanel(CharacterPanel.None);
                SetGearSlotsVisible(true);
                break;
        }

        UI_ItemTooltip.Hide();
    }
    #endregion

    #region ── 스태시 허브 탭 전환용 (UI_StashScene.OnClickTab) ─────────────────────
    public void SetGearSlotsVisible(bool visible)
    {
        _gearSlotsRoot?.SetActive(visible);
        _healthPanelRoot?.SetActive(!visible);

        // 탭 전환 직후 타이머를 기다리지 않고 즉시 동기화
        if (_healthSummaries != null)
        {
            foreach (var s in _healthSummaries)
            {
                if (s != null && s.isActiveAndEnabled) s.Refresh();
            }
        }
    }
    #endregion

    #region ── 장착/해제 ─────────────────────────────────────────────────────────
    public void EquipItem(ItemData item, UI_GridContainer sourceContainer, UI_GridItem sourceGridItem)
    {
        if (item.IsNull() == true || sourceContainer.IsNull() == true || sourceGridItem.IsNull() == true) return;

        // 상점이 열려 있는 동안은 장착 금지 (Alt+클릭 / 더블클릭 / 착용하기 / 상세정보 '장착하기' 전부 여기를 지난다)
        if (UI_ShopPopup.Instance != null && UI_ShopPopup.Instance.isActiveAndEnabled)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("상점에서는 장착할 수 없습니다.", Color.yellow);
            return;
        }

        if (item is ArmorItemData armor)
        {
            EquipArmorItem(armor, sourceGridItem);
            return;
        }

        if (item is WeaponItemData weapon)
        {
            EquipWeaponItem(weapon, sourceGridItem);
            return;
        }

        Managers.UI.MakeSubItem<UI_Guide>().SetInfo("장착할 수 없는 아이템입니다.", Color.red);
    }

    /// <summary>
    /// 사용 가능한 무기 슬롯을 찾아 우선순위에 따라 아이템을 장착한다.
    /// </summary>
    void EquipWeaponItem(WeaponItemData weapon, UI_GridItem sourceGridItem)
    {
        UI_WeaponSlot slot = FindAvailableWeaponSlot(weapon);
        if (slot == null)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("장착 가능한 무기 슬롯이 없습니다.", Color.red);
            return;
        }

        slot.OnGridItemDropped(sourceGridItem);
    }

    /// <summary>
    /// 방어구 타입에 맞는 슬롯을 찾아 아이템을 장착한다.
    /// </summary>
    void EquipArmorItem(ArmorItemData armor, UI_GridItem sourceGridItem)
    {
        UI_ArmorSlot slot = System.Array.Find(_armorSlots, s => s != null && s.armorType == armor.armorType);
        if (slot.IsNull() == true)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("착용 가능한 부위가 없습니다.", Color.red);
            return;
        }

        slot.OnGridItemDropped(sourceGridItem);
    }

    /// <summary>
    /// 장착 가능한 권총 슬롯을 우선하고, 이후 빈 슬롯과 기존 슬롯 순서로 무기 슬롯을 찾는다.
    /// </summary>
    UI_WeaponSlot FindAvailableWeaponSlot(WeaponItemData weapon)
    {
        if (_weaponPistol != null && _weaponPistol.CanAccept(weapon))
            return _weaponPistol;

        if (_weaponPrimary != null && _weaponPrimary.CanAccept(weapon) && _weaponPrimary.IsEmpty)
            return _weaponPrimary;

        if (_weaponSecondary != null && _weaponSecondary.CanAccept(weapon) && _weaponSecondary.IsEmpty)
            return _weaponSecondary;

        if (_weaponPrimary != null && _weaponPrimary.CanAccept(weapon))
            return _weaponPrimary;

        if (_weaponSecondary != null && _weaponSecondary.CanAccept(weapon))
            return _weaponSecondary;

        return null;
    }

    /// <summary>
    /// 장착 아이템을 현재 씬에 맞는 보관 그리드로 옮긴 뒤 장착 슬롯을 비운다.
    /// 스태시 씬에서는 스태시 그리드로, 인게임에서는 플레이어 소지 인벤토리로 이동한다.
    /// </summary>
    public bool TryUnequipToCarried(ItemData item, UI_ArmorSlot armorSlot, UI_WeaponSlot weaponSlot)
    {
        if (!TryStoreToCarried(item)) return false;

        if (armorSlot != null) armorSlot.ClearSlot();
        else if (weaponSlot != null) weaponSlot.ClearSlot();

        return true;
    }

    /// <summary>
    /// 아이템을 현재 씬에 맞는 보관 그리드에 넣는다. (스태시 씬: 스태시, 인게임: 주머니 -> 조끼 -> 배낭)
    /// 장착 해제와 무기에서 분리한 탄창 보관에 함께 쓴다.
    /// </summary>
    public bool TryStoreToCarried(ItemData item)
    {
        bool isStashScene = Managers.Scene.CurrentScene != null
            && Managers.Scene.CurrentScene.SceneType == Define.Scene.Stash;

        return isStashScene
            ? _playerStashGrid != null && _playerStashGrid.TryAdd(item)
            : InventoryGridTransfer.TryAddToFirstAvailable(item, _pocketGrid, _rigGrid, _backpackGrid);
    }

    // 우클릭/더블클릭/컨텍스트 메뉴용 (부위 자동 선정). HandleQuickMove의 Action<UseItemData, UI_GridContainer>에 맞추기 위해 유지.
    public void TryUseItem(UseItemData useItem, UI_GridContainer sourceContainer)
        => TryUseItem(useItem, sourceContainer, null);

    /// <summary>
    /// 소모품을 사용한다.
    /// sourceContainer가 null이면(퀵슬롯 단축키) 소지 그리드에서 아이템이 있는 곳을 찾는다.
    /// targetPart는 건강 패널의 특정 부위에 드롭했을 때만 넘긴다.
    /// </summary>
    public void TryUseItem(UseItemData useItem, UI_GridContainer sourceContainer, Define.BodyPart? targetPart)
    {
        // 즉시 사용(음식/음료)이고 최대용량·현재용량이 둘 다 1회 초과면 사용 횟수를 고르는 팝업을 띄운다.
        bool instant = useItem.useType == Define.UseType.Food || useItem.useType == Define.UseType.Drink;
        if (instant && useItem.maxUseValue > 1 && useItem.currentValue > 1)
        {
            int maxUses = Mathf.CeilToInt((float)useItem.currentValue / Mathf.Max(1, useItem.useValue));
            if (maxUses > 1)
            {
                UI_NumberCheckPopup popup = Managers.UI.ShowPopupUI<UI_NumberCheckPopup>();
                popup.SetInfo(maxUses, count => UseRepeatedly(useItem, sourceContainer, targetPart, count));
                return;
            }
        }

        TryUseItemOnce(useItem, sourceContainer, targetPart);
    }

    void UseRepeatedly(UseItemData useItem, UI_GridContainer sourceContainer, Define.BodyPart? targetPart, int count)
    {
        bool stop = false;
        for (int i = 0; i < count && !stop; i++)
        {
            // 즉시 사용이라 콜백이 동기 호출된다. 바닥나 제거됐으면 더 쓰지 않는다.
            if (!TryUseItemOnce(useItem, sourceContainer, targetPart,
                    r => { if (r != UseItemData.UseResult.UsedRemaining) stop = true; }))
                break;
        }
    }

    bool TryUseItemOnce(UseItemData useItem, UI_GridContainer sourceContainer, Define.BodyPart? targetPart,
        System.Action<UseItemData.UseResult> onResult = null)
    {
        UI_GridContainer source = sourceContainer != null ? sourceContainer : FindCarriedContainerOf(useItem);

        bool started = Managers.Game.Medical.TryStartTreatment(useItem, result =>
        {
            onResult?.Invoke(result);
            if (source == null) return;

            if (result == UseItemData.UseResult.UsedDepleted)
                InventoryGridTransfer.RemoveFromContainer(source, useItem);
            else if (result == UseItemData.UseResult.UsedRemaining)
                source.FindGridItem(useItem)?.RefreshUI();
        }, targetPart);

        if (!started)
        {
            string reason = Managers.Game.Medical.LastFailReason ?? "치료할 부위가 없거나 이미 사용 중입니다.";
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(reason, Color.red);
        }

        return started;
    }

    // 건강 패널 드롭으로 사용할 수 있는 출처인지 (스태시/루팅 그리드의 아이템은 사용 불가)
    public bool CanUseItemFrom(UI_GridContainer container)
    {
        if (container == null) return false;
        if (container == _playerStashGrid || container == _lootGridPanel) return false;
        return FindLootGrid(container) == null;
    }

    UI_GridContainer FindCarriedContainerOf(UseItemData item)
    {
        foreach (UI_GridContainer grid in new[] { _pocketGrid, _rigGrid, _backpackGrid, _pouchGrid })
        {
            if (grid != null && grid.FindGridItem(item) != null) return grid;
        }

        return null;
    }
    #endregion

    #region ── 유틸 ──────────────────────────────────────────────────────────────────
    /// <summary>
    /// 창고 아이템을 카테고리별로 필터링합니다.
    /// </summary>
    public void FilterStashByCategory(Define.ItemType itemType)
    {
        _stashToolbar?.FilterByCategory(itemType);
    }

    /// <summary>
    /// 월드에 버려진 아이템 줍기 (팝업이 닫혀 있어도 그리드는 유지되므로 바로 배치 가능).
    /// 우선순위는 UI_InvenPopup.TryUnequipToCarried와 동일: 주머니 -> 조끼 -> 배낭.
    /// </summary>
    public static bool TryPickupWorldItem(ItemData item)
    {
        UI_InvenPopup inven = Instance;
        if (inven.IsNull() == true || item.IsNull() == true) return false;

        // 우선순위: 주머니 -> 조끼 -> 배낭
        if (!InventoryGridTransfer.TryAddToFirstAvailable(item, inven._pocketGrid, inven._rigGrid, inven._backpackGrid))
        {
            return false;
        }

        inven._inventoryPersistence?.SaveAll();
        return true;
    }

    /// <summary>
    /// 퀘스트 제출 집계/차감용: 일반 보관 그리드(스태시·파우치·조끼·주머니·배낭).
    /// 인벤 팝업이 활성일 때만 라이브 그리드를 돌려주고, 아니면 비어 있다(호출 측이 GameData로 대체).
    /// </summary>
    public static IEnumerable<UI_GridContainer> GetStorageGridsForQuest()
    {
        UI_InvenPopup inven = Instance;
        if (inven == null || !inven.gameObject.activeInHierarchy) yield break;

        if (inven._playerStashGrid != null) yield return inven._playerStashGrid;
        if (inven._pouchGrid != null) yield return inven._pouchGrid;
        if (inven._rigGrid != null) yield return inven._rigGrid;
        if (inven._pocketGrid != null) yield return inven._pocketGrid;
        if (inven._backpackGrid != null) yield return inven._backpackGrid;
    }

    /// <summary>
    /// 조끼/가방/보안 컨테이너 안에 아이템이 들어 있는지 확인한다. (상인 판매 차단용)
    /// 보관 중인 가방은 bag.Contents에, 장착 중인 가방은 라이브 그리드(단일 저장소)에 내용물이 있다.
    /// </summary>
    public static bool BagHasItems(ArmorItemData bag)
    {
        if (bag == null || !bag.HasContainer) return false;
        if (bag.Contents.Count > 0) return true;

        UI_InvenPopup inven = Instance;
        if (inven == null) return false;
        if (!Managers.Game.CurrentArmor.TryGetValue(bag.armorType, out ArmorItemData worn) || !ReferenceEquals(worn, bag)) return false;

        UI_GridContainer grid = null;
        if (bag.armorType == Define.ArmorType.Vest) grid = inven._rigGrid;
        else if (bag.armorType == Define.ArmorType.Backpack) grid = inven._backpackGrid;
        else if (bag.armorType == Define.ArmorType.SecureContainer) grid = inven._pouchGrid;
        if (grid == null) return false;

        foreach (UI_GridItem gi in grid.GetPlacedItems())
            if (gi != null && gi.Item != null) return true;
        return false;
    }

    /// <summary>라이브 그리드 내용을 GameData에 즉시 반영한다. (제출로 차감한 뒤 호출)</summary>
    public static void SaveStorageNow() => Instance?._inventoryPersistence?.SaveAll();

    /// <summary>
    /// 맵에 설치된 퀘스트 아이템을 퀘스트 전용 그리드(QuestItemRaidGrid)에 넣는다.
    /// 그리드가 restrictToQuestItems라 item.isQuestItem이 true여야 들어간다. 자리 없으면 false.
    /// </summary>
    public static bool TryPickupQuestItem(ItemData item)
    {
        UI_InvenPopup inven = Instance;
        if (inven.IsNull() == true || item.IsNull() == true) return false;

        UI_GridContainer grid = inven._questPanel != null ? inven._questPanel.GetQuestItemRaidGrid() : null;
        return grid != null && grid.TryAdd(item);
    }

    #endregion
}


/* 버튼 카데고리 필터 구조체.*/
[Serializable]
public class CategoryFilterButton
{
    public Button button;
    public bool isAll;
    public Define.ItemType itemType;
}