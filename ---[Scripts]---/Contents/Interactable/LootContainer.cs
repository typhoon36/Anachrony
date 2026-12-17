using System.Collections.Generic;

/*
 * 루팅 대상(시체/상자) 내부의 서브 컨테이너 1개(주머니/조끼/배낭 등) 데이터.
 */
public class LootContainer
{
    public string Name;             // 그리드에 표시될 이름 ("주머니", "조끼", "배낭" 등)
    public float SearchDuration;    // 이 컨테이너를 여는 데 걸리는 수색 시간(초)
    public List<ItemData> Items;    // 수색 완료 시 루팅 그리드에 풀릴 아이템들

    // UI 렌더링에 필요한 추가 정보
    public ArmorItemData SourceArmor; // 시체가 입고 있던 원본 장비 데이터 (아이콘 참조용)
    public int Cols; // 그리드 가로 칸 수
    public int Rows; // 그리드 세로 칸 수

    // 한 번 수색을 마친 컨테이너인지 여부. 패널을 닫았다 다시 열어도(Release -> Setup) 덮개 없이 바로 열리게 한다.
    public bool IsSearched;

    public LootContainer(string name, float searchDuration, List<ItemData> items, ArmorItemData sourceArmor = null, int cols = 4, int rows = 4)
    {
        Name = name;
        SearchDuration = searchDuration;
        Items = items;
        SourceArmor = sourceArmor;
        Cols = cols;
        Rows = rows;
    }
}