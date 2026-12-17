using System;
using System.Collections.Generic;
using UnityEngine;

/*
 * File : ItemDataLoader.cs
 * Desc : 아이템 관련 마스터 데이터(사용/무기/방어구/탄약/탄창/열쇠/잡템)를 파싱하고 보관한다.
 */
public sealed class ItemDataLoader
{
    /// <summary>
    /// 아이템 데이터 목록입니다.
    /// </summary>
    public Dictionary<int, ItemData> Items { get; private set; }

    /// <summary>
    /// 드롭 테이블 목록입니다.
    /// </summary>
    public Dictionary<int, List<DropItemData>> DropItems
    {
        get;
        private set;
    }

    /// <summary>
    /// 아이템 데이터를 초기화합니다.
    /// </summary>
    public ItemDataLoader()
    {
        Reset();
    }

    /// <summary>
    /// 아이템 데이터와 드롭 데이터를 초기화합니다.
    /// </summary>
    public void Reset()
    {
        Items = new Dictionary<int, ItemData>();
        DropItems = new Dictionary<int, List<DropItemData>>();
    }

    /// <summary>
    /// 아이템 관련 시트를 파싱합니다.
    /// </summary>
    public bool TryLoad(string dataNumber, string data)
    {
        switch (dataNumber)
        {
            case Define.UseItemNumber:
                LoadUseItems(data);
                return true;

            case Define.JunkItemNumber:
                LoadJunkItems(data);
                return true;

            case Define.WeaponItemNumber:
                LoadWeaponItems(data);
                return true;

            case Define.ArmorItemNumber:
                LoadArmorItems(data);
                return true;

            case Define.AmmoItemNumber:
                LoadAmmoItems(data);
                return true;

            case Define.MagazineNumber:
                LoadMagazineItems(data);
                return true;

            case Define.DropItemNumber:
                LoadDropItems(data);
                return true;

            case Define.KeyItemNumber:
                LoadKeyItems(data);
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// CSV 행을 순회합니다.
    /// </summary>
    void ForEachRow(
        string data,
        Action<int, string[]> onRow)
    {
        List<string> lines = CsvParser.SplitLines(data);

        for (int rowIndex = 1;
             rowIndex < lines.Count;
             rowIndex++)
        {
            try
            {
                string[] row =
                    CsvParser.ParseLine(lines[rowIndex]);

                if (row.Length == 0 ||
                    string.IsNullOrEmpty(row[0]))
                {
                    continue;
                }

                onRow(rowIndex, row);
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    $"[ItemDataLoader] row {rowIndex} 파싱 실패: " +
                    $"{exception}");
            }
        }
    }

    /// <summary>
    /// 다중 통화 가격을 적용합니다.
    /// </summary>
    void ApplyCurrencyPrices(
        ItemData item,
        string[] row,
        int eurColumn,
        int usdColumn)
    {
        if (item.itemPrice > 0)
        {
            item.itemPrices[Define.Currency.Credit] =
                item.itemPrice;
        }

        if (row.Length > eurColumn)
        {
            int eur =
                CsvValueParser.ParseInt(row[eurColumn]);

            if (eur > 0)
            {
                item.itemPrices[
                    Define.Currency.TetherCoin] = eur;
            }
        }

        if (row.Length > usdColumn)
        {
            int usd =
                CsvValueParser.ParseInt(row[usdColumn]);

            if (usd > 0)
            {
                item.itemPrices[
                    Define.Currency.ChronoChip] = usd;
            }
        }
    }

    /// <summary>
    /// UseItemData 시트의 MaxStack 열(한 칸에 겹칠 수 있는 최대 개수)을 읽습니다.
    /// 열이 없거나 비어 있거나 0 이하이면 기존 기본값(99)을 씁니다.
    /// </summary>
    static int ParseMaxStack(string[] row, int index, int fallback = 99)
    {
        if (row.Length <= index) return fallback;

        int value = CsvValueParser.ParseInt(row[index]);
        return value > 0 ? value : fallback;
    }

    /// <summary>
    /// 사용 아이템 데이터를 로드합니다.
    /// </summary>
    void LoadUseItems(string data)
    {
        ForEachRow(data, (rowIndex, row) =>
        {
            UseItemData item = new UseItemData
            {
                id = CsvValueParser.ParseInt(row[0]),
                itemName = row.Length > 1 ? row[1] : string.Empty,
                useType = (Define.UseType)CsvValueParser.ParseInt(
                    row.Length > 2 ? row[2] : "0"),
                useValue = CsvValueParser.ParseInt(
                    row.Length > 3 ? row[3] : "0"),
                maxUseValue = CsvValueParser.ParseInt(
                    row.Length > 4 ? row[4] : "0"),
                itemPrice = CsvValueParser.ParseInt(
                    row.Length > 5 ? row[5] : "0"),
                itemDesc = row.Length > 6 ? row[6] : string.Empty,
                itemMaxCount = ParseMaxStack(row, 18),
                itemIcon = row.Length > 7
                    ? LoadItemIcon("UseItem|Use", row[7])
                    : null,
                itemObject = row.Length > 8
                    ? Managers.Resource.Load<GameObject>(
                        "Prefabs/Object/Use/" + row[8])
                    : null,
                itemType = Define.ItemType.Use,
                gridWidth = row.Length > 9
                    ? CsvValueParser.ParseInt(row[9])
                    : 1,
                gridHeight = row.Length > 10
                    ? CsvValueParser.ParseInt(row[10])
                    : 1,
                subEffectType = (Define.UseType)CsvValueParser.ParseInt(
                    row.Length > 11 ? row[11] : "0"),
                subEffectValue = CsvValueParser.ParseInt(
                    row.Length > 12 ? row[12] : "0"),
                stimBuffDuration = CsvValueParser.ParseFloat(
                    row.Length > 13 ? row[13] : "0"),
                stimSideEffectDuration = CsvValueParser.ParseFloat(
                    row.Length > 14 ? row[14] : "0"),
                tourniquetDuration = CsvValueParser.ParseFloat(
                    row.Length > 15 ? row[15] : "0"),
            };

            item.currentValue = item.maxUseValue;
            ApplyCurrencyPrices(item, row, 16, 17);
            Items.Add(item.id, item);
        });
    }

    /// <summary>
    /// 잡동사니 아이템 데이터를 로드합니다.
    /// </summary>
    void LoadJunkItems(string data)
    {
        ForEachRow(data, (rowIndex, row) =>
        {
            JunkItemData item = new JunkItemData
            {
                id = CsvValueParser.ParseInt(row[0]),
                itemName = row.Length > 1 ? row[1] : string.Empty,
                itemPrice = CsvValueParser.ParseInt(
                    row.Length > 2 ? row[2] : "0"),
                itemDesc = row.Length > 3 ? row[3] : string.Empty,
                itemIcon = row.Length > 4
                    ? LoadItemIcon("JunkItem|Junk", row[4])
                    : null,
                itemObject = row.Length > 5
                    ? Managers.Resource.Load<GameObject>(
                        "Prefabs/Object/Junk/" + row[5])
                    : null,
                itemType = Define.ItemType.Junk,
                itemMaxCount = 99,
                gridWidth = row.Length > 6
                    ? CsvValueParser.ParseInt(row[6])
                    : 1,
                gridHeight = row.Length > 7
                    ? CsvValueParser.ParseInt(row[7])
                    : 1,
            };

            ApplyCurrencyPrices(item, row, 8, 9);
            Items.Add(item.id, item);
        });
    }

    /// <summary>
    /// Resources/Art/UI/Item/{folder}/ 에서 아이콘을 읽습니다.
    /// 앞뒤 공백을 제거하고, 실패하면 대체 파일명을 차례로 시도합니다.
    /// 모두 실패하면 시도한 경로를 경고로 남깁니다.
    /// </summary>
    static Sprite LoadItemIcon(string folders, string fileName, params string[] altNames)
    {
        string name = fileName == null ? string.Empty : fileName.Trim();
        if (name.Length == 0) return null;

        // folders는 "UseItem|Use"처럼 '|'로 후보 폴더를 나열한다.
        foreach (string folder in folders.Split('|'))
        {
            Sprite sprite = Managers.Resource.Load<Sprite>($"Art/UI/Item/{folder}/{name}");
            if (sprite != null) return sprite;

            foreach (string alt in altNames)
            {
                sprite = Managers.Resource.Load<Sprite>($"Art/UI/Item/{folder}/{alt}");
                if (sprite != null) return sprite;
            }
        }

        UnityEngine.Debug.LogWarning($"[ItemDataLoader] 아이콘 로드 실패: Resources/Art/UI/Item/({folders})/{name}");
        return null;
    }

    /// <summary>
    /// 무기 데이터를 로드합니다.
    /// </summary>
    void LoadWeaponItems(string data)
    {
        ForEachRow(data, (rowIndex, row) =>
        {
            WeaponItemData item = new WeaponItemData
            {
                id = CsvValueParser.ParseInt(row[0]),
                itemName = row.Length > 1 ? row[1] : string.Empty,
                weaponType = (Define.WeaponType)CsvValueParser.ParseInt(
                    row.Length > 2 ? row[2] : "0"),
                itemPrice = CsvValueParser.ParseInt(
                    row.Length > 3 ? row[3] : "0"),
                itemDesc = row.Length > 4 ? row[4] : string.Empty,
                itemMaxCount = 1,
                itemIcon = row.Length > 5
                    ? LoadItemIcon("Weapon", row[5],
                        "W_" + row[5].Trim().Replace(' ', '_'))
                    : null,
                itemObject = row.Length > 6
                    ? Managers.Resource.Load<GameObject>(
                        "Prefabs/Object/Weapon/" + row[6])
                    : null,
                itemType = Define.ItemType.Weapon,
                gridWidth = row.Length > 7
                    ? CsvValueParser.ParseInt(row[7])
                    : 1,
                gridHeight = row.Length > 8
                    ? CsvValueParser.ParseInt(row[8])
                    : 1,
                caliber = row.Length > 13
                    ? row[13]
                    : string.Empty,
                defaultMagId = row.Length > 14
                    ? CsvValueParser.ParseInt(row[14])
                    : -1,
                weight = row.Length > 15
                    ? CsvValueParser.ParseFloat(row[15])
                    : 0f,
                baseErgonomics = row.Length > 16
                    ? CsvValueParser.ParseFloat(row[16])
                    : 0f,
                baseRecoilModifierPercent = row.Length > 17
                    ? CsvValueParser.ParseFloat(row[17])
                    : 0f,
            };

            Items.Add(item.id, item);
            ApplyCurrencyPrices(item, row, 11, 12);
        });
    }

    /// <summary>
    /// 탄약 데이터를 로드합니다.
    /// </summary>
    void LoadAmmoItems(string data)
    {
        ForEachRow(data, (rowIndex, row) =>
        {
            AmmoItemData item = new AmmoItemData
            {
                id = CsvValueParser.ParseInt(row[0]),
                itemName = row.Length > 1 ? row[1] : string.Empty,
                caliber = row.Length > 2 ? row[2] : string.Empty,
                damage = CsvValueParser.ParseInt(
                    row.Length > 3 ? row[3] : "0"),
                penetration = CsvValueParser.ParseInt(
                    row.Length > 4 ? row[4] : "0"),
                armorDamage = CsvValueParser.ParseInt(
                    row.Length > 5 ? row[5] : "0"),
                bleedChance = CsvValueParser.ParseFloat(
                    row.Length > 6 ? row[6] : "0"),
                heavyBleedChance = CsvValueParser.ParseFloat(
                    row.Length > 7 ? row[7] : "0"),
                itemPrice = CsvValueParser.ParseInt(
                    row.Length > 8 ? row[8] : "0"),
                itemDesc = row.Length > 9 ? row[9] : string.Empty,
                itemMaxCount = 99,
                itemIcon = row.Length > 10
                    ? Managers.Resource.Load<Sprite>(
                        "Art/UI/Item/Ammo/" + row[10])
                    : null,
                itemObject = row.Length > 11 &&
                             !string.IsNullOrEmpty(row[11])
                    ? Managers.Resource.Load<GameObject>(
                        "Prefabs/Object/Ammo/" + row[11])
                    : null,
                itemType = Define.ItemType.Ammo,
                gridWidth = row.Length > 12
                    ? CsvValueParser.ParseInt(row[12])
                    : 1,
                gridHeight = row.Length > 13
                    ? CsvValueParser.ParseInt(row[13])
                    : 1,
                weight = row.Length > 14
                    ? CsvValueParser.ParseFloat(row[14])
                    : 0f,
            };

            ApplyCurrencyPrices(item, row, 15, 16);
            Items.Add(item.id, item);
        });
    }

    /// <summary>
    /// 탄창 데이터를 로드합니다.
    /// </summary>
    void LoadMagazineItems(string data)
    {
        ForEachRow(data, (rowIndex, row) =>
        {
            MagazineItemData item = new MagazineItemData
            {
                id = CsvValueParser.ParseInt(row[0]),
                itemName = row.Length > 1 ? row[1] : string.Empty,
                caliber = row.Length > 2 ? row[2] : string.Empty,
                capacity = CsvValueParser.ParseInt(
                    row.Length > 3 ? row[3] : "0"),
                itemPrice = CsvValueParser.ParseInt(
                    row.Length > 4 ? row[4] : "0"),
                itemDesc = row.Length > 5 ? row[5] : string.Empty,
                itemMaxCount = 1,
                itemIcon = row.Length > 6
                    ? LoadItemIcon("Mag|Magazine", row[6])
                    : null,
                itemObject = row.Length > 7
                    ? Managers.Resource.Load<GameObject>(
                        "Prefabs/Object/Mag/" + row[7])
                    : null,
                itemType = Define.ItemType.Magazine,
                gridWidth = row.Length > 8
                    ? CsvValueParser.ParseInt(row[8])
                    : 1,
                gridHeight = row.Length > 9
                    ? CsvValueParser.ParseInt(row[9])
                    : 1,
                loadedAmmoId = -1,
                currentAmmoCount = 0,
                weight = row.Length > 12
                    ? CsvValueParser.ParseFloat(row[12])
                    : 0f,
            };

            if (row.Length > 13 &&
                !string.IsNullOrEmpty(row[13]))
            {
                foreach (string weaponId in row[13].Split('|'))
                {
                    if (int.TryParse(
                        weaponId.Trim(),
                        out int parsedId))
                    {
                        item.compatibleWeaponIds.Add(parsedId);
                    }
                }
            }

            ApplyCurrencyPrices(item, row, 10, 11);
            Items.Add(item.id, item);
        });
    }

    /// <summary>
    /// 방어구 데이터를 로드합니다.
    /// </summary>
    void LoadArmorItems(string data)
    {
        ForEachRow(data, (rowIndex, row) =>
        {
            int id = CsvValueParser.ParseInt(row[0]);

            ArmorItemData item =
                Items.ContainsKey(id) &&
                Items[id] is ArmorItemData existing
                    ? existing
                    : new ArmorItemData();

            item.id = id;
            item.itemName = row.Length > 1 ? row[1] : string.Empty;
            item.armorType = (Define.ArmorType)CsvValueParser.ParseInt(
                row.Length > 2 ? row[2] : "0");
            item.itemPrice = CsvValueParser.ParseInt(
                row.Length > 3 ? row[3] : "0");
            item.armorClass = CsvValueParser.ParseInt(
                row.Length > 4 ? row[4] : "0");
            item.moveSpeed = CsvValueParser.ParseInt(
                row.Length > 5 ? row[5] : "0");
            item.itemDesc = row.Length > 6 ? row[6] : string.Empty;
            item.itemMaxCount = 1;
            item.itemIcon = row.Length > 7 &&
                            !string.IsNullOrEmpty(row[7])
                ? LoadItemIcon("Armor", row[7])
                : null;
            item.itemObject = row.Length > 8 &&
                              !string.IsNullOrEmpty(row[8])
                ? Managers.Resource.Load<GameObject>(
                    "Prefabs/Object/Armor/" + row[8])
                : null;
            item.durability = CsvValueParser.ParseInt(
                row.Length > 9 ? row[9] : "0");
            item.maxDurability = CsvValueParser.ParseInt(
                row.Length > 9 ? row[9] : "0");
            item.weight = row.Length > 10
                ? CsvValueParser.ParseFloat(row[10])
                : 0f;
            item.itemType = Define.ItemType.Armor;
            item.gridWidth = row.Length > 12
                ? CsvValueParser.ParseInt(row[12])
                : 1;
            item.gridHeight = row.Length > 13
                ? CsvValueParser.ParseInt(row[13])
                : 1;

            item.coveredParts = new List<Define.BodyPart>();

            if (row.Length > 11 &&
                !string.IsNullOrEmpty(row[11]))
            {
                foreach (string part in row[11].Split('|'))
                {
                    if (Enum.TryParse(
                        part.Trim(),
                        out Define.BodyPart bodyPart))
                    {
                        item.coveredParts.Add(bodyPart);
                    }
                }
            }

            if (Items.ContainsKey(id) == false)
                Items.Add(id, item);

            ApplyCurrencyPrices(item, row, 15, 16);

            if (row.Length > 17 && Enum.TryParse(row[17].Trim(), out Define.ArmorMaterial material))
            {
                item.material = material;
            }

            if (row.Length > 18)
                item.destructibility =
                    CsvValueParser.ParseFloat(row[18]);

            if (row.Length > 19)
                item.bluntThroughput =
                    CsvValueParser.ParseFloat(row[19]);

            if (row.Length > 20)
                item.ergonomics =
                    CsvValueParser.ParseInt(row[20]);

            if (row.Length > 21)
                item.turnSpeed =
                    CsvValueParser.ParseInt(row[21]);

            // 보안 컨테이너 등 내부 수납 크기 (0이면 기본값 사용)
            if (row.Length > 22)
                item.containerCols =
                    CsvValueParser.ParseInt(row[22]);

            if (row.Length > 23)
                item.containerRows =
                    CsvValueParser.ParseInt(row[23]);

            // ArmorData 시트 마지막 열 "ContainerLayout" (블록 레이아웃, 비워두면 균일 격자)
            if (row.Length > 24)
                item.containerLayout = row[24].Trim().Trim('"');
        });
    }

    /// <summary>
    /// 드롭 테이블을 로드합니다.
    /// </summary>
    void LoadDropItems(string data)
    {
        DropItems = new Dictionary<int, List<DropItemData>>();

        ForEachRow(data, (rowIndex, row) =>
        {
            // ItemId 칸: "2001" 또는 "2001|2002|2003" (여러 개 중 하나 랜덤)
            List<int> candidates = new List<int>();
            string idField = row.Length > 1 ? row[1] : "0";

            foreach (string token in idField.Split('|'))
            {
                int id = CsvValueParser.ParseInt(token.Trim());
                if (id > 0) candidates.Add(id);
            }

            DropItemData item = new DropItemData
            {
                dropTableId = CsvValueParser.ParseInt(row[0]),
                itemId = candidates.Count > 0 ? candidates[0] : 0,
                itemIds = candidates.ToArray(),
                chance = CsvValueParser.ParseFloat(
                    row.Length > 2 ? row[2] : "0"),
                minCount = CsvValueParser.ParseInt(
                    row.Length > 3 ? row[3] : "0"),
                maxCount = CsvValueParser.ParseInt(
                    row.Length > 4 ? row[4] : "0"),
            };

            if (DropItems.ContainsKey(item.dropTableId) == false)
            {
                DropItems.Add(
                    item.dropTableId,
                    new List<DropItemData>());
            }

            DropItems[item.dropTableId].Add(item);
        });
    }

    /// <summary>
    /// 키 아이템 데이터를 로드합니다.
    /// </summary>
    void LoadKeyItems(string data)
    {
        ForEachRow(data, (rowIndex, row) =>
        {
            KeyItemData item = new KeyItemData
            {
                id = CsvValueParser.ParseInt(row[0]),
                itemName = row.Length > 1 ? row[1] : string.Empty,
                itemPrice = CsvValueParser.ParseInt(row.Length > 2 ? row[2] : "0"),
                itemDesc = row.Length > 3 ? row[3] : string.Empty,
                itemMaxCount = 99,
                itemIcon = row.Length > 4 ? LoadItemIcon("KeyItem|Key", row[4]) : null,
                itemObject = row.Length > 5
                    ? Managers.Resource.Load<GameObject>(
                        "Prefabs/Object/Key/" + row[5])
                    : null,
                itemType = Define.ItemType.Key,
                gridWidth = row.Length > 6
                    ? CsvValueParser.ParseInt(row[6])
                    : 1,
                gridHeight = row.Length > 7
                    ? CsvValueParser.ParseInt(row[7])
                    : 1,
            };

            ApplyCurrencyPrices(item, row, 8, 9);

            item.targetDoorId = row.Length > 10
                ? row[10].Trim()
                : string.Empty;
            item.maxUses = row.Length > 11 &&
                           !string.IsNullOrEmpty(row[11])
                ? CsvValueParser.ParseInt(row[11])
                : 1;

            Items.Add(item.id, item);
        });
    }
}