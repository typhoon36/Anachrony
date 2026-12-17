using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/*
 * File : DropdownUtil.cs
 * Desc : TMP_Dropdown 펼침 목록이 잘리지 않고 모든 항목이 한 번에 보이도록 크기를 맞춘다.
 *
 *  [구조] TMP_Dropdown은 열 때 Template을 복제해 "Dropdown List"를 만든다. 그래서 열리는 순간의 Template/Content/Item 값이 곧 결과다.
 *  [잘림 원인] TMP_Dropdown.Show()는 Content 높이 = Item 높이 x 개수 + (Content 높이 - Item 높이)로 계산한다.
 *         프리팹의 Content 높이(28)가 기본값인데 Item이 100이면 여백이 -72가 되어 마지막 항목이 잘린다.
 *         -> Content 높이를 Item 높이 + 여백으로 맞춘다.
 *  [전부 보이기] 드롭다운 위/아래 중 화면 여유가 큰 쪽에 맞춰 항목 높이를 줄여(글자는 AutoSize로 따라 줄어듦) 스크롤 없이 모두 보여 준다.
 *         위치는 열리는 순간에야 정확하므로 클릭 직전(DropdownRefit)에 다시 계산한다.
 *  [사용] 옵션을 채운 직후(AddOptions 다음 줄)에 DropdownUtil.FitTemplate(dropdown) 한 줄을 호출한다.
 */
public static class DropdownUtil
{
    // Content 높이 - Item 높이. TMP_Dropdown.Show()가 목록 전체 높이 계산에 쓰는 위아래 여백 합이다.
    const float Margin = 8f;
    // 항목을 줄이더라도 이보다 작아지지는 않는다. (화면에 도저히 안 들어갈 때만 스크롤)
    const float MinItemHeight = 30f;
    const float ScreenPadding = 10f;

    /// <param name="maxVisibleItems">0이면 전부 보여 준다(화면에 맞춰 항목 높이를 줄임). 1 이상이면 그 개수만큼만 보이고 나머지는 스크롤.</param>
    /// <param name="minItemHeight">프리팹 Item 높이의 하한(0이면 프리팹 값 그대로).</param>
    public static void FitTemplate(TMP_Dropdown dropdown, int maxVisibleItems = 0, float minItemHeight = 0f)
    {
        if (dropdown == null || dropdown.template == null) return;

        RectTransform item = FindItemRect(dropdown);
        if (item == null) return;
        RectTransform content = item.parent as RectTransform;
        if (content == null) return;

        Toggle toggle = item.GetComponent<Toggle>();
        RectTransform check = toggle != null && toggle.graphic != null ? toggle.graphic.rectTransform : null;

        // 프리팹 원본 값은 처음 한 번만 기록한다. (여러 번 호출해도 줄어든 값 위에 또 줄이지 않도록)
        DropdownRefit refit = dropdown.GetComponent<DropdownRefit>();
        if (refit == null) refit = dropdown.gameObject.AddComponent<DropdownRefit>();
        if (!refit.captured)
        {
            refit.baseItemHeight = Mathf.Max(HeightOf(item), minItemHeight, 1f);
            refit.baseCheckSize = check != null ? check.sizeDelta : Vector2.zero;
            refit.captured = true;
        }

        float baseHeight = refit.baseItemHeight;
        int count = Mathf.Max(1, dropdown.options.Count);
        int visible = count;
        float itemHeight = baseHeight;

        if (maxVisibleItems > 0)
        {
            visible = Mathf.Min(count, maxVisibleItems);
        }
        else
        {
            float avail = AvailableHeight(dropdown); // 0이면 알 수 없음(비활성 등) -> 프리팹 높이 그대로
            if (avail > 0f && count * baseHeight + Margin > avail)
            {
                itemHeight = Mathf.Max(Mathf.Min(baseHeight, MinItemHeight), (avail - Margin) / count);
                // 최소 높이로도 안 들어가면 들어가는 만큼만 보이고 스크롤
                if (count * itemHeight + Margin > avail)
                    visible = Mathf.Max(1, Mathf.FloorToInt((avail - Margin) / itemHeight));
            }
        }

        item.sizeDelta = new Vector2(item.sizeDelta.x, itemHeight);
        content.sizeDelta = new Vector2(content.sizeDelta.x, itemHeight + Margin);

        if (check != null)
        {
            float limit = itemHeight * 0.8f;
            check.sizeDelta = new Vector2(Mathf.Min(refit.baseCheckSize.x, limit), Mathf.Min(refit.baseCheckSize.y, limit));
        }

        // Template는 가로만 늘어나고 세로는 앵커가 한 점이라 sizeDelta.y가 곧 목록 높이다.
        RectTransform template = dropdown.template;
        template.sizeDelta = new Vector2(template.sizeDelta.x, itemHeight * visible + Margin);
    }

    // 드롭다운 위/아래 중 화면(루트 캔버스) 여유가 큰 쪽의 높이를 Template 로컬 단위로 돌려준다. 알 수 없으면 0.
    static float AvailableHeight(TMP_Dropdown dropdown)
    {
        if (!dropdown.gameObject.activeInHierarchy) return 0f;

        Canvas canvas = dropdown.GetComponentInParent<Canvas>();
        if (canvas == null) return 0f;
        canvas = canvas.rootCanvas;

        Vector3[] canvasCorners = new Vector3[4];
        Vector3[] dropdownCorners = new Vector3[4];
        ((RectTransform)canvas.transform).GetWorldCorners(canvasCorners);
        ((RectTransform)dropdown.transform).GetWorldCorners(dropdownCorners);

        // 코너 0 = 왼쪽 아래, 1 = 왼쪽 위
        float below = dropdownCorners[0].y - canvasCorners[0].y;
        float above = canvasCorners[1].y - dropdownCorners[1].y;
        float scale = Mathf.Max(0.0001f, dropdown.template.lossyScale.y);
        return Mathf.Max(below, above) / scale - ScreenPadding;
    }

    static float HeightOf(RectTransform rt)
    {
        if (rt == null) return 0f;
        return rt.rect.height > 1f ? rt.rect.height : rt.sizeDelta.y;
    }

    // Template 아래에서 Toggle이 붙은 오브젝트가 "항목(Item)"이다. (Unity 매뉴얼: 템플릿에는 Toggle이 있는 항목이 정확히 1개)
    static RectTransform FindItemRect(TMP_Dropdown dropdown)
    {
        Toggle toggle = dropdown.template.GetComponentInChildren<Toggle>(true);
        return toggle != null ? toggle.transform as RectTransform : null;
    }
}

// 프리팹 원본 값을 기억하고, 클릭(Show) 직전에 FitTemplate을 다시 호출한다.
// PointerDown은 TMP_Dropdown의 PointerClick(Show)보다 먼저 오고, 이 시점에는 패널이 활성화되어 위치/크기가 정확하다.
public class DropdownRefit : MonoBehaviour, IPointerDownHandler
{
    [HideInInspector] public bool captured;
    [HideInInspector] public float baseItemHeight;
    [HideInInspector] public Vector2 baseCheckSize;

    public void OnPointerDown(PointerEventData eventData)
    {
        var dropdown = GetComponent<TMP_Dropdown>();
        if (dropdown != null) DropdownUtil.FitTemplate(dropdown);
    }
}