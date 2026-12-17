using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Scripts.UI.SubItem;

namespace Scripts.UI.Scene
{
    /*
     * File: UI_MapSelectScene.Insurance.cs
     * Desc : UI_MapSelectScene의 보험 화면 (PMC 전용)
     */
    public partial class UI_MapSelectScene
    {
        List<TraderData> _insuranceTraders = new List<TraderData>();
        TraderData _selectedInsuranceTrader;
        List<UI_InsuranceItemSlot> _insuranceSlots = new List<UI_InsuranceItemSlot>();
        UI_InsuranceEquipmentPreview _equipmentPreview;
        Color? _defaultInsuranceCostColor;   // 보험료 텍스트의 원래 색 (소지금 부족 시 빨강으로 바꿨다가 되돌린다)

        // 회수 소요시간 라벨 기준(초)
        const float FastCollectMaxSec = 18000f;
        const float NormalCollectMaxSec = 72000f;

        #region === Panel & Tabs ===
        void ShowInsurancePanel()
        {
            ShowPanel(Gameobjects.InsurancePanel);

            // 왼쪽 장비 미리보기 - 슬롯 11개를 수동으로 InsuranceEquipmentPreviewRoot 밑에 직접
            // 배치했으므로, 별도 Resources 프리팹을 새로 Instantiate하지 않고 이미 씬에 붙여둔
            // UI_InsuranceEquipmentPreview 컴포넌트를 그대로 가져다 쓴다.
            // (UI_Base.Start()가 씬 로드 시 Init()을 한 번 자동 호출하므로 여기서 또 Init()을 부를 필요 없음)
            GameObject previewRoot = GetObject((int)Gameobjects.InsuranceEquipmentPreviewRoot);
            if (previewRoot != null)
            {
                if (_equipmentPreview == null)
                    _equipmentPreview = previewRoot.GetComponent<UI_InsuranceEquipmentPreview>();

                _equipmentPreview?.Refresh(); // 마지막 장착 상태 이후 바뀌었을 수 있으니 화면 열 때마다 갱신
            }

            LoadInsuranceTraders();
            RefreshInsuranceItemList();
            ShowInsuranceTab(false); // 기본은 "보험들 물품 선택" 탭
        }

        // showInsured=true: "보험된 물품"(가입 완료 목록, 읽기전용) / false: "보험들 물품 선택"
        void ShowInsuranceTab(bool showInsured)
        {
            GetObject((int)Gameobjects.InsuredItemsPanel)?.SetActive(showInsured);
            GetObject((int)Gameobjects.InsuranceSelectPanel)?.SetActive(!showInsured);

            if (showInsured) RefreshInsuredItemsList();
        }
        #endregion

        #region === Insured Items Tab ===
        // 이미 보험 가입된 장비 목록(읽기전용) - "보험된 물품" 탭
        void RefreshInsuredItemsList()
        {
            GameObject parent = GetObject((int)Gameobjects.InsuredItemsLayoutGroup);
            if (parent == null) return;

            parent.transform.DestroyAllChildren();

            int insuredCount = 0;
            foreach (var (item, indent) in GetInsurableRaidItems())
            {
                if (AddInsuredItemSlot(parent.transform, item, indent))
                    insuredCount++;
            }

            SetText(Texts.InsuredItemsCountText, Loc.Format("{0}개의 물품이 보험 가입됨", insuredCount));
        }

        /// <summary>
        /// 보험 가입된 아이템의 읽기 전용 슬롯을 생성한다.
        /// </summary>
        bool AddInsuredItemSlot(Transform parent, ItemData item, int indent)
        {
            if (!item.isInsured) return false;

            TraderData trader = FindTrader(item.insuredTraderId);
            UI_InsuranceItemSlot slot = Managers.UI.MakeSubItem<UI_InsuranceItemSlot>(parent);

            // 이미 가입된 항목은 비용 없이 가입 완료 상태로 표시한다.
            slot.SetInfo(item, 0, true, null, trader?.traderName);
            slot.SetIndent(indent);
            return true;
        }
        #endregion

        #region === Trader ===
        void LoadInsuranceTraders()
        {
            _insuranceTraders = FilterTraders(t => t.canInsure);

            TMP_Dropdown dropdown = GetObject((int)Gameobjects.InsuranceTraderDropdown)?.GetComponent<TMP_Dropdown>();
            if (dropdown == null) return;

            dropdown.ClearOptions();
            List<string> options = new List<string>();
            foreach (TraderData t in _insuranceTraders)
                options.Add(Loc.Format("{0} (보험료 {1})", Loc.Get(t.traderName),
                    (t.insuranceRate *
                    (1f - Managers.Game.Trader.GetTraderLoyaltyDiscount(t.traderId))).ToString("P0")));
            dropdown.AddOptions(options);
            DropdownUtil.FitTemplate(dropdown);

            dropdown.SetValueWithoutNotify(0);
            _selectedInsuranceTrader = _insuranceTraders.Count > 0 ? _insuranceTraders[0] : null;
            RefreshInsuranceTraderInfo();
        }

        void OnChangeInsuranceTrader(int index)
        {
            // 보험업자를 바꾸면 보험료가 달라져 목록을 다시 만든다. 이때 체크해 둔 항목이 풀리지 않게 기억해 둔다.
            HashSet<ItemData> keepChecked = new HashSet<ItemData>();
            foreach (UI_InsuranceItemSlot slot in _insuranceSlots)
                if (slot.IsChecked && !slot.Item.isInsured) keepChecked.Add(slot.Item);

            _selectedInsuranceTrader = (index >= 0 && index < _insuranceTraders.Count) ? _insuranceTraders[index] : null;
            RefreshInsuranceTraderInfo();
            RefreshInsuranceItemList(keepChecked);
        }

        // 트레이더 아이콘 + 회수 시간 + 회수 소요시간(느림/보통/빠름) + 소지금 표시
        void RefreshInsuranceTraderInfo()
        {
            Image icon = GetObject((int)Gameobjects.InsuranceTraderIcon)?.GetComponent<Image>();
            if (icon != null) icon.sprite = _selectedInsuranceTrader != null ? _selectedInsuranceTrader.traderIcon : null;

            TraderData trader = _selectedInsuranceTrader;
            if (trader == null)
            {
                SetText(Texts.InsuranceReturnTimeText, "-");
                SetText(Texts.InsuranceCollectSpeedText, "-");
                SetText(Texts.InsuranceWalletText, "0");
                SetText(Texts.InsuranceTraderLevelText, "-");
                SetText(Texts.InsuranceTraderLoyaltyText, "-");
                return;
            }

            SetText(Texts.InsuranceTraderLevelText, $"{Managers.Game.GetTraderLoyaltyLevel(trader.traderId)}");
            SetText(Texts.InsuranceTraderLoyaltyText, Loc.Format("{0} (호감도)",
                Managers.Game.GetTraderLoyalty(trader.traderId).ToString("N2")));

            float delaySec = trader.insuranceReturnDelaySec > 0f
                ? trader.insuranceReturnDelaySec
                : InsuranceService.DEFAULT_RETURN_DELAY_SEC;
            float expireSec = trader.insuranceMailboxExpireSec > 0f
                ? trader.insuranceMailboxExpireSec
                : InsuranceService.DEFAULT_MAILBOX_EXPIRE_SEC;

            string speedLabel = expireSec <= FastCollectMaxSec
                ? Loc.Get("빠름") : expireSec <= NormalCollectMaxSec
                ? Loc.Get("보통") : Loc.Get("느림");

            SetText(Texts.InsuranceReturnTimeText, Loc.Format("회수 시간: {0}시간", Mathf.CeilToInt(delaySec / 3600f)));
            SetText(Texts.InsuranceCollectSpeedText, Loc.Format("회수 소요시간: {0}", speedLabel));
            SetText(Texts.InsuranceWalletText, Loc.Format($"창고{{0:N0}} : \n", Managers.Game.GetCurrency(trader.preferredCurrency)));
        }

        List<TraderData> FilterTraders(System.Func<TraderData, bool> predicate)
        {
            List<TraderData> result = new List<TraderData>();
            foreach (TraderData t in Managers.Data.Traders)
                if (predicate(t)) result.Add(t);
            return result;
        }

        /// <summary>
        /// traderId에 해당하는 상인을 반환한다. 없으면 null.
        /// </summary>
        TraderData FindTrader(int traderId)
        {
            List<TraderData> found = FilterTraders(t => t.traderId == traderId);
            return found.Count > 0 ? found[0] : null;
        }
        #endregion

        #region === Insurable Items ===
        // 보험 가능 여부는 "어디에 들어있는지"가 아니라 "아이템 종류"로 결정된다
        static bool IsInsurableType(ItemData item)
        {
            if (item == null) return false;
            // 무기/방어구(부위)/탄창 자체는 보험 가능
            if (item is WeaponItemData) return true;
            else if (item is ArmorItemData) return true;
            else if (item is MagazineItemData) return true;

            return false;
        }

        // (item, indent) - indent>0이면 부모(무기) 아래 부착물 행. 방탄판(부위별 파츠)은 세분화 대상에서 제외.
        List<(ItemData item, int indent)> GetInsurableRaidItems()
        {
            List<(ItemData, int)> insurable = new List<(ItemData, int)>();
            AddEquippedInsurableItems(insurable);

            // 리그/주머니/배낭에 "낱개로" 들어있는 아이템들 - 위치 상관없이 기어 타입(무기/방어구/탄창)만
            // 개별 보험 대상. UseItem/Junk/Ammo/Key 등은 IsInsurableType()에서 걸러져 자동 제외된다.
            AddInsurableContents(insurable, Managers.Game.RigItem);
            AddInsurableContents(insurable, Managers.Game.PocketItem);
            AddInsurableContents(insurable, Managers.Game.BackpackItem);

            return insurable;
        }

        /// <summary>
        /// 현재 장착된 무기와 보험 가능한 방어구를 목록에 추가한다.
        /// </summary>
        void AddEquippedInsurableItems(List<(ItemData, int)> insurable)
        {
            AddIfEquipped(insurable, Managers.Game.CurrentWeapon);
            AddIfEquipped(insurable, Managers.Game.SecondaryWeapon);

            // 권총(권총집). 권총은 보험 가능 - 주무기와 동일하게 취급.
            // 근접무기는 데이터 필드가 없어 여전히 미포함(요구사항).
            AddIfEquipped(insurable, Managers.Game.PistolWeapon);

            foreach (var kv in Managers.Game.Inventory.CurrentArmor)
            {
                // 파우치(보안 컨테이너)는 보험에 가입할 수 없다.
                if (kv.Key == Define.ArmorType.SecureContainer) continue;
                AddIfEquipped(insurable, kv.Value);
            }
        }

        // 장착하지 않은 슬롯은 null이 아니라 id 0인 빈 데이터로 남는다(JsonUtility가 null 필드를 기본 객체로 복원).
        // 이런 빈 데이터는 보험 목록에 올리지 않는다.
        static bool IsEmptyGear(ItemData item)
        {
            return item == null || item.IsNull() || item.id == 0;
        }

        static void AddIfEquipped(List<(ItemData, int)> insurable, ItemData item)
        {
            if (IsEmptyGear(item)) return;
            insurable.Add((item, 0));

            // 무기에 꽂힌 탄창/튜브 탄창도 별도 보험 대상
            if (item is WeaponItemData weapon)
            {
                if (!IsEmptyGear(weapon.AttachedMag)) insurable.Add((weapon.AttachedMag, 1));
                if (!IsEmptyGear(weapon.TubeMag)) insurable.Add((weapon.TubeMag, 1));
            }
        }

        void AddInsurableContents(List<(ItemData, int)> insurable, Dictionary<int, ItemData> source)
        {
            if (source == null) return;
            foreach (ItemData item in source.Values)
            {
                if (IsEmptyGear(item)) continue;
                if (!IsInsurableType(item)) continue;

                insurable.Add((item, 0));
            }
        }
        #endregion

        #region === Select & Buy ===
        // 현재 장착 중이거나 보관 중인 보험 가능 아이템 목록을 그린다.
        void RefreshInsuranceItemList(HashSet<ItemData> keepChecked = null)
        {
            GameObject parent = GetObject((int)Gameobjects.InsuranceItemLayoutGroup);
            if (parent == null) return;

            parent.transform.DestroyAllChildren();
            _insuranceSlots.Clear();

            foreach (var (item, indent) in GetInsurableRaidItems())
            {
                int cost = _selectedInsuranceTrader != null
                    ? Managers.Game.GetInsuranceCost(item, _selectedInsuranceTrader)
                    : 0;

                UI_InsuranceItemSlot slot = Managers.UI.MakeSubItem<UI_InsuranceItemSlot>(parent.transform);
                slot.SetInfo(item, cost, item.isInsured, OnToggleInsuranceItem);
                slot.SetIndent(indent);
                _insuranceSlots.Add(slot);


                if (keepChecked != null && keepChecked.Contains(item)) slot.SetChecked(true);
            }

            RefreshInsuranceCostText();
        }

        void OnToggleInsuranceItem(UI_InsuranceItemSlot slot, bool value)
        {
            RefreshInsuranceCostText();
        }

        void OnClickSelectAllInsurance(bool value)
        {
            foreach (UI_InsuranceItemSlot slot in _insuranceSlots)
                slot.SetChecked(value);
            RefreshInsuranceCostText();
        }

        void RefreshInsuranceCostText()
        {
            int checkedCount = 0;
            int total = 0;
            foreach (UI_InsuranceItemSlot slot in _insuranceSlots)
            {
                if (!slot.IsChecked || slot.Item.isInsured) continue;
                checkedCount++;
                if (_selectedInsuranceTrader != null)
                    total += Managers.Game.GetInsuranceCost(slot.Item, _selectedInsuranceTrader);
            }

            // 주의: 앞에 $를 붙이면 {0:N0}가 숫자 0으로 먼저 계산돼 합계가 항상 0으로 표시된다.
            SetText(Texts.InsuranceTotalCostText, Loc.Format("비용 : \n {0:N0}", total));
            SetText(Texts.InsuranceSelectedCountText, Loc.Format("{0}개의 아이템이 선택됨", checkedCount));

            // 소지금보다 비싸면 보험료를 빨간색으로 표시
            long wallet = _selectedInsuranceTrader != null
                ? Managers.Game.GetCurrency(_selectedInsuranceTrader.preferredCurrency) : 0;

            TextMeshProUGUI costText = GetText((int)Texts.InsuranceTotalCostText);
            if (costText != null)
            {
                if (_defaultInsuranceCostColor == null) _defaultInsuranceCostColor = costText.color;
                costText.color = total > wallet ? Color.red : _defaultInsuranceCostColor.Value;
            }

            SyncSelectAllToggle();
        }

        // 개별 체크 상태에 맞춰 "전체 보험 들기" 토글을 갱신한다. (이벤트는 발생시키지 않는다)
        void SyncSelectAllToggle()
        {
            Toggle selectAll = GetObject((int)Gameobjects.InsuranceSelectAllToggle)?.GetComponent<Toggle>();
            if (selectAll == null) return;

            int selectable = 0;
            int selected = 0;
            foreach (UI_InsuranceItemSlot slot in _insuranceSlots)
            {
                if (slot.Item.isInsured) continue;

                selectable++;
                if (slot.IsChecked) selected++;
            }

            selectAll.SetIsOnWithoutNotify(selectable > 0 && selected == selectable);

        }

        void OnClickBuyInsurance()
        {
            if (_selectedInsuranceTrader == null)
            {
                ShowGuide("보험업자를 선택해주세요.", Color.yellow);
                return;
            }

            // 소지금이 모자라면 일부만 가입되지 않도록 먼저 전체 보험료를 확인한다.
            int requiredTotal = 0;
            foreach (UI_InsuranceItemSlot slot in _insuranceSlots)
            {
                if (!slot.IsChecked || slot.Item.isInsured) continue;
                requiredTotal += Managers.Game.GetInsuranceCost(slot.Item, _selectedInsuranceTrader);
            }

            long wallet = Managers.Game.GetCurrency(_selectedInsuranceTrader.preferredCurrency);
            if (requiredTotal > wallet)
            {
                ShowGuide(Loc.Format("보험료가 부족합니다. (필요 {0:N0} / 보유 {1:N0})", requiredTotal, wallet), Color.yellow);
                return;
            }

            int insuredCount = 0;
            int totalCost = 0;

            foreach (UI_InsuranceItemSlot slot in _insuranceSlots)
            {
                if (!slot.IsChecked || slot.Item.isInsured) continue;

                if (Managers.Game.TryInsureItem(slot.Item, _selectedInsuranceTrader, out int cost))
                {
                    insuredCount++;
                    totalCost += cost;
                }
            }

            if (insuredCount == 0)
            {
                ShowGuide("보험에 가입할 아이템을 선택해주세요.", Color.yellow);
                return;
            }

            ShowGuide(Loc.Format("{0}개 아이템 보험 가입 완료 (-{1})", insuredCount, totalCost.ToString("N0")), Color.white);
            RefreshInsuranceItemList();   // 가입 완료된 항목은 체크 고정 + 비용 재계산
            RefreshInsuranceTraderInfo(); // 소지금 갱신
            _equipmentPreview?.Refresh(); // 왼쪽 장비 미리보기의 보험 배지 즉시 반영
        }
        #endregion
    }
}