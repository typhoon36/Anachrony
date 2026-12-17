using System.Globalization;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using TMPro;

namespace Scripts.UI.SubItem
{

    /*
     * File: UI_HealthSummary.cs
     * Desc : 인벤토리 하단의 "무게 / 총 체력 / 목마름 / 배고픔" 요약 표시 컴포넌트 (타르코프 HUD 스타일)
     *
     *  [표시 규칙] 항목 하나 = 아이콘 + 값 텍스트 + 서브 텍스트
     *   - 값 텍스트   : 현재값만 크게.        예) 435
     *   - 서브 텍스트 : 값 오른쪽에 작게, 2줄. 윗줄 = 분당 변화량(▲/▼) 또는 단위(KG), 아랫줄 = "/최대값"
     *                   예) ▲9.9
     *                       /435
     *   - 색   : 항목 고유색(체력 초록 / 목마름 파랑 / 배고픔 노랑)이 기본, 남은 비율이 낮으면 경고/위험색으로 바뀐다.
     *            무게는 PlayerMotor 규칙과 동일하게 0.8 미만 정상 / 0.8 이상 노랑 / 1.0 이상 빨강.
     *   - 아이콘: 각 항목의 아이콘 Image를 연결하면 값과 같은 색으로 물든다. (에디터 작업, 비워 두면 무시)
     *
     *  [Memo]
     *  UI_HealthPanel(부위별 전담)과 책임을 섞지 않기 위해 독립 컴포넌트로 두고, 자체 타이머로 Managers.Game을 직접 구독한다.
     *  값/서브 텍스트를 서로 다른 TMP로 나눈 이유: 한 TMP 안에서 <size>/<voffset> 태그로 "윗줄/아랫줄"을 쌓으면
     *  폰트·해상도에 따라 줄 간격이 틀어지기 때문에, 서브 텍스트는 별도 TMP(2줄)로 두고 레이아웃 그룹에 맡긴다.
     */

    public class UI_HealthSummary : MonoBehaviour
    {
        [Header("Value Text (현재값만 크게)")]
        [SerializeField] TextMeshProUGUI _totalHpText;
        [SerializeField] TextMeshProUGUI _hungerText;
        [SerializeField] TextMeshProUGUI _thirstText;
        [SerializeField] TextMeshProUGUI _weightText;

        // 예전 필드명(_hungerRateText/_thirstRateText)으로 연결해 둔 프리팹 참조를 그대로 이어받는다.
        [Header("Sub Text (값 오른쪽 작은 2줄: 윗줄=변화량/단위, 아랫줄=/최대값) - 비워 두면 표시하지 않음")]
        [SerializeField] TextMeshProUGUI _totalHpSubText;
        [FormerlySerializedAs("_hungerRateText")][SerializeField] TextMeshProUGUI _hungerSubText;
        [FormerlySerializedAs("_thirstRateText")][SerializeField] TextMeshProUGUI _thirstSubText;
        [SerializeField] TextMeshProUGUI _weightSubText;

        [Header("Sub Text Format")]
        [SerializeField] string _drainFormat = "▼{0:0.0}";     // 레이드: 분당 감소량 (폰트에 ▼가 없으면 "-{0:0.0}"로 바꾼다)
        [SerializeField] string _recoverFormat = "▲{0:0.0}";   // 스태시: 분당 회복량 (폰트에 ▲가 없으면 "+{0:0.0}"로 바꾼다)
        [SerializeField] string _weightUnit = "KG";

        [Header("Icons")]
        [SerializeField] Image _weightIcon;
        [SerializeField] Image _totalHpIcon;
        [SerializeField] Image _hungerIcon;
        [SerializeField] Image _thirstIcon;
        [SerializeField] bool _tintIcons = true;   // 값과 같은 상태 색으로 아이콘도 물들인다

        [Header("Colors (항목 고유색 = 정상일 때 색)")]
        [SerializeField] Color _weightColor = Color.white;
        [SerializeField] Color _totalHpColor = new Color(0.55f, 0.90f, 0.20f, 1f);   // 초록
        [SerializeField] Color _thirstColor = new Color(0.35f, 0.75f, 1.00f, 1f);    // 파랑
        [SerializeField] Color _hungerColor = new Color(1.00f, 0.85f, 0.20f, 1f);    // 노랑
        [SerializeField] Color _maxColor = new Color(0.60f, 0.60f, 0.60f, 1f);       // "/최대값" 색(고정)

        [Header("State Colors")]
        [SerializeField] Color _warningColor = new Color(0.9f, 0.7f, 0.1f, 1f);
        [SerializeField] Color _criticalColor = new Color(0.85f, 0.2f, 0.2f, 1f);
        [SerializeField] Color _recoverColor = new Color(0.45f, 0.85f, 0.45f, 1f);   // 스태시 회복 표시
        [SerializeField] Color _drainColor = new Color(0.85f, 0.45f, 0.35f, 1f);     // 레이드 감소 표시
        [SerializeField, Range(0f, 1f)] float _warningRatio = 0.3f;   // UI_StatusIconBar의 경고 임계치와 동일하게 맞춤
        [SerializeField, Range(0f, 1f)] float _criticalRatio = 0.15f;

        [Header("Weight Thresholds (PlayerMotor의 무게 규칙과 맞출 것)")]
        [SerializeField, Range(0f, 2f)] float _weightWarningRatio = 0.8f;    // 이 비율부터 이동속도 감소 시작 -> 노랑
        [SerializeField, Range(0f, 2f)] float _weightCriticalRatio = 1.0f;   // 과적: 속도 0.5배, 달리기 불가 -> 빨강

        [SerializeField] float _refreshInterval = 0.5f;
        float _timer;

        void OnEnable()
        {
            SetupTexts();
            Refresh();
        }

        void Update()
        {
            _timer += Time.deltaTime;
            if (_timer < _refreshInterval) return;

            _timer = 0f;
            Refresh();
        }

        // 리치텍스트(색 태그) 사용 + 줄바꿈 금지(값/단위가 다음 줄로 넘어가는 문제 방지). 서브 텍스트의 줄바꿈(\n)은 그대로 먹는다.
        void SetupTexts()
        {
            // 프리팹에 서브 텍스트가 연결돼 있지 않으면 값 텍스트의 자식으로 자동 생성한다. (타르코프식: 435 ▲9.9 / 435)
            EnsureSubText(_totalHpText, ref _totalHpSubText);
            EnsureSubText(_hungerText, ref _hungerSubText);
            EnsureSubText(_thirstText, ref _thirstSubText);
            EnsureSubText(_weightText, ref _weightSubText);

            // 프리팹에 연결된 서브 텍스트(RateText)도 앵커/피벗/크기가 제각각이라 같은 규칙으로 통일한다.
            StyleSub(_totalHpText, _totalHpSubText);
            StyleSub(_hungerText, _hungerSubText);
            StyleSub(_thirstText, _thirstSubText);
            StyleSub(_weightText, _weightSubText);

            SetupText(_totalHpText);
            SetupText(_hungerText);
            SetupText(_thirstText);
            SetupText(_weightText);

            SetupText(_totalHpSubText);
            SetupText(_hungerSubText);
            SetupText(_thirstSubText);
            SetupText(_weightSubText);
        }

        void EnsureSubText(TextMeshProUGUI value, ref TextMeshProUGUI sub)
        {
            if (value == null || sub != null) return;

            Transform existing = value.transform.Find("SubText");
            if (existing != null) { sub = existing.GetComponent<TextMeshProUGUI>(); if (sub != null) return; }

            var go = new GameObject("SubText", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.layer = value.gameObject.layer;
            go.transform.SetParent(value.transform, false);

            sub = go.GetComponent<TextMeshProUGUI>();
            sub.font = value.font;
        }

        // 서브 텍스트 공통 규칙: 값 텍스트의 자식일 때만, 값 글자 크기의 55% / 왼쪽 정렬 / 줄바꿈 없음 / 가운데 앵커 + 왼쪽 피벗.
        // (위치는 PlaceSub가 값 글자 바로 오른쪽으로 옮긴다)
        static void StyleSub(TextMeshProUGUI value, TextMeshProUGUI sub)
        {
            if (value == null || sub == null || sub.transform.parent != value.transform) return;

            sub.fontSize = value.fontSize * 0.55f;
            sub.enableAutoSizing = false;
            sub.alignment = TextAlignmentOptions.Left;
            sub.textWrappingMode = TextWrappingModes.NoWrap;
            sub.overflowMode = TextOverflowModes.Overflow;
            sub.lineSpacing = -20f;
            sub.raycastTarget = false;

            var rt = (RectTransform)sub.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(value.fontSize * 3f, value.fontSize * 1.4f);
        }

        // 서브 텍스트를 값 텍스트 글자 바로 오른쪽에 붙인다. (값 길이가 바뀔 때마다)
        static void PlaceSub(TextMeshProUGUI value, TextMeshProUGUI sub)
        {
            if (value == null || sub == null || sub.transform.parent != value.transform) return;

            float w = value.GetPreferredValues(value.text).x;
            Rect r = ((RectTransform)value.transform).rect;
            float left = value.horizontalAlignment == HorizontalAlignmentOptions.Left ? r.xMin
                       : value.horizontalAlignment == HorizontalAlignmentOptions.Right ? r.xMax - w
                       : r.center.x - w * 0.5f;

            ((RectTransform)sub.transform).anchoredPosition = new Vector2(left + w + 6f - r.center.x, 0f);
        }

        static void SetupText(TextMeshProUGUI text)
        {
            if (text == null) return;

            text.richText = true;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
        }

        public void Refresh()
        {
            if (Managers.Game == null) return;

            var game = Managers.Game;
            MetabolismService meta = game.Metabolism;

            // 총 체력: 변화량 표시 없음 (윗줄 비움)
            SetStat(_totalHpText, _totalHpSubText, _totalHpIcon, game.TotalHp, game.TotalMaxHp, _totalHpColor, null, default);

            // 배고픔/목마름: 레이드면 분당 감소량(▼), 스태시면 분당 회복량(▲)
            GetRateLine(meta, game, isThirst: false, out string hungerRate, out Color hungerRateColor);
            GetRateLine(meta, game, isThirst: true, out string thirstRate, out Color thirstRateColor);

            SetStat(_hungerText, _hungerSubText, _hungerIcon, game.Hunger, game.MaxHunger, _hungerColor, hungerRate, hungerRateColor);
            SetStat(_thirstText, _thirstSubText, _thirstIcon, game.Thirst, game.MaxThirst, _thirstColor, thirstRate, thirstRateColor);

            SetWeight(game.TotalCarryWeight, game.MaxCarryWeight);
        }

        #region 값 + 색
        static string Hex(Color color) => ColorUtility.ToHtmlStringRGB(color);

        // 값 텍스트: 현재값만, 지정 색으로
        static string FormatValue(string current, Color color) => $"<color=#{Hex(color)}>{current}</color>";

        // 서브 텍스트: 윗줄(변화량/단위, 없으면 빈 줄) + 아랫줄 "/최대값".
        // 윗줄이 비어 있어도 "\n"을 남겨 두어, 모든 항목의 "/최대값"이 같은 높이에 놓이게 한다.
        string FormatSub(string topLine, Color topColor, string max)
        {
            string top = string.IsNullOrEmpty(topLine) ? string.Empty : $"<color=#{Hex(topColor)}>{topLine}</color>";
            return $"{top}\n<color=#{Hex(_maxColor)}>/{max}</color>";
        }

        // 상태색은 태그가 직접 지정하므로, 텍스트 컴포넌트 색은 흰색(곱하기 기준)으로 둔다.
        void ApplyColor(TextMeshProUGUI text, Image icon, Color color)
        {
            text.color = Color.white;
            if (_tintIcons && icon != null) icon.color = color;
        }

        void SetStat(TextMeshProUGUI valueText, TextMeshProUGUI subText, Image icon,
                     int current, int max, Color baseColor, string topLine, Color topColor)
        {
            if (valueText == null) return;

            Color color = baseColor;
            if (max > 0)
            {
                // [수정] 예전 코드는 (float)max / current 였다. 현재값이 가득일 때 1.0, 절반일 때 2.0이 되어
                // 경고/위험 조건(≤0.3 / ≤0.15)에 절대 걸리지 않았다. 남은 비율은 current / max 다.
                float ratio = (float)current / max;
                if (ratio <= _criticalRatio) color = _criticalColor;
                else if (ratio <= _warningRatio) color = _warningColor;
            }

            valueText.text = FormatValue(current.ToString(), color);
            ApplyColor(valueText, icon, color);

            if (subText != null) { subText.text = FormatSub(topLine, topColor, max.ToString()); PlaceSub(valueText, subText); }
        }

        void SetWeight(float current, float max)
        {
            if (_weightText == null) return;

            Color color = _weightColor;
            if (max > 0f)
            {
                float ratio = current / max;
                color = ratio >= _weightCriticalRatio ? _criticalColor
                      : ratio >= _weightWarningRatio ? _warningColor
                      : _weightColor;
            }

            // 숫자 서식은 문화권(1,000.0 / 1.000,0)에 따라 달라지지 않도록 Invariant로 고정한다.
            _weightText.text = FormatValue(current.ToString("0.0", CultureInfo.InvariantCulture), color);
            ApplyColor(_weightText, _weightIcon, color);

            if (_weightSubText != null)
            {
                _weightSubText.text = FormatSub(_weightUnit, _maxColor, max.ToString("0.#", CultureInfo.InvariantCulture));
                PlaceSub(_weightText, _weightSubText);
            }
        }
        #endregion

        #region 분당 감소/회복량
        void GetRateLine(MetabolismService meta, GameManager game, bool isThirst, out string line, out Color color)
        {
            line = null;
            color = _drainColor;

            if (meta == null) return;

            if (meta.IsRecovering)
            {
                // 스태시: 감소가 멈추고 천천히 차오른다. 이미 가득이면 더 올라갈 곳이 없으므로 +0 (회색)
                int cur = isThirst ? game.Thirst : game.Hunger;
                int max = isThirst ? game.MaxThirst : game.MaxHunger;
                bool full = max > 0 && cur >= max;
                float rate = full ? 0f : meta.RecoverPerMinute;

                line = string.Format(CultureInfo.InvariantCulture, _recoverFormat, rate);
                color = rate > 0.001f ? _recoverColor : _maxColor;
                return;
            }

            float drain = isThirst
                ? meta.GetThirstDrainPerMinute(game.Stats, game.Health)
                : meta.GetHungerDrainPerMinute(game.Stats);
            if (drain <= 0.001f) return;

            line = string.Format(CultureInfo.InvariantCulture, _drainFormat, drain);
            color = _drainColor;
        }
        #endregion
    }
}