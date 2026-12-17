using UnityEngine;

namespace Scripts.Contents
{
    /*
    * File : QuestItemPickup.cs
    * Desc : 씬에 미리 놓아두는 퀘스트 아이템 줍기용 월드 오브젝트.
    *         - itemId         : 줍게 될 아이템 ID (FindItem 목표의 targetId와 동일하게 지정)
    *         - requiredQuestId: 0이 아니면 해당 퀘스트를 수락 중(미완료)일 때만 오브젝트가 나타남
    *        줍은 아이템은 FIR(레이드에서 발견) 상태로 인벤토리에 들어간다.
    *        상호작용은 레이어와 무관하게 카메라 레이캐스트로 IInteractable을 찾으므로
    *        콜라이더만 있으면 된다(이동을 방해하지 않도록 트리거 콜라이더 권장).
    */
    public class QuestItemPickup : MonoBehaviour, IInteractable, IInteractLabel
    {
        [SerializeField] int itemId;
        [SerializeField] int itemCount = 1;
        [SerializeField] int requiredQuestId = 0;
        [SerializeField] string _itemNameOverride = "";

        // Auto: DataManager.WorldPlacedOnlyItemIds(현재 8011만)는 퀘스트 전용 그리드, 그 외 전부 일반 인벤토리.
        // 무기/방어구/열쇠/다른 잡템은 Auto에서 일반 인벤토리로 간다.
        public enum PickupDestination { Auto, Inventory, QuestGrid }
        [SerializeField] PickupDestination _destination = PickupDestination.Auto;

        bool _consumed;

        public string InteractionVerb => Loc.Get("줍기");

        public string InteractionTargetName
        {
            get
            {
                if (!string.IsNullOrEmpty(_itemNameOverride))
                    return Loc.Get(_itemNameOverride);

                return Managers.Data.TryGetItem(itemId, out ItemData data)
                    ? Loc.Get(data.itemName) : null;
            }
        }

        void Start()
        {
            if (requiredQuestId == 0) return;

            bool active = false;

            foreach (QuestData quest in Managers.Game.CurrentQuests)
            {
                if (quest != null && quest.id == requiredQuestId && !quest.isClear)
                {
                    active = true;
                    break;
                }
            }

            // 퀘스트 수락은 레이드 밖에서만 하므로 시작 시 한 번만 판정하면 된다.
            gameObject.SetActive(active);
        }

        public void Interact(GameObject interactor)
        {
            if (_consumed) return;

            ItemData item = Managers.Data.CallItem(itemId);
            if (item.IsNull() == true) return;

            item.itemCount = Mathf.Max(1, itemCount);
            item.isFoundInRaid = true;

            bool toQuestGrid = _destination == PickupDestination.QuestGrid
                || (_destination == PickupDestination.Auto && DataManager.WorldPlacedOnlyItemIds.Contains(item.id));

            // 퀘스트 그리드는 isQuestItem인 아이템만 받는다. (판매/버리기 불가, 제출 집계 대상)
            item.isQuestItem = toQuestGrid;

            bool picked = toQuestGrid
                ? UI_InvenPopup.TryPickupQuestItem(item)
                : UI_InvenPopup.TryPickupWorldItem(item);

            if (!picked)
            {
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("공간이 부족합니다!", Color.yellow);
                return;
            }

            _consumed = true;
            Destroy(gameObject);
        }
    }
}