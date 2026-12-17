using TMPro;
using UnityEngine;

/*
 * File: UI_KillListRow.cs
 * Desc : 레이드 킬 목록 행
 */
public class UI_KillListRow : UI_Base
{
    enum Texts
    {
        IndexText,
        LocationText,
        TimeText,
        TargetNameText,
        StatusText,
        FactionText,
        WeaponText,
    }

    // 칸 폭에 비해 글자가 길어지면(긴 무기 이름, 장소 등) 줄바꿈 뒤 칸 높이를 넘거나 옆 칸을 침범해 잘렸다.
    // 글자 크기를 프리팹 값(최대)에서 최소값까지 자동으로 줄여 칸 안에 맞추고, 그래도 넘치면 말줄임(...)으로 처리한다.
    const float MinFontSize = 24f;

    public override bool Init()
    {
        if (base.Init() == false) return false;

        BindText(typeof(Texts));

        foreach (Texts t in System.Enum.GetValues(typeof(Texts)))
        {
            ApplyFit(GetText((int)t));
        }

        return true;
    }

    static void ApplyFit(TMP_Text text)
    {
        if (text == null) return;

        text.fontSizeMax = text.fontSize;          // 프리팹에 정한 크기(55)를 상한으로 유지
        text.fontSizeMin = MinFontSize;
        text.enableAutoSizing = true;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Ellipsis;
    }

    public void SetInfo(int index, RaidRecord.KillRecord record)
    {
        Init();   // MakeSubItem 직후엔 Start()(=Init)가 아직 안 돌아 텍스트 바인딩이 비어 있다. (안 하면 프리팹 기본 글자가 그대로 남는다)

        SetText(Texts.IndexText, index.ToString());
        SetText(Texts.LocationText, record.location);

        int min = Mathf.FloorToInt(record.raidTime / 60f);
        int sec = Mathf.FloorToInt(record.raidTime % 60f);

        SetText(Texts.TimeText, $"{min:00}:{sec:00}");
        SetText(Texts.TargetNameText, record.targetName);
        SetText(Texts.StatusText, record.statusText);
        SetText(Texts.FactionText, record.faction);
        SetText(Texts.WeaponText, record.weaponName);
    }

    void SetText(Texts t, string value)
    {
        var comp = GetText((int)t);

        if (comp.IsNull() == false) comp.text = value;
    }
}