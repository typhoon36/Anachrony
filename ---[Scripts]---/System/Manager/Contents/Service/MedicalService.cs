using UnityEngine;

// 치료 아이템 사용 채널링
public class MedicalService
{
    public bool IsChanneling { get; set; }
    public float Progress { get; set; }
    public Define.UseType CurrentUseType { get; set; }

    UseItemData _pendingItem;
    // 퀵슬롯 UI가 "지금 진행 중인 게 내 아이템인지" 확인할 수 있도록 외부 노출.
    // (OnProgress/OnCanceled/OnCompleted 이벤트 자체는 어떤 아이템인지 정보를 안 실어 보내므로 필요)
    public UseItemData PendingItem => _pendingItem;

    Define.BodyPart? _targetPart;
    float _timer;
    float _duration;
    float _channelStartTime;
    System.Action<UseItemData.UseResult> _onComplete;

    // 마지막 TryStartTreatment가 실패한 이유 (UI 안내 문구용). 성공하면 null.
    public string LastFailReason { get; private set; }

    public static event System.Action<float> OnProgress;
    public static event System.Action OnCanceled;
    public static event System.Action<UseItemData.UseResult> OnCompleted;

    static readonly Define.UseType[] BodyTargetTypes =
    {
        Define.UseType.Bandage, Define.UseType.Splint, Define.UseType.MediKit,
        Define.UseType.SurgeryKit, Define.UseType.Tourniquet,
    };

    // 대상 부위가 필요한 타입인데 치료할 부위가 없으면(이미 다 나음) false.
    // preferredPart: 건강 패널의 특정 부위에 드롭했을 때 그 부위를 지정한다. null이면 가장 시급한 부위를 자동 선정.
    //                부위가 필요 없는 타입(음식/음료/진통제/스팀)은 무시한다.
    public bool TryStartTreatment(UseItemData item, System.Action<UseItemData.UseResult> onComplete = null,
        Define.BodyPart? preferredPart = null)
    {
        LastFailReason = null;

        if (IsChanneling)
        {
            LastFailReason = "이미 사용 중입니다.";
            return false;
        }

        if (item == null || item.currentValue <= 0)
        {
            LastFailReason = "사용할 수 없는 아이템입니다.";
            return false;
        }

        bool needsTarget = System.Array.IndexOf(BodyTargetTypes, item.useType) >= 0;

        Define.BodyPart? target = null;
        if (needsTarget)
        {
            if (preferredPart.HasValue)
            {
                if (item.CanUseOn(preferredPart.Value) == false)
                {
                    LastFailReason = "이 부위에는 사용할 수 없습니다.";
                    return false;
                }
                target = preferredPart;
            }
            else
            {
                target = AutoSelectTarget(item);
                if (target == null)
                {
                    LastFailReason = "치료할 부위가 없습니다.";
                    return false;
                }
            }
        }

        _pendingItem = item;
        _targetPart = target;
        _duration = item.ChannelDuration;
        _onComplete = onComplete;
        _timer = 0f;
        _channelStartTime = Time.time;
        CurrentUseType = item.useType;

        if (_duration <= 0f)
        {
            Complete();
            return true;
        }

        IsChanneling = true;
        Progress = 0f;
        return true;
    }

    public void CancelTreatment()
    {
        if (!IsChanneling) return;

        IsChanneling = false;
        Progress = 0f;
        _pendingItem = null;
        OnCanceled?.Invoke();
    }

    // GameManager.OnUpdate()에서 호출
    public void Tick(float deltaTime)
    {
        if (!IsChanneling) return;

        // 피격당했으면 즉시 취소
        if (PlayerHealth.LastHitTime > _channelStartTime)
        {
            CancelTreatment();
            return;
        }

        _timer += deltaTime;
        Progress = Mathf.Clamp01(_timer / _duration);
        OnProgress?.Invoke(Progress);

        if (_timer >= _duration)
            Complete();
    }

    void Complete()
    {
        IsChanneling = false;
        Progress = 1f;

        UseItemData item = _pendingItem;
        UseItemData.UseResult result = item.UseItem(_targetPart);

        // 스택(itemCount > 1)은 한 개분 용량이 바닥나도 나머지 개수가 남아 있으니, 개수를 1 줄이고 새 아이템처럼 용량을 채운다.
        // (이걸 안 하면 바닥난 순간 스택 전체가 인벤토리에서 사라진다)
        if (result == UseItemData.UseResult.UsedDepleted && item.itemCount > 1)
        {
            item.itemCount--;
            item.currentValue = item.maxUseValue;
            result = UseItemData.UseResult.UsedRemaining;
        }

        OnCompleted?.Invoke(result);
        _onComplete?.Invoke(result);

        _onComplete = null;
        _pendingItem = null;
    }

    // 사용 유형별로 가장 시급한 부위를 자동 선정
    static Define.BodyPart? AutoSelectTarget(UseItemData item)
    {
        for (int i = 0; i < (int)Define.BodyPart.MaxCount; i++)
        {
            var part = (Define.BodyPart)i;
            if (item.CanUseOn(part)) return part;
        }
        return null;
    }
}