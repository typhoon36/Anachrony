using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/*
 * File: UI_TooltipHover.cs
 * Desc : 아이콘에 붙여 호버 시 기존 UI_ItemTooltip을 간단 텍스트(제목 + 본문)로 재사용하는 컴포넌트.
 *        배지(FIR/보험), 치료 화면 부위 상태 아이콘 등이 공용 사용.
 */
public class UI_TooltipHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    string _title, _body;
    bool _hovered;       // 포인터가 이 아이콘 위에 있는지
    bool _showPending;   // 부모 툴팁 처리가 끝난 뒤 표시하기 위한 예약

    public static UI_TooltipHover Attach(GameObject go)
    {
        if (go == null) return null;

        // 호버를 받으려면 Raycast Target이 켜진 Graphic이 필요하다.
        if (go.TryGetComponent(out Graphic g)) g.raycastTarget = true;

        // ?? 연산자는 Unity의 == null 검사를 거치지 않으므로 TryGetComponent로 확인한다.
        return go.TryGetComponent(out UI_TooltipHover hover) ? hover : go.AddComponent<UI_TooltipHover>();
    }

    public void Set(string title, string body = null)
    {
        _title = title;
        _body = body;
    }

    // 슬롯 밖에서 아이콘으로 바로 들어오면 Enter가 아이콘 -> 부모 순서로 호출되어
    // 부모의 아이템 툴팁이 덮어쓴다. 같은 프레임의 LateUpdate에서 표시해 아이콘 툴팁을 우선한다.
    public void OnPointerEnter(PointerEventData e)
    {
        _hovered = true;
        _showPending = true;
    }

    void LateUpdate()
    {
        if (!_showPending) return;
        _showPending = false;
        Show();
    }

    // 호버 중에 아이콘이 꺼지면(장착 해제, 팝업 닫기) Exit가 오지 않을 수 있어 직접 숨긴다.
    void OnDisable()
    {
        if (_hovered) UI_ItemTooltip.Hide();
        _hovered = false;
        _showPending = false;
    }

    void Show()
    {
        if (string.IsNullOrEmpty(_title)) return;
        // 배지/상태 아이콘 툴팁의 제목·본문을 보여주는 순간의 언어로 번역한다. (번역표에 없는 문구는 원문 그대로)
        UI_ItemTooltip.Instance.ShowSimple(transform as RectTransform, Loc.Get(_title), string.IsNullOrEmpty(_body) ? _body : Loc.Get(_body));
    }

    public void OnPointerExit(PointerEventData e)
    {
        _hovered = false;
        _showPending = false;
        UI_ItemTooltip.Hide();

        // 부모(그리드 아이템/슬롯)의 호버 툴팁을 다시 띄운다.
        // (자식 위에 있던 동안 부모는 Exit가 아니므로 Enter가 다시 오지 않는다)
        if (transform.parent == null || e == null) return;
        GameObject parentHandler = ExecuteEvents.GetEventHandler<IPointerEnterHandler>(transform.parent.gameObject);
        if (parentHandler != null && parentHandler != gameObject && IsPointerInside(parentHandler, e))
            ExecuteEvents.Execute(parentHandler, e, ExecuteEvents.pointerEnterHandler);
    }

    static bool IsPointerInside(GameObject go, PointerEventData e)
    {
        RectTransform rt = go.transform as RectTransform;
        return rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, e.position, e.enterEventCamera);
    }
}