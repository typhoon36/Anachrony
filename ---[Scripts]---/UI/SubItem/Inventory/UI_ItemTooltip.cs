using UnityEngine;
using UnityEngine.UI;

/*
 *  File : UI_ItemTooltip
 *  Desc : 마우스를 댈 때 나오는 아이템 호버 툴팁 (SubItem).
 *         팝업 스택(sortingOrder)에 묶이지 않고 최상단 오버레이(@UI_TooltipRoot)에 그려진다.
 *         프리팹: Resources/Prefabs/UI/SubItem/UI_ItemTooltip.prefab
 *         (루트는 스트레치 RectTransform, 자식 Background / ItemNameText / PriceText. Canvas 컴포넌트 없음)
 */
public class UI_ItemTooltip : UI_Base
{
    enum Gameobjects { Background, }

    enum Texts { ItemNameText, PriceText, }

    static readonly Color NotBuyableColor = new Color(0.85f, 0.25f, 0.25f);

    static UI_ItemTooltip _instance;

    /// <summary>모든 씬에서 쓰는 단일 툴팁. 없으면 생성한다.</summary>
    public static UI_ItemTooltip Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = Managers.UI.MakeSubItem<UI_ItemTooltip>();
                _instance.Init();   // Start()는 다음 프레임이라 바로 쓰려면 직접 호출
            }
            return _instance;
        }
    }

    /// <summary>
    /// 툴팁이 이미 있을 때만 숨긴다. (없으면 만들지 않음)
    /// </summary>
    public static void Hide()
    {
        if (_instance != null) _instance.OnSlotTip(false);
    }

    public RectTransform background;
    RectTransform _root;

    public override bool Init()
    {
        if (base.Init() == false) return false;

        BindObject(typeof(Gameobjects));
        BindText(typeof(Texts));

        background = GetObject((int)Gameobjects.Background).GetComponent<RectTransform>();
        // 화면 경계 기준 = 툴팁이 붙은 오버레이 캔버스(@UI_TooltipRoot)
        _root = (transform.parent as RectTransform) ?? (transform as RectTransform);

        // 마우스를 가로채면 호버가 풀려 툴팁이 깜빡인다.
        CanvasGroup group = gameObject.GetOrAddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        gameObject.SetActive(false);
        return true;
    }

    // 슬롯 팁 활성화
    public void OnSlotTip(bool isActive)
    {
        if (gameObject.activeSelf != isActive)
            gameObject.SetActive(isActive);
    }

    // 호출 전에 background.position을 호버된 슬롯 위치로 설정한다. (기존 호출부와 동일)
    public void RefreshUI(ItemData item, TraderData shopTrader = null)
    {
        if (item.IsNull() == true)
        {
            OnSlotTip(false);
            return;
        }

        GetText((int)Texts.ItemNameText).text = BuildDisplayName(item);
        GetText((int)Texts.ItemNameText).color = Color.white;
        SetPriceText(item, shopTrader);

        // 텍스트 크기가 확정된 뒤 위치를 잡는다.
        LayoutRebuilder.ForceRebuildLayoutImmediate(background);

        Vector3 pos = background.anchoredPosition;
        pos.x += background.rect.width * 0.65f;
        pos.y -= background.rect.height * 0.65f;
        background.anchoredPosition = pos;

        ClampToScreen();
    }

    /// <summary>
    /// 아이템이 아닌 단순 설명용 (배지/상태 아이콘). 
    /// 기존 프리팹의 이름/가격 텍스트를 제목/본문으로 재사용한다.
    /// </summary>
    public void ShowSimple(RectTransform source, string title, string body = null)
    {
        OnSlotTip(true);
        if (source != null) background.position = source.position;

        GetText((int)Texts.ItemNameText).text = title;
        GetText((int)Texts.ItemNameText).color = Color.white;

        var bodyText = GetText((int)Texts.PriceText);
        bodyText.gameObject.SetActive(!string.IsNullOrEmpty(body));
        bodyText.text = body ?? "";
        bodyText.color = Color.white;

        LayoutRebuilder.ForceRebuildLayoutImmediate(background);

        Vector3 pos = background.anchoredPosition;
        pos.x += background.rect.width * 0.65f;
        pos.y -= background.rect.height * 0.65f;
        background.anchoredPosition = pos;

        ClampToScreen();
    }

    // 화면 밖으로 나가지 않게 보정
    void ClampToScreen()
    {
        if (_root == null || background == null) return;

        Vector3[] c = new Vector3[4];
        Vector3[] r = new Vector3[4];
        background.GetWorldCorners(c);
        _root.GetWorldCorners(r);

        Vector3 shift = Vector3.zero;
        if (c[0].x < r[0].x) shift.x = r[0].x - c[0].x;
        else if (c[2].x > r[2].x) shift.x = r[2].x - c[2].x;
        if (c[0].y < r[0].y) shift.y = r[0].y - c[0].y;
        else if (c[2].y > r[2].y) shift.y = r[2].y - c[2].y;

        background.position += shift;
    }

    static string BuildDisplayName(ItemData item) => ItemNameUtil.Build(item);

    void SetPriceText(ItemData item, TraderData shopTrader)
    {
        var priceText = GetText((int)Texts.PriceText);

        // 가격 줄이 없을 땐 아예 꺼서 레이아웃 높이를 차지하지 않게 한다.
        priceText.gameObject.SetActive(shopTrader != null);

        if (shopTrader == null)
        {
            priceText.text = "";
            return;
        }

        if (shopTrader.CanBuyItem(item))
        {
            priceText.color = Color.white;
            priceText.text = $"￦{item.itemPrice:N0}";
        }
        else
        {
            priceText.color = NotBuyableColor;
            priceText.text = Loc.Get("이 상인은 매입하지 않습니다.");
        }
    }
}