using System.Text;
using TMPro;
using UnityEngine;

namespace Scripts.UI.SubItem
{
    /*
     * File : UI_TraderInfoTooltip.cs 
     * Desc : 상인 슬롯의 InfoText 호버 시 상인 정보를 표시하는 툴팁입니다.
     *        슬롯의 자식이 아니라 소속 캔버스 루트의 자식으로 생성되어(MakeSubItem),
     *        슬롯 순서와 상관없이 항상 맨 위에 그려집니다.
     */
    public class UI_TraderInfoTooltip : UI_Base
    {
        [SerializeField] TextMeshProUGUI _titleText;
        [SerializeField] TextMeshProUGUI _descriptionText;
        [SerializeField] TextMeshProUGUI _detailText;

        CanvasGroup _canvasGroup;

        public override bool Init()
        {
            if (base.Init() == false) return false;

            _canvasGroup = GetComponent<CanvasGroup>();

            // 툴팁 위에 포인터가 있어도 InfoText의 호버 이벤트가 유지되도록 합니다.
            if (_canvasGroup != null)
            {
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = false;
            }

            return true;
        }

        /// <summary>
        /// 상인 정보와 우호도 조건을 채운 뒤 앵커 근처에 툴팁을 표시합니다.
        /// </summary>
        /// <param name="traderData">표시할 상인 데이터</param>
        /// <param name="anchor">위치 기준이 되는 RectTransform (InfoText)</param>
        public void Show(TraderData traderData, RectTransform anchor)
        {
            if (traderData == null) return;

            Init(); // Start() 전 호출 대비

            if (_titleText != null)
                _titleText.text = Loc.Get(traderData.traderName);

            if (_descriptionText != null)
                _descriptionText.text = Loc.Get(traderData.traderDescription ?? string.Empty);

            if (_detailText != null)
                _detailText.text = BuildDetailText(traderData);

            RectTransform self = (RectTransform)transform;
            self.localScale = Vector3.one;   // SetParent(worldPositionStays) 때문에 바뀐 스케일 복구

            gameObject.SetActive(true);
            PlaceNear(anchor);
        }

        /// <summary>
        /// 현재 우호도, 거래액 및 다음 우호도 레벨 조건을 문자열로 구성합니다.
        /// </summary>
        string BuildDetailText(TraderData traderData)
        {
            int traderId = traderData.traderId;
            int currentLevel = Managers.Game.GetTraderLoyaltyLevel(traderId);
            float loyalty = Managers.Game.GetTraderLoyalty(traderId);
            long tradeVolume = Managers.Game.GetTraderTradeVolume(traderId);

            StringBuilder text = new StringBuilder();
            text.AppendLine(Loc.Format("우호도 레벨: {0}", ToRoman(currentLevel)));
            text.AppendLine(Loc.Format("우호도: {0}", loyalty.ToString("0.000")));
            text.AppendLine(Loc.Format("거래액: {0}", GameManager.FormatAbbreviated(tradeVolume)));

            if (Managers.Game.TryGetNextLoyaltyRequirement(traderId, out int nextLevel,
                out int requiredPlayerLevel, out float requiredValue, out long requiredSpend))
            {
                text.AppendLine();
                text.AppendLine(Loc.Format("다음 우호도 레벨: {0}", ToRoman(nextLevel)));
                text.AppendLine(Loc.Format("플레이어 레벨: {0}", requiredPlayerLevel));
                text.AppendLine(Loc.Format("필요 우호도: {0}", requiredValue.ToString("0.000")));
                text.Append(Loc.Format("필요 거래액: {0}", GameManager.FormatAbbreviated(requiredSpend)));
            }
            else
            {
                text.AppendLine();
                text.Append(Loc.Get("최대"));
            }

            return text.ToString();
        }

        /// <summary>
        /// 우호도 레벨을 툴팁에 사용할 로마 숫자로 변환합니다.
        /// </summary>
        static string ToRoman(int level)
        {
            return level switch
            {
                1 => "I",
                2 => "II",
                3 => "III",
                _ => "-"
            };
        }

        /// <summary>
        /// 툴팁 패널을 숨깁니다.
        /// </summary>
        public void Hide()
        {
            gameObject.SetActive(false);
        }

        /// <summary>
        /// 앵커(InfoText)의 우하단에 툴팁 좌상단을 맞추고, 캔버스 밖으로 나가면 안쪽으로 당깁니다.
        /// </summary>
        void PlaceNear(RectTransform anchor)
        {
            if (anchor == null) return;

            RectTransform self = (RectTransform)transform;
            RectTransform area = transform.parent as RectTransform;   // 루트 캔버스
            if (area == null) return;

            self.pivot = new Vector2(0f, 1f);

            Vector3[] a = new Vector3[4];
            anchor.GetWorldCorners(a);          // 0:좌하 1:좌상 2:우상 3:우하
            self.position = a[3];

            Vector3[] c = new Vector3[4];
            Vector3[] s = new Vector3[4];
            area.GetWorldCorners(c);
            self.GetWorldCorners(s);

            Vector3 shift = Vector3.zero;
            if (s[2].x > c[2].x) shift.x = c[2].x - s[2].x;   // 오른쪽 초과
            if (s[0].x < c[0].x) shift.x = c[0].x - s[0].x;   // 왼쪽 초과
            if (s[0].y < c[0].y) shift.y = c[0].y - s[0].y;   // 아래 초과
            if (s[2].y > c[2].y) shift.y = c[2].y - s[2].y;   // 위 초과

            self.position += shift;
        }
    }
}