using System;
using System.Collections.Generic;
using UnityEngine;

/*
 * 방어구 아이템 데이터
 */

[Serializable]
public class ArmorItemData : EquipmentData, IRepairable
{
    public Define.ArmorType armorType = Define.ArmorType.Unknown;
    public int armorClass = 0;
    public int durability = 100;
    public int maxDurability = 100;
    public List<Define.BodyPart> coveredParts = new List<Define.BodyPart>();
    public Define.ArmorMaterial material = Define.ArmorMaterial.Unknown;

    // 파괴율(0~1). 값이 클수록 같은 피격 데미지에도 내구도가 더 크게 깎인다.
    public float destructibility = 1f;

    // 관통 실패(비관통) 시 그래도 전달되는 피해 비율(0~1). CombatMath에서 하드코딩됐던
    // 0.15f를 아이템별로 대체하기 위한 필드. 시트에 값이 없으면 기존 기본값 0.15f로 폴백.
    public float bluntThroughput = 0.15f;

    // 인체공학 페널티(무기 조작감에 영향, 음수일수록 나쁨).
    public int ergonomics = 0;

    // 회전 속도 페널티(마우스 감도에 영향, 음수일수록 나쁨).
    public int turnSpeed = 0;

    // ── 부위(파츠)별 개별 내구도 ──────────────────────────────────────────
    // Dictionary는 JsonUtility로 저장이 안 되므로 리스트+Serializable 엔트리로 구성.
    [Serializable]
    public class PartDurabilityEntry
    {
        public Define.BodyPart part;
        public int durability;
    }

    public List<PartDurabilityEntry> partDurabilities = new List<PartDurabilityEntry>();

    /// <summary>
    /// 최초 접근 시 coveredParts 각각을 내구도 값으로 채워 마이그레이션한다.
    /// </summary>
    void EnsurePartDurabilities()
    {
        if (partDurabilities.Count > 0) return;

        foreach (Define.BodyPart part in coveredParts)
        {
            partDurabilities.Add(new PartDurabilityEntry { part = part, durability = this.durability });
        }
    }

    public int GetPartDurability(Define.BodyPart part)
    {
        EnsurePartDurabilities();
        PartDurabilityEntry e = partDurabilities.Find(x => x.part == part);
        return e != null ? e.durability : this.durability;
    }

    public void SetPartDurability(Define.BodyPart part, int value)
    {
        EnsurePartDurabilities();
        value = Mathf.Clamp(value, 0, maxDurability);

        PartDurabilityEntry e = partDurabilities.Find(x => x.part == part);
        if (e != null) e.durability = value;
        else partDurabilities.Add(new PartDurabilityEntry { part = part, durability = value });
    }

    // 특정 부위만 내구도를 소모시킨다 (예: 흉부 피격 시 등판/어깨 파츠는 그대로 유지).
    public void DamagePart(Define.BodyPart part, int amount)
    {
        if (amount <= 0) return;
        SetPartDurability(part, GetPartDurability(part) - amount);
    }

    // 가장 닳은 파츠 기준 요약치. 인벤토리 아이콘/한 줄 요약처럼 부위별로 나눠 보여주기 어려운 곳에서 사용.
    public int MinPartDurability()
    {
        EnsurePartDurabilities();
        if (partDurabilities.Count == 0) return durability;

        int min = maxDurability;
        foreach (PartDurabilityEntry e in partDurabilities)
            min = Mathf.Min(min, e.durability);
        return min;
    }

    public int moveSpeed = 0;

    // 조끼(Vest)/배낭(Backpack)일 때 실제 수납 그리드 크기. 0이면 아래 기본값으로 폴백.
    public int containerCols = 0;
    public int containerRows = 0;

    // 블록 레이아웃. 
    public string containerLayout = "";

    public List<RectInt> ParseLayout()
    {
        string layout = containerLayout;

        // 복제본/예전 세이브는 레이아웃 문자열이 비어 있을 수 있으므로 원본(시트) 데이터에서 다시 찾는다.
        if (string.IsNullOrWhiteSpace(layout)
            && Managers.Data.Item.TryGetValue(id, out ItemData master)
            && master is ArmorItemData masterArmor)
        {
            layout = masterArmor.containerLayout;
        }

        if (string.IsNullOrWhiteSpace(layout)) return null;

        List<RectInt> list = new List<RectInt>();
        foreach (string token in layout.Split(';'))
        {
            string[] p = token.Split(',');
            if (p.Length != 4) continue;
            if (int.TryParse(p[0].Trim(), out int x) && int.TryParse(p[1].Trim(), out int y) &&
                int.TryParse(p[2].Trim(), out int w) && int.TryParse(p[3].Trim(), out int h) && w > 0 && h > 0)
                list.Add(new RectInt(x, y, w, h));
        }
        return list.Count > 0 ? list : null;
    }

    // 데이터에 값이 없을 때 쓰는 기본 용량 (UI_InvenPopup, InventoryService 공용 - 여기 한 곳에서만 관리)
    public const int DefaultRigCols = 4, DefaultRigRows = 2;
    public const int DefaultBackpackCols = 10, DefaultBackpackRows = 9;
    public const int DefaultSecureContainerCols = 2, DefaultSecureContainerRows = 2; // 기존 고정 파우치(2x2)와 동일한 기본값 유지

    // ── 컨테이너 내용물 ───────────────────────────────────────────────────────
    // 장착하지 않은 조끼/배낭/파우치도 아이템을 품을 수 있게 하는 저장소 (타르코프 방식).
    // 장착 중에는 인벤토리 그리드가 실제 저장소이므로 이 목록은 비어 있고,
    // 장착 해제/더블클릭 창에서만 채워진다. JsonUtility는 다형성/재귀를 못 쓰므로 구체 타입별 리스트 사용.
    // 중첩 가방은 armorJson(문자열) 안에 가방의 JSON을 다시 담는 방식으로 직렬화한다.
    [Serializable]
    public class ContainerContents : ISerializationCallbackReceiver
    {
        public List<UseItemData> use = new List<UseItemData>();
        public List<WeaponItemData> weapon = new List<WeaponItemData>();
        public List<AmmoItemData> ammo = new List<AmmoItemData>();
        public List<MagazineItemData> magazine = new List<MagazineItemData>();
        public List<KeyItemData> key = new List<KeyItemData>();
        public List<JunkItemData> junk = new List<JunkItemData>();

        // 방어구 전체(헬멧/방탄복 등 + 가방·리그·파우치 같은 중첩 가방). 중첩 가방은 내용물도 함께 따라간다.
        // List<ArmorItemData>를 그대로 직렬화하면 ArmorItemData -> ContainerContents -> ArmorItemData 타입 순환이 생겨
        // "Serialization depth limit 10 exceeded"가 나므로, 런타임 목록은 직렬화에서 빼고 JSON 문자열로만 저장한다.
        [NonSerialized] public List<ArmorItemData> armor = new List<ArmorItemData>();
        [SerializeField] List<string> armorJson = new List<string>();

        public void OnBeforeSerialize()
        {
            if (armorJson == null) armorJson = new List<string>();
            armorJson.Clear();
            if (armor == null) return;

            foreach (ArmorItemData a in armor)
                if (a != null) armorJson.Add(JsonUtility.ToJson(a));
        }

        public void OnAfterDeserialize()
        {
            armor = new List<ArmorItemData>();
            if (armorJson == null) return;

            foreach (string json in armorJson)
            {
                if (string.IsNullOrEmpty(json)) continue;
                ArmorItemData a = JsonUtility.FromJson<ArmorItemData>(json);
                if (a != null) armor.Add(a);
            }
        }

        public int Count => use.Count + weapon.Count + ammo.Count + magazine.Count + key.Count + junk.Count + (armor?.Count ?? 0);

        public static bool CanStore(ItemData item)
            => item is UseItemData || item is WeaponItemData || item is AmmoItemData
            || item is MagazineItemData || item is KeyItemData || item is JunkItemData
            || item is ArmorItemData;

        /// <summary>
        /// owner 가방에 item을 넣을 수 있는지. 자기 자신이나, 자기 내용물 안에 owner가 들어 있는 가방(순환)은 막는다.
        /// </summary>
        public static bool CanStoreInto(ArmorItemData owner, ItemData item)
        {
            if (!CanStore(item)) return false;
            if (item is ArmorItemData bag && owner != null && (bag == owner || bag.ContainsBag(owner))) return false;
            return true;
        }

        public bool Add(ItemData item)
        {
            if (item is UseItemData u) use.Add(u);
            else if (item is WeaponItemData w) weapon.Add(w);
            else if (item is AmmoItemData a) ammo.Add(a);
            else if (item is MagazineItemData m) magazine.Add(m);
            else if (item is KeyItemData k) key.Add(k);
            else if (item is JunkItemData j) junk.Add(j);
            else if (item is ArmorItemData ar) (armor ??= new List<ArmorItemData>()).Add(ar);
            else return false;
            return true;
        }

        public void Clear()
        {
            use.Clear(); weapon.Clear(); ammo.Clear(); magazine.Clear(); key.Clear(); junk.Clear(); armor?.Clear();
        }

        public List<ItemData> ToList()
        {
            List<ItemData> list = new List<ItemData>(Count);
            list.AddRange(use); list.AddRange(weapon); list.AddRange(ammo);
            list.AddRange(magazine); list.AddRange(key); list.AddRange(junk); if (armor != null) list.AddRange(armor);
            return list;
        }

        public ContainerContents DeepClone()
        {
            ContainerContents copy = new ContainerContents();
            foreach (ItemData item in ToList())
            {
                ItemData c = item.ItemClone();
                if (c == null) continue;
                c.itemCount = item.itemCount;
                c.isFoundInRaid = item.isFoundInRaid;
                c.isInsured = item.isInsured;
                c.gridPlaced = item.gridPlaced; c.gridCol = item.gridCol;
                c.gridRow = item.gridRow; c.gridRotated = item.gridRotated;
                copy.Add(c);
            }
            return copy;
        }
    }

    public ContainerContents contents = new ContainerContents();
    public ContainerContents Contents => contents ??= new ContainerContents();

    /// <summary>
    /// 이 장비가 수납 공간을 가지면 true. 데이터에 크기가 없으면 타입별 기본 용량을 쓴다.
    /// (일반 방탄복/헬멧 등은 false → 더블클릭 창이 열리지 않는다)
    /// </summary>
    public bool TryGetContainerSize(out int cols, out int rows)
    {
        cols = containerCols;
        rows = containerRows;
        if (cols > 0 && rows > 0) return true;

        switch (armorType)
        {
            case Define.ArmorType.Vest: cols = DefaultRigCols; rows = DefaultRigRows; return true;
            case Define.ArmorType.Backpack: cols = DefaultBackpackCols; rows = DefaultBackpackRows; return true;
            case Define.ArmorType.SecureContainer: cols = DefaultSecureContainerCols; rows = DefaultSecureContainerRows; return true;
        }
        cols = rows = 0;
        return false;
    }

    /// <summary>수납 공간(조끼/배낭/파우치)을 가진 장비인지.</summary>
    public bool HasContainer => TryGetContainerSize(out _, out _);

    /// <summary>
    /// 장착하지 않은 상태(contents 저장)에서 item이 들어갈 빈 자리를 찾는다.
    /// 블록 레이아웃과 이미 들어 있는 아이템의 배치(gridCol/gridRow/gridRotated)를 그대로 반영한다.
    /// </summary>
    public bool TryFindContentsSpace(ItemData item, out int col, out int row, out bool rotated)
    {
        col = row = 0; rotated = false;
        if (item == null || item == this || item.isQuestItem) return false;
        if (!ContainerContents.CanStoreInto(this, item)) return false;
        if (!TryGetContainerSize(out int cols, out int rows)) return false;

        // 칸별 블록 번호 (-1 = 사용 불가). 레이아웃이 없으면 전체가 하나의 블록.
        int[,] block = new int[cols, rows];
        List<RectInt> layout = ParseLayout();
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                block[c, r] = layout == null ? 0 : -1;

        if (layout != null)
        {
            for (int i = 0; i < layout.Count; i++)
            {
                RectInt rect = layout[i];
                for (int r = rect.y; r < rect.y + rect.height && r < rows; r++)
                    for (int c = rect.x; c < rect.x + rect.width && c < cols; c++)
                        if (c >= 0 && r >= 0) block[c, r] = i;
            }
        }

        // 이미 들어 있는 아이템이 차지한 칸
        bool[,] occupied = new bool[cols, rows];
        foreach (ItemData stored in Contents.ToList())
        {
            if (stored == null || !stored.gridPlaced) continue;
            int sw = stored.gridRotated ? stored.gridHeight : stored.gridWidth;
            int sh = stored.gridRotated ? stored.gridWidth : stored.gridHeight;
            for (int r = stored.gridRow; r < stored.gridRow + sh && r < rows; r++)
                for (int c = stored.gridCol; c < stored.gridCol + sw && c < cols; c++)
                    if (c >= 0 && r >= 0) occupied[c, r] = true;
        }

        for (int pass = 0; pass < 2; pass++)
        {
            bool rot = pass == 1;
            if (rot && item.gridWidth == item.gridHeight) break;
            int w = rot ? item.gridHeight : item.gridWidth;
            int h = rot ? item.gridWidth : item.gridHeight;

            for (int r = 0; r <= rows - h; r++)
                for (int c = 0; c <= cols - w; c++)
                {
                    int id = block[c, r];
                    if (id < 0) continue;

                    bool fits = true;
                    for (int rr = r; rr < r + h && fits; rr++)
                        for (int cc = c; cc < c + w; cc++)
                            if (block[cc, rr] != id || occupied[cc, rr]) { fits = false; break; }

                    if (!fits) continue;
                    col = c; row = r; rotated = rot;
                    return true;
                }
        }
        return false;
    }

    /// <summary>이 가방의 내용물(중첩 포함) 안에 target 가방이 들어 있는지.</summary>
    public bool ContainsBag(ArmorItemData target)
    {
        if (target == null || contents?.armor == null) return false;

        foreach (ArmorItemData inner in contents.armor)
        {
            if (inner == null) continue;
            if (inner == target || inner.ContainsBag(target)) return true;
        }
        return false;
    }

    public bool CanReceive(ItemData item) => TryFindContentsSpace(item, out _, out _, out _);

    /// <summary>contents에 직접 넣는다(창이 닫혀 있을 때). 자리가 없으면 false.</summary>
    public bool StoreInContents(ItemData item)
    {
        if (!TryFindContentsSpace(item, out int col, out int row, out bool rotated)) return false;

        item.gridPlaced = true;
        item.gridCol = col;
        item.gridRow = row;
        item.gridRotated = rotated;
        return Contents.Add(item);
    }

    [NonSerialized] public List<GameObject> charEquipment;

    public bool NeedsRepair()
    {
        EnsurePartDurabilities();
        return MinPartDurability() < maxDurability;
    }
    public int CurrentRepairValue() { EnsurePartDurabilities(); return MinPartDurability(); }
    public int MaxRepairValue() => maxDurability;

    // 커버하는 모든 파츠의 부족분을 합산해서 비용을 낸다 (전 파츠 일괄 수리).
    public int RepairCost(TraderData trader, int targetValue)
    {
        EnsurePartDurabilities();
        if (maxDurability <= 0 || partDurabilities.Count == 0) return 0;

        int target = Mathf.Clamp(targetValue, 0, maxDurability);
        int totalMissing = 0;
        foreach (PartDurabilityEntry e in partDurabilities)
            totalMissing += Mathf.Max(0, target - e.durability);
        if (totalMissing <= 0) return 0;

        float ratio = (float)totalMissing / (maxDurability * partDurabilities.Count);
        float multiplier = RepairRules.RepairCostMultiplier(trader);
        return Mathf.Max(1, Mathf.CeilToInt(itemPrice * ratio * multiplier));
    }

    public void ApplyRepair(TraderData trader, int targetValue)
    {
        EnsurePartDurabilities();
        int current = MinPartDurability();
        int target = Mathf.Clamp(targetValue, current, maxDurability);
        int points = target - current;
        if (points <= 0) return;

        int loss = RepairRules.RollArmorLoss(this, trader, points);
        int newMax = Mathf.Max(1, maxDurability - loss);
        foreach (PartDurabilityEntry e in partDurabilities)
            e.durability = Mathf.Min(Mathf.Max(e.durability, target), newMax);

        maxDurability = newMax;
        durability = MinPartDurability();
    }

    public int RepairCost(TraderData trader = null) => RepairCost(trader, maxDurability);
    public void ApplyRepair(TraderData trader = null) => ApplyRepair(trader, maxDurability);

    public ArmorItemData ArmorClone()
    {
        ArmorItemData armor = new ArmorItemData();

        (this as EquipmentData).EquipmentClone(armor);

        armor.armorType = this.armorType;
        armor.armorClass = this.armorClass;
        armor.durability = this.durability;
        armor.maxDurability = this.maxDurability;
        armor.coveredParts = this.coveredParts;
        armor.moveSpeed = this.moveSpeed;
        armor.containerCols = this.containerCols;
        armor.containerRows = this.containerRows;
        armor.containerLayout = this.containerLayout;

        armor.material = this.material;
        armor.destructibility = this.destructibility;
        armor.bluntThroughput = this.bluntThroughput;
        armor.ergonomics = this.ergonomics;
        armor.turnSpeed = this.turnSpeed;

        armor.charEquipment = this.charEquipment;
        armor.contents = Contents.DeepClone();

        armor.partDurabilities = new List<PartDurabilityEntry>();

        foreach (PartDurabilityEntry e in this.partDurabilities)
        {
            armor.partDurabilities.Add
            (
                new PartDurabilityEntry
                {
                    part = e.part,
                    durability = e.durability
                }
            );
        }
        return armor;
    }
}