using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/*
 * File : UI_ContainerWindow.cs
 *  Desc : 조끼/배낭/파우치 더블클릭 시 열리는 별도 창
 *          - 프리팹 없이 코드로 구성한다. 
 *          내부 격자는 기존 Prefabs/UI/SubItem/UI_GridContainer 프리팹을 재사용.
 *          - 내용물은 ArmorItemData.contents에 실시간으로 기록되므로 창을 닫거나 저장해도 유지된다.
 *          - 장착하면(CloseFor) 창이 닫히고, 내용물은 인벤토리 그리드로 펼쳐진다.
 */
public class UI_ContainerWindow : MonoBehaviour, IPointerDownHandler
{
    static readonly Dictionary<ArmorItemData, UI_ContainerWindow> _open = new Dictionary<ArmorItemData, UI_ContainerWindow>();
    static Canvas _rootCanvas;

    ArmorItemData _bag;
    UI_GridContainer _grid;
    RectTransform _panel;
    bool _loading;

    // 인벤토리 팝업이 3840x2160 기준 + 셀 128px이라, 창도 같은 기준으로 키운다.
    const float Padding = 20f, HeaderHeight = 84f, TitleFontSize = 33f, MinWidth = 560f;
    const float DefaultCellSize = 128f, DefaultCellSpacing = 2f;

    // ── 외부 API ──────────────────────────────────────────────────────────────
    public static void Open(ArmorItemData bag, Vector2 screenPos)
    {
        if (bag == null || !bag.TryGetContainerSize(out int cols, out int rows)) return;

        if (_open.TryGetValue(bag, out UI_ContainerWindow existing) && existing != null)
        {
            existing.transform.SetAsLastSibling();   // 이미 열려 있으면 맨 앞으로
            return;
        }

        EnsureRoot();

        GameObject go = new GameObject($"ContainerWindow_{bag.itemName}", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(_rootCanvas.transform, false);

        UI_ContainerWindow win = go.AddComponent<UI_ContainerWindow>();
        _open[bag] = win;
        win.Build(bag, cols, rows, screenPos);
    }

    /// <summary>이 가방의 창이 열려 있으면 그 안의 격자를 돌려준다. (가방 아이콘에 드롭할 때 창에도 바로 반영하기 위함)</summary>
    public static bool TryGetOpenGrid(ArmorItemData bag, out UI_GridContainer grid)
    {
        grid = null;
        if (bag == null || !_open.TryGetValue(bag, out UI_ContainerWindow w) || w == null) return false;
        grid = w._grid;
        return grid != null;
    }

    public static void CloseFor(ArmorItemData bag)
    {
        if (bag != null && _open.TryGetValue(bag, out UI_ContainerWindow w) && w != null) w.Close();
    }

    /// <summary>가장 위에 있는(마지막으로 클릭/열린) 창 하나만 닫는다. ESC용. 닫을 창이 없으면 false.</summary>
    public static bool CloseTop()
    {
        UI_ContainerWindow top = null;
        int topIndex = -1;

        foreach (UI_ContainerWindow w in _open.Values)
        {
            if (w == null) continue;
            int index = w.transform.GetSiblingIndex();   // 클릭하면 SetAsLastSibling이라 가장 큰 값이 맨 위 창
            if (index > topIndex) { topIndex = index; top = w; }
        }

        if (top == null) return false;
        top.Close();
        return true;
    }

    public static void CloseAll()
    {
        foreach (UI_ContainerWindow w in new List<UI_ContainerWindow>(_open.Values))
            if (w != null) w.Close();
        _open.Clear();
    }

    // ── 구성 ──────────────────────────────────────────────────────────────────
    static void EnsureRoot()
    {
        if (_rootCanvas != null) return;

        GameObject root = new GameObject("@UI_ContainerWindowRoot", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        DontDestroyOnLoad(root);

        _rootCanvas = root.GetComponent<Canvas>();
        _rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _rootCanvas.overrideSorting = true;
        _rootCanvas.sortingOrder = 20000;   // 인벤토리 팝업 위, 툴팁(29000) 아래

        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(3840f, 2160f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        scaler.gameObject.AddComponent<UI_CanvasFit>();
    }

    void Build(ArmorItemData bag, int cols, int rows, Vector2 screenPos)
    {
        _bag = bag;

        // 격자(프리팹 재사용) — 크기를 알아야 창 크기가 정해지므로 먼저 만든다.
        GameObject gridGo = Managers.Resource.Instantiate("UI/SubItem/UI_GridContainer");
        _grid = gridGo.GetComponent<UI_GridContainer>();
        _grid.SetCarriedByPlayer(false);   // 무게/재장전 대상 아님 (장착 전 가방)
        _grid.SetCellSize(DefaultCellSize, DefaultCellSpacing);   // 프리팹 기본(64)이면 인벤토리 칸(128)의 절반으로 보인다
        _grid.PlaceFilter = item => ArmorItemData.ContainerContents.CanStoreInto(_bag, item);
        _grid.SetBlocks(bag.ParseLayout());   // Resize 전에 호출해야 시트의 ContainerLayout(블록)대로 그려진다. 없으면 균일 격자
        _grid.Resize(cols, rows);

        Vector2 gridSize = _grid.GetPixelSize(cols, rows);
        float w = Mathf.Max(gridSize.x + Padding * 2f, MinWidth);
        float h = gridSize.y + HeaderHeight + Padding * 2f;

        _panel = (RectTransform)transform;
        _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 0.5f);
        _panel.pivot = new Vector2(0.5f, 1f);
        _panel.sizeDelta = new Vector2(w, h);
        GetComponent<Image>().color = new Color(0.09f, 0.09f, 0.1f, 0.97f);

        BuildHeader(w);

        RectTransform grt = (RectTransform)_grid.transform;
        grt.SetParent(_panel, false);
        grt.anchorMin = grt.anchorMax = new Vector2(0f, 1f);
        grt.pivot = new Vector2(0f, 1f);
        grt.anchoredPosition = new Vector2(Padding, -(HeaderHeight + Padding));

        // 내용물 로드 (로드 중 발생하는 추가 이벤트는 동기화하지 않는다)
        _loading = true;
        List<ItemData> stored = _bag.Contents.ToList();
        foreach (ItemData item in stored) item.RestoreAssets();
        InventoryGridPersistence.PlaceAll(_grid, stored);
        _loading = false;

        UI_GridContainer.OnItemAddedGlobal += OnAdded;
        UI_GridContainer.OnItemRemovedGlobal += OnRemoved;

        PlaceAt(screenPos);
        transform.SetAsLastSibling();
    }

    void BuildHeader(float width)
    {
        GameObject header = new GameObject("Header", typeof(RectTransform), typeof(Image), typeof(WindowDragHandle));
        RectTransform hrt = (RectTransform)header.transform;
        hrt.SetParent(_panel, false);
        hrt.anchorMin = new Vector2(0f, 1f);
        hrt.anchorMax = new Vector2(1f, 1f);
        hrt.pivot = new Vector2(0.5f, 1f);
        hrt.sizeDelta = new Vector2(0f, HeaderHeight);
        hrt.anchoredPosition = Vector2.zero;
        header.GetComponent<Image>().color = new Color(0.18f, 0.18f, 0.2f, 1f);
        header.GetComponent<WindowDragHandle>().target = _panel;

        // 제목
        GameObject title = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform trt = (RectTransform)title.transform;
        trt.SetParent(hrt, false);
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(Padding, 0f); trt.offsetMax = new Vector2(-HeaderHeight, 0f);
        TextMeshProUGUI tmp = title.GetComponent<TextMeshProUGUI>();
        tmp.text = Loc.Get(_bag.itemName);
        tmp.font = Managers.Resource.Load<TMP_FontAsset>("Art/Fonts/S-Core_Dream_OTF/SCDream9 SDF");
        tmp.fontSize = TitleFontSize;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.raycastTarget = false;
        tmp.color = Color.white;

        GameObject close = new GameObject("CloseButton", typeof(RectTransform), typeof(Image), typeof(Button));
        RectTransform crt = (RectTransform)close.transform;
        crt.SetParent(hrt, false);
        crt.anchorMin = crt.anchorMax = new Vector2(1f, 0.5f);
        crt.pivot = new Vector2(1f, 0.5f);
        crt.sizeDelta = new Vector2(HeaderHeight - 16f, HeaderHeight - 16f);
        crt.anchoredPosition = new Vector2(-8f, 0f);
        close.GetComponent<Image>().color = new Color(0.55f, 0.15f, 0.15f, 1f);
        close.GetComponent<Button>().onClick.AddListener(Close);

        GameObject x = new GameObject("X", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform xrt = (RectTransform)x.transform;
        xrt.SetParent(crt, false);
        xrt.anchorMin = Vector2.zero; xrt.anchorMax = Vector2.one;
        xrt.offsetMin = xrt.offsetMax = Vector2.zero;
        TextMeshProUGUI xt = x.GetComponent<TextMeshProUGUI>();
        xt.text = "X"; xt.fontSize = TitleFontSize; xt.alignment = TextAlignmentOptions.Center; xt.raycastTarget = false;
    }

    void PlaceAt(Vector2 screenPos)
    {
        RectTransform root = (RectTransform)_rootCanvas.transform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screenPos, null, out Vector2 local))
            local = Vector2.zero;

        // 화면 밖으로 나가지 않게 보정 (root 중심 기준 좌표)
        Vector2 half = root.rect.size * 0.5f;
        Vector2 size = _panel.sizeDelta;
        local.x = Mathf.Clamp(local.x, -half.x + size.x * 0.5f, half.x - size.x * 0.5f);
        local.y = Mathf.Clamp(local.y, -half.y + size.y, half.y);
        _panel.anchoredPosition = local;
    }

    // ── 동기화: 격자 → bag.contents ────────────────────────────────────────────
    void OnAdded(ItemData item, UI_GridContainer container)
    {
        if (container == _grid) Sync();
    }

    void OnRemoved(ItemData item) => Sync();   // 제거 이벤트엔 컨테이너 정보가 없어 항상 재기록 (비용 작음)

    void Sync()
    {
        if (_loading || _bag == null || _grid == null) return;

        _bag.Contents.Clear();
        foreach (UI_GridItem gi in _grid.GetPlacedItems())
        {
            if (gi?.Item == null) continue;
            if (_grid._placed.TryGetValue(gi, out Vector2Int cell))
            {
                gi.Item.gridPlaced = true;
                gi.Item.gridCol = cell.x;
                gi.Item.gridRow = cell.y;
                gi.Item.gridRotated = gi.IsRotated;
            }
            _bag.Contents.Add(gi.Item);
        }
    }

    public void Close()
    {
        UI_GridContainer.OnItemAddedGlobal -= OnAdded;
        UI_GridContainer.OnItemRemovedGlobal -= OnRemoved;

        Sync();
        if (_bag != null) _open.Remove(_bag);
        _bag = null;   // 파괴 중 추가 이벤트 무시

        // 인벤토리가 저장 주기를 기다리지 않도록 즉시 저장 요청
        UI_InvenPopup.Instance?.SaveInventory();
        Destroy(gameObject);
    }

    void OnDestroy()
    {
        UI_GridContainer.OnItemAddedGlobal -= OnAdded;
        UI_GridContainer.OnItemRemovedGlobal -= OnRemoved;
        if (_bag != null) _open.Remove(_bag);
    }

    public void OnPointerDown(PointerEventData e) => transform.SetAsLastSibling();

    #region ── 헤더 드래그 ───────────────────────────────────────────────────────────
    class WindowDragHandle : MonoBehaviour, IDragHandler
    {
        public RectTransform target;

        public void OnDrag(PointerEventData e)
        {
            if (target == null || _rootCanvas == null) return;
            target.anchoredPosition += e.delta / _rootCanvas.scaleFactor;
        }
    }
    #endregion
}