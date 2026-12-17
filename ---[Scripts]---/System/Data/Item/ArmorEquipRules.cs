using UnityEngine;

/*
 * File: ArmorEquipRules.cs
 * Desc : 방어구 동시 장착 제한 규칙 (한 곳에서만 관리)
 *        - 방탄 리그(Vest + armorClass > 0, 3020~3023)는 방탄복(Chest)과 동시에 장착할 수 없다.
 *        - 일반(비방탄) 리그는 방탄복과 함께 입을 수 있다.
 */
public static class ArmorEquipRules
{
    public const string ConflictMessage = "방탄 리그는 방탄복과 동시에 장착할 수 없습니다.";

    public static bool IsArmoredRig(ArmorItemData a)
        => a != null && a.armorType == Define.ArmorType.Vest && a.armorClass > 0;

    /// <summary>
    /// incoming을 장착하면 현재 장착 중인 다른 방어구와 충돌하는지.
    /// </summary>
    public static bool HasConflict(ArmorItemData incoming)
    {
        if (incoming == null || Managers.Game == null) return false;

        var current = Managers.Game.CurrentArmor;
        if (current == null) return false;

        if (IsArmoredRig(incoming))
            return current.TryGetValue(Define.ArmorType.Chest, out ArmorItemData chest) && chest != null;

        if (incoming.armorType == Define.ArmorType.Chest)
            return current.TryGetValue(Define.ArmorType.Vest, out ArmorItemData rig) && IsArmoredRig(rig);

        return false;
    }
}