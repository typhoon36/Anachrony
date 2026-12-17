using UnityEngine;

namespace Scripts.UI.SubItem
{
    /*
     * File: UI_HealthPanel.cs
     * Desc : 플레이어 건강 상태 패널
     */
    public class UI_HealthPanel : MonoBehaviour, IGridDropTarget
    {
        [SerializeField] UI_BodyPart[] _bodyParts;
        [SerializeField] float _refreshInterval = 0.5f;

        float _timer = 0f;

        void OnEnable() => RefreshAll();

        void Update()
        {
            _timer += Time.deltaTime;
            if (_timer >= _refreshInterval)
            {
                _timer = 0f;
                RefreshAll();
            }
        }

        public void RefreshAll()
        {
            if (Managers.Game == null || Managers.Game.Health == null) return;

            foreach (var partUI in _bodyParts)
            {
                if (partUI == null) continue;

                var bpData = Managers.Game.Health.GetPart(partUI.bodyPart);
                if (bpData != null)
                {
                    partUI.RefreshUI(bpData);
                }
            }
        }

        // ── 소모품 드롭 사용 ─────────────────────────────────────────────────
        // 패널 배경(부위 밖)에 놓았을 때: 부위는 자동 선정. 특정 부위 위에 놓으면 UI_BodyPart가 먼저 받는다.
        // 주의: 패널 루트에 Raycast Target이 켜진 Image가 있어야 드롭이 감지된다.
        public bool CanAccept(ItemData item) => item is UseItemData;

        public void OnGridItemDropped(UI_GridItem gridItem)
        {
            UI_InvenPopup inven = UI_InvenPopup.Instance;
            if (inven == null || gridItem == null || !(gridItem.Item is UseItemData use)) return;

            if (inven.CanUseItemFrom(gridItem.Container) == false)
            {
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("소지품에 있는 아이템만 사용할 수 있습니다.", Color.red);
                return;
            }

            inven.TryUseItem(use, gridItem.Container);
        }
    }
}