using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

/*
 * File: UI_GridItem.cs
 * Desc : 그리드 아이템 UI 컴포넌트
 */

[RequireComponent(typeof(RectTransform))]
public class UI_GridItem : MonoBehaviour,
    IBeginDragHandler, IDragHandler, IEndDragHandler,
    IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, IGridDropTarget
{
    [SerializeField] Image _iconImage;
    [SerializeField] TextMeshProUGUI _countText;
    [SerializeField] TextMeshProUGUI _NameText;
    [SerializeField] Image _background;
    [SerializeField] UI_ItemBadge _badge;   // 보험 아이콘/하이라이트 + 인레이드 체크
    Image _dragTintOverlay;                 // 드래그 유효/무효 표시용 (런타임 생성)

    public ItemData Item { get; set; }
    public UI_GridContainer Container { get; set; }
    public bool IsLocked { get; set; }

    #region ── 회전(Rotate) ──────────────────────────────────────────────────────
    // 배치 인스턴스별 상태(같은 ItemData라도 놓을 때마다 다르게 회전 가능하므로 ItemData가 아닌 여기에 둠)
    public bool IsRotated { get; set; }
    public int EffectiveWidth => IsRotated ? Item.gridHeight : Item.gridWidth;
    public int EffectiveHeight => IsRotated ? Item.gridWidth : Item.gridHeight;
    #endregion

    // 프리팹의 ItemImage 여백(Stretch + 음수 sizeDelta)을 Init 때 한 번만 읽어 둔다.
    Vector2 _iconPadding;
    bool _iconPaddingCaptured;

    // 아이콘 스프라이트는 전부 512x512 정사각형 캔버스에 총이 가로로 길게 그려져 있다.
    // 소총/샷건처럼 가로로 긴 칸에 "칸 안에 맞춰서" 넣으면 총이 칸 높이만큼만 작게 보인다.
    // -> 권총을 제외한 무기는 "가로 폭에 맞춘 정사각형"을 칸 중앙에 두고 위아래로 넘치게 둔다(투명 영역이라 안 보임).
    //    좌우 여백 64 = 샷건 기준 Left/Right 64, Top/Bottom -192 (칸 높이에 맞춰 자동 계산).
    const float LongGunSideMargin = 64f;
    const float ContentFitMargin = 8f;   // 불투명 영역 기준 맞춤에서는 좌우 여백을 작게 (64면 5x1 같은 칸에서 총이 너무 작아진다)

    bool UsesFitWidthIcon()
        => Item is WeaponItemData w && w.weaponType != Define.WeaponType.Pistol && w.weaponType != Define.WeaponType.Unknown;

    // 드래그 시작 시점의 회전 상태 (맞교환/복귀 계산용)
    public bool OriginRotated => _origRotated;
    public bool IsSearched => _isSearched;

    // Ctrl을 누른 채 드래그하면 "개수 지정 이동"(스택 일부만 이동)으로 처리한다.
    // 스태시/인벤토리/루팅 그리드 모두 UI_GridItem + UI_GridContainer를 공용으로 쓰므로 여기서 한 번만 판정한다.
    bool _splitMoveHeld;
    public bool IsSplitMoveRequested => _splitMoveHeld && Item != null && Item.itemCount > 1;

    static bool IsCtrlHeld() => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

    static bool IsShiftHeld() => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

    // 드래그 중에는 컨테이너 창(별도 캔버스) 위로도 보이도록 자기 캔버스를 최상단 정렬로 올린다.
    Canvas _dragCanvas;
    const int DragSortingOrder = 28500;

    /// <summary>드래그 중 R키로 돌렸더라도, 그리드에 기록된 점유 칸 기준(원래 회전)으로 되돌린다. 제거 직전에 호출.</summary>
    public void RestoreRotationForRemoval()
    {
        if (UI_GridContainer.DraggingItem == this) SetRotated(_origRotated);
    }

    public void SetRotated(bool rotated)
    {
        IsRotated = rotated;
        ApplyRotationVisual();
    }

    /// <summary>
    /// 회전 상태에 맞게 루트 크기와 아이콘 배치를 갱신한다.
    /// - 루트: 회전 후 점유 칸(EffectiveWidth x EffectiveHeight) 크기로 맞춘다. (피벗이 좌상단이라 위치 유지)
    /// - 아이콘: 기본은 루트를 꽉 채우는 Stretch. 회전 시에는 가로/세로를 바꾼 크기로 두고 90도 돌린다.
    ///   (Stretch 상태로 그냥 돌리면 가로/세로가 뒤바뀐 채 칸을 넘치거나 찌그러진다.)
    /// </summary>
    void ApplyRotationVisual()
    {
        if (_rt == null || Container == null || Item == null || _iconImage == null) return; // Init 이전 호출 방어

        Vector2 size = Container.GetPixelSize(EffectiveWidth, EffectiveHeight);
        _rt.sizeDelta = size;

        RectTransform icon = _iconImage.rectTransform;

        bool fitWidth = UsesFitWidthIcon();

        if (IsRotated)
        {
            icon.anchorMin = icon.anchorMax = new Vector2(0.5f, 0.5f);
            icon.pivot = new Vector2(0.5f, 0.5f);
            icon.anchoredPosition = Vector2.zero;

            if (fitWidth && ApplyContentFitIcon(icon, new Vector2(size.y - ContentFitMargin * 2f, size.x), 90f))
            {
                // 불투명 영역 기준으로 배치 완료 (아래 icon.localEulerAngles는 ApplyContentFitIcon이 설정)
                _iconImage.preserveAspect = true;
                return;
            }
            else if (fitWidth)
            {
                // 90도 돌린 상태: 긴 축은 칸의 세로(size.y). 정사각형 한 변을 긴 축에 맞춘다.
                float side = Mathf.Max(size.y - LongGunSideMargin * 2f, Mathf.Min(size.x, size.y));
                icon.sizeDelta = new Vector2(side, side);
            }
            else
            {
                icon.sizeDelta = new Vector2(size.y - _iconPadding.y, size.x - _iconPadding.x);
            }
            icon.localEulerAngles = new Vector3(0f, 0f, 90f);
            icon.localScale = Vector3.one;
        }
        else
        {
            icon.anchorMin = Vector2.zero;
            icon.anchorMax = Vector2.one;
            icon.pivot = new Vector2(0.5f, 0.5f);

            if (fitWidth && ApplyContentFitIcon(icon, new Vector2(size.x - ContentFitMargin * 2f, size.y), 0f))
            {
                _iconImage.preserveAspect = true;
                return;
            }
            else if (fitWidth)
            {
                // Left/Right = 64, Top/Bottom = -(정사각형 변 - 칸 높이) / 2  (예: 5x1 샷건 -> 64, -192, 64, -192)
                float side = Mathf.Max(size.x - LongGunSideMargin * 2f, Mathf.Min(size.x, size.y));
                float extra = (side - size.y) * 0.5f;
                icon.offsetMin = new Vector2(LongGunSideMargin, -extra);
                icon.offsetMax = new Vector2(-LongGunSideMargin, extra);
            }
            else
            {
                icon.offsetMin = new Vector2(_iconPadding.x * 0.5f, _iconPadding.y * 0.5f);
                icon.offsetMax = new Vector2(-_iconPadding.x * 0.5f, -_iconPadding.y * 0.5f);
            }
            icon.localEulerAngles = Vector3.zero;
            icon.localScale = Vector3.one;
        }
        _iconImage.preserveAspect = true;
    }

    // 장총 스프라이트는 정사각형 + 투명 여백이고 총의 세로 위치도 스프라이트마다 다르다.
    // 불투명 영역(SpriteContentBounds)을 칸 안(box)에 비율 유지로 맞춰 넣고, 총 중심을 칸 중심에 둔다.
    // 그러면 위아래로 넘쳐 이웃 아이템/배지를 가리거나(샷건 버그) 가려지는 일이 없다.
    // 읽을 수 없는 스프라이트면 false를 반환해 기존(정사각형 fit-width) 방식을 쓴다.
    bool ApplyContentFitIcon(RectTransform icon, Vector2 box, float angle)
    {
        Sprite sp = _iconImage.sprite;
        if (sp == null || box.x <= 1f || box.y <= 1f) return false;
        if (!SpriteContentBounds.TryGet(sp, out Rect nb)) return false;

        float cw = nb.width * sp.rect.width;
        float ch = nb.height * sp.rect.height;
        if (cw < 1f || ch < 1f) return false;

        float s = Mathf.Min(box.x / cw, box.y / ch);
        Vector2 full = new Vector2(sp.rect.width * s, sp.rect.height * s);
        Vector2 off = new Vector2((0.5f - nb.center.x) * full.x, (0.5f - nb.center.y) * full.y);

        icon.anchorMin = icon.anchorMax = icon.pivot = new Vector2(0.5f, 0.5f);
        icon.sizeDelta = full;
        icon.localEulerAngles = new Vector3(0f, 0f, angle);
        icon.localScale = Vector3.one;
        icon.anchoredPosition = angle == 0f ? off : new Vector2(-off.y, off.x);
        return true;
    }

    Canvas _canvas;
    RectTransform _rt;
    Vector2 _grabOffset;                       // 잡은 지점 - 아이템 좌상단 (스크린 px)
    readonly Vector3[] _corners = new Vector3[4];

    // 드래그 중 아이템 좌상단 모서리의 스크린 좌표 (드롭 칸 계산용)
    public Vector2 DragTopLeftScreen { get; private set; }
    Transform _originalParent;
    int _originalSiblingIndex;
    // 원위치 복귀용 스냅샷 (앵커/피벗/크기/위치/회전). 부모만 되돌리면 드롭한 화면 위치에 그대로 남는다.
    Vector2 _origAnchorMin, _origAnchorMax, _origPivot, _origAnchoredPos, _origSize;
    bool _origRotated;
    CanvasGroup _dragGroup;   // 드래그 중 레이캐스트 차단 해제용 (자기 자신이 드롭 대상을 가로채는 것 방지)

    UI_GridContainer _hoverContainer;
    Component _dropTargetHit;

    // ── Delete키 폐기 ─────────────────────────────────────────────────────
    // 현재 마우스가 올라가 있는 그리드 아이템을 전역에서 추적. Delete 키는
    // 특정 UI에 포커스가 없는 전역 입력이라 정적 참조로 "지금 호버 중인 아이템"을 기억해둔다.
    static UI_GridItem _hoveredItem;

    // ── 개별 슬롯 수색(Search) ────────────────────────────────────
    // 루팅 그리드에 배치된 아이템만 미수색 상태로 시작. 클릭 시 진행바가 차오르고
    // X 버튼으로 취소 가능. 완료 전까지는 드래그/우클릭 이동 불가.
    bool _isSearched = true;
    float _searchDuration;
    string _unsearchedLabel = "UNSEARCHED";
    Coroutine _searchRoutine;
    GameObject _unsearchedOverlay;
    Image _progressFill;
    Button _cancelButton;

    // 수색 중 표시: 회전 로딩 아이콘 + 남은 시간(m:ss)
    const float SpinnerDegreesPerSecond = 180f;
    static Sprite s_spinnerSprite;          // 코드로 만든 링 스프라이트(전 인스턴스 공유)
    TextMeshProUGUI _unsearchedLabelText;
    RectTransform _spinner;
    TextMeshProUGUI _remainingTimeText;

    // 수색 완료 시 1회 호출. LootContainer 자리표시(ContainerLootItem)가 컨테이너 개봉 후
    // 자기 자신을 제거하고 실제 내용물을 그리드에 풀어놓는 용도로 사용.
    public System.Action<UI_GridItem> OnSearchCompleted;

    public void Init(ItemData item, UI_GridContainer container)
    {
        Item = item;
        Container = container;
        _rt = GetComponent<RectTransform>();
        _canvas = GetComponentInParent<Canvas>();

        // 프리팹에서 _badge 연결을 빠뜨려도 배지가 프리팹 기본값(전부 켜짐)으로 남지 않게 한다.
        if (_badge == null) _badge = GetComponentInChildren<UI_ItemBadge>(true);

        if (_iconImage != null && _iconPaddingCaptured == false)
        {
            Vector2 d = _iconImage.rectTransform.sizeDelta;
            _iconPadding = new Vector2(Mathf.Max(0f, -d.x), Mathf.Max(0f, -d.y));
            _iconPaddingCaptured = true;
        }

        // 칸 수가 다른 아이템(리그 4x3, 무기 5x2 ...)에서 스프라이트가 찌그러지지 않게 비율 유지
        if (_iconImage != null)
        {
            _iconImage.preserveAspect = true;
            _iconImage.raycastTarget = false;   // 무기 아이콘이 칸 밖(위아래)으로 넘쳐도 이웃 칸의 클릭/드롭을 가로채지 않게 한다
        }

        if (_NameText == null) _NameText = CreateNameText();
        ApplyNameAutoSize();

        RefreshUI();
    }

    // 이름이 길면 칸에 맞게 글자 크기를 줄인다. 프리팹에 지정한 Font Size가 최대값, NameMinFontSize가 최소값.
    const float NameMinFontSize = 10f;

    void ApplyNameAutoSize()
    {
        if (_NameText == null) return;

        if (!_NameText.enableAutoSizing)
        {
            _NameText.fontSizeMax = _NameText.fontSize;
            _NameText.fontSizeMin = Mathf.Min(NameMinFontSize, _NameText.fontSize);
            _NameText.enableAutoSizing = true;
        }
        _NameText.overflowMode = TextOverflowModes.Ellipsis;   // 최소 크기로도 안 들어가면 말줄임
    }



    // 프리팹에 ItemNameText를 연결해 두지 않았을 때를 위한 대비. 프리팹 값(ItemNameText)이 있으면 그것을 쓴다.
    TextMeshProUGUI CreateNameText()
    {
        GameObject go = new GameObject("ItemNameText", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(transform, false);
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(6f, -4f);
        rt.sizeDelta = new Vector2(-30f, 32f);   // 오른쪽 24px은 우상단 보험 아이콘 자리

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (_countText != null) tmp.font = _countText.font;
        tmp.fontSize = 22f;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 12f;
        tmp.fontSizeMax = 22f;
        tmp.alignment = TextAlignmentOptions.TopLeft;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.raycastTarget = false;
        tmp.color = Color.white;

        // 배지(맨 위)보다는 아래, 아이콘/개수 텍스트보다는 위
        Transform badge = _badge != null ? _badge.transform : null;
        if (badge != null && badge.parent == transform) go.transform.SetSiblingIndex(badge.GetSiblingIndex());
        return tmp;
    }


    /// <summary>
    /// 루팅 컨테이너에서 아이템을 꺼냈을 때 호출한다. FIR 플래그/경험치를 처리하고, 이미 화면에 만들어진 같은 아이템의 UI를 다시 그려
    /// 인레이드 배지가 바로 보이게 한다. (이동 직후에 플래그를 세우는 경로가 많아서, 갱신 없이는 다음 드래그 때까지 배지가 안 보였다)
    /// </summary>
    public static void NotifyLooted(ItemData item)
    {
        Managers.Game.Stats.OnItemLooted(item);
        if (item == null) return;

        foreach (UI_GridItem gi in FindObjectsByType<UI_GridItem>())
        {
            if (gi != null && gi.Item == item) gi.RefreshUI();
        }
    }

    public void RefreshUI()
    {
        Item?.RestoreAssets();

        if (_iconImage != null)
        {
            _iconImage.sprite = Item.itemIcon;
            _iconImage.color = Item.itemIcon != null ? Color.white : Color.clear;
        }

        if (_countText != null)
        {

            if (Item is AmmoItemData ammoItem && ammoItem.itemCount > 1)
            {
                _countText.text = ammoItem.itemCount.ToString();
                _countText.enabled = true;
            }
            else if (Item is UseItemData useItem && useItem.maxUseValue > 1)
            {
                // 소모품: 남은 용량/전체 용량
                _countText.text = $"{useItem.currentValue}/{useItem.maxUseValue}";
                _countText.enabled = true;
            }
            else if (Item is MagazineItemData magItem)
            {
                _countText.text = $"{magItem.currentAmmoCount}/{magItem.capacity}";
                _countText.enabled = true;
            }
            else if (Item is WeaponItemData weaponItem && weaponItem.AttachedMag != null)
            {
                // 탄창이 꽂힌 무기: 잔탄/용량 표시
                _countText.text = $"{weaponItem.AttachedMag.currentAmmoCount}/{weaponItem.AttachedMag.capacity}";
                _countText.enabled = true;
            }

            else _countText.enabled = false;
        }

        if (_NameText != null)
            _NameText.text = string.IsNullOrEmpty(Item.itemName) ? string.Empty : Loc.Get(Item.itemName);

        if (_background != null)
            _background.color = CategoryColor(Item.itemType);

        _badge?.Refresh(Item, _isSearched, true, Container != null && Container.IsLootSource);   // 미수색 상태에선 숨김 (CompleteSearch가 RefreshUI를 다시 호출)
    }


    public void OnBeginDrag(PointerEventData e)
    {
        if (IsLocked || !_isSearched) return;

        if (_canvas == null) _canvas = GetComponentInParent<Canvas>();
        UI_GridContainer.DraggingItem = this;
        _splitMoveHeld = IsCtrlHeld() || IsShiftHeld();   // Ctrl/Shift+드래그: 개수 지정 이동

        _originalParent = transform.parent;
        _originalSiblingIndex = transform.GetSiblingIndex();
        _origAnchorMin = _rt.anchorMin; _origAnchorMax = _rt.anchorMax; _origPivot = _rt.pivot;
        _origAnchoredPos = _rt.anchoredPosition; _origSize = _rt.sizeDelta; _origRotated = IsRotated;

        // 드래그 중인 아이템이 커서 아래에서 레이캐스트를 먹으면 그리드 OnDrop/슬롯 판정이 전부 막힌다.
        if (_dragGroup == null && !TryGetComponent(out _dragGroup)) _dragGroup = gameObject.AddComponent<CanvasGroup>();
        _dragGroup.blocksRaycasts = false;

        // 잡은 지점이 아이템 좌상단에서 얼마나 떨어져 있는지 기억 (스크린 px)
        Camera cam = GetEventCamera();
        _rt.GetWorldCorners(_corners);                       // 0:좌하 1:좌상 2:우상 3:우하
        Vector2 topLeft = RectTransformUtility.WorldToScreenPoint(cam, _corners[1]);
        _grabOffset = e.position - topLeft;
        DragTopLeftScreen = topLeft;

        transform.SetParent(_canvas.transform, true);
        transform.SetAsLastSibling();

        _dragCanvas = gameObject.GetOrAddComponent<Canvas>();
        _dragCanvas.overrideSorting = true;
        _dragCanvas.sortingOrder = DragSortingOrder;
    }

    public void OnDrag(PointerEventData e)
    {
        // 드롭 직전에 Ctrl을 눌렀다 뗐다 해도 반영되도록 매 프레임 갱신
        _splitMoveHeld = IsCtrlHeld() || IsShiftHeld();

        Camera cam = GetEventCamera();
        DragTopLeftScreen = e.position - _grabOffset;

        // 잡은 지점이 커서 아래에 그대로 유지되도록, 좌상단 모서리를 목표 위치로 옮긴다.
        // 앵커/피벗과 무관하게 월드 모서리 기준으로 보정한다.
        RectTransformUtility.ScreenPointToWorldPointInRectangle(
            (RectTransform)_canvas.transform, DragTopLeftScreen, cam, out Vector3 target);
        _rt.GetWorldCorners(_corners);
        _rt.position += target - _corners[1];

        // R키: 드래그 중 회전 토글
        if (Input.GetKeyDown(KeyCode.R))
            SetRotated(!IsRotated);

        // Component (UI_GridContainer 또는 IGridDropTarget 구현체)
        _dropTargetHit = GetDropTargetUnderPointer(e);

        // 하이라이트는 UI_GridContainer일 때만
        UI_GridContainer hov = _dropTargetHit as UI_GridContainer;
        if (hov != _hoverContainer)
        {
            _hoverContainer?.ClearHighlight();
            _hoverContainer = hov;
        }

        if (_hoverContainer != null)
        {
            Vector2Int cell = _hoverContainer.WorldToCell(DragTopLeftScreen, EffectiveWidth, EffectiveHeight);
            bool ok = _hoverContainer.CanPlace(EffectiveWidth, EffectiveHeight,
                                               cell.x, cell.y, this, Item)
                   || _hoverContainer.CanSwap(this, cell)
                   || _hoverContainer.CanDropOnItemAt(this, cell);   // 스택 병합/탄창 장전 등 아이템 위 드롭

            _hoverContainer.ShowHighlight(cell.x, cell.y,
                                          EffectiveWidth, EffectiveHeight, ok);
            SetDragTint(ok);
        }
        else
        {
            SetDragTint(null);
        }
    }

    // 드래그 중인 아이템 자체를 틴트한다. (바닥 셀 하이라이트는 드래그 아이템/배치된 아이템에 가려짐)
    // ok: true=초록, false=빨강, null=원복
    void SetDragTint(bool? ok)
    {
        if (Item == null) return;
        Color tint = ok == null ? Color.white
                   : ok.Value ? new Color(0.6f, 1f, 0.6f, 1f)
                              : new Color(1f, 0.35f, 0.35f, 1f);

        if (_background != null)
            _background.color = ok == null ? CategoryColor(Item.itemType) : tint;

        // 1칸 아이템은 아이콘이 배경을 완전히 덮어 틴트가 안 보인다. 아이콘 위에 반투명 오버레이를 얹는다.
        EnsureDragTintOverlay();
        _dragTintOverlay.color = ok == null ? Color.clear
                               : ok.Value ? new Color(0.2f, 0.9f, 0.2f, 0.40f)
                                          : new Color(0.95f, 0.15f, 0.15f, 0.55f);
        if (ok != null) _dragTintOverlay.transform.SetAsLastSibling();
    }

    void EnsureDragTintOverlay()
    {
        if (_dragTintOverlay != null) return;

        GameObject go = new GameObject("DragTintOverlay", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(transform, false);
        RectTransform rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        _dragTintOverlay = go.GetComponent<Image>();
        _dragTintOverlay.raycastTarget = false;
        _dragTintOverlay.color = Color.clear;
    }

    public void OnEndDrag(PointerEventData e)
    {
        if (_dragCanvas != null)
        {
            Destroy(_dragCanvas);
            _dragCanvas = null;
        }
        SetDragTint(null);

        if (_dragGroup != null)
        {
            _dragGroup.blocksRaycasts = true;
        }

        _hoverContainer?.ClearHighlight();
        _hoverContainer = null;

        // OnDrop(그리드 배치)이 성공했으면 DraggingItem이 null이고 이 오브젝트는 이미 제거됨.
        if (UI_GridContainer.DraggingItem != this)
        {
            _dropTargetHit = null;
            return;
        }

        // 슬롯/탄창/스택 병합 등 IGridDropTarget 처리
        if (_dropTargetHit is IGridDropTarget quick && quick.CanAccept(Item))
        {
            quick.OnGridItemDropped(this);

            // 대상이 이 아이템을 그리드에서 제거했다면(장착/병합 완료) 복귀할 필요 없음
            if (Container == null || !Container._placed.ContainsKey(this))
            {
                _dropTargetHit = null;
                UI_GridContainer.DraggingItem = null;
                return;
            }
        }
        else if (_fullMessage != null)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(_fullMessage, Color.yellow);
        }
        _dropTargetHit = null;
        _fullMessage = null;

        // 유효하지 않은 곳/가득 찬 대상 -> 원래 칸으로 복귀. 회전도 원래대로.
        RestoreToOrigin();
        UI_GridContainer.DraggingItem = null;
    }

    void RestoreToOrigin()
    {
        transform.SetParent(_originalParent, false);
        transform.SetSiblingIndex(_originalSiblingIndex);
        _rt.anchorMin = _origAnchorMin; _rt.anchorMax = _origAnchorMax; _rt.pivot = _origPivot;
        SetRotated(_origRotated);
        _rt.sizeDelta = _origSize;
        _rt.anchoredPosition = _origAnchoredPos;
    }

    // 이 캔버스를 그리는 카메라 (Overlay 캔버스면 null)
    Camera GetEventCamera()
    {
        Canvas c = _canvas != null ? _canvas.rootCanvas : null;
        return (c == null || c.renderMode == RenderMode.ScreenSpaceOverlay) ? null : c.worldCamera;
    }

    public void OnPointerEnter(PointerEventData e)
    {
        if (!_isSearched) return;
        // 두 번째 인자(RectTransform)는 UI_ItemTooltipPopup의 위치 기준점으로 쓰인다.
        GearPopupEvents.OnItemHover?.Invoke(Item, transform as RectTransform);
        _hoveredItem = this;
    }

    public void OnPointerExit(PointerEventData e)
    {
        GearPopupEvents.OnItemHover?.Invoke(null, null);
        if (_hoveredItem == this) _hoveredItem = null;
    }

    void Update()
    {
        // 잠긴 슬롯/미수색 아이템/퀘스트 아이템은 컨텍스트 메뉴와 동일하게 폐기 대상에서 제외.
        if (_hoveredItem != this || IsLocked || !_isSearched) return;
        if (!Input.GetKeyDown(KeyCode.Delete)) return;

        RequestDiscard();
    }

    // ── Delete키 폐기 ─────────────────────────────────────────────────────
    void RequestDiscard()
    {
        // 보안 컨테이너는 월드에 버릴 수 없다 (ItemObject 없음 → 큐브 생성 및 유실 방지)
        if (Item is ArmorItemData sc && sc.armorType == Define.ArmorType.SecureContainer)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("보안 컨테이너는 버릴 수 없습니다.", Color.yellow);
            return;
        }

        if (Item.isQuestItem)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("퀘스트 아이템은 버릴 수 없습니다.", Color.yellow);
            return;
        }

        // 스택형 아이템(2개 이상)은 몇 개를 버릴지 먼저 물어본다 (컨텍스트 메뉴 버리기와 동일 규칙).
        if (Item.itemCount > 1)
        {
            UI_NumberCheckPopup numberPopup = Managers.UI.ShowPopupUI<UI_NumberCheckPopup>();
            numberPopup?.SetInfo(this, ExecuteDiscard, allowFullStack: true);
            return;
        }

        ExecuteDiscard(Item.itemCount);
    }

    // Delete키: 플레이어가 바라보는 위치에 월드 아이템으로 버린다. (단, 탄약은 월드에 생성하지 않고 삭제만 한다.)
    void ExecuteDiscard(int discardCount)
    {
        bool dropAll = discardCount >= Item.itemCount;
        bool deleteOnly = Item is AmmoItemData; // 탄약은 월드 오브젝트 없이 삭제 처리

        // 스택 일부만 버리면 복제본을 월드에 생성
        ItemData dropped = dropAll ? Item : Item.ItemClone();
        if (dropped == null) return;
        if (!dropAll) dropped.itemCount = discardCount;

        // 월드 생성이 성공했을 때만 인벤토리에서 차감 (실패 시 아이템 유실 방지)
        if (!deleteOnly && !DroppedItem.Spawn(dropped))
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("이곳에는 버릴 수 없습니다.", Color.yellow);
            return;
        }

        if (dropAll)
        {
            if (_hoveredItem == this) _hoveredItem = null;
            Managers.Game.RemoveInvenItem(Item);
            Container.RemoveItem(this);
        }
        else
        {
            Item.itemCount -= discardCount;
            RefreshUI();
        }

        string droppedName = Loc.Get(dropped.itemName);
        string message = deleteOnly
            ? Loc.Format("{0} {1}개를 삭제했습니다.", droppedName, discardCount)
            : Loc.Format("{0} {1}개를 버렸습니다.", droppedName, discardCount);
        Managers.UI.MakeSubItem<UI_Guide>().SetInfo(message, Color.white);
    }

    public void OnPointerClick(PointerEventData e)
    {
        // 잠긴 아이템(컨테이너 자체를 나타내는 장식용 슬롯 등)은 상호작용 메뉴를 열지 않음
        if (IsLocked) return;

        // 마우스 가운데 버튼: 아이템 검사(Examine) - 타르코프와 동일
        if (e.button == PointerEventData.InputButton.Middle)
        {
            if (!_isSearched) return;
            Managers.UI.ShowPopupUI<UI_ItemDetailPopup>()?.Open(Item);
            return;
        }

        if (e.button == PointerEventData.InputButton.Left)
        {
            // 미수색 상태에서 좌클릭 → 수색 시작 (이미 진행 중이면 무시, 취소는 X 버튼으로만)
            if (!_isSearched)
            {
                StartSearch();
                return;
            }

            // Ctrl+좌클릭: 빠른 이동 (타르코프). 스태시 씬: 스태시 <-> 소지 그리드, 레이드: 기존 우클릭 경로
            if (IsCtrlHeld() && !Input.GetKey(KeyCode.LeftShift))
            {
                GearPopupEvents.OnItemQuickMove?.Invoke(Item, Container);
                return;
            }

            // Ctrl+Shift+좌클릭: 무기에 꽂힌 탄창 분리
            if (IsCtrlHeld() && Item is WeaponItemData magWeapon && magWeapon.SupportsMagazine)
            {
                WeaponMagazineService.TryDetach(magWeapon, Container, this);
                return;
            }

            // Alt+좌클릭: 장비 빠른 장착 (컨텍스트 메뉴 '착용하기'와 동일 경로)
            if (Input.GetKey(KeyCode.LeftAlt) && Item is EquipmentData && UI_InvenPopup.Instance.IsNull() == false)
            {
                UI_InvenPopup.Instance.EquipItem(Item, Container, this);
                return;
            }

            // Shift+좌클릭: 스택 분리 (2개 이상 쌓여있을 때만)
            if (Input.GetKey(KeyCode.LeftShift) && Item.itemCount > 1)
            {
                OpenSplitPopup();
                return;
            }

            // 더블클릭: 기본 동작 (컨테이너 창 열기 / 장착 / 소모품 사용). 일반 좌클릭은 아무 동작 없음 (타르코프)
            if (e.clickCount >= 2) DoubleClickAction();
            return;
        }

        // 우클릭: 아이템 컨텍스트 메뉴 (상세정보/재장전/착용/수리/보험/검색/버리기). 빠른 이동은 Ctrl+좌클릭
        if (e.button == PointerEventData.InputButton.Right)
        {
            if (!_isSearched) return;   // 수색 전엔 메뉴 없음
            UI_ItemContextMenu.OpenFor(new UI_ItemContextMenu.ItemContextInfo
            {
                item = Item,
                container = Container,
                gridItem = this,
            }, e.position);
        }
    }

    void DoubleClickAction()
    {
        if (Item == null) return;

        if (Item is ArmorItemData bag && bag.TryGetContainerSize(out _, out _))
        {
            UI_ContainerWindow.Open(bag, Input.mousePosition);
            return;
        }

        UI_InvenPopup inven = UI_InvenPopup.Instance;
        if (inven.IsNull()) return;

        if (Item is UseItemData use) { inven.TryUseItem(use, Container); return; }
        if (Item is EquipmentData) inven.EquipItem(Item, Container, this);
    }

    // ── 스택 분리(Split) ────────────────────────────────────────────────────
    void OpenSplitPopup()
    {
        UI_NumberCheckPopup popup = Managers.UI.ShowPopupUI<UI_NumberCheckPopup>();
        popup?.SetInfo(this, OnSplitConfirmed);
    }

    // splitCount만큼 원본 스택에서 떼어내 같은 컨테이너의 빈 자리에 새 스택으로 배치.
    // 공간이 없으면 아무것도 바뀌지 않는다(원자성 보장).
    void OnSplitConfirmed(int splitCount)
    {
        if (splitCount <= 0 || splitCount >= Item.itemCount) return;

        ItemData clone = Item.ItemClone();
        clone.itemCount = splitCount;

        if (!Container.TryAdd(clone))
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("공간이 부족합니다!", Color.yellow);
            return;
        }

        Item.itemCount -= splitCount;
        RefreshUI();
    }

    // ── 수색(Search) 시스템 ──────────────────────────────────────────────────
    // 루팅 그리드에 아이템이 배치된 직후 UI_InvenPopup이 호출. duration초 동안
    // 클릭 상태를 유지할 필요 없이, 한 번 클릭하면 자동으로 진행되고 X로만 취소된다.
    public void SetUnsearched(float duration, string label = "UNSEARCHED")
    {
        _isSearched = false;
        _searchDuration = Mathf.Max(0.1f, duration);
        _unsearchedLabel = label;
        BuildUnsearchedOverlay();
    }

    /// <summary>
    /// 미수색 아이템을 덮는 오버레이와 진행 표시, 취소 버튼을 구성한다.
    /// </summary>
    void BuildUnsearchedOverlay()
    {
        _unsearchedOverlay = new GameObject("UnsearchedOverlay", typeof(RectTransform));
        RectTransform overlayRect = _unsearchedOverlay.GetComponent<RectTransform>();
        overlayRect.SetParent(transform, false);
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;

        Image background = _unsearchedOverlay.AddComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.75f);
        background.raycastTarget = false; // 클릭은 부모(UI_GridItem)의 OnPointerClick이 받는다

        CreateUnsearchedLabel();
        CreateSearchProgressFill();
        CreateSearchCancelButton();
        CreateSearchStatusIndicators();

        if (_iconImage != null) _iconImage.color = Color.clear;
        if (_countText != null) _countText.enabled = false;
    }

    /// <summary>
    /// 오버레이 전체를 채우는 미수색 안내 문구를 생성한다.
    /// </summary>
    void CreateUnsearchedLabel()
    {
        TextMeshProUGUI label = CreateText(_unsearchedLabel, 10, _unsearchedOverlay.transform);
        _unsearchedLabelText = label;
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = Vector2.zero;
        label.rectTransform.offsetMax = Vector2.zero;
    }

    /// <summary>
    /// 오버레이 하단에 검색 진행률 표시 이미지를 생성한다.
    /// </summary>
    void CreateSearchProgressFill()
    {
        GameObject fillGo = new GameObject("SearchFill", typeof(RectTransform), typeof(Image));
        fillGo.transform.SetParent(_unsearchedOverlay.transform, false);
        RectTransform fillRect = fillGo.GetComponent<RectTransform>();
        fillRect.anchorMin = new Vector2(0f, 0f);
        fillRect.anchorMax = new Vector2(1f, 0.15f);
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;

        _progressFill = fillGo.GetComponent<Image>();
        _progressFill.color = Color.white;
        _progressFill.type = Image.Type.Filled;
        _progressFill.fillMethod = Image.FillMethod.Horizontal;
        _progressFill.fillAmount = 0f;
        _progressFill.raycastTarget = false;
    }

    /// <summary>
    /// 수색 중에만 보이는 취소 버튼을 생성하고 취소 동작을 연결한다.
    /// </summary>
    void CreateSearchCancelButton()
    {
        GameObject buttonObject = new GameObject("CancelBtn", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(_unsearchedOverlay.transform, false);
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = new Vector2(1f, 1f);
        buttonRect.anchorMax = new Vector2(1f, 1f);
        buttonRect.sizeDelta = new Vector2(16f, 16f);
        buttonRect.anchoredPosition = new Vector2(-2f, -2f);
        buttonObject.GetComponent<Image>().color = new Color(0.6f, 0.1f, 0.1f, 0.9f);

        _cancelButton = buttonObject.GetComponent<Button>();
        _cancelButton.onClick.AddListener(CancelSearch);

        TextMeshProUGUI label = CreateText("X", 10, buttonObject.transform);
        label.raycastTarget = false;
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = Vector2.zero;
        label.rectTransform.offsetMax = Vector2.zero;

        buttonObject.SetActive(false); // 수색 시작 전엔 취소 버튼 숨김
    }

    /// <summary>
    /// 수색 중에만 보이는 회전 로딩 아이콘과 남은 시간(m:ss) 텍스트를 생성한다.
    /// </summary>
    void CreateSearchStatusIndicators()
    {
        GameObject spinnerGo = new GameObject("Spinner", typeof(RectTransform), typeof(Image));
        spinnerGo.transform.SetParent(_unsearchedOverlay.transform, false);
        _spinner = spinnerGo.GetComponent<RectTransform>();
        _spinner.anchorMin = _spinner.anchorMax = new Vector2(0.5f, 0.62f);
        _spinner.pivot = new Vector2(0.5f, 0.5f);
        _spinner.sizeDelta = new Vector2(22f, 22f);
        _spinner.anchoredPosition = Vector2.zero;

        Image spinnerImage = spinnerGo.GetComponent<Image>();
        spinnerImage.sprite = GetSpinnerSprite();
        spinnerImage.type = Image.Type.Filled;
        spinnerImage.fillMethod = Image.FillMethod.Radial360;
        spinnerImage.fillAmount = 0.75f;           // 비어 있는 구간이 있어야 회전이 눈에 보인다
        spinnerImage.color = Color.white;
        spinnerImage.raycastTarget = false;

        GameObject timeGo = new GameObject("RemainingTime", typeof(RectTransform), typeof(TextMeshProUGUI));
        timeGo.transform.SetParent(_unsearchedOverlay.transform, false);
        RectTransform timeRect = timeGo.GetComponent<RectTransform>();
        timeRect.anchorMin = new Vector2(0f, 0.15f);
        timeRect.anchorMax = new Vector2(1f, 0.45f);
        timeRect.offsetMin = Vector2.zero;
        timeRect.offsetMax = Vector2.zero;

        _remainingTimeText = timeGo.GetComponent<TextMeshProUGUI>();
        _remainingTimeText.font = GetUIFont();   // 지정하지 않으면 TMP 기본 폰트가 붙는다
        _remainingTimeText.alignment = TextAlignmentOptions.Center;
        _remainingTimeText.color = Color.white;
        _remainingTimeText.enableAutoSizing = true;
        _remainingTimeText.fontSizeMin = 6f;
        _remainingTimeText.fontSizeMax = 18f;
        _remainingTimeText.textWrappingMode = TextWrappingModes.NoWrap;
        _remainingTimeText.raycastTarget = false;

        SetSearchingVisual(false);  // 수색 시작 전에는 숨김
    }

    /// <summary>
    /// 수색 중에는 스피너/남은 시간을 보이고 안내 문구를 숨기며, 취소하면 반대로 되돌린다.
    /// </summary>
    void SetSearchingVisual(bool searching)
    {
        if (_unsearchedLabelText != null) _unsearchedLabelText.gameObject.SetActive(!searching);

        if (_spinner != null)
        {
            _spinner.gameObject.SetActive(searching);
            _spinner.localRotation = Quaternion.identity;
        }

        if (_remainingTimeText != null) _remainingTimeText.gameObject.SetActive(searching);
    }

    /// <summary> 남은 시간을 m:ss 형식으로 표시한다. (올림 처리: 0.3초 남아도 0:01) </summary>
    void UpdateRemainingTime(float remainingSeconds)
    {
        if (_remainingTimeText == null) return;

        int total = Mathf.CeilToInt(Mathf.Max(0f, remainingSeconds));
        _remainingTimeText.text = $"{total / 60}:{total % 60:00}";
    }

    // 스프라이트 에셋 없이 쓰기 위해 링 모양을 코드로 한 번만 만든다.
    static Sprite GetSpinnerSprite()
    {
        if (s_spinnerSprite != null) return s_spinnerSprite;

        const int size = 64;
        const float outer = 30f;
        const float inner = 22f;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center);
                // 바깥/안쪽 경계 1px를 부드럽게 처리
                float a = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - inner + 0.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();

        s_spinnerSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return s_spinnerSprite;
    }

    // 프로젝트 공용 폰트(SCDream6 SDF). Resources 폴더 기준 경로, 확장자(.asset) 제외.
    // 폰트를 Art/Fonts 바로 아래로 옮겼든, S-Core_Dream_OTF 하위 폴더에 두었든 찾도록 순서대로 시도한다.
    static readonly string[] UIFontPaths =
    {
        "Art/Fonts/SCDream6 SDF",
        "Art/Fonts/S-Core_Dream_OTF/SCDream6 SDF",
    };
    static TMP_FontAsset s_uiFont;

    static TMP_FontAsset GetUIFont()
    {
        if (s_uiFont != null) return s_uiFont;

        foreach (string path in UIFontPaths)
        {
            s_uiFont = Resources.Load<TMP_FontAsset>(path);
            if (s_uiFont != null) return s_uiFont;
        }

        Debug.LogWarning("[UI_GridItem] SCDream6 SDF를 Resources/Art/Fonts 아래에서 찾지 못했습니다.");
        return null;
    }

    // 레거시 Text(LegacyRuntime.ttf)는 한글 글리프가 없어 □로 나오므로 TMP + SCDream6 SDF를 사용한다.
    TextMeshProUGUI CreateText(string content, int size, Transform parent)
    {
        GameObject go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);

        TextMeshProUGUI t = go.GetComponent<TextMeshProUGUI>();
        TMP_FontAsset font = GetUIFont();
        if (font != null) t.font = font;
        t.text = content;
        t.fontSize = size;
        t.enableAutoSizing = true;          // 좁은 칸(그리드 1칸)에서 글자가 넘치지 않게 축소
        t.fontSizeMin = 4f;
        t.fontSizeMax = size;
        t.alignment = TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;            // 클릭은 부모(UI_GridItem)가 받는다
        return t;
    }

    void StartSearch()
    {
        if (_searchRoutine != null) return;
        _cancelButton.gameObject.SetActive(true);
        SetSearchingVisual(true);
        UpdateRemainingTime(_searchDuration);
        _searchRoutine = StartCoroutine(SearchRoutine());
    }

    IEnumerator SearchRoutine()
    {
        float t = 0f;
        while (t < _searchDuration)
        {
            t += Time.deltaTime;
            _progressFill.fillAmount = t / _searchDuration;

            if (_spinner != null)
                _spinner.Rotate(0f, 0f, -SpinnerDegreesPerSecond * Time.deltaTime);
            UpdateRemainingTime(_searchDuration - t);

            yield return null;
        }
        CompleteSearch();
    }

    void CancelSearch()
    {
        if (_searchRoutine != null)
        {
            StopCoroutine(_searchRoutine);
            _searchRoutine = null;
        }
        _progressFill.fillAmount = 0f;
        _cancelButton.gameObject.SetActive(false);
        SetSearchingVisual(false);
    }

    void CompleteSearch()
    {
        _isSearched = true;
        _searchRoutine = null;

        if (_unsearchedOverlay != null) Destroy(_unsearchedOverlay);
        _unsearchedOverlay = null;
        _unsearchedLabelText = null;
        _spinner = null;
        _remainingTimeText = null;

        RefreshUI();

        OnSearchCompleted?.Invoke(this);
    }


    // 반환 타입은 Component 하나로 통일 (UI_GridContainer[] 아님, 배열 아님)
    string _fullMessage;

    Component GetDropTargetUnderPointer(PointerEventData e)
    {
        _fullMessage = null;
        var results = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(e, results);
        foreach (var r in results)
        {
            if (r.gameObject == gameObject || r.gameObject.transform.IsChildOf(transform)) continue;
            var quick = r.gameObject.GetComponentInParent<IGridDropTarget>();
            if (quick != null && quick.CanAccept(Item)) return quick as Component;

            // 방탄 리그 <-> 방탄복 동시 장착 불가: 드롭 시 이유를 안내한다.
            if (quick is UI_ArmorSlot armorSlot && Item is ArmorItemData dragArmor
                && armorSlot.armorType == dragArmor.armorType && ArmorEquipRules.HasConflict(dragArmor))
                _fullMessage = Loc.Get(ArmorEquipRules.ConflictMessage);

            // 같은 구경의 탄창/리볼버가 이미 가득 찬 경우: 드롭 시 안내 문구를 띄우기 위해 기억
            if (quick is UI_GridItem target && Item is AmmoItemData ammoItem)
            {
                if (target.Item is MagazineItemData m && m.caliber == ammoItem.caliber && m.IsFull)
                    _fullMessage = "탄창이 가득 찼습니다.";
                else if (target.Item is WeaponItemData w && w.IsRevolver && w.caliber == ammoItem.caliber && w.IsCylinderFull)
                    _fullMessage = "실린더가 가득 찼습니다.";
            }

            var cont = r.gameObject.GetComponentInParent<UI_GridContainer>();
            if (cont != null) return cont;

            // 드롭 대상이 아닌 UI(위에 열린 팝업의 Background 등)가 먼저 맞았다면 그 아래는 가려진 것이다.
            // 계속 내려가면 아래 깔린 팝업의 그리드가 타겟이 되므로 여기서 멈춘다.
            if (quick == null) break;
        }
        return null;
    }


    static Color CategoryColor(Define.ItemType type) => type switch
    {
        Define.ItemType.Ammo => new Color(0.75f, 0.65f, 0.10f, 0.45f),   // 탄약: 노랑
        Define.ItemType.Weapon => new Color(0.08f, 0.08f, 0.08f, 0.55f),   // 무기: 검정
        Define.ItemType.Armor => new Color(0.15f, 0.30f, 0.55f, 0.45f),   // 방어구: 파랑
        Define.ItemType.Use => new Color(0.40f, 0.28f, 0.15f, 0.45f),   // 소모품(의료/전술): 갈색
        Define.ItemType.Magazine => new Color(0.20f, 0.20f, 0.20f, 0.50f),   // 탄창: 무기(검정)보다 밝은 회흑색
        _ => new Color(0.35f, 0.55f, 0.60f, 0.35f),                    // 미분류/잡화: 하늘색 계열
    };

    // 탄창 위에 탄약을 드롭 -> 장전 / 동일 아이템끼리 드롭 -> 스택 병합
    public bool CanAccept(ItemData item)
    {
        // 조끼/배낭/파우치 아이템 위에 드롭 -> 그 안의 빈 칸에 넣는다. (맞교환보다 우선)
        if (Item is ArmorItemData bag && item != Item && bag.HasContainer && bag.CanReceive(item))
            return true;

        if (Item is MagazineItemData mag && item is AmmoItemData ammo)
            return ammo.caliber == mag.caliber && !mag.IsFull;

        // 리볼버(탈착 탄창 없음) 위에 탄약 드롭 -> 실린더 장전
        if (Item is WeaponItemData rv && rv.IsRevolver && item is AmmoItemData rAmmo)
            return rAmmo.caliber == rv.caliber && !rv.IsCylinderFull && rv.CanLoadCylinder(rAmmo);

        // 탄창을 무기(그리드 위) 위에 드롭 -> 탄창 장착 (이미 꽂힌 탄창이 있으면 교체)
        if (Item is WeaponItemData wpn && item is MagazineItemData dropMag)
            return wpn.CanAttachMag(dropMag);

        // 스택형 아이템(itemMaxCount > 1)끼리 같은 id면 병합 가능. 자기 자신 제외.
        if (item != Item && Item.id == item.id && Item.itemMaxCount > 1 && Item.itemCount < Item.itemMaxCount
            && CanStackTogether(Item, item))
            return true;

        return false;
    }

    // 용량이 서로 다른 소모품(반쯤 쓴 MFAK 등)을 합치면 남은 용량 정보가 사라지므로 병합을 막는다.
    public static bool CanStackTogether(ItemData a, ItemData b)
    {
        if (a is UseItemData ua && b is UseItemData ub)
            return ua.maxUseValue <= 1 || ua.currentValue == ub.currentValue;

        return true;
    }

    public void OnGridItemDropped(UI_GridItem droppedGridItem)
    {
        if (Item is ArmorItemData targetBag && droppedGridItem.Item != Item
            && targetBag.HasContainer && targetBag.CanReceive(droppedGridItem.Item))
        {
            StoreDroppedIntoBag(targetBag, droppedGridItem);
            return;
        }

        if (Item is MagazineItemData mag && droppedGridItem.Item is AmmoItemData ammo)
        {
            int loaded = mag.LoadAmmo(ammo, ammo.itemCount); // 갖고 있는 만큼 최대한 채움
            if (loaded <= 0) return;

            ammo.itemCount -= loaded;
            RefreshUI(); // 탄창 쪽 표시 갱신 (잔탄수 등)

            if (ammo.itemCount <= 0)
                droppedGridItem.Container.RemoveItem(droppedGridItem); // 탄약 스택 완전히 소모되면 제거
            else
                droppedGridItem.RefreshUI(); // 남은 탄약 개수만 갱신
            return;
        }
        if (Item is WeaponItemData targetWeapon && droppedGridItem.Item is MagazineItemData)
        {
            WeaponMagazineService.TryAttach(targetWeapon, droppedGridItem, this);
            return;
        }


        if (Item is WeaponItemData revolver && droppedGridItem.Item is AmmoItemData rammo && revolver.IsRevolver)
        {
            int loaded = revolver.LoadCylinder(rammo, rammo.itemCount);
            if (loaded <= 0) return;

            rammo.itemCount -= loaded;
            if (rammo.itemCount <= 0)
                droppedGridItem.Container.RemoveItem(droppedGridItem);
            else
                droppedGridItem.RefreshUI();
            return;
        }

        // 동일 아이템 스택 병합
        if (Item.id == droppedGridItem.Item.id && Item.itemMaxCount > 1 && CanStackTogether(Item, droppedGridItem.Item))
        {
            int space = Item.itemMaxCount - Item.itemCount;
            if (space <= 0) return;

            int movable = Mathf.Min(space, droppedGridItem.Item.itemCount);

            // Ctrl+드래그: 옮길 개수를 먼저 묻는다. 드래그한 아이템은 OnEndDrag에서 원위치로 복귀하고,
            // 병합은 팝업 확인 시점에 실행된다. (옮길 수 있는 개수가 1개뿐이면 물어볼 필요가 없다)
            if (droppedGridItem.IsSplitMoveRequested && movable > 1)
            {
                UI_NumberCheckPopup popup = Managers.UI.ShowPopupUI<UI_NumberCheckPopup>();
                popup?.SetInfo(movable, count => MergeStackFrom(droppedGridItem, count));
                return;
            }

            MergeStackFrom(droppedGridItem, movable);
        }
    }

    /// <summary>
    /// 드래그한 아이템을 이 가방/리그 안으로 옮긴다.
    /// 창이 열려 있으면 창의 격자에 바로 놓고(창이 contents를 동기화), 닫혀 있으면 contents에 직접 기록한다.
    /// </summary>
    void StoreDroppedIntoBag(ArmorItemData bag, UI_GridItem dropped)
    {
        UI_GridContainer source = dropped.Container;
        ItemData moving = dropped.Item;
        if (source == null || moving == null) return;

        // 컨테이너 간 이동(MoveWholeItem)과 같은 순서: 원본 제거 -> 대상 추가. 실패하면 원위치로 롤백.
        dropped.RestoreRotationForRemoval();
        Vector2Int origin = source._placed.TryGetValue(dropped, out Vector2Int p) ? p : Vector2Int.zero;
        bool originRotated = dropped.IsRotated;
        bool fromLoot = source.IsLootSource;

        source.RemoveItem(dropped);

        bool stored = UI_ContainerWindow.TryGetOpenGrid(bag, out UI_GridContainer windowGrid)
            ? windowGrid.TryAdd(moving)
            : bag.StoreInContents(moving);

        if (!stored)
        {
            source.AddItem(moving, origin.x, origin.y, originRotated);   // 롤백
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(Loc.Get("공간이 없습니다."), Color.red);
            return;
        }

        if (fromLoot) NotifyLooted(moving);
        Managers.Game.Inventory?.MarkWeightDirty();
        UI_InvenPopup.Instance?.SaveInventory();
    }

    /// <summary>
    /// source 스택에서 requestedCount개를 이 스택으로 옮긴다.
    /// 팝업 확인 사이에 아이템이 사라지거나 바뀌었을 수 있어 실행 시점에 다시 검증한다.
    /// </summary>
    void MergeStackFrom(UI_GridItem source, int requestedCount)
    {
        if (this == null || source == null) return;
        if (Container == null || !Container._placed.ContainsKey(this)) return;
        if (source.Container == null || !source.Container._placed.ContainsKey(source)) return;
        if (Item.id != source.Item.id || !CanStackTogether(Item, source.Item)) return;

        int moved = Mathf.Min(requestedCount, Item.itemMaxCount - Item.itemCount, source.Item.itemCount);
        if (moved <= 0) return;

        Item.itemCount += moved;
        source.Item.itemCount -= moved;
        RefreshUI();

        if (source.Item.itemCount <= 0)
            source.Container.RemoveItem(source); // 원본 스택 전부 옮겨졌으면 제거
        else
            source.RefreshUI(); // 남은 만큼만 갱신

        // 병합은 추가/제거 이벤트가 없어 무게 캐시가 갱신되지 않으므로 직접 무효화한다.
        Managers.Game.Inventory?.MarkWeightDirty();
    }
}

public static class GearPopupEvents
{
    // [변경] 두 번째 인자로 호버된 아이템의 RectTransform을 추가.
    // UI_ItemTooltipPopup의 위치 기준점(= UI_ItemSlot이 넘기는 icon.transform과 동일한 역할)으로 사용된다.
    public static System.Action<ItemData, RectTransform> OnItemHover;
    public static System.Action<ItemData, UI_GridContainer> OnItemRightClick;
    public static System.Action<ItemData, UI_GridContainer> OnItemQuickMove;   // Ctrl+좌클릭 빠른 이동
    public static System.Action<ItemData> OnEquipRequested;
}