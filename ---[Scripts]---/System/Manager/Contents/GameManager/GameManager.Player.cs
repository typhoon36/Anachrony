using Scripts.Contents.Controllers.Monster;
using Scripts.Controller.Player;
using UnityEngine;

// 플레이어 기본 정보, 피격/사망 처리, 신체 상태 갱신
public partial class GameManager
{
    public string Name
    {
        get { return _gameData.Name; }
        set { _gameData.Name = value; }
    }

    public Define.Faction PlayerFaction
    {
        get { return _gameData.PlayerFaction; }
        set { _gameData.PlayerFaction = value; }
    }

    public Vector3 CurrentPos
    {
        get { return _gameData.CurrentPos; }
        set { _gameData.CurrentPos = value; }
    }

    public System.Collections.Generic.Dictionary<Define.DefaultPart, SkinnedData> DefaultPart
    {
        get { return _gameData.DefaultPart; }
        set { _gameData.DefaultPart = value; }
    }

    #region ================ 체력 (UI 표시용) =========================================================
    public BodyPartHealth GetPart(Define.BodyPart part) => Health.GetPart(part);
    public int TotalHp => Health.TotalHp;
    public int TotalMaxHp => Health.TotalMaxHp;
    public bool IsDead => Health.IsDead; // 사망조건

    // 플레이어가 쓰러진 상태인가. 체력 사망(IsDead)뿐 아니라 레이드 시간초과(MIA)도 포함한다.
    // 몬스터 AI/피격/사운드가 "사망 후 연출" 중인지 판단하는 데 쓴다. 플레이어 오브젝트가 사라지면 false.
    PlayerController _downCheckController;

    public bool IsPlayerDown
    {
        get
        {
            if (_player == null) return false;

            if (_downCheckController == null) _downCheckController = _player.GetComponent<PlayerController>();

            return _downCheckController != null && _downCheckController.State == Define.State.Die;
        }
    }
    #endregion

    #region ================ 레이드 월드 정리 =========================================================
    /// <summary>
    /// 탈출 성공 시 월드를 정리한다: 몬스터 스폰 중단, 남은 몬스터 제거, 플레이어 오브젝트 제거.
    /// 플레이어는 다음 레이드 GameScene.Init()에서 랜덤 스폰 위치에 새로 만들어진다.
    /// </summary>
    public void ClearRaidWorld()
    {
        // 스포너가 더 이상 몬스터를 만들지 못하게 한다 (Update의 리필 루프 정지)
        foreach (MonsterSpawningPool pool in Object.FindObjectsByType<MonsterSpawningPool>())
        {
            pool.StopAllCoroutines();
            pool.enabled = false;
        }

        // 몬스터(살아있는 개체와 시체 모두) 제거
        foreach (MonsterHealth monster in Object.FindObjectsByType<MonsterHealth>())
            Object.Destroy(monster.gameObject);

        if (_player != null)
            Object.Destroy(_player);

        _player = null;
        _downCheckController = null;
    }
    #endregion

    #region ================ 피격 / 사망 =========================================================
    public HealthService.AttackResult OnAttacked(DamageInfo info, float armorClass = 0f, float? bluntThroughput = null)
    {
        HealthService.AttackResult result = Health.OnAttacked(info, armorClass, bluntThroughput);

        if (result.isDead)
        {
            OnDead(info.attacker);
        }

        return result;
    }

    // killer: 사망 시점의 마지막 피격 공격자(DamageInfo.attacker). null이면 "알 수 없음"으로 표기.
    public void OnDead(GameObject killer = null)
    {
        HandlePlayerDown(ResolveKillerName(killer), isTimeout: false);
    }

    /// <summary>
    /// 레이드 타임리밋 초과 시 사망처리
    /// </summary>
    public void OnRaidTimeout()
    {
        HandlePlayerDown(null, isTimeout: true);
    }

    /// <summary>
    /// 마지막 공격자의 표시 이름을 반환합니다. 공격자가 없으면 "???"입니다.
    /// </summary>
    static string ResolveKillerName(GameObject killer)
    {
        if (killer == null)
        {
            return "???";
        }

        MonsterStat stat = killer.GetComponentInParent<MonsterStat>();

        return stat != null ? stat.Name : killer.name;
    }

    /// <summary>
    /// 사망/시간초과 공통 처리. State.Die 가드로 같은 프레임의 중복 호출을 무시합니다.
    /// </summary>
    void HandlePlayerDown(string killerName, bool isTimeout)
    {
        if (_player == null)
        {
            Debug.LogWarning("[PlayerDown] _player가 null이라 사망 처리를 건너뜀 (사망 BGM/팝업 없음)");
            return;
        }

        PlayerController controller = _player.GetComponent<PlayerController>();

        if (controller == null ||
            controller.State == Define.State.Die)
        {
            Debug.LogWarning($"[PlayerDown] 사망 처리 건너뜀: controller={(controller == null ? "null" : controller.State.ToString())}");
            return;
        }

        controller.State = Define.State.Die;

        // 다른 소리는 모두 멈추고 사망 BGM(BGM2)만 재생한다.
        Debug.Log($"[PlayerDown] PlayDeathBgm 호출 (timeout={isTimeout}, killer={killerName})");
        Managers.Sound.PlayDeathBgm();

        // 손실 요약 팝업과 이후 처리는 MissionManager가 담당한다.
        MissionManager.ShowDeathSummary(Name, killerName, isTimeout);
    }
    #endregion

    #region ================ 신체 상태 =========================================================
    int _lastBodyStateFrame = -1;

    public void UpdateBodyStates(float deltaTime)
    {
        // 다른 곳에서도 호출될 수 있으므로 한 프레임에 한 번만 실행한다.
        if (_lastBodyStateFrame == Time.frameCount)
        {
            return;
        }

        _lastBodyStateFrame = Time.frameCount;

        bool isDead = Health.UpdateBodyStates(deltaTime);

        // 골절/파괴 다리 상태로 질주 시 사지 추가 피해
        if (!isDead)
        {
            Health.TickFractureSprintDamage(deltaTime, IsPlayerSprinting());
        }

        if (isDead)
        {
            OnDead();
        }
    }

    bool IsPlayerSprinting()
    {
        if (_player == null)
        {
            return false;
        }

        PlayerMotor motor = _player.GetComponent<PlayerMotor>();

        return motor != null && motor.IsSprinting;
    }
    #endregion
}