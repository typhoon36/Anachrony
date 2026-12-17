using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Scripts.UI.SubItem
{
    /*
     * File: UI_InsuranceGearSlot.cs
     * 
     * Desc : 보험 화면 왼쪽 "현재 장착 장비" 미리보기 전용 슬롯.
     * 
     * [Memo]
     * UI_ArmorSlot / UI_WeaponSlot과 달리 드래그&드롭, 장착/해제, Managers.Game 상태 변경을
     * 전혀 하지 않는다 - 순수하게 아이콘만 보여주는 읽기 전용 뷰.
     * (UI_ArmorSlot.AddItem()을 그대로 쓰면 실제로 방어구가 재장착되어 스탯이 다시 적용되는
     *  부작용이 있어서 미리보기 용도로는 부적합함)
     */
    public class UI_InsuranceGearSlot : UI_Slot
    {
        // 장착한 아이템이 없을 때 ItemImage(icon)의 알파값. 아이콘만 완전히 숨기고,
        // 슬롯 배경/테두리는 별도 Image라서 그대로 보인다.
        const float EMPTY_ALPHA = 0f;

        // 슬롯 상단(또는 원하는 자리) 아이템 이름 - 모든 슬롯 공통.
        // 무기 슬롯만 구경("9x19PARA") 같은 보조 정보를 SubText에 추가로 표시.
        // 프리팹에 이름이 정확히 일치하는 TMP_Text가 없으면 그냥 무시됨(없어도 에러 안 남).
        // BindText()는 못 찾으면 LogError를 남기므로 쓰지 않고, 이름으로 직접 찾는다.
        const string CountTextName = "ItemCountText";
        const string NameTextName = "ItemNameText";
        const string SubTextName = "ItemSubNameText";
        // 보험 가입 표시용 배지. 프리팹에 UI_ItemBadge(UI_ArmorSlot 프리팹의 Badge 복사)를 자식으로 두면 자동 연결된다.
        // 보험 화면에서는 인레이드 체크는 필요 없어 숨긴다.
        [SerializeField] UI_ItemBadge _badge;
        TextMeshProUGUI _countText;
        TextMeshProUGUI _nameText;
        TextMeshProUGUI _subText;

        public override void SetInfo()
        {
            base.SetInfo();

            if (_badge == null) _badge = GetComponentInChildren<UI_ItemBadge>(true);
            _countText = FindOptionalText(CountTextName);
            _nameText = FindOptionalText(NameTextName);
            _subText = FindOptionalText(SubTextName);
        }

        // ── 스크롤 전달 ────────────────────────────────────────────────────────────
        // UI_Slot.SetEventHandler()가 모든 슬롯에 UI_EventHandler(IBeginDrag/IDrag/IEndDrag 구현)를 붙인다.
        // 드래그 이벤트는 가장 가까운 핸들러 하나만 받으므로, 슬롯 위에서 시작한 드래그는 부모 ScrollRect에
        // 닿지 않아 EquipPreviewScrollView가 스크롤되지 않았다. 읽기 전용 슬롯이라 드래그는 부모 ScrollRect로 넘긴다.
        ScrollRect _parentScroll;

        ScrollRect GetParentScroll()
        {
            if (_parentScroll == null) _parentScroll = GetComponentInParent<ScrollRect>();
            return _parentScroll;
        }

        protected override void OnBeginDragSlot(PointerEventData eventData) => GetParentScroll()?.OnBeginDrag(eventData);
        protected override void OnDragSlot(PointerEventData eventData) => GetParentScroll()?.OnDrag(eventData);
        protected override void OnEndDragSlot(PointerEventData eventData) => GetParentScroll()?.OnEndDrag(eventData);

        // 없어도 되는 텍스트. 못 찾으면 에러 로그 없이 null을 돌려준다.
        TextMeshProUGUI FindOptionalText(string childName)
        {
            return ComponentUtil.FindChild<TextMeshProUGUI>(gameObject, childName, true);
        }

        // countText: 방어구 내구도 / 무기에 결합된 탄창 잔탄. subText: 무기 구경 등 보조 정보.
        // 둘 다 null/빈 문자열이면 해당 텍스트는 숨김.
        public void SetItem(ItemData item, string countText = null, string subText = null)
        {
            // 아무것도 장착하지 않은 슬롯(null 또는 id 0인 빈 데이터): 아이콘을 비우고 알파 0
            if (item.IsNull() || item.id == 0)
            {
                icon.sprite = null;
                SetColor(EMPTY_ALPHA);
                _badge?.Refresh(null);
                SetCountText(null);
                SetOptionalText(_nameText, null);
                SetOptionalText(_subText, null);
                return;
            }

            if (item.itemIcon.IsFakeNull() && Managers.Data.Item.TryGetValue(item.id, out ItemData master))
                item.itemIcon = master.itemIcon;

            icon.sprite = item.itemIcon;
            SetColor(1f);
            _badge?.Refresh(item, true, false);
            SetCountText(countText);
            SetOptionalText(_nameText, Loc.Get(item.itemName));
            SetOptionalText(_subText, subText);
        }

        void SetCountText(string text) => SetOptionalText(_countText, text);

        void SetOptionalText(TextMeshProUGUI text, string content)
        {
            if (text == null) return; // 프리팹에 해당 텍스트를 아직 안 만들었어도 에러 없이 그냥 무시됨

            if (string.IsNullOrEmpty(content))
            {
                text.enabled = false;
                return;
            }

            text.text = content;
            text.enabled = true;
        }
    }
}