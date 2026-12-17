using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/*
 * File: UI_GridContainer.cs
 *  Desc :그리드 기반 인벤토리 컨테이너
 *  
 *  [Memo]
 *  책임: 셀 단위 점유 상태 관리, UI 셀(빈 슬롯) 생성/갱신, UI_GridItem의 배치/제거
 *  설계 포인트: 좌표계는 RectTransform anchor(0,1)=좌상단, _occupied는 [col,row] 인덱싱
 */
public class UI_GridContainer : MonoBehaviour, IDropHandler
{
    [Header("Grid Config")]
    [SerializeField] int _cols = 10;
    [SerializeField] int _rows = 4;
    [SerializeField] float _cellSize = 64f;
    [SerializeField] float _cellSpacing = 2f;

    [Header("Prefabs")]
    [SerializeField] GameObject _cellImagePrefab;   // 빈 슬롯(비주얼) 프리팹. 로컬 좌표(anchor 0,1)로 배치됨
    [SerializeField] UI_GridItem _gridItemPrefab;   // 격자에 놓일 아이템 뷰 프리팹. Init 이후 크기/위치가 결정됨

    [Header("Anchor (조끼/배낭/파우치 자체를 그리드 (0,0) 칸에 고정 표시)")]
    // 장착된 장비(조끼/배낭/시큐어컨테이너) 아이콘이 자신의 내부 그리드
    // 좌상단 칸을 차지하는 형태를 구현하기 위한 참조. 인스펙터에서 대응하는
    // UI_ArmorSlot(예: RigGrid ↔ ArmorSlot_Vest)의 RectTransform을 직접 드래그해서 연결한다.
    // 이 슬롯은 그리드의 자식이 아니라 별도 오브젝트로 존재하며, 장착 시에만 그리드
    // 좌표계 위로 겹쳐 그려진다 (드롭 판정/컨텍스트 메뉴 등 기존 UI_ArmorSlot 로직 그대로 재사용).
    [SerializeField] RectTransform _anchorVisual;
    int _anchorW = 0;
    int _anchorH = 0;

    [Header("Drag Highlight Colors")]
    [SerializeField] Color _highlightOk = new Color(0.2f, 0.8f, 0.2f, 0.35f);
    [SerializeField] Color _highlightFail = new Color(0.8f, 0.2f, 0.2f, 0.35f);

    // 점유 맵: [col, row] 순서. true면 해당 셀이 다른 아이템에 점유되어 있음
    bool[,] _occupied;


    // 배치된 아이템들의 메타: UI_GridItem -> top-left 셀 인덱스
    // 삭제/이동 시 이 맵을 기준으로 기존 점유를 해제한다
    internal readonly Dictionary<UI_GridItem, Vector2Int> _placed = new Dictionary<UI_GridItem, Vector2Int>();


    readonly List<Image> _highlightCells = new List<Image>();


    // 시각적 셀(Image) 캐시. 하이라이트/리셋 시 직접 접근
    Image[,] _cellImages;

    public static UI_GridItem DraggingItem { get; set; }

    // 기존 구독자(InventoryService)는 무게 재계산용이라 item만 쓰지만, 시그니처 변경 시
    // 구독부도 같이 고쳤음(현재 유일한 구독자라 회귀 범위 작음).
    public static event System.Action<ItemData, UI_GridContainer> OnItemAddedGlobal;
    public static event System.Action<ItemData> OnItemRemovedGlobal;

    [SerializeField] bool IsCarriedByPlayer = false;//누가 들고있는지 
    public static readonly List<UI_GridContainer> PlayerCarriedContainers = new List<UI_GridContainer>();
    [SerializeField] bool isRiskContainer = false; // 미션 실패 시 내용물 손실 대상 (백팩에만 체크)
    public static readonly List<UI_GridContainer> RiskContainers = new List<UI_GridContainer>();
    [SerializeField] bool isSecureContainer = false; // 시큐어 컨테이너 - 사망해도 내용물이 절대 손실되지 않음 isRiskContainer와
                                                     // 동시에 켜면 안 되며, MissionManager는 이 목록을 아예 순회하지 않는다.
    public static readonly List<UI_GridContainer> SecureContainers = new List<UI_GridContainer>();
    public bool IsSecureContainer => isSecureContainer;
    public bool IsRiskContainer => isRiskContainer;
    [SerializeField] bool restrictToQuestItems = false; // 켜면 ItemData.isQuestItem == true인 것만 배치 가능
                                                        // (퀘스트 아이템 전용 인벤토리/창고 그리드용)
    public bool RestrictToQuestItems => restrictToQuestItems;
    [SerializeField] bool singleCellOnly = false; // 켜면 1x1 아이템만 배치 가능 (주머니 그리드용 - 인스펙터에서 체크)
    public bool SingleCellOnly => singleCellOnly;

    // ── 블록 레이아웃(타르코프 조끼식) ────────────────────────────────────────
    // null이면 기존처럼 1x1 칸 전체. 값이 있으면 블록 하나가 하나의 큰 칸이고,
    // 아이템은 블록 하나 안에 통째로 들어가야 한다. 블록에 속하지 않은 칸은 쓸 수 없는 빈 공간.
    List<RectInt> _blocks;
    int[,] _cellBlock;   // [col,row] -> 블록 인덱스(-1 = 없음)

    /// <summary>Resize() 직전에 호출. null/빈 목록이면 균일 격자로 되돌린다.</summary>
    public void SetBlocks(List<RectInt> blocks)
    {
        _blocks = (blocks != null && blocks.Count > 0) ? blocks : null;
    }

    [SerializeField] bool isLootSource = false; // 켜면 이 그리드에서 다른 컨테이너로 아이템이 나갈 때 FIR(Found in Raid) 플래그가 붙음
                                                // (UI_InvenPopup의 _lootGrid 전용 - 월드 컨테이너/시체 루팅 시 열리는 그 하나의 패널에만 체크)
    public bool IsLootSource => isLootSource;

    /// <summary>배치 가능 여부를 추가로 제한하는 필터 (UI_ContainerWindow가 사용). null이면 제한 없음.</summary>
    public System.Func<ItemData, bool> PlaceFilter;

    /// <summary>소지 그리드 등록 여부를 코드로 변경한다. 장착하지 않은 가방 창은 false로 두어 무게/재장전 대상에서 제외한다.</summary>
    public void SetCarriedByPlayer(bool value)
    {
        IsCarriedByPlayer = value;
        if (!value)
        {
            PlayerCarriedContainers.Remove(this);
            Managers.Game?.Inventory?.MarkWeightDirty();
        }
    }

    /// <summary>
    /// 이 그리드를 루팅 소스로 지정/해제한다. (UI_LootContainerPanel이 풀링된 패널을 재사용할 때 코드로 켠다)
    /// true면 이 그리드에서 다른 그리드로 나가는 아이템에 FIR + 최초 획득 경험치가 붙는다.
    /// </summary>
    public void SetLootSource(bool value) => isLootSource = value;

    // 퀘스트 아이템 전용 인벤토리 그리드들 (레이드용 QuestItemRaidGrid, 창고용 QuestItemStorageGrid 등).
    // HandOverItem/FindItem 퀘스트 판정은 이 목록 + Managers.Game.QuestStorageItem 딕셔너리(닫혀있는 창고분)만 본다.
    public static readonly List<UI_GridContainer> QuestItemContainers = new List<UI_GridContainer>();

    void Awake()
    {
        // Awake 시점에 그리드(비주얼+내부 상태) 구성
        BuildGrid();

        if (isRiskContainer && isSecureContainer)
            Debug.LogWarning($"[UI_GridContainer] '{name}': isRiskContainer와 isSecureContainer가 동시에 켜져 있습니다. " +
                              "시큐어 컨테이너는 절대 손실되면 안 되므로 둘 중 하나만 선택하세요.");


        // 손실/보호/퀘스트 컨테이너는 비활성(인벤토리를 닫은 풀링 상태)이어도 등록돼 있어야 한다.
        // (OnEnable/OnDisable에 두면 인벤토리를 닫은 채 사망했을 때 목록이 비어 아무것도 지워지지 않는다)
        if (isRiskContainer && !RiskContainers.Contains(this)) RiskContainers.Add(this);
        if (isSecureContainer && !SecureContainers.Contains(this)) SecureContainers.Add(this);
        if (restrictToQuestItems && !QuestItemContainers.Contains(this)) QuestItemContainers.Add(this);
    }

    void OnEnable()
    {
        // 재장전 등에서 "지금 활성인 소지 그리드"만 보도록 활성 상태에 맞춰 등록
        if (IsCarriedByPlayer)
        {
            PlayerCarriedContainers.Add(this);
            Managers.Game?.Inventory?.MarkWeightDirty();   // 활성/비활성 전환은 아이템 이벤트가 없으므로 직접 무효화
        }
    }

    void OnDisable()
    {
        PlayerCarriedContainers.Remove(this);
        Managers.Game?.Inventory?.MarkWeightDirty();
    }

    void OnDestroy()
    {
        RiskContainers.Remove(this);

        SecureContainers.Remove(this);

        QuestItemContainers.Remove(this);
    }


    /// <summary>
    /// w x h 칸을 차지하는 아이템의 화면 크기(셀 크기 + 셀 간격 반영).
    /// UI_GridItem이 회전할 때 루트 크기를 다시 맞추는 데도 쓴다.
    /// </summary>
    public float CellSize => _cellSize;
    public float CellSpacing => _cellSpacing;

    /// <summary>셀 크기를 코드로 바꾼다. Resize()/BuildGrid 전에 호출해야 반영된다. (컨테이너 창이 인벤토리와 같은 크기를 쓰기 위함)</summary>
    public void SetCellSize(float cellSize, float spacing)
    {
        _cellSize = cellSize;
        _cellSpacing = spacing;
    }

    public Vector2 GetPixelSize(int w, int h)
    {
        return new Vector2(w * _cellSize + (w - 1) * _cellSpacing,
                           h * _cellSize + (h - 1) * _cellSpacing);
    }

    void BuildGrid()
    {
        // 크기 변경이나 리빌드를 대비한 새 배열 할당
        _occupied = new bool[_cols, _rows];
        _cellImages = new Image[_cols, _rows];
        BuildCellBlockMap();

        RectTransform rt = GetComponent<RectTransform>();
        float totalW = _cols * _cellSize + (_cols - 1) * _cellSpacing;
        float totalH = _rows * _cellSize + (_rows - 1) * _cellSpacing;
        // 0칸(장비 해제 상태)이면 (0-1)*spacing 으로 음수가 되어 레이아웃이 깨지므로 0으로 고정
        totalW = Mathf.Max(0f, totalW);
        totalH = Mathf.Max(0f, totalH);
        rt.sizeDelta = new Vector2(totalW, totalH);

        // [레이아웃 보고] 부모에 VerticalLayoutGroup 등이 있을 경우, 방금 계산한 실제
        // 그리드 크기를 LayoutElement에도 반영해야 레이아웃 그룹이 이 값을 인식한다.
        // sizeDelta만 바꾸면 다음 레이아웃 리빌드 때(예: 형제 오브젝트 활성/비활성 등으로
        // VerticalLayoutGroup이 다시 계산할 때) 자기 자신의 preferredHeight가 없어서
        // 0으로 눌려버릴 수 있다.
        LayoutElement le = GetComponent<LayoutElement>();
        if (le != null)
        {
            le.preferredWidth = totalW;
            le.preferredHeight = totalH;
        }
        LayoutRebuilder.MarkLayoutForRebuild(rt);

        // 비주얼 셀 프리팹 없으면 더 이상 할 필요 없음
        if (_cellImagePrefab == null) return;
        // 기존 자식(이전 빌드에서 생성한 셀들)을 전부 제거하고 재생성.
        // [주의] _anchorVisual은 이 그리드의 "자식"으로 재부모화되어 겹쳐 그려질 수 있으므로
        // (ApplyAnchor 참고), 여기서 함께 파괴되지 않도록 반드시 제외해야 한다.
        // 이걸 빠뜨리면 장비 교체(Resize) 때마다 조끼/배낭 슬롯 오브젝트 자체가 파괴되어
        // 다음 장착부터 앵커가 아예 표시되지 않는 버그가 생긴다.
        foreach (Transform child in transform)
        {
            if (_anchorVisual != null && child == _anchorVisual) continue;
            Destroy(child.gameObject);
        }

        if (_blocks != null)
        {
            BuildBlockVisuals();
            ApplyAnchor();
            return;
        }

        for (int r = 0; r < _rows; r++)
        {
            for (int c = 0; c < _cols; c++)
            {
                GameObject cell = Instantiate(_cellImagePrefab, transform);
                RectTransform crt = cell.GetComponent<RectTransform>();
                crt.sizeDelta = new Vector2(_cellSize, _cellSize);
                // anchor/pivot 모두 좌상단(0,1)으로 맞춰야 anchoredPosition이 셀의 좌상단이 된다
                crt.anchorMin = crt.anchorMax = new Vector2(0, 1);
                crt.pivot = new Vector2(0, 1);
                crt.anchoredPosition = CellToLocal(c, r);
                cell.name = $"Cell_{c}_{r}";

                _cellImages[c, r] = cell.GetComponent<Image>();
            }
        }

        // Resize()로 그리드가 재생성된 경우, 기존에 예약돼 있던 앵커 칸(_anchorW/_anchorH)을
        // 새 크기 기준으로 다시 점유 처리 + 재배치한다. (SetAnchor를 다시 호출하지 않아도
        // 리사이즈 이후 자동 복원되도록 필드에 크기를 남겨둔 것)
        ApplyAnchor();
    }

    void BuildCellBlockMap()
    {
        _cellBlock = null;
        if (_blocks == null) return;

        _cellBlock = new int[Mathf.Max(0, _cols), Mathf.Max(0, _rows)];
        for (int c = 0; c < _cols; c++)
            for (int r = 0; r < _rows; r++)
                _cellBlock[c, r] = -1;

        for (int i = 0; i < _blocks.Count; i++)
        {
            RectInt b = _blocks[i];
            for (int r = b.y; r < b.y + b.height && r < _rows; r++)
                for (int c = b.x; c < b.x + b.width && c < _cols; c++)
                    if (c >= 0 && r >= 0) _cellBlock[c, r] = i;
        }

        // 블록 밖 칸은 영구 점유 처리 -> TryAdd/드롭 모두 자동으로 막힌다
        for (int c = 0; c < _cols; c++)
            for (int r = 0; r < _rows; r++)
                if (_cellBlock[c, r] < 0) _occupied[c, r] = true;
    }

    void BuildBlockVisuals()
    {
        for (int i = 0; i < _blocks.Count; i++)
        {
            RectInt b = _blocks[i];
            int w = Mathf.Min(b.width, _cols - b.x);
            int h = Mathf.Min(b.height, _rows - b.y);
            if (w <= 0 || h <= 0) continue;

            GameObject cell = Instantiate(_cellImagePrefab, transform);
            RectTransform crt = cell.GetComponent<RectTransform>();
            crt.anchorMin = crt.anchorMax = new Vector2(0, 1);
            crt.pivot = new Vector2(0, 1);
            crt.sizeDelta = GetPixelSize(w, h);          // 1칸/2칸/4칸 블록을 각자 크기로 그린다
            crt.anchoredPosition = CellToLocal(b.x, b.y);
            cell.name = $"Block_{i}_{w}x{h}";

            Image img = cell.GetComponent<Image>();
            if (img != null) img.type = Image.Type.Sliced;   // 큰 블록에서 테두리가 늘어나지 않게 (스프라이트에 9-slice 테두리가 있을 때)

            for (int r = b.y; r < b.y + h; r++)
                for (int c = b.x; c < b.x + w; c++)
                    _cellImages[c, r] = img;                 // 하이라이트는 블록 전체가 칠해진다
        }
    }



    #region ── 앵커(조끼/배낭/파우치 자체 아이콘) ───────────────────────────────────────
    // w,h: 장착된 장비 아이템 자신의 아이콘 크기(ItemData.gridWidth/gridHeight).
    // 내부 수납 용량(containerCols/Rows)과는 별개의 값이다.
    public void SetAnchor(int w, int h)
    {
        ClearAnchor(); // 이전 예약 해제 후 새 크기로 재적용 (장비 교체 시 크기가 달라질 수 있음)
        _anchorW = w;
        _anchorH = h;
        ApplyAnchor();
    }

    public void ClearAnchor()
    {
        if (_anchorW > 0 && _anchorH > 0)
        {
            int w = Mathf.Min(_anchorW, _cols);
            int h = Mathf.Min(_anchorH, _rows);
            SetOccupied(0, 0, w, h, false);
        }
        _anchorW = 0;
        _anchorH = 0;
        if (_anchorVisual != null) _anchorVisual.gameObject.SetActive(false);
    }

    void ApplyAnchor()
    {
        if (_anchorVisual == null || _anchorW <= 0 || _anchorH <= 0) return;

        int w = Mathf.Min(_anchorW, _cols);
        int h = Mathf.Min(_anchorH, _rows);

        // 좌상단 (0,0)부터 w×h 칸을 영구 점유 처리 -> 일반 아이템은 이 칸에 절대 배치되지 않음
        // (CanPlace가 _occupied만 보므로 별도 분기 없이 기존 배치 로직이 그대로 막아준다)
        SetOccupied(0, 0, w, h, true);

        _anchorVisual.gameObject.SetActive(true);
        _anchorVisual.SetParent(transform, false);
        _anchorVisual.anchorMin = _anchorVisual.anchorMax = new Vector2(0, 1);
        _anchorVisual.sizeDelta = new Vector2(w * _cellSize + (w - 1) * _cellSpacing,
                                                h * _cellSize + (h - 1) * _cellSpacing);
        _anchorVisual.anchoredPosition = CellToLocal(0, 0);
        // 셀 배경 이미지들보다 위에 그려져야 드래그&드롭/클릭 판정을 앵커 슬롯이 가로챌 수 있다.
        if (_anchorVisual != null) _anchorVisual.SetAsLastSibling();
    }
    #endregion

    /// <summary>TryAdd와 같은 규칙(First-Fit + 회전)으로 들어갈 자리가 있는지만 확인한다. (배치하지 않음)</summary>
    public bool HasSpaceFor(ItemData item)
    {
        if (item == null) return false;
        int w = item.gridWidth, h = item.gridHeight;
        for (int pass = 0; pass < 2; pass++)
        {
            bool rot = pass == 1;
            if (rot && w == h) break;
            int ww = rot ? h : w, hh = rot ? w : h;
            for (int r = 0; r <= _rows - hh; r++)
                for (int c = 0; c <= _cols - ww; c++)
                    if (CanPlace(ww, hh, c, r, item: item)) return true;
        }
        return false;
    }

    public bool TryAdd(ItemData item)
    {
        int w = item.gridWidth, h = item.gridHeight;
        // First-Fit 스캔: 위->아래, 좌->우. 안 들어가면 회전(타르코프 R)해서 한 번 더 검사한다.
        for (int pass = 0; pass < 2; pass++)
        {
            bool rot = pass == 1;
            if (rot && w == h) break;
            int ww = rot ? h : w, hh = rot ? w : h;
            for (int r = 0; r <= _rows - hh; r++)
                for (int c = 0; c <= _cols - ww; c++)
                    if (CanPlace(ww, hh, c, r, item: item))
                        return AddItem(item, c, r, rot);
        }

        return false;
    }

    public bool AddItem(ItemData item, int col, int row, bool rotated = false)
    {
        int w = rotated ? item.gridHeight : item.gridWidth;
        int h = rotated ? item.gridWidth : item.gridHeight;
        if (!CanPlace(w, h, col, row, item: item)) return false;

        // 내부 점유 상태를 먼저 반영 (동기적인 상태 유지가 중요)
        SetOccupied(col, row, w, h, true);

        // 뷰 생성: 초기화 후 RectTransform을 정확한 셀 크기/위치로 설정
        UI_GridItem gi = Instantiate(_gridItemPrefab, transform);
        gi.Init(item, this);
        gi.SetRotated(rotated);

        RectTransform rt = gi.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);   // 프리팹 피벗이 (0.5,1)이라 좌상단으로 고정
        rt.sizeDelta = GetPixelSize(w, h);
        rt.anchoredPosition = CellToLocal(col, row);
        rt.SetAsLastSibling(); // 시각적으로 위에 놓기

        _placed[gi] = new Vector2Int(col, row);
        SortItemsByRow();   // 무기 아이콘이 칸 밖(아래)으로 넘치므로, 위쪽 행 아이템이 위에 그려지게 한다
        OnItemAddedGlobal?.Invoke(item, this);
        return true;
    }


    // 아래 행 아이템이 나중에 그려지면 위 행 무기 아이콘의 넘친 부분(샷건 등)이 가려진다.
    // 아래 행부터 먼저 그리고 위 행을 나중에 그린다.
    void SortItemsByRow()
    {
        List<KeyValuePair<UI_GridItem, Vector2Int>> list = new List<KeyValuePair<UI_GridItem, Vector2Int>>(_placed);
        list.Sort((a, b) => b.Value.y.CompareTo(a.Value.y));
        foreach (var kv in list)
            if (kv.Key != null) kv.Key.transform.SetAsLastSibling();

        if (_anchorVisual != null) _anchorVisual.SetAsLastSibling();
    }

    public void RemoveItem(UI_GridItem gi)
    {
        // 존재 확인 후 점유 해제 -> 맵에서 제거 -> 오브젝트 파괴
        // 주의: 반드시 EffectiveWidth/EffectiveHeight(회전 반영)를 써야 한다. gi.Item.gridWidth/gridHeight는
        // 회전 여부와 무관한 아이템 "원본" 크기라, 회전 배치된 아이템(예: 1x3 -> 회전 3x1)을 제거하면
        // 엉뚱한 칸을 해제(다른 아이템과 겹침 허용)하고 실제 점유 칸 일부는 영구 점유로 남는 버그가 있었다.
        if (!_placed.TryGetValue(gi, out Vector2Int pos)) return;
        SetOccupied(pos.x, pos.y, gi.EffectiveWidth, gi.EffectiveHeight, false);
        _placed.Remove(gi);
        OnItemRemovedGlobal?.Invoke(gi.Item);
        Destroy(gi.gameObject);
    }

    // 배치 가능 여부
    public bool CanPlace(int w, int h, int col, int row, UI_GridItem ignore = null, ItemData item = null)
    {
        if (restrictToQuestItems && item != null && item.isQuestItem == false) return false;
        if (PlaceFilter != null && item != null && !PlaceFilter(item)) return false;   // 컨테이너 창: 중첩 가방 등 배치 제한
        // 반대 방향 제약: 퀘스트 아이템은 전용 인벤토리(restrictToQuestItems=true)에만 들어갈 수 있음.
        // 일반 가방/조끼에 섞여 들어가지 않게 막아서, 제출형 퀘스트 판정이 전용 인벤토리만 보면 되게 한다.
        if (!restrictToQuestItems && item != null && item.isQuestItem) return false;

        if (col < 0 || row < 0 || col + w > _cols || row + h > _rows) return false;

        // 주머니: 1x1 아이템만
        if (singleCellOnly && (w != 1 || h != 1)) return false;

        // 블록 레이아웃: 아이템 전체가 같은 블록 하나 안에 들어가야 한다
        if (_cellBlock != null)
        {
            int blockId = _cellBlock[col, row];
            if (blockId < 0) return false;
            for (int r = row; r < row + h; r++)
                for (int c = col; c < col + w; c++)
                    if (_cellBlock[c, r] != blockId) return false;
        }

        for (int r = row; r < row + h; r++)
            for (int c = col; c < col + w; c++)
            {
                // 이동 중인(UI 드래그) 아이템의 기존 점유는 검사에서 제외한다
                // -> 같은 컨테이너 내에서 자기 자신을 재배치할 때 필요
                if (ignore != null && _placed.TryGetValue(ignore, out Vector2Int ipos) &&
                    c >= ipos.x && c < ipos.x + ignore.EffectiveWidth &&
                    r >= ipos.y && r < ipos.y + ignore.EffectiveHeight)
                    continue;
                if (_occupied[c, r]) return false;
            }
        return true;
    }

    #region ── 드래그 오버 하이라이트 ─────────────────────────────────────────────────
    public void ShowHighlight(int col, int row, int w, int h, bool canPlace)
    {
        ClearHighlight();
        // 유효성에 따른 색상으로 영역을 칠함. ClearHighlight로 원상복구 가능
        Color c = canPlace ? _highlightOk : _highlightFail;

        // 셀 이미지는 배치된 아이템 아래에 있어 겹친 칸이 안 보인다 -> 아이템 위에 덮는 오버레이를 추가로 그린다.
        Image ov = GetHighlightOverlay();
        RectTransform ort = ov.rectTransform;
        int cw = Mathf.Max(1, Mathf.Min(w, _cols - col));
        int ch = Mathf.Max(1, Mathf.Min(h, _rows - row));
        ort.anchorMin = ort.anchorMax = new Vector2(0f, 1f);
        ort.pivot = new Vector2(0f, 1f);
        ort.anchoredPosition = CellToLocal(col, row);
        ort.sizeDelta = GetPixelSize(cw, ch);
        ov.color = new Color(c.r, c.g, c.b, Mathf.Max(c.a, 0.45f));
        ov.gameObject.SetActive(true);
        ort.SetAsLastSibling();

        for (int r = row; r < row + h && r < _rows; r++)
        {
            for (int cc = col; cc < col + w && cc < _cols; cc++)
            {
                Image img = _cellImages[cc, r];
                if (img == null) continue;
                img.color = c;
                _highlightCells.Add(img);
            }
        }
    }

    public void ClearHighlight()
    {
        foreach (Image img in _highlightCells)
            if (img != null) img.color = Color.white;
        _highlightCells.Clear();

        if (_highlightOverlay != null) _highlightOverlay.gameObject.SetActive(false);
    }

    Image _highlightOverlay;

    Image GetHighlightOverlay()
    {
        if (_highlightOverlay == null)   // BuildGrid가 자식을 지우면 Unity null이 되므로 다시 만든다
        {
            GameObject go = new GameObject("HighlightOverlay", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            _highlightOverlay = go.GetComponent<Image>();
            _highlightOverlay.raycastTarget = false;
        }
        return _highlightOverlay;
    }

    /// <summary>cell 위치에 놓았을 때 겹치는 아이템이 dragged를 받아 줄 수 있는지 (스택 병합, 탄창 장전 등).</summary>
    public bool CanDropOnItemAt(UI_GridItem dragged, Vector2Int cell)
    {
        if (dragged == null || dragged.Item == null) return false;
        int w = dragged.EffectiveWidth, h = dragged.EffectiveHeight;

        foreach (var kv in _placed)
        {
            UI_GridItem gi = kv.Key;
            if (gi == null || gi == dragged) continue;
            if (!RectsOverlap(cell.x, cell.y, w, h, kv.Value.x, kv.Value.y, gi.EffectiveWidth, gi.EffectiveHeight)) continue;
            if (gi.CanAccept(dragged.Item)) return true;
        }
        return false;
    }
    #endregion

    #region  ── IDropHandler — 드래그된 아이템을 이 컨테이너에 드롭 ────────────────────
    public void OnDrop(PointerEventData eventData)
    {
        if (DraggingItem == null) return;
        ClearHighlight();

        // 커서가 아니라 드래그 중인 아이템의 좌상단 모서리 기준으로 칸을 정한다
        Vector2Int cell = WorldToCell(DraggingItem.DragTopLeftScreen,
                                      DraggingItem.EffectiveWidth, DraggingItem.EffectiveHeight);
        TryPlaceDraggedItem(DraggingItem, cell);
    }

    /// <summary>
    /// 드래그 아이템을 지정한 셀에 배치하고, 성공한 경우에만 원본 위치에서 제거한다.
    /// </summary>
    void TryPlaceDraggedItem(UI_GridItem draggedItem, Vector2Int cell)
    {
        // Ctrl+드래그: 몇 개를 옮길지 묻는다. (스태시/인벤토리/루팅 그리드 공통 경로)
        if (draggedItem.IsSplitMoveRequested)
        {
            RequestSplitMove(draggedItem, cell);
            return;
        }

        ItemData item = draggedItem.Item;
        int width = draggedItem.EffectiveWidth;
        int height = draggedItem.EffectiveHeight;
        if (!CanPlace(width, height, cell.x, cell.y, draggedItem, item))
        {
            //겹치면 DraggingItem을 유지해 OnEndDrag가 원위치로 복귀시킨다.
            return;
        }

        MoveWholeItem(draggedItem, cell, draggedItem.IsRotated);

        // 실패 시 DraggingItem을 유지해 UI_GridItem.OnEndDrag가 원위치로 복귀시킨다.
        DraggingItem = null;
    }

    /// <summary>
    /// 아이템 스택 전체를 이 컨테이너의 지정 칸으로 옮긴다. (호출 전에 CanPlace를 통과해야 한다)
    /// </summary>
    void MoveWholeItem(UI_GridItem draggedItem, Vector2Int cell, bool rotated)
    {
        ItemData item = draggedItem.Item;
        UI_GridContainer source = draggedItem.Container;

        // 드래그 중 R키로 돌렸더라도 그리드에 기록된 점유 칸(원래 회전) 기준으로 해제해야 한다.
        // (빠뜨리면 회전한 채 옮길 때 엉뚱한 칸이 해제되거나 점유가 남는다)
        draggedItem.RestoreRotationForRemoval();
        int oldWidth = draggedItem.EffectiveWidth;
        int oldHeight = draggedItem.EffectiveHeight;

        // 기존 컨테이너에서 제거 후 이 컨테이너에 추가
        if (source != null && source != this)
        {
            source.RemoveItem(draggedItem);
        }
        else if (source == this && _placed.TryGetValue(draggedItem, out Vector2Int oldPosition))
        {
            SetOccupied(oldPosition.x, oldPosition.y, oldWidth, oldHeight, false);
            _placed.Remove(draggedItem);
            Destroy(draggedItem.gameObject);
        }

        if (source != null && source.IsLootSource && !IsLootSource)
            UI_GridItem.NotifyLooted(item);   // isFoundInRaid 설정 + 최초 획득 경험치

        AddItem(item, cell.x, cell.y, rotated);
    }
    #endregion

    #region ── 개수 지정 이동(Ctrl+드래그) ────────────────────────────────────────────
    /// <summary>
    /// Ctrl+드래그로 빈 칸에 놓았을 때: 놓을 수 있는 자리면 개수 선택 팝업을 띄운다.
    /// DraggingItem을 비우지 않으므로 OnEndDrag가 원본을 원래 칸으로 되돌리고, 실제 이동은 확인 시점에 일어난다.
    /// 다른 아이템 위(스택 병합 대상 포함)는 여기서 처리하지 않는다. 병합은 UI_GridItem.OnGridItemDropped가 담당.
    /// </summary>
    void RequestSplitMove(UI_GridItem draggedItem, Vector2Int cell)
    {
        ItemData item = draggedItem.Item;
        bool rotated = draggedItem.IsRotated;

        // 원본이 제자리에 남으므로 ignore 없이 검사한다 (자기 칸에는 분할 배치 불가)
        if (!CanPlace(draggedItem.EffectiveWidth, draggedItem.EffectiveHeight, cell.x, cell.y, null, item)) return;

        UI_NumberCheckPopup popup = Managers.UI.ShowPopupUI<UI_NumberCheckPopup>();
        popup?.SetInfo(item.itemCount, count => ConfirmSplitMove(draggedItem, cell, rotated, count));
    }

    /// <summary>
    /// 개수 선택 확인: count가 스택 전체면 일반 이동, 일부면 복제본을 만들어 이 칸에 배치하고 원본에서 차감한다.
    /// 팝업이 떠 있는 동안 상태가 바뀌었을 수 있어 실행 시점에 다시 검증한다.
    /// </summary>
    void ConfirmSplitMove(UI_GridItem draggedItem, Vector2Int cell, bool rotated, int count)
    {
        if (this == null || draggedItem == null) return;

        UI_GridContainer source = draggedItem.Container;
        if (source == null || !source._placed.ContainsKey(draggedItem)) return;

        ItemData item = draggedItem.Item;
        if (count <= 0 || count > item.itemCount) return;

        int width = rotated ? item.gridHeight : item.gridWidth;
        int height = rotated ? item.gridWidth : item.gridHeight;
        bool isWholeStack = count == item.itemCount;

        // 전체 이동은 자기 원래 칸을 무시, 일부 이동은 원본이 남으므로 무시하지 않는다
        if (!CanPlace(width, height, cell.x, cell.y, isWholeStack ? draggedItem : null, item))
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("공간이 부족합니다!", Color.yellow);
            return;
        }

        if (isWholeStack)
        {
            MoveWholeItem(draggedItem, cell, rotated);
            return;
        }

        // 복제 전에 처리해야 복제본도 isFoundInRaid가 true로 복사된다 (경험치는 아이템당 1회만 지급)
        if (source.IsLootSource && !IsLootSource)
            UI_GridItem.NotifyLooted(item);

        ItemData clone = item.ItemClone();
        if (clone == null) return;
        clone.itemCount = count;

        item.itemCount -= count;
        draggedItem.RefreshUI();

        AddItem(clone, cell.x, cell.y, rotated); // 추가 이벤트가 무게 캐시를 무효화한다
    }
    #endregion

    #region ── 맞교환(Swap) ──────────────────────────────────────────────────────────
    /// <summary>
    /// 드래그 중인 아이템을 이 칸에 놓았을 때 맞교환이 가능한지(하이라이트 표시용).
    /// </summary>
    public bool CanSwap(UI_GridItem dragged, Vector2Int cell) => TrySwapDraggedItem(dragged, cell, false);

    static bool RectsOverlap(int ax, int ay, int aw, int ah, int bx, int by, int bw, int bh)
        => ax < bx + bw && bx < ax + aw && ay < by + bh && by < ay + ah;

    // 지정한 영역 안에 (무시할 사각형 둘을 빼고) 점유된 칸이 없는지 검사한다.
    // CanPlace의 ignore는 아이템의 "현재" 회전 기준 크기를 쓰는데, 드래그 중엔 회전이 원래 점유 칸과 다를 수 있어
    // 맞교환에서는 원래 점유 영역을 사각형으로 직접 넘긴다.
    bool CanPlaceIgnoringRects(int w, int h, int col, int row, ItemData item, RectInt? ignoreA, RectInt? ignoreB)
    {
        if (restrictToQuestItems && item != null && item.isQuestItem == false) return false;
        if (!restrictToQuestItems && item != null && item.isQuestItem) return false;
        if (col < 0 || row < 0 || col + w > _cols || row + h > _rows) return false;
        if (singleCellOnly && (w != 1 || h != 1)) return false;
        if (_cellBlock != null)
        {
            int blockId = _cellBlock[col, row];
            if (blockId < 0) return false;
            for (int r = row; r < row + h; r++)
                for (int c = col; c < col + w; c++)
                    if (_cellBlock[c, r] != blockId) return false;
        }

        for (int r = row; r < row + h; r++)
            for (int c = col; c < col + w; c++)
            {
                if (ignoreA.HasValue && ignoreA.Value.Contains(new Vector2Int(c, r))) continue;
                if (ignoreB.HasValue && ignoreB.Value.Contains(new Vector2Int(c, r))) continue;
                if (_occupied[c, r]) return false;
            }
        return true;
    }

    static bool IsLoadingTarget(ItemData dragged, ItemData target)
    {
        // 탄약을 같은 구경의 탄창/리볼버에 놓은 경우(가득 찼어도)는 맞교환이 아니라 장전 시도/안내 문구가 우선이다.
        if (dragged is AmmoItemData ammo)
        {
            if (target is MagazineItemData m && m.caliber == ammo.caliber) return true;
            if (target is WeaponItemData w && w.IsRevolver && w.caliber == ammo.caliber) return true;
        }
        return false;
    }

    /// <summary>
    /// 드롭 영역에 겹친 아이템이 정확히 1개일 때 두 아이템의 자리를 맞바꾼다. commit=false면 가능 여부만 본다.
    /// 같은 컨테이너/다른 컨테이너 모두 지원한다. 미수색/잠금 아이템, 병합·장전 대상은 제외한다.
    /// </summary>
    bool TrySwapDraggedItem(UI_GridItem dragged, Vector2Int cell, bool commit)
    {
        UI_GridContainer source = dragged.Container;
        if (source == null || dragged.IsLocked || !dragged.IsSearched) return false;
        if (!source._placed.TryGetValue(dragged, out Vector2Int sourcePos)) return false;

        ItemData dItem = dragged.Item;
        bool wantRotated = dragged.IsRotated;
        int dW = wantRotated ? dItem.gridHeight : dItem.gridWidth;
        int dH = wantRotated ? dItem.gridWidth : dItem.gridHeight;

        // 드래그 시작 시점의 점유 영역 (R키로 돌렸어도 실제로 점유 중인 칸은 이쪽이다)
        bool originRotated = dragged.OriginRotated;
        int oldW = originRotated ? dItem.gridHeight : dItem.gridWidth;
        int oldH = originRotated ? dItem.gridWidth : dItem.gridHeight;
        RectInt draggedOldRect = new RectInt(sourcePos.x, sourcePos.y, oldW, oldH);

        if (cell.x < 0 || cell.y < 0 || cell.x + dW > _cols || cell.y + dH > _rows) return false;

        // 1) 드롭 영역에 겹치는 아이템 수집 (자기 자신 제외)
        UI_GridItem other = null;
        Vector2Int otherPos = default;
        foreach (var kv in _placed)
        {
            if (kv.Key == dragged) continue;
            UI_GridItem gi = kv.Key;
            if (!RectsOverlap(cell.x, cell.y, dW, dH, kv.Value.x, kv.Value.y, gi.EffectiveWidth, gi.EffectiveHeight)) continue;
            if (other != null) return false; // 2개 이상 겹치면 맞교환 불가
            other = gi;
            otherPos = kv.Value;
        }
        if (other == null || other.IsLocked || !other.IsSearched) return false;

        ItemData oItem = other.Item;
        if (oItem.id == dItem.id) return false;                    // 같은 아이템은 병합 규칙이 담당
        if (other.CanAccept(dItem) || IsLoadingTarget(dItem, oItem)) return false; // 장전/장착/병합이 우선

        int oW = other.EffectiveWidth, oH = other.EffectiveHeight;
        RectInt otherRect = new RectInt(otherPos.x, otherPos.y, oW, oH);
        bool sameContainer = source == this;

        // 2) 드래그한 아이템이 상대 자리(+자기 원래 자리)를 쓰고 들어갈 수 있는가
        if (!CanPlaceIgnoringRects(dW, dH, cell.x, cell.y, dItem, otherRect, sameContainer ? draggedOldRect : (RectInt?)null))
            return false;

        // 3) 상대 아이템이 드래그한 아이템의 원래 컨테이너로 돌아갈 자리가 있는가 (같은 칸 우선, 없으면 첫 빈 칸)
        Vector2Int? spot = null;
        RectInt draggedNewRect = new RectInt(cell.x, cell.y, dW, dH);
        RectInt? ignoreInSource = draggedOldRect;
        RectInt? ignoreOtherInSource = sameContainer ? otherRect : (RectInt?)null;

        bool Fits(int c, int r)
        {
            if (!source.CanPlaceIgnoringRects(oW, oH, c, r, oItem, ignoreInSource, ignoreOtherInSource)) return false;
            // 같은 컨테이너면 방금 정한 드래그 아이템의 새 자리와 겹치면 안 된다
            return !(sameContainer && RectsOverlap(c, r, oW, oH, draggedNewRect.x, draggedNewRect.y, dW, dH));
        }

        if (Fits(sourcePos.x, sourcePos.y)) spot = sourcePos;
        for (int r = 0; spot == null && r <= source._rows - oH; r++)
            for (int c = 0; spot == null && c <= source._cols - oW; c++)
                if (Fits(c, r)) spot = new Vector2Int(c, r);

        if (spot == null)
        {
            if (commit) Managers.UI.MakeSubItem<UI_Guide>().SetInfo("교체할 공간이 없습니다.", Color.yellow);
            return false;
        }

        if (!commit) return true;

        // 4) 확정: 둘 다 제거한 뒤 서로의 자리에 다시 배치한다.
        bool otherRotated = other.IsRotated;
        dragged.SetRotated(originRotated); // RemoveItem은 EffectiveWidth/Height로 점유를 해제하므로 원래 회전으로 맞춘다

        RemoveItem(other);
        source.RemoveItem(dragged);

        if (source.IsLootSource && !IsLootSource) UI_GridItem.NotifyLooted(dItem);
        if (IsLootSource && !source.IsLootSource) UI_GridItem.NotifyLooted(oItem);

        AddItem(dItem, cell.x, cell.y, wantRotated);
        source.AddItem(oItem, spot.Value.x, spot.Value.y, otherRotated);

        DraggingItem = null;
        return true;
    }
    #endregion

    #region ── 유틸 ──────────────────────────────────────────────────────────────────
    void SetOccupied(int col, int row, int w, int h, bool val)
    {
        // 경계 검사 포함하여 영역을 설정.
        for (int r = row; r < row + h; r++)
        {
            for (int c = col; c < col + w; c++)
            {
                if (c < _cols && r < _rows)
                    _occupied[c, r] = val;
            }
        }
    }

    // 로컬 좌표 계산 (anchorMin/Max = 0,1 → 좌상단 기준)
    Vector2 CellToLocal(int col, int row)
    {
        // 로컬 좌표계(좌상단 기준)로 변환.

        float x = col * (_cellSize + _cellSpacing);
        float y = -row * (_cellSize + _cellSpacing);  // y는 아래로 갈수록 음수

        return new Vector2(x, y);
    }

    // 이 그리드를 그리는 카메라 (Overlay 캔버스면 null)
    Camera GetEventCamera()
    {
        Canvas c = GetComponentInParent<Canvas>();
        if (c != null) c = c.rootCanvas;
        return (c == null || c.renderMode == RenderMode.ScreenSpaceOverlay) ? null : c.worldCamera;
    }

    // 스크린 좌표 → 그리드 좌상단 기준 로컬 좌표(px, 오른쪽 +, 아래쪽 +).
    // ScreenPointToLocal...의 결과는 "피벗 기준"이므로 rect로 좌상단 기준으로 보정한다.
    Vector2 ScreenToGridLocal(Vector2 screenPos)
    {
        RectTransform rt = (RectTransform)transform;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screenPos, GetEventCamera(), out Vector2 local);
        Rect r = rt.rect;
        return new Vector2(local.x - r.xMin, r.yMax - local.y);
    }

    // 커서 위치가 속한 칸 (좌상단 칸을 정할 때가 아닌, 단순 조회용)
    public Vector2Int WorldToCell(Vector2 screenPos)
    {
        Vector2 p = ScreenToGridLocal(screenPos);
        float step = _cellSize + _cellSpacing;
        int col = Mathf.Clamp(Mathf.FloorToInt(p.x / step), 0, Mathf.Max(0, _cols - 1));
        int row = Mathf.Clamp(Mathf.FloorToInt(p.y / step), 0, Mathf.Max(0, _rows - 1));
        return new Vector2Int(col, row);
    }

    // 디아블로식: 아이템 "좌상단 모서리"(스크린 좌표)에 가장 가까운 칸 경계로 스냅한다.
    // w,h는 회전이 반영된 아이템 크기. 아이템이 그리드 밖으로 나가지 않게 클램프한다.
    public Vector2Int WorldToCell(Vector2 itemTopLeftScreen, int w, int h)
    {
        Vector2 p = ScreenToGridLocal(itemTopLeftScreen);
        float step = _cellSize + _cellSpacing;
        int col = Mathf.Clamp(Mathf.RoundToInt(p.x / step), 0, Mathf.Max(0, _cols - w));
        int row = Mathf.Clamp(Mathf.RoundToInt(p.y / step), 0, Mathf.Max(0, _rows - h));
        return new Vector2Int(col, row);
    }

    // 현재 그리드 크기 조회
    public int Cols => _cols;
    public int Rows => _rows;
    public void Resize(int cols, int rows)
    {
        ClearAll();

        _cols = cols;
        _rows = rows;

        BuildGrid();
    }

    public UI_GridItem FindGridItem(ItemData item)
    {
        foreach (var kv in _placed)
            if (kv.Key.Item == item) return kv.Key;
        return null;
    }

    public float GetTotalWeight()
    {
        float sum = 0f;
        foreach (var kv in _placed) sum += kv.Key.Item.weight;

        return sum;
    }

    public UI_GridItem FindItemByPrdicate(System.Func<ItemData, bool> predicate)
    {
        foreach (var kv in _placed)
        {
            if (predicate(kv.Key.Item))
                return kv.Key;
        }

        return null;
    }

    // 배치된 아이템 전체 조회 (무게 집계 등 외부 순회용)
    public IEnumerable<UI_GridItem> GetPlacedItems()
    {
        return _placed.Keys;
    }

    public void ClearAll()
    {
        foreach (var gi in new List<UI_GridItem>(_placed.Keys))
            RemoveItem(gi);
    }

    /// <summary>
    /// 전역 이벤트(OnItemRemovedGlobal)를 발생시키지 않고 배치된 아이템 뷰만 전부 지운다.
    /// 루팅 패널을 닫거나 재사용할 때 쓴다. ClearAll()을 쓰면 RemoveItem이 전역 이벤트를 쏘고,
    /// WorldContainer/MonsterHealth가 이를 구독해 자기 _lootItems에서 아이템을 지워버려
    /// 닫았다 다시 열면 내용물이 사라진다. (데이터는 SyncItemsToData로 이미 LootContainer에 저장됨)
    /// </summary>
    public void ClearAllSilently()
    {
        foreach (var kv in new List<KeyValuePair<UI_GridItem, Vector2Int>>(_placed))
        {
            UI_GridItem gi = kv.Key;
            if (gi == null) continue;
            // 회전 상태와 무관하게 점유 해제가 맞도록 RemoveItem과 같은 기준(EffectiveWidth/Height)을 쓴다
            SetOccupied(kv.Value.x, kv.Value.y, gi.EffectiveWidth, gi.EffectiveHeight, false);
            Destroy(gi.gameObject);
        }
        _placed.Clear();
    }

    #endregion
}