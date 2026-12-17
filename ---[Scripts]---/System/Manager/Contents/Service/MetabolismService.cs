using Scripts.Contents.Scenes;
using UnityEngine;

/// <summary>
/// 시간 경과에 따른 배고픔/목마름 감소와, 0이 되었을 때의 지속 데미지를 처리합니다.
/// Stats와 Health 인스턴스는 Init/LoadGame에서 교체되므로 생성자에서 보관하지 않고
/// Tick 호출 때마다 전달받습니다.
/// </summary>
public class MetabolismService
{
    const float REDUCE_INTERVAL_SEC = 60f; // 배고픔/목마름 감소 간격

    const float PENALTY_INTERVAL_SEC = 1f;   // 배고픔/목마름이 0일 때 지속 데미지를 주는 간격

    const float HUNGER_REDUCE_AMOUNT = 3.5f;
    const float THIRST_REDUCE_AMOUNT = 3.3f;

    const float STIM_SIDE_EFFECT_THIRST_MULTIPLIER = 2f; //부작용

    // 스태시 씬(은신처)에서만 배고픔/목마름이 천천히 차오른다. 이 동안에는 감소/굶주림 데미지를 멈춘다.
    const float STASH_RECOVER_INTERVAL_SEC = 10f; // 회복 간격
    const int STASH_RECOVER_AMOUNT = 10;          // 한 번에 차는 양
    const float SCENE_CHECK_INTERVAL_SEC = 0.5f;  // 씬 종류 확인 간격 (CurrentScene이 매번 FindAnyObjectByType이라 캐시한다)

    float _reduceTime;
    float _penaltyTime;
    float _recoverTime;
    float _sceneCheckTime = SCENE_CHECK_INTERVAL_SEC; // 첫 Tick에 바로 확인
    bool _isStashScene;

    // 정수 스탯에 반영하고 남은 소수 감소량 (정수로 버리면 3.5가 사실상 4가 되어 스킬 보정이 먹히지 않는다)
    float _hungerRemainder;
    float _thirstRemainder;

    // ── UI 표시용: 분당 감소/회복량 ──────────────────────────────────────────────
    /// <summary>스태시 씬이라 감소가 멈추고 회복 중인가.</summary>
    public bool IsRecovering => _isStashScene;

    /// <summary>스태시에서 분당 회복량.</summary>
    public float RecoverPerMinute => STASH_RECOVER_AMOUNT * (60f / STASH_RECOVER_INTERVAL_SEC);

    /// <summary>레이드 중 분당 배고픔 감소량. 스킬(에너지 소모 배율)을 반영한다.</summary>
    public float GetHungerDrainPerMinute(StatsService stats)
        => stats == null ? 0f : HUNGER_REDUCE_AMOUNT * stats.EnergyConsumptionMultiplier * (60f / REDUCE_INTERVAL_SEC);

    /// <summary>레이드 중 분당 목마름 감소량. 스킬과 자극제 부작용(2배)을 반영한다.</summary>
    public float GetThirstDrainPerMinute(StatsService stats, HealthService health)
    {
        if (stats == null) return 0f;

        float amount = THIRST_REDUCE_AMOUNT * stats.EnergyConsumptionMultiplier;
        if (health != null && health.IsStimSideEffectActive) amount *= STIM_SIDE_EFFECT_THIRST_MULTIPLIER;
        return amount * (60f / REDUCE_INTERVAL_SEC);
    }

    /// <summary>
    /// 매 프레임 호출합니다.
    /// </summary>
    public void Tick(float deltaTime, StatsService stats, HealthService health)
    {
        if (stats == null || health == null) return;

        // 둘 다 0이면 감소하지 않음
        if (stats.MaxHunger <= 0 && stats.MaxThirst <= 0) return;

        UpdateSceneCache(deltaTime);

        // 스태시 씬: 천천히 회복만 하고, 감소/굶주림 데미지 타이머는 멈춘다.
        if (_isStashScene)
        {
            RecoverInStash(deltaTime, stats);
            return;
        }

        _recoverTime = 0f;

        _reduceTime += deltaTime;
        _penaltyTime += deltaTime;

        if (_reduceTime >= REDUCE_INTERVAL_SEC)
        {
            _reduceTime = 0f;
            ReduceStats(stats, health);
        }

        // 대사량 0 페널티(지속 데미지)는 1초에 한 번만 적용
        if (_penaltyTime >= PENALTY_INTERVAL_SEC)
        {
            _penaltyTime = 0f;
            ApplyDepletionDamage(stats, health);
        }
    }

    void UpdateSceneCache(float deltaTime)
    {
        _sceneCheckTime += deltaTime;
        if (_sceneCheckTime < SCENE_CHECK_INTERVAL_SEC) return;

        _sceneCheckTime = 0f;
        BaseScene scene = Managers.Scene != null ? Managers.Scene.CurrentScene : null;
        _isStashScene = scene != null && scene.SceneType == Define.Scene.Stash;
    }

    /// <summary>
    /// 스태시 씬에서 STASH_RECOVER_INTERVAL_SEC마다 배고픔/목마름을 STASH_RECOVER_AMOUNT씩 채웁니다.
    /// (Stats의 setter가 최대치로 Clamp 한다)
    /// </summary>
    void RecoverInStash(float deltaTime, StatsService stats)
    {
        _recoverTime += deltaTime;
        if (_recoverTime < STASH_RECOVER_INTERVAL_SEC) return;

        _recoverTime = 0f;
        if (stats.MaxHunger > 0) stats.Hunger += STASH_RECOVER_AMOUNT;
        if (stats.MaxThirst > 0) stats.Thirst += STASH_RECOVER_AMOUNT;
    }

    /// <summary>
    /// 배고픔과 목마름을 한 번 감소시킵니다.
    /// 탈수 가속 중에는 목마름이 2배로 감소하고, 건강 스킬이 높을수록 감소량이 줄어듭니다.
    /// 소수 감소량은 버리지 않고 다음 감소 때로 이월합니다.
    /// </summary>
    void ReduceStats(StatsService stats, HealthService health)
    {
        float energyMultiplier = stats.EnergyConsumptionMultiplier;

        if (stats.MaxHunger > 0)
        {
            _hungerRemainder += HUNGER_REDUCE_AMOUNT * energyMultiplier;

            int wholeHunger = (int)_hungerRemainder;
            _hungerRemainder -= wholeHunger;

            stats.Hunger = Mathf.Max(0, stats.Hunger - wholeHunger);
        }

        if (stats.MaxThirst > 0)
        {
            float thirstAmount = THIRST_REDUCE_AMOUNT * energyMultiplier;

            if (health.IsStimSideEffectActive)
            {
                thirstAmount *= STIM_SIDE_EFFECT_THIRST_MULTIPLIER;
            }

            _thirstRemainder += thirstAmount;

            int wholeThirst = (int)_thirstRemainder;
            _thirstRemainder -= wholeThirst;

            stats.Thirst = Mathf.Max(0, stats.Thirst - wholeThirst);
        }
    }

    /// <summary>
    /// 배고픔/목마름이 0일 때 부위에 데미지를 줍니다.
    /// 배고픔 0: 머리와 흉부에 1. 목마름 0: 모든 부위에 1이며, 탈진으로 스태미나가 0이 됩니다.
    /// 엘리트 신진대사는 피해만 받지 않고, 스태미나 봉인 같은 다른 효과는 그대로 유지됩니다.
    /// </summary>
    void ApplyDepletionDamage(StatsService stats, HealthService health)
    {
        bool immuneToDamage = stats.IsImmuneToDepletionDamage;

        if (stats.Hunger <= 0 && !immuneToDamage)
        {
            health.GetPart(Define.BodyPart.Head).TakeDamage(1);
            health.GetPart(Define.BodyPart.Thorax).TakeDamage(1);
        }

        if (stats.Thirst <= 0)
        {
            stats.Stamina = 0;

            if (immuneToDamage)
            {
                return;
            }

            for (int i = 0; i < (int)Define.BodyPart.MaxCount; i++)
            {
                health.GetPart((Define.BodyPart)i).TakeDamage(1);
            }
        }
    }
}