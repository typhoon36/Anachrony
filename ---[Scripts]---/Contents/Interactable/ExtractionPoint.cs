using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/*
 * File : ExtractionPoint.cs
 * Desc : 탈출구.
 *        진입 조건(열쇠, 루블, 배낭, 진영, 퀘스트, 최소 레이드 시간, 개방 확률)을 검사하고,
 *        조건을 만족한 채 extractTime 동안 머물면 탈출을 완료한다.
 *        활성 목록(Active)은 UI의 탈출구 목록이 사용한다.
 */
public class ExtractionPoint : MonoBehaviour
{
    [Header("Extract Settings")]
    public string extractName = "탈출구";
    public float extractTime = 5f;

    [Header("Conditions")]
    public string requireKeyId = "";
    public int requireRoubles = 0;
    public bool requireNoBackpack = false;
    public bool pmcOnly = false;
    public bool scavOnly = false;

    [Tooltip("이 탈출구를 쓰려면 클리어해야 하는 퀘스트 Id입니다. 0이면 조건 없음.")]
    public int requireQuestId = 0;

    [Header("Timing")]
    [Tooltip("레이드 시작 후 최소 몇 초가 지나야 이 탈출구가 열리는지 설정합니다. 0이면 처음부터 열립니다.")]
    public float minRaidTimeSeconds = 0f;

    [Header("Random Availability")]
    [Range(0f, 1f)]
    [Tooltip("이번 레이드에 이 탈출구가 열릴 확률입니다. 1이면 항상 열립니다.")]
    public float openChance = 1f;

    // 탈출 완료 후 MonitorRoutine이 ExtractRoutine을 다시 시작하지 않게 막는 플래그 (레이드당 1회)
    static bool s_extracted;

    bool _isOpenThisRaid = true;
    bool _isPlayerInZone = false;
    Coroutine _monitorCoroutine;
    Coroutine _extractCoroutine;
    string _lastShownReason;

    // 씬에서 활성화된 탈출구 목록 (UI_PlayScene의 탈출구 목록 표시용)
    static readonly List<ExtractionPoint> _active = new List<ExtractionPoint>();
    public static IReadOnlyList<ExtractionPoint> Active => _active;

    // UI_PlayScene의 ExtractionCountText용. 남은 초를 1초마다 알리고, 끝나거나 취소되면 End를 보낸다.
    public static event System.Action<int> OnExtractCountdown;
    public static event System.Action OnExtractCountdownEnd;

    /// <summary>
    /// 이번 레이드에서 내 모드(PMC/스캐브) 기준으로 목록에 노출되는 탈출구인지 여부.
    /// 이번 레이드에 닫혀 있거나 다른 모드 전용이면 false.
    /// </summary>
    public bool IsListedThisRaid
    {
        get
        {
            if (!_isOpenThisRaid) return false;
            if (pmcOnly && MissionManager.Mode != RaidMode.Pmc) return false;
            if (scavOnly && MissionManager.Mode != RaidMode.Scav) return false;
            return true;
        }
    }

    /// <summary>
    /// 지금 바로 조건 없이 탈출할 수 있는지 여부. false면 목록에 "?"로 표시됩니다.
    /// </summary>
    public bool CanExtractNow => CheckConditions() == null;

    void Awake()
    {
        s_extracted = false;
        _isOpenThisRaid = openChance >= 1f || Random.value < openChance;
    }

    void OnEnable()
    {
        if (!_active.Contains(this)) _active.Add(this);
    }

    void OnDisable()
    {
        _active.Remove(this);


        if (_extractCoroutine != null)
        {
            _extractCoroutine = null;
            OnExtractCountdownEnd?.Invoke();
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
        {
            return;
        }

        _isPlayerInZone = true;
        _lastShownReason = null;
        _monitorCoroutine = StartCoroutine(MonitorRoutine());
    }

    void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("Player"))
        {
            return;
        }

        _isPlayerInZone = false;

        if (_monitorCoroutine != null)
        {
            StopCoroutine(_monitorCoroutine);
            _monitorCoroutine = null;
        }

        if (_extractCoroutine != null)
        {
            StopCoroutine(_extractCoroutine);
            _extractCoroutine = null;
            OnExtractCountdownEnd?.Invoke();

            Managers.UI.MakeSubItem<UI_Guide>()
                .SetInfo(Loc.Get("탈출 취소됨"), Color.yellow);
        }
    }

    /// <summary>
    /// 탈출구 조건을 반복 확인하고 조건 충족 시 탈출을 시작합니다.
    /// </summary>
    IEnumerator MonitorRoutine()
    {
        while (_isPlayerInZone && !s_extracted)
        {
            if (_extractCoroutine == null)
            {
                string failReason = CheckConditions();

                if (failReason != null)
                {
                    if (failReason != _lastShownReason)
                    {
                        Managers.UI.MakeSubItem<UI_Guide>()
                            .SetInfo(Loc.Format("{0}: {1}",
                            Loc.Get(extractName), failReason),
                            Color.red);

                        _lastShownReason = failReason;
                    }
                }
                else
                {
                    _lastShownReason = null;
                    _extractCoroutine = StartCoroutine(ExtractRoutine());
                }
            }

            yield return new WaitForSeconds(0.3f);
        }
    }

    /// <summary>
    /// 탈출 조건을 확인합니다.
    /// </summary>
    /// <returns>
    /// 조건을 만족하면 null을 반환하고,
    /// 조건을 만족하지 않으면 실패 사유를 반환합니다.
    /// </returns>
    string CheckConditions()
    {
        if (!_isOpenThisRaid)
        {
            return Loc.Get("탈출구가 닫혀 있습니다.");
        }

        if (pmcOnly && MissionManager.Mode != RaidMode.Pmc)
        {
            return Loc.Get("PMC 전용 탈출구입니다.");
        }

        if (scavOnly && MissionManager.Mode != RaidMode.Scav)
        {
            return Loc.Get("스캐브 전용 탈출구입니다.");
        }

        if (requireNoBackpack)
        {
            if (Managers.Game.Inventory.CurrentArmor.TryGetValue(Define.ArmorType.Backpack,
                out ArmorItemData backpack))
            {
                if (backpack != null && !backpack.IsNull())
                {
                    return Loc.Get("가방을 착용하지 않아야 합니다.");
                }
            }
        }

        if (requireRoubles > 0 &&
            Managers.Game.Gold < requireRoubles)
        {
            return Loc.Format("돈{0} 필요합니다.", requireRoubles);
        }

        if (!string.IsNullOrEmpty(requireKeyId) &&
            int.TryParse(requireKeyId, out int keyId))
        {
            int count =
                Managers.Game.Inventory.CountItemAcrossPlayer(keyId);

            if (count <= 0)
            {
                return Loc.Get("열쇠가 없습니다.");
            }
        }

        if (requireQuestId > 0 && !IsQuestCleared(requireQuestId))
        {
            return Loc.Get("특정 임무를 완료해야 사용할 수 있습니다.");
        }

        if (minRaidTimeSeconds > 0f &&
            RaidStats.ElapsedTime < minRaidTimeSeconds)
        {
            int remain
                = Mathf.CeilToInt(minRaidTimeSeconds - RaidStats.ElapsedTime);

            return Loc.Format("{0}초 후에 사용할 수 있습니다.", remain);
        }

        return null;
    }

    /// <summary>
    /// GameManager의 런타임 완료 퀘스트 조회 API를 사용합니다.
    /// </summary>
    static bool IsQuestCleared(int questId)
    {
        return Managers.Game.IsQuestCleared(questId);
    }

    /// <summary>
    /// 탈출 카운트다운을 처리합니다.
    /// </summary>
    IEnumerator ExtractRoutine()
    {
        float startTime = Time.time;
        float timer = 0f;

        while (timer < extractTime)
        {
            if (!_isPlayerInZone)
            {
                OnExtractCountdownEnd?.Invoke();
                yield break;
            }

            if (PlayerHealth.LastHitTime >= startTime)
            {
                _extractCoroutine = null;
                OnExtractCountdownEnd?.Invoke();

                yield break;
            }

            string midReason = CheckConditions();

            if (midReason != null)
            {
                _extractCoroutine = null;
                OnExtractCountdownEnd?.Invoke();

                yield break;
            }

            // 매초 Guide를 새로 띄우면 메시지가 겹치므로, 고정 위치의 ExtractionCountText로 표시한다.
            OnExtractCountdown?.Invoke(Mathf.CeilToInt(extractTime - timer));

            yield return new WaitForSeconds(1f);
            timer += 1f;
        }

        OnExtractCountdownEnd?.Invoke();

        if (requireRoubles > 0)
        {
            Managers.Game.Gold -= requireRoubles;
        }

        if (!string.IsNullOrEmpty(requireKeyId) &&
            int.TryParse(requireKeyId, out int keyId))
        {
            Managers.Game.Inventory.TryConsumeItemAcrossPlayer(
                keyId,
                1);
        }

        s_extracted = true;
        _isPlayerInZone = false;
        if (_monitorCoroutine != null)
        {
            StopCoroutine(_monitorCoroutine);
            _monitorCoroutine = null;
        }

        _extractCoroutine = null;
        OnExtractCountdownEnd?.Invoke();
        MissionManager.OnExtractSuccess();
    }
}