using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scripts.UI.SubItem
{
    /*
     * File: UI_InfoPanel.cs
     * Desc : 종합정보 패널 UI 
     * 
     * [Memo]
     * HealthPanel과 동일하게 OnEnable() 시 자동 갱신되므로
     * UI_StashScene 쪽에서는 다른 패널처럼 SetActive 토글만 해주면 된다 (별도 분기 불필요).
     * 레벨/재화/스킬 + 누적 통계(LifetimeStats)를 한 화면에 보여준다.
     */

    public class UI_InfoPanel : MonoBehaviour
    {
        [Header("닉네임/레벨/경험치")]
        [SerializeField] TextMeshProUGUI _nicknameText;       // 비워 두면 자식 중 이름이 "NicknameText"인 텍스트를 자동으로 찾는다
        [SerializeField] TextMeshProUGUI _levelText;
        [SerializeField] TextMeshProUGUI _expText;

        [Header("누적 통계 - 상단 요약 타일 1줄")]
        [SerializeField] TextMeshProUGUI _raidCountText;      // (R) 레이드 횟수
        [SerializeField] TextMeshProUGUI _survivedText;       // (S) 생존 횟수
        [SerializeField] TextMeshProUGUI _kiaText;            // KIA
        [SerializeField] TextMeshProUGUI _miaText;            // (MIA) 작전 중 실종
        [SerializeField] TextMeshProUGUI _killText;           // (K) 사살 횟수
        [SerializeField] TextMeshProUGUI _playtimeText;       // 플레이 시간

        [Header("누적 통계 - 상단 요약 타일 2줄")]
        [SerializeField] TextMeshProUGUI _ranThroughText;     // (RT) 도주 횟수
        [SerializeField] TextMeshProUGUI _survivalRateText;   // (S/R) 생존률
        [SerializeField] TextMeshProUGUI _avgSurvivalTimeText;// 평균 생존 시간
        [SerializeField] TextMeshProUGUI _survivalStreakText; // 연속 생존 횟수
        [SerializeField] TextMeshProUGUI _killDeathText;      // (K/D)
        [SerializeField] TextMeshProUGUI _createdAgoText;     // 캐릭터 만든지

        [Header("누적 통계 - 일반 통계")]
        [SerializeField] TextMeshProUGUI _createdDateText;    // 캐릭터 생성 날짜
        [SerializeField] TextMeshProUGUI _lastPlayedText;     // 마지막 플레이 날짜
        [SerializeField] TextMeshProUGUI _stashValueText;      // 창고에 있는 아이템 가치 합계
        [SerializeField] TextMeshProUGUI _lootedExpText;      // 아이템 획득 경험치 합계
        [SerializeField] TextMeshProUGUI _healthExpText;      // 체력 회복 경험치 합계

        [Header("누적 통계 - 건강 및 신체 상태")]
        [SerializeField] TextMeshProUGUI _healTotalText;        // 치료한 체력 합계
        [SerializeField] TextMeshProUGUI _foodTotalText;        // 섭취한 음식 합계
        [SerializeField] TextMeshProUGUI _waterTotalText;       // 섭취한 물 합계
        [SerializeField] TextMeshProUGUI _usedItemTotalText;    // 사용한 의약품 합계

        [Header("누적 통계 - 파밍")]
        [SerializeField] TextMeshProUGUI _moveTotalText;       // 이동 거리 합계

        [Header("누적 통계 - 전투")]
        [SerializeField] TextMeshProUGUI _usedAmmoText;        // 사용한 탄약 합계
        [SerializeField] TextMeshProUGUI _armorAbsorbedText;     // 방어구로 흡수한 피해 합계

        void OnEnable()
        {
            RefreshAll();
        }

        public void RefreshAll()
        {
            if (Managers.Game == null) return;
            StatsService stats = Managers.Game.Stats;

            if (stats != null)
                RefreshCharacter(stats);

            RefreshLifetime(Managers.Game.LifetimeStats);
        }

        void RefreshCharacter(StatsService stats)
        {
            if (_nicknameText == null)
            {
                foreach (TextMeshProUGUI t in GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    if (t.name == "NicknameText") { _nicknameText = t; break; }
                }
            }

            if (_nicknameText != null)
                _nicknameText.text = Managers.Game.Name;

            if (_levelText != null)
                _levelText.text = $"Lv. {stats.Level}";

            if (_expText != null)
                _expText.text = $"{stats.TotalExp:N0}";
        }

        void RefreshLifetime(LifetimeStats ls)
        {
            if (ls == null) return;

            bool hasRaid = ls.RaidCount > 0;
            bool hasSurvived = (ls.SurvivedCount + ls.RanThroughCount) > 0;

            // 상단 1줄
            Set(_raidCountText, ls.RaidCount.ToString());
            Set(_survivedText, ls.SurvivedCount.ToString());
            Set(_kiaText, ls.KiaCount.ToString());
            Set(_miaText, ls.MiaCount.ToString());
            Set(_killText, ls.KillCount.ToString());
            Set(_playtimeText, FormatDuration(ls.TotalPlaytimeSec));

            // 상단 2줄 - 분모가 0이면 "-" (EFT 화면과 동일)
            Set(_ranThroughText, ls.RanThroughCount.ToString());
            Set(_survivalRateText, hasRaid ? $"{ls.SurvivalRate * 100f:0}%" : "-");
            Set(_avgSurvivalTimeText, hasSurvived ? FormatDuration(ls.AverageSurvivalTimeSec) : "-");
            Set(_survivalStreakText, ls.CurrentSurvivalStreak.ToString());

            Set(_killDeathText, hasRaid ? $"{ls.KillDeathRatio:0.00}" : "-");
            Set(_createdAgoText, FormatAgo(ls.CharacterCreatedTicks));

            // 하단 상세 - 일반
            Set(_createdDateText, FormatDate(ls.CharacterCreatedTicks));
            Set(_lastPlayedText, FormatDate(ls.LastPlayedTicks));
            Set(_stashValueText, CalcStashValue().ToString("N0"));
            Set(_lootedExpText, "-"); // 아이템 획득 경험치 시스템이 아직 없음(경험치는 처치/퀘스트로만 획득)
            if (Managers.Game.Stats != null)
                Set(_healthExpText, Managers.Game.Stats.VitalitySkillExp.ToString("N0")); // 치료로 쌓인 생명력 경험치

            // 건강 및 신체 상태
            Set(_healTotalText, ls.TotalHealed.ToString("N0"));
            Set(_foodTotalText, ls.TotalFoodConsumed.ToString("N0"));
            Set(_waterTotalText, ls.TotalWaterConsumed.ToString("N0"));
            Set(_usedItemTotalText, ls.TotalMedicalUsed.ToString("N0"));

            // 파밍
            Set(_moveTotalText, FormatDistance(ls.TotalDistanceTraveled));

            // 전투
            Set(_usedAmmoText, ls.TotalAmmoFired.ToString("N0"));
            Set(_armorAbsorbedText, ls.TotalArmorAbsorbed.ToString("N0"));
        }

        // 창고(InvenItem)에 있는 아이템의 가치 합계 = 단가 x 수량
        static long CalcStashValue()
        {
            long sum = 0;
            foreach (var item in Managers.Game.InvenItem.Values)
            {
                if (item == null) continue;
                sum += (long)item.itemPrice * Mathf.Max(1, item.itemCount);
            }
            return sum;
        }

        // 미터 -> "850 m" / "12.35 km"
        static string FormatDistance(float meters)
        {
            return meters >= 1000f ? $"{meters / 1000f:0.00} km" : $"{meters:0} m";
        }

        static void Set(TextMeshProUGUI text, string value)
        {
            if (text != null) text.text = value;
        }

        // 초 단위 -> "12시간 34분". 1시간 미만이면 분만 표기.
        static string FormatDuration(float totalSeconds)
        {
            int totalMinutes = Mathf.FloorToInt(totalSeconds / 60f);
            int hours = totalMinutes / 60;
            int minutes = totalMinutes % 60;
            return hours > 0 ? Loc.Format("{0}시간 {1}분", hours, minutes) : Loc.Format("{0}분", minutes);
        }

        // Ticks(long) -> "yyyy.MM.dd". 0이면(아직 기록 안 됨) "-".
        static string FormatDate(long ticks)
        {
            if (ticks == 0) return "-";
            return new DateTime(ticks).ToString("yyyy.MM.dd");
        }

        // Ticks(long) -> "방금 전 / 5분 전 / 3시간 전 / 12일 전".
        static string FormatAgo(long ticks)
        {
            if (ticks == 0) return "-";

            TimeSpan span = DateTime.Now - new DateTime(ticks);
            if (span.TotalMinutes < 1) return Loc.Get("방금 전");
            if (span.TotalHours < 1) return Loc.Format("{0}분 전", (int)span.TotalMinutes);
            if (span.TotalDays < 1) return Loc.Format("{0}시간 전", (int)span.TotalHours);
            return Loc.Format("{0}일 전", (int)span.TotalDays);
        }
    }
}