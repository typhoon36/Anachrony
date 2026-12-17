using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/*
 * UI_InsurancePopup 
 * - 아이템 보험 팝업 (보험업자 선택 / 보험료 / 반환 시간).
 */
public class UI_InsurancePopup : UI_Popup
{
    enum Gameobjects { InsureDropdown }
    enum Images { ItemImage, TraderIconImage }
    enum Texts
    {
        ItemNameText,
        RateText,
        ReturnRateText,
        ReturnTimeText,
        LoyaltyText,
        WealthText,
        CostText,
    }
    enum Buttons { CloseButton, InsureButton }

    ItemData _item;
    List<TraderData> _traders;
    TraderData _trader;
    Action _onInsured;
    TMP_Dropdown _dropdown;

    public override bool Init()
    {
        if (base.Init() == false) return false;

        popupType = Define.Popup.Insurance;

        //자식객체 설정
        BindObject(typeof(Gameobjects));
        BindImage(typeof(Images));
        BindText(typeof(Texts));
        BindButton(typeof(Buttons));

        GetButton((int)Buttons.CloseButton)?.onClick.AddListener(Close);
        GetButton((int)Buttons.InsureButton)?.onClick.AddListener(OnClickInsure);

        _dropdown = GetObject((int)Gameobjects.InsureDropdown)?.GetComponent<TMP_Dropdown>();
        _dropdown?.onValueChanged.AddListener(OnSelectInsurer);

        Managers.UI.ClosePopupUI(this);
        return true;
    }

    ///<summary>
    /// 보험 팝업 열기
    /// </summary>
    /// <param name="item">보험 가입할 아이템</param>
    /// <param name="traders">보험 업체 목록</param>
    /// <param name="onInsured">보험 가입 완료 시 호출될 액션</param>
    public void Open(ItemData item, List<TraderData> traders, Action onInsured = null)
    {
        if (item == null || traders == null || traders.Count == 0) return;

        // ShowPopupUI 직후에는 Start()(=Init)가 아직 실행 전이라 자식 바인딩(GetButton/GetText 등)이 비어 있다.
        // 먼저 Init()을 실행한다. 첫 Init()은 끝에서 팝업을 스스로 닫으므로, 아래 OnPopupUI가 다시 열어 준다.
        // (UI_ItemDetailPopup.Open과 같은 방식. Init()은 두 번째 호출부터 무시되므로 Start()와 겹쳐도 안전하다)
        Init();

        _item = item;
        _traders = traders;
        _onInsured = onInsured;

        Managers.UI.OnPopupUI(this);
        Managers.UI.SetOrder(GetComponent<Canvas>());

        Image itemImage = GetImage((int)Images.ItemImage);
        if (itemImage != null) itemImage.sprite = item.itemIcon;
        SetText(Texts.ItemNameText, Loc.Format("보험: {0}", Loc.Get(item.itemName)));

        if (_dropdown != null)
        {
            _dropdown.ClearOptions();
            _dropdown.AddOptions(traders.ConvertAll(t => Loc.Get(t.traderName)));
            DropdownUtil.FitTemplate(_dropdown);
            _dropdown.SetValueWithoutNotify(0);
        }
        OnSelectInsurer(0);
    }

    ///<summary>
    /// 텍스트 설정
    /// </summary>
    /// <param name="t">텍스트 유형</param>
    /// <param name="value">설정할 텍스트 값</param>
    void SetText(Texts t, string value)
    {
        TMP_Text text = GetText((int)t);
        if (text != null) text.text = value;
    }

    ///<summary>
    /// "반환 속도" 표기
    /// </summary>
    /// <param name="sec">반환 지연 시간(초)</param>
    static string ReturnRateLabel(float sec)
    {
        if (sec <= 3 * 3600f) return Loc.Get("매우 빠름");
        if (sec <= 12 * 3600f) return Loc.Get("빠름");
        if (sec <= 24 * 3600f) return Loc.Get("보통");

        return Loc.Get("느림");
    }

    ///<summary>
    /// 보험 업체 선택 시 호출되는 함수
    /// </summary>
    /// <param name="index">선택된 업체 인덱스</param>
    void OnSelectInsurer(int index)
    {
        _trader = _traders[Mathf.Clamp(index, 0, _traders.Count - 1)];

        Image icon = GetImage((int)Images.TraderIconImage);
        if (icon != null && _trader.traderIcon != null) icon.sprite = _trader.traderIcon;

        // 보험사 호감도와 보험료, 반환 정보를 표시
        float loyalty = Managers.Game.GetTraderLoyalty(_trader.traderId);
        int loyaltyLevel = Managers.Game.GetTraderLoyaltyLevel(_trader.traderId);
        SetText(Texts.LoyaltyText, $"{loyalty:0.00}");
        SetText(Texts.RateText, $"{_trader.insuranceRate:P0}");
        SetText(Texts.ReturnRateText, Loc.Format("반환 속도: {0}", ReturnRateLabel(_trader.insuranceReturnDelaySec)));
        SetText(Texts.ReturnTimeText, _trader.insuranceReturnDelaySec <= 0f
            ? Loc.Get("반환 시간: 즉시")
            : Loc.Format("반환 시간: {0}", TimeSpan.FromSeconds(_trader.insuranceReturnDelaySec).ToString(@"hh\:mm\:ss")));

        Refresh();
    }

    void Refresh()
    {
        if (_item == null || _trader == null) return;

        int cost = Managers.Game.GetInsuranceCost(_item, _trader);
        Define.Currency currency = _trader.preferredCurrency;
        bool insured = _item.isInsured;

        SetText(Texts.WealthText, Loc.Format("소지금(창고):  {0}", Managers.Game.GetTotalWealthInRub().ToString("N0")));
        SetText(Texts.CostText, insured ? Loc.Get("이미 보험에 가입됨") : $"{cost:N0} {CurrencyUtil.GetSymbol(currency)}");

        // 보험료를 지불할 수 있는지 여부
        bool canAfford = Managers.Game.GetTotalWealthInRub() >= CurrencyExchange.ConvertToRub(cost, currency);
        TMP_Text costText = GetText((int)Texts.CostText);
        if (costText != null) costText.color = canAfford ? Color.white : Color.red;
        Button insureButton = GetButton((int)Buttons.InsureButton);
        if (insureButton != null) insureButton.interactable = !insured && canAfford;
    }

    void OnClickInsure()
    {
        if (_item.IsNull() == true || _trader.IsNull() == true) return;

        if (Managers.Game.TryInsureItem(_item, _trader, out int cost))
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo(Loc.Format("보험 가입 완료 (-{0}{1})",
                cost.ToString("N0"),
                CurrencyUtil.GetSymbol(_trader.preferredCurrency)),
                Color.white);

            _onInsured?.Invoke();
            Refresh();
        }
        else
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("금액이 부족합니다!", Color.yellow);
        }
    }

    void Close() => Managers.UI.ClosePopupUI(this);
}