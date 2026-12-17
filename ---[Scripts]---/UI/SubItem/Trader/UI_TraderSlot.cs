using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using Scripts.UI.Popup;

namespace Scripts.UI.SubItem
{
    /*
     * File: UI_TraderSlot.cs
     * Desc : 상인 슬롯 UI
     */
    public class UI_TraderSlot : UI_Base
    {
        enum Gameobjects
        {
            TraderIcon,
            SelectedHighlight,
        }
        enum Texts
        {
            TraderNameText,
            LoyaltyLevelText,
            LoyaltyValueText,
            LoyaltyTimerText,
            InfoText,
        }

        UI_TraderInfoTooltip _infoTooltip;
        RectTransform _infoAnchor;   // 툴팁 위치 기준이 되는 InfoText
        TraderData _traderData;
        UI_Popup _ownerPopup;

        public TraderData TraderData => _traderData;

        public override bool Init()
        {
            if (base.Init() == false) return false;

            BindObject(typeof(Gameobjects));
            BindObject(typeof(Texts));

            GameObject infoText = GetObject(typeof(Texts), (int)Texts.InfoText);
            if (infoText != null)
            {
                _infoAnchor = infoText.GetComponent<RectTransform>();
                infoText.BindEvent(OnPointerEnterInfo, Define.UIEvent.Enter);
                infoText.BindEvent(OnPointerExitInfo, Define.UIEvent.Exit);
            }

            gameObject.BindEvent(OnClickTraderSlot);

            SetSelected(false);

            return true;
        }
        void Update()
        {
            if (_traderData.IsNull() == true) return;

            _timerAccum += Time.deltaTime;
            if (_timerAccum < 1f) return;
            _timerAccum = 0f;

            RefreshTimerText();
        }
        void OnDisable()
        {
            if (_infoTooltip != null)
            {
                _infoTooltip.Hide();
            }
        }

        void OnDestroy()
        {
            if (_infoTooltip != null)
            {
                Destroy(_infoTooltip.gameObject);
            }
        }

        public void SetInfo(TraderData traderData, UI_Popup ownerPopup = null)
        {
            if (traderData.IsNull() == true) return;

            Init(); // Start() 전 호출 대비

            _traderData = traderData;
            _ownerPopup = ownerPopup;

            Image icon = GetObject((int)Gameobjects.TraderIcon)?.GetComponent<Image>();
            if (icon != null && traderData.traderIcon != null)
                icon.sprite = traderData.traderIcon;

            TextMeshProUGUI nameText = GetObject(typeof(Texts), (int)Texts.TraderNameText)?.GetComponent<TextMeshProUGUI>();
            if (nameText != null)
            {
                nameText.text = Loc.Get(traderData.traderName);
            }

            RefreshLoyalty();
        }

        ///<summary>
        /// 우호도 수치가 바뀔 때 다시 불러서 배지를 갱신
        /// </summary>
        public void RefreshLoyalty()
        {
            if (_traderData.IsNull() == true) return;

            int level = Managers.Game.GetTraderLoyaltyLevel(_traderData.traderId);
            float value = Managers.Game.GetTraderLoyalty(_traderData.traderId);

            TextMeshProUGUI levelText = GetObject(typeof(Texts), (int)Texts.LoyaltyLevelText)?.GetComponent<TextMeshProUGUI>();
            if (levelText != null)
            {
                levelText.text = level switch
                {
                    1 => "I",
                    2 => "II",
                    3 => "III",
                    _ => "-"
                };
            }

            TextMeshProUGUI valueText = GetObject(typeof(Texts), (int)Texts.LoyaltyValueText)?.GetComponent<TextMeshProUGUI>();
            if (valueText != null)
            {
                valueText.text = value.ToString("0.000");
            }

            RefreshTimerText();
        }


        float _timerAccum;
        void RefreshTimerText()
        {
            if (_traderData.IsNull() == true) return;

            TextMeshProUGUI timerText = GetObject(typeof(Texts), (int)Texts.LoyaltyTimerText)?.GetComponent<TextMeshProUGUI>();
            if (timerText.IsNull() == true) return;

            float remain = Managers.Game.GetTraderRestockRemaining(_traderData.traderId);
            System.TimeSpan ts = System.TimeSpan.FromSeconds(Mathf.Max(0f, remain));
            timerText.text = ts.ToString(@"hh\:mm\:ss");
        }

        /// <summary>
        /// 이 탭이 현재 열려있는 상인인지 표시
        /// true: 선택됨, false: 선택되지 않음
        /// </summary>
        public void SetSelected(bool selected)
        {
            GameObject highlight = GetObject((int)Gameobjects.SelectedHighlight);

            if (highlight != null)
            {
                highlight.SetActive(selected);
            }
        }

        #region ============ Event =====================
        void OnClickTraderSlot(PointerEventData evt)
        {
            if (_traderData.IsNull() == true) return;

            if (_ownerPopup is UI_ShopPopup shopPopup2)
            {
                shopPopup2.Open(_traderData);
            }
            else if (_ownerPopup is UI_QuestPopup questPopup)
            {
                questPopup.Open(_traderData); // 임무 탭 안에서 상인만 전환 (상점으로 넘어가지 않음)
            }
            else
            {
                UI_ShopPopup shopPopup = Managers.UI.ShowPopupUI<UI_ShopPopup>();
                if (shopPopup.IsNull() == true)
                    shopPopup = UI_ShopPopup.Instance; // 이미 떠있으면(Hide 상태) 재사용

                if (shopPopup != null)
                    shopPopup.Open(_traderData);
            }

            Managers.Game.IsInteract = true;
        }

        void OnPointerEnterInfo(PointerEventData evt)
        {
            if (_traderData == null) return;

            // 처음 올릴 때만 생성: 소속 캔버스 루트의 자식으로 만들어 슬롯 순서와 무관하게 맨 위에 그린다.
            if (_infoTooltip == null)
            {
                Canvas canvas = GetComponentInParent<Canvas>();
                if (canvas == null) return;

                _infoTooltip = Managers.UI.MakeSubItem<UI_TraderInfoTooltip>(canvas.rootCanvas.transform);
                if (_infoTooltip == null) return;
            }

            _infoTooltip.transform.SetAsLastSibling();
            _infoTooltip.Show(_traderData, _infoAnchor);
        }

        void OnPointerExitInfo(PointerEventData evt)
        {
            if (_infoTooltip != null)
            {
                _infoTooltip.Hide();
            }
        }
        #endregion
    }
}