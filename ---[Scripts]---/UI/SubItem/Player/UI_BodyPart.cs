using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Scripts.UI.SubItem
{
    /*
     * File: UI_BodyPart.cs
     * Desc : 플레이어 신체 부위 UI (인벤 건강 패널에서는 소모품 드롭 대상)
     */
    public class UI_BodyPart : MonoBehaviour, IGridDropTarget
    {
        public Define.BodyPart bodyPart;

        [Header("UI Elements")]
        [SerializeField] Image _partImage;
        [SerializeField] GameObject _lightBleedIcon;
        [SerializeField] GameObject _heavyBleedIcon;
        [SerializeField] GameObject _fractureIcon;
        [SerializeField] GameObject _tourniquetIcon;

        // 부위별 수치 텍스트(선택). PlayScene HUD의 미니 실루엣은 색상만 쓰므로 비워두고,
        // InvenPopup의 HealthPanel(7부위 상세)에서만 연결해서 쓴다 - 같은 스크립트를
        // 두 화면이 공유하므로 다른 필드들과 동일하게 null 체크 후 옵셔널로 동작시킨다.
        [Header("HP Text (InvenPopup 상세 전용, PlayScene은 비워둠)")]
        [SerializeField] TextMeshProUGUI _hpText;

        // 원게임 인벤토리 라벨(예: "60/60") 아래에 있는 채워지는 초록 바.
        // Image.type = Filled, Fill Method = Horizontal로 설정된 오브젝트를 연결한다.
        // PlayScene 미니 실루엣에는 연결하지 않으므로 null이면 그냥 스킵한다.
        [Header("HP Fill Bar (InvenPopup 상세 전용, PlayScene은 비워둠)")]
        [SerializeField] Image _fillBar;

        [Header("Colors")]
        [SerializeField] Color _colorHealthy = new Color(0.2f, 0.8f, 0.2f, 1f); // 녹색
        [SerializeField] Color _colorDamaged = new Color(0.8f, 0.8f, 0.2f, 1f); // 노란색
        [SerializeField] Color _colorCritical = new Color(0.8f, 0.2f, 0.2f, 1f); // 붉은색
        [SerializeField] Color _colorDestroyed = new Color(0.1f, 0.1f, 0.1f, 1f); // 검은/회색

        public void RefreshUI(BodyPartHealth hpData)
        {
            float ratio = hpData.maxHp > 0 ? (float)hpData.currentHp / hpData.maxHp : 0f;

            if (_partImage != null)
            {
                if (hpData.IsDestroyed)
                {
                    _partImage.color = _colorDestroyed;
                }
                else
                {
                    if (ratio > 0.66f)
                        _partImage.color = _colorHealthy;
                    else if (ratio > 0.33f)
                        _partImage.color = _colorDamaged;
                    else
                        _partImage.color = _colorCritical;
                }
            }

            if (_lightBleedIcon != null)
                _lightBleedIcon.SetActive(hpData.HasState(Define.BodyState.LightBleed));

            if (_heavyBleedIcon != null)
                _heavyBleedIcon.SetActive(hpData.HasState(Define.BodyState.HeavyBleed));

            if (_fractureIcon != null)
                _fractureIcon.SetActive(hpData.HasState(Define.BodyState.Fracture));

            if (_tourniquetIcon != null)
                _tourniquetIcon.SetActive(hpData.HasState(Define.BodyState.TourniquetApplied));

            if (_hpText != null)
            {
                _hpText.text = hpData.IsDestroyed ? "-" : $"{hpData.currentHp} / {hpData.maxHp}";
            }

            if (_fillBar != null)
            {
                // 파괴된 부위는 바를 완전히 비워서(0) 원게임처럼 "이 부위는 죽었다"는 걸 시각적으로 구분.
                _fillBar.fillAmount = hpData.IsDestroyed ? 0f : ratio;
            }
        }

        // ── 소모품 드롭 사용 (인벤 팝업 HealthPanel) ──────────────────────────
        // 이 부위 위에 놓으면 그 부위를 대상으로 사용한다. 부위가 필요 없는 아이템(음식/음료 등)은 부위를 무시한다.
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

            inven.TryUseItem(use, gridItem.Container, bodyPart);
        }
    }
}