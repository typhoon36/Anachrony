using UnityEngine;
using UnityEngine.UI;

namespace Scripts.UI.SubItem
{
    /*
     * File: UI_InsuranceItemSlot.cs
     * Desc : 보험 화면의 아이템 1줄 (체크박스 + 이름 + 개별 보험료).
     */
    public class UI_InsuranceItemSlot : UI_Base
    {
        enum Gameobjects
        {
            SelectToggle,
        }

        enum Texts
        {
            ItemNameText,
            CostText,
            TraderNameText,
        }

        ItemData _item;
        System.Action<UI_InsuranceItemSlot, bool> _onToggle;

        public ItemData Item => _item;

        public override bool Init()
        {
            if (base.Init() == false) return false;

            BindObject(typeof(Gameobjects));
            BindText(typeof(Texts));

            Toggle toggle = GetObject((int)Gameobjects.SelectToggle)?.GetComponent<Toggle>();
            toggle?.onValueChanged.AddListener(v => _onToggle?.Invoke(this, v));

            return true;
        }

        // alreadyInsured면 체크된 채로 비활성화(이미 가입돼 있어 다시 걸 필요 없음을 표시).
        // traderName: "보험된 물품" 탭에서만 채워 넣음
        // 미가입/선택 탭에서는 null로 비워둠.
        public void SetInfo(ItemData item, int cost, bool alreadyInsured, System.Action<UI_InsuranceItemSlot, bool> onToggle, string traderName = null)
        {
            // MakeSubItem 직후에는 Start()(=Init)가 아직 실행 전이라 텍스트/토글이 바인딩되지 않았다.
            // 그대로 SetInfo를 하면 이름/비용이 비어 있는 "빈 줄"이 만들어지므로 먼저 Init()을 실행한다.
            // (Init()은 두 번째 호출부터는 무시되므로 Start()와 겹쳐도 안전하다)
            Init();
            _item = item;
            _onToggle = null; // 값 세팅 중 콜백 오발화 방지

            if (GetText((int)Texts.ItemNameText) != null)
                GetText((int)Texts.ItemNameText).text = Loc.Get(item.itemName);

            if (GetText((int)Texts.CostText) != null)
                GetText((int)Texts.CostText).text = alreadyInsured ? Loc.Get("가입됨") : $"{cost:N0}";

            if (GetText((int)Texts.TraderNameText) != null)
                GetText((int)Texts.TraderNameText).text = string.IsNullOrEmpty(traderName) ? "" : Loc.Get(traderName);

            Toggle toggle = GetObject((int)Gameobjects.SelectToggle)?.GetComponent<Toggle>();
            if (toggle != null)
            {
                toggle.isOn = alreadyInsured;
                toggle.interactable = !alreadyInsured;
            }

            _onToggle = onToggle;
        }

        // 부착물(모드) 행을 부모 무기 아래 들여쓰기로 표시 - 별도 프리팹 없이 RectTransform만 이동.
        public void SetIndent(int level)
        {
            RectTransform rt = transform as RectTransform;
            if (rt == null) return;
            rt.anchoredPosition = new Vector2(20f * level, rt.anchoredPosition.y);
        }

        public bool IsChecked
        {
            get
            {
                Init(); // 아직 Init()이 안 된 상태에서 IsChecked를 읽으면 null 참조 오류가 나므로 안전하게 Init()을 먼저 호출
                Toggle toggle = GetObject((int)Gameobjects.SelectToggle)?.GetComponent<Toggle>();
                return toggle != null && toggle.isOn;
            }
        }

        public void SetChecked(bool value)
        {
            Init(); // 아직 Init()이 안 된 상태에서 SetChecked를 호출하면 null 참조 오류가 나므로 안전하게 Init()을 먼저 호출
            Toggle toggle = GetObject((int)Gameobjects.SelectToggle)?.GetComponent<Toggle>();

            if (toggle == null || !toggle.interactable) return; // 이미 가입된 항목은 강제로도 못 바꿈

            toggle.isOn = value; // onValueChanged 발화 -> 정상적으로 콜백 탐
        }
    }
}