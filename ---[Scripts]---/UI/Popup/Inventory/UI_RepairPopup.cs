using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/*
 * File : UI_RepairPopup.cs
 * Desc : 인벤토리 아이템 수리 팝업 
 *        (수리업자 선택 / 수리 내구도 설정 / 최대 내구도 감소 표시).
 */
public class UI_RepairPopup : UI_Popup
{
    #region Enums
    enum Gameobjects
    {
        RepairerDropdown,
        RepairSlider,
        WarningArea,
        LossArea,
    }
    enum Images
    {
        ItemImage,
        TraderIconImage
    }
    enum Texts
    {
        TitleText,
        WarningText,
        LossText,

        // 수리업자 정보
        LoyaltyText,
        QualityText,
        TraitTimeText,
        TraitQualityText,
        TraitCostText,
        PointsText,
        WealthText,
        TimeText,
        CostText,
    }
    enum Buttons
    {
        CloseButton,
        RepairButton
    }
    #endregion

    ItemData _item;
    IRepairable _repairable;
    List<TraderData> _traders;
    TraderData _trader;
    Slider _slider;
    TMP_Dropdown _dropdown;

    public override bool Init()
    {
        if (base.Init() == false) return false;

        popupType = Define.Popup.Repair;

        //자식 객체 바인딩
        BindObject(typeof(Gameobjects));
        BindImage(typeof(Images));
        BindText(typeof(Texts));
        BindButton(typeof(Buttons));

        GetButton((int)Buttons.CloseButton)?.onClick.AddListener(Close);
        GetButton((int)Buttons.RepairButton)?.onClick.AddListener(OnClickRepair);

        // 드롭다운: 수리업자 선택
        _dropdown = GetObject((int)Gameobjects.RepairerDropdown)?.GetComponent<TMP_Dropdown>();
        _dropdown?.onValueChanged.AddListener(OnSelectRepairer);

        _slider = GetObject((int)Gameobjects.RepairSlider)?.GetComponent<Slider>();
        if (_slider != null)
        {
            _slider.wholeNumbers = true;
            _slider.onValueChanged.AddListener(_ => Refresh());
        }

        Managers.UI.ClosePopupUI(this);
        return true;
    }

    public void Open(ItemData item, List<TraderData> traders)
    {
        _item = item;
        _repairable = item as IRepairable;
        _traders = traders;
        if (_repairable.IsNull() == true || traders.IsNull() == true || traders.Count == 0) return;

        // ShowPopupUI 직후에는 Start()(=Init)가 아직 실행 전이라 자식 바인딩(GetButton/GetText 등)이 비어 있다.
        // 먼저 Init()을 실행한다. 첫 Init()은 끝에서 팝업을 스스로 닫으므로, 아래 OnPopupUI가 다시 열어 준다.
        // (UI_ItemDetailPopup.Open과 같은 방식. Init()은 두 번째 호출부터 무시되므로 Start()와 겹쳐도 안전하다)
        Init();

        Managers.UI.OnPopupUI(this);
        Managers.UI.SetOrder(GetComponent<Canvas>());

        Image itemImage = GetImage((int)Images.ItemImage);
        if (itemImage != null) itemImage.sprite = item.itemIcon;
        GetText((int)Texts.TitleText).text = Loc.Format("수리: {0}", Loc.Get(item.itemName));

        if (_dropdown != null)
        {
            _dropdown.ClearOptions();
            _dropdown.AddOptions(traders.ConvertAll(t => Loc.Get(t.traderName)));
            DropdownUtil.FitTemplate(_dropdown);
            _dropdown.SetValueWithoutNotify(0);
        }

        SetupSlider();
        OnSelectRepairer(0);
    }

    /// <summary>
    /// 슬라이더: 현재 내구도 ~ 현재 최대 내구도. 기본값은 최대(전체 수리).
    /// </summary>
    void SetupSlider()
    {
        if (_slider == null) return;
        int current = _repairable.CurrentRepairValue();
        int max = _repairable.MaxRepairValue();

        _slider.minValue = current;
        _slider.maxValue = Mathf.Max(max, current);
        _slider.interactable = max > current;
        _slider.SetValueWithoutNotify(max);
    }

    void OnSelectRepairer(int index)
    {
        _trader = _traders[Mathf.Clamp(index, 0, _traders.Count - 1)];

        Image icon = GetImage((int)Images.TraderIconImage);
        if (icon != null && _trader.traderIcon != null) icon.sprite = _trader.traderIcon;

        int level = Managers.Game.GetTraderLoyaltyLevel(_trader.traderId);
        GetText((int)Texts.LoyaltyText).text = $"{Managers.Game.GetTraderLoyalty(_trader.traderId):0}  Lv.{level}";
        GetText((int)Texts.QualityText).text = Loc.Get(RepairRules.QualityLabel(_trader));

        // 수리업자 특성 문구는 장식용이다. 프리팹에 없어도(Bind 실패 로그는 남음) 수리 흐름이 막히지 않게 한다.
        SetTraitText(Texts.TraitTimeText, Loc.Get("수리 : 즉시"));
        SetTraitText(Texts.TraitQualityText, Loc.Format("수리 품질 : {0}", Loc.Get(RepairRules.QualityLabel(_trader))));
        SetTraitText(Texts.TraitCostText, Loc.Get("수리 능력 : 예측불가"));

        Refresh();
    }

    /// <summary>
    /// 바인딩된 특성 텍스트가 있을 때만 문자열을 대입한다.
    /// </summary>
    void SetTraitText(Texts key, string value)
    {
        TextMeshProUGUI text = GetText((int)key);

        if (text != null)
        {
            text.text = value;
        }
    }

    void Refresh()
    {
        if (_repairable == null || _trader == null) return;

        int current = _repairable.CurrentRepairValue();
        int max = _repairable.MaxRepairValue();
        int target = _slider != null ? Mathf.RoundToInt(_slider.value) : max;
        int points = Mathf.Max(0, target - current);
        float lossMin;
        float lossMax;

        if (_item is ArmorItemData armor)
            RepairRules.GetArmorLossRange(armor, _trader, points, out lossMin, out lossMax);
        else
            RepairRules.GetLossRange(_trader, points, out lossMin, out lossMax);

        int cost = points > 0 ? _repairable.RepairCost(_trader, target) : 0;
        Define.Currency currency = Managers.Game.GetTraderCurrency(_trader);

        GetObject((int)Gameobjects.WarningArea).SetActive(true);
        GetObject((int)Gameobjects.LossArea).SetActive(true);

        TMP_Text warningText = GetText((int)Texts.WarningText);
        TMP_Text lossText = GetText((int)Texts.LossText);
        warningText.gameObject.SetActive(true);
        lossText.gameObject.SetActive(true);

        warningText.text = current <= 0
            ? Loc.Get("아이템이 완전히 망가졌습니다. 수리가 필요합니다.")
            : _repairable.NeedsRepair() ? Loc.Get("수리가 필요한 상태입니다.")
            : Loc.Get("수리할 내구도가 없습니다.");

        lossText.text = Loc.Format("최대 내구도가 {0} ~ {1} 만큼 감소합니다",
            lossMin.ToString("0.0"), lossMax.ToString("0.0"));

        GetText((int)Texts.PointsText).text = Loc.Format("수리할 내구도: {0} + {1} = {2} / {3}", current, points, current + points, max);

        GetText((int)Texts.WealthText).text = Loc.Format("소지금: {0}", Managers.Game.GetTotalWealthInRub().ToString("N0"));

        GetText((int)Texts.TimeText).text = Loc.Get("수리 시간: 0");

        GetText((int)Texts.CostText).text = Loc.Format("비용: {0} {1}", cost.ToString("N0"), CurrencyUtil.GetSymbol(currency));

        bool canAfford = Managers.Game.GetTotalWealthInRub() >= CurrencyExchange.ConvertToRub(cost, currency);
        GetText((int)Texts.CostText).color = canAfford ? Color.white : Color.red;
        GetButton((int)Buttons.RepairButton).interactable = points > 0 && canAfford;
    }

    void OnClickRepair()
    {
        if (_repairable == null || _trader == null) return;

        int target = _slider != null ? Mathf.RoundToInt(_slider.value) : _repairable.MaxRepairValue();
        if (target <= _repairable.CurrentRepairValue()) return;

        int cost = _repairable.RepairCost(_trader, target);
        Define.Currency currency = Managers.Game.GetTraderCurrency(_trader);

        if (!Managers.Game.TrySpend(currency, cost))
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("금액이 부족합니다.", Color.red);
            return;
        }

        _repairable.ApplyRepair(_trader, target);
        Managers.Game.AddTraderTradeVolume(_trader.traderId, cost);
        Managers.UI.MakeSubItem<UI_Guide>().SetInfo(Loc.Format("수리 완료 (-{0}{1})",
            cost.ToString("N0"),
            CurrencyUtil.GetSymbol(currency)),
            Color.white);

        SetupSlider();
        Refresh();
    }

    void Close() => Managers.UI.ClosePopupUI(this);
}