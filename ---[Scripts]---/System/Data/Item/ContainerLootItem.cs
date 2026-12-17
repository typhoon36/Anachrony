/*
 * 루팅 그리드에 LootContainer(주머니/조끼/배낭 등) 하나를 자리표시로 넣기 위한 가짜 ItemData.
 * 실제로 인벤토리에 들어가거나 저장되지 않고, UI_InvenPopup.OpenLoot()에서 만들어졌다가
 * 수색 완료 즉시 제거된다 (UI_GridItem.SetUnsearched/OnSearchCompleted 재사용).
 */
public class ContainerLootItem : ItemData
{
    public LootContainer SourceContainer;

    public ContainerLootItem(LootContainer source)
    {
        SourceContainer = source;
        itemName = source.Name;
        itemType = Define.ItemType.Unknown;
        gridWidth = 2;
        gridHeight = 2;
        itemDesc = Loc.Format("{0} 수색 중...", Loc.Get(source.Name));
    }
}