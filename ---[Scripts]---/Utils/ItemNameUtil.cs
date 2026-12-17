/*
 * File: ItemNameUtil.cs
 * Desc : 아이템 표시 이름 조립 (커스텀 태그). FIR/보험은 UI_ItemBadge 아이콘으로 표시. 툴팁·상세정보·장착 슬롯이 공용으로 사용
 */
public static class ItemNameUtil
{
    public static string Build(ItemData item)
    {
        if (item == null) return "";

        string name = Loc.Get(item.itemName);
        if (!string.IsNullOrEmpty(item.customTag))
            name = $"<color=#66CCFF>[{item.customTag}]</color> {name}";
        return name;
    }
}