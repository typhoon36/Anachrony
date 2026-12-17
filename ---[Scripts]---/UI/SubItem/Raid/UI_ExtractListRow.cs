using UnityEngine;

namespace Scripts.UI.SubItem
{
    /*
     * File: UI_ExtractListRow.cs
     * Desc : 탈출구 목록(O 두 번 탭)의 한 줄. UI_PlayScene이 탈출구 수만큼 생성/재사용한다.
     */
    public class UI_ExtractListRow : UI_Base
    {
        enum Texts
        {
            NameText,
            MarkText,
        }

        static readonly Color AvailableColor = new Color(0.55f, 1f, 0.55f, 1f);
        static readonly Color ConditionColor = new Color(1f, 0.85f, 0.35f, 1f);

        public override bool Init()
        {
            if (base.Init() == false) return false;

            BindText(typeof(Texts));

            return true;
        }

        public void SetInfo(string extractName, bool canExtractNow)
        {
            // MakeSubItem 직후에는 Start()가 아직 안 돌아서 Bind가 안 된 상태
            // 직접 Init으로 보장
            Init();

            Color color = canExtractNow ? AvailableColor : ConditionColor;

            var nameText = GetText((int)Texts.NameText);
            if (nameText != null)
            {
                nameText.text = Loc.Get(extractName); // 씬에서 한글로 지은 탈출구 이름도 번역
                nameText.color = color;
            }

            // 조건이 남아 있으면 "?" 표시
            var markText = GetText((int)Texts.MarkText);
            if (markText != null)
            {
                markText.text = canExtractNow ? string.Empty : "?";
                markText.color = color;
            }
        }
    }
}