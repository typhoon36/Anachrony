using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/*
 * File : UI_AfterRaidTreatmentPopup.cs
 * Desc : 레이드 후 치료 팝업
 *        왼쪽  : 부위별 현재 체력과 총 체력
 *        오른쪽: 치료 항목 목록(체크박스 + 회복량 + 비용), 보유 금액, 총 지불액
 *        하단  : 초기화(Reset) / 치료 적용(Apply) / 이전(Back) / 다음(Next)
 *        UI_RaidDeathPopup의 2페이지에서 다음 버튼을 누르면 열리고,
 *        이전은 레이드 종료 팝업으로 돌아가며 다음은 레이드 종료를 확정한다.
 */
public class UI_AfterRaidTreatmentPopup : UI_Popup
{
    #region Enums
    enum Gameobjects
    {
        TreatmentListArea,      // 항목 목록 영역 (치료할 것이 없으면 숨김)
        TreatmentListContent,   // 행이 쌓이는 곳 (Vertical Layout Group)
    }

    enum Texts
    {
        TitleText,
        BannerText,
        TotalHpText,
        CashText,
        TotalCostText,
    }

    enum Buttons
    {
        ResetButton,
        ApplyButton,
        BackButton,
        NextButton,
    }
    #endregion

    static string TitleMessage
        => Loc.Get("레이드 종료 - 치료");
    static string BannerMessage
        => Loc.Get("상인에게 즉시 치료받을 항목을 고르세요. 꼭 받아야 하는 것은 아니며 스태시의 의료품으로도 회복할 수 있습니다. 총 비용은 우호도 레벨에 따라 달라집니다.");

    static string HealthyMessage
        => Loc.Get("캐릭터가 완전히 건강합니다.");


    [SerializeField] UI_BodyPartStatus[] _bodyViews;

    // 프리팹에 이름이 같은 TotalCostText가 두 개(ListHeader의 "치료 선택" 글자, FooterBar의 금액) 있어
    // 이름 바인딩이 첫 번째(헤더)를 잡는다. 푸터 쪽을 부모 이름으로 따로 찾는다.
    TMP_Text _totalCostText;

    TMP_Text FindFooterText(string objectName)
    {
        foreach (TMP_Text t in GetComponentsInChildren<TMP_Text>(true))
        {
            if (t.gameObject.name != objectName) continue;
            if (t.transform.parent != null && t.transform.parent.name == "FooterBar") return t;
        }
        return GetText((int)Texts.TotalCostText);   // 못 찾으면 기존 방식
    }

    // 프리팹의 CashLabel("보유 금액 : ")과 CashText가 FooterBar(가로 레이아웃, Force Expand)에서
    // 서로 다른 칸을 차지해 간격이 벌어지고 숫자가 따로 놀았다.
    // 라벨 오브젝트는 숨기고, CashText 한 칸에 "보유 금액 : 숫자"를 통째로 표시한다.
    void HideCashLabel()
    {
        foreach (TMP_Text t in GetComponentsInChildren<TMP_Text>(true))
        {
            if (t.gameObject.name == "CashLabel") t.gameObject.SetActive(false);
        }

        TMP_Text cash = GetText((int)Texts.CashText);
        if (cash != null) cash.textWrappingMode = TextWrappingModes.NoWrap;   // 긴 금액이 줄바꿈되지 않게
    }

    TraderData _healer;
    Action _onBack;
    Action _onNext;

    readonly List<TreatmentOption> _options = new List<TreatmentOption>();
    readonly List<UI_TreatmentRow> _rows = new List<UI_TreatmentRow>();

    public override bool Init()
    {
        if (base.Init() == false) return false;

        popupType = Define.Popup.Treatment;

        BindObject(typeof(Gameobjects));
        BindText(typeof(Texts));
        BindButton(typeof(Buttons));

        _totalCostText = FindFooterText("TotalCostText");
        HideCashLabel();

        GetButton((int)Buttons.ResetButton)?.onClick.AddListener(OnClickReset);
        GetButton((int)Buttons.ApplyButton)?.onClick.AddListener(OnClickApply);
        GetButton((int)Buttons.BackButton)?.onClick.AddListener(OnClickBack);
        GetButton((int)Buttons.NextButton)?.onClick.AddListener(OnClickNext);

        return true;
    }

    // onBack: 이전 버튼(레이드 종료 팝업 다시 보이기), onNext: 다음 버튼(레이드 종료 확정)
    public void SetInfo(TraderData healer, Action onBack, Action onNext)
    {
        Init();

        _healer = healer;
        _onBack = onBack;
        _onNext = onNext;

        Managers.UI.SetOrder(GetComponent<Canvas>());
        GetText((int)Texts.TitleText).text = TitleMessage;

        Rebuild();
    }

    // 현재 부상 상태 기준으로 화면 전체를 다시 그린다. (처음 열 때, 치료 적용 후)
    void Rebuild()
    {
        _options.Clear();
        _options.AddRange(AfterRaidTreatmentService.BuildOptions(Managers.Game.Health, _healer));

        RefreshBodyViews();
        RebuildRows();
        RefreshBanner();
        RefreshFooter();
    }

    void RefreshBodyViews()
    {
        HealthService health = Managers.Game.Health;

        if (_bodyViews != null)
        {
            foreach (UI_BodyPartStatus view in _bodyViews)
            {
                if (view != null)
                {
                    view.Refresh(health.GetPart(view.Part));
                }
            }
        }

        GetText((int)Texts.TotalHpText).text = $"{health.TotalHp}/{health.TotalMaxHp}";
    }

    void RebuildRows()
    {
        GameObject content = GetObject((int)Gameobjects.TreatmentListContent);

        if (content.IsNull() == true) return;

        foreach (UI_TreatmentRow row in _rows)
        {
            if (row.IsNull() == false)
            {
                Managers.Resource.Destroy(row.gameObject);
            }
        }

        _rows.Clear();

        // 프리팹의 VerticalLayoutGroup이 높이를 강제로 늘려(Force Expand Height) 행 1개가 영역 전체를 채우던 문제 방지
        VerticalLayoutGroup vlg = content.GetComponent<VerticalLayoutGroup>();
        if (vlg != null)
        {
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
        }

        string symbol = CurrencyUtil.GetSymbol(_healer.preferredCurrency);

        foreach (TreatmentOption option in _options)
        {
            UI_TreatmentRow row = Managers.UI.MakeSubItem<UI_TreatmentRow>(content.transform);
            row.transform.localScale = Vector3.one;
            FixRowHeight(row);
            string amountText = option.kind == TreatmentKind.GeneralHealth ? $"{option.amount} HP" : "";

            row.SetInfo(option, AfterRaidTreatmentService.GetOptionName(option), amountText, $"{option.cost:N0}{symbol}", OnToggleOption);
            _rows.Add(row);
        }
    }

    // 행 높이를 프리팹 원본 높이(없으면 100)로 고정한다. 레이아웃 그룹이 임의로 늘리지 못하게 LayoutElement로 지정.
    static void FixRowHeight(UI_TreatmentRow row)
    {
        RectTransform rt = row.GetComponent<RectTransform>();
        float height = rt != null && rt.sizeDelta.y > 1f ? rt.sizeDelta.y : 100f;

        LayoutElement le = row.GetComponent<LayoutElement>();
        if (le == null) le = row.gameObject.AddComponent<LayoutElement>();

        le.minHeight = height;
        le.preferredHeight = height;
        le.flexibleHeight = 0f;
    }

    void RefreshBanner()
    {
        bool isHealthy = _options.Count == 0;

        GetText((int)Texts.BannerText).text = isHealthy ? HealthyMessage : BannerMessage;

        GameObject listArea = GetObject((int)Gameobjects.TreatmentListArea);

        if (listArea.IsNull() == false)
        {
            listArea.SetActive(isHealthy == false);
        }

        GetButton((int)Buttons.ResetButton)?.gameObject.SetActive(isHealthy == false);
        GetButton((int)Buttons.ApplyButton)?.gameObject.SetActive(isHealthy == false);
    }

    void RefreshFooter()
    {
        Define.Currency currency = _healer.preferredCurrency;
        string symbol = CurrencyUtil.GetSymbol(currency);

        int total = AfterRaidTreatmentService.GetSelectedCost(_options);
        int wealthInRub = Managers.Game.GetTotalWealthInRub();

        // 보유 금액 : 스태시 전체 자산을 치료사 선호 통화로 환산한 값 (아래 canPay 판정과 같은 기준)
        GetText((int)Texts.CashText).text =
            $"{Loc.Get("보유 금액")} : {CurrencyExchange.ConvertFromRub(wealthInRub, currency):N0}{symbol}";
        _totalCostText.text = $"{total:N0}{symbol}";

        // 스태시 자동환전 기준으로 지불할 수 없으면 빨간색 (상점과 같은 판정)
        bool canPay = wealthInRub >= CurrencyExchange.ConvertToRub(total, currency);
        _totalCostText.color = canPay ? Color.white : Color.red;
    }

    // 이전: 치료 화면만 닫고 레이드 종료 팝업(2페이지)으로 돌아간다. 이미 치료한 내용은 그대로 유지된다.
    void OnClickBack()
    {
        Action callback = _onBack;

        Managers.UI.ClosePopupUI(this);
        callback?.Invoke();
    }

    // 다음: 치료 화면을 닫고 레이드 종료를 확정한다. (레이드 종료 팝업의 확인 동작)
    void OnClickNext()
    {
        Action callback = _onNext;

        Managers.UI.ClosePopupUI(this);
        callback?.Invoke();
    }

    #region Callbacks
    void OnToggleOption(TreatmentOption option, bool isOn)
    {
        option.isSelected = isOn;
        RefreshFooter();
    }

    void OnClickReset()
    {
        for (int i = 0; i < _options.Count; i++)
        {
            _options[i].isSelected = true;
            _rows[i].SetCheckedWithoutNotify(true);
        }

        RefreshFooter();
    }

    void OnClickApply()
    {
        if (AfterRaidTreatmentService.GetSelectedCost(_options) <= 0)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("치료할 항목을 선택하세요.", Color.yellow);
            return;
        }

        if (Managers.Game.TryApplyTreatment(_healer, _options, out int paid) == false)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("금액이 부족합니다.", Color.yellow);
            return;
        }

        Managers.UI.MakeSubItem<UI_Guide>().SetInfo("치료를 받았습니다.", Color.white);
        // 저장은 하지 않는다. 레이드 종료가 확정될 때(손실 처리 뒤) 한 번에 저장해야 레이드 도중 상태가 저장되지 않는다.

        // 남은 부상(선택하지 않은 항목)만 다시 표시. 모두 치료했으면 "완전히 건강합니다" 상태가 된다.
        Rebuild();
    }
    #endregion
}