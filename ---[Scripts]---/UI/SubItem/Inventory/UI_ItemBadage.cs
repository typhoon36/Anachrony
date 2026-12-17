using UnityEngine;
using UnityEngine.UI;
using TMPro;

/*
 * File: UI_ItemBadge.cs
 * Desc : 아이템 상태 배지 (보험 아이콘/하이라이트, 인레이드 체크 아이콘). 그리드 아이템·장착 슬롯이 공용 사용
 *      - 인레이드 아이콘은 좌측 하단, 보험 아이콘은 우측 하단에 배치한다.
 *      - 같은 부모의 ItemCountText 글자가 보이면 보험 아이콘은 그 글자 위로 올린다.
 *        인레이드 아이콘은 글자가 좌측 하단까지 넘어올 때만 올린다.
 *      - 아이콘에 커서를 올리면 기존 UI_ItemTooltip을 재사용해 설명을 보여준다.
 */
public class UI_ItemBadge : MonoBehaviour
{
    const string CountTextName = "ItemCountText";
    const float MaxHeightRatio = 0.3f;   // 아이콘이 배지(=칸) 높이에서 차지할 수 있는 최대 비율

    [SerializeField] GameObject _insuredIcon;    // 보험 아이콘
    [SerializeField] GameObject _insuredFrame;   // 보험 하이라이트 (테두리/오버레이, Raycast Target 끔)
    [SerializeField] GameObject _firIcon;        // 인레이드 체크 아이콘
    [SerializeField] float _badgeSize = 32f;     // 아이콘 한 변 (칸 128 기준)
    [SerializeField] Vector2 _badgeMargin = new Vector2(8f, 8f);   // 좌우, 하단 여백
    [SerializeField] float _badgeSpacing = 2f;   // 카운트 텍스트와의 간격

    bool _initialized;
    TMP_Text _countText;
    UI_TooltipHover _insuredHover, _firHover;

    void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        _countText = FindCountText();

        // 하이라이트는 칸 전체를 덮으므로 레이를 끄고, 아이콘만 호버를 받는다.
        // 클릭/드래그/드롭 이벤트는 아이콘이 처리하지 않으므로 부모(슬롯/그리드 아이템)로 전달된다.
        SetRaycast(_insuredFrame, false);
        _insuredHover = UI_TooltipHover.Attach(_insuredIcon);
        _firHover = UI_TooltipHover.Attach(_firIcon);
    }

    TMP_Text FindCountText()
    {
        Transform parent = transform.parent;
        if (parent == null) return null;

        foreach (TMP_Text text in parent.GetComponentsInChildren<TMP_Text>(true))
            if (text.name == CountTextName) return text;

        return null;
    }

    static void SetRaycast(GameObject go, bool on)
    {
        if (go == null) return;
        foreach (Graphic g in go.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = on;
    }

    // 카운트 텍스트는 배지 갱신 이후에 바뀌는 경로가 있어(무기 슬롯 잔탄 등) 렌더 직전에 위치를 맞춘다.
    void LateUpdate() => ApplyLayout();

    void ApplyLayout()
    {
        RectTransform area = transform as RectTransform;
        if (area == null) return;

        float height = area.rect.height;
        if (height <= 0f) return;

        float size = Mathf.Min(_badgeSize, height * MaxHeightRatio);
        float aboveCount = _badgeMargin.y;
        bool countReachesLeft = false;

        if (TryGetCountArea(area, out float countLeft, out float countTop))
        {
            aboveCount = Mathf.Max(_badgeMargin.y, countTop + _badgeSpacing);
            countReachesLeft = countLeft < _badgeMargin.x + size + _badgeSpacing;
        }

        Place(_firIcon, size, Vector2.zero, new Vector2(_badgeMargin.x, countReachesLeft ? aboveCount : _badgeMargin.y));
        Place(_insuredIcon, size, new Vector2(1f, 0f), new Vector2(-_badgeMargin.x, aboveCount));
    }

    // 카운트 글자의 왼쪽 끝과 윗변을 배지 좌하단 기준 좌표로 구한다. 글자가 안 보이면 false
    bool TryGetCountArea(RectTransform area, out float left, out float top)
    {
        left = top = 0f;
        if (_countText == null || !_countText.isActiveAndEnabled || string.IsNullOrEmpty(_countText.text))
            return false;

        Bounds bounds = _countText.textBounds;
        RectTransform countRect = _countText.rectTransform;

        // 텍스트 메시가 아직 생성되기 전이면 RectTransform 영역을 사용한다.
        bool hasMesh = bounds.size.y > 0f;
        Vector3 localTopLeft = hasMesh
            ? new Vector3(bounds.min.x, bounds.max.y, 0f)
            : new Vector3(countRect.rect.xMin, countRect.rect.yMax, 0f);

        Vector3 point = area.InverseTransformPoint(countRect.TransformPoint(localTopLeft));
        left = point.x - area.rect.xMin;
        top = point.y - area.rect.yMin;
        return true;
    }

    static void Place(GameObject go, float size, Vector2 corner, Vector2 offset)
    {
        if (go == null || !go.activeSelf) return;
        if (!(go.transform is RectTransform rt)) return;

        rt.anchorMin = rt.anchorMax = rt.pivot = corner;
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = offset;
        rt.localScale = Vector3.one;

        if (go.TryGetComponent(out Image image)) image.preserveAspect = true;
    }

    // forceFir: 아직 꺼내지 않은 루팅 컨테이너 안의 아이템처럼, 플래그는 false여도 레이드 획득품으로 표시해야 할 때 true
    public void Refresh(ItemData item, bool visible = true, bool showFir = true, bool forceFir = false)
    {
        Initialize();

        bool on = visible && item != null;
        if (_insuredIcon != null) _insuredIcon.SetActive(on && item.isInsured);
        if (_insuredFrame != null) _insuredFrame.SetActive(on && item.isInsured);
        if (_firIcon != null) _firIcon.SetActive(on && showFir && (item.isFoundInRaid || forceFir));

        if (!on) return;

        ApplyLayout();

        if (_firHover != null)
            _firHover.Set("레이드에서 획득");

        if (_insuredHover != null && item.isInsured)
        {
            TraderData trader = Managers.Data.GetTrader(item.insuredTraderId);
            string name = trader != null ? Loc.Get(trader.traderName) : Loc.Get("알 수 없는 상인");
            _insuredHover.Set(Loc.Format("보험 상인: {0}", name));
        }
    }
}