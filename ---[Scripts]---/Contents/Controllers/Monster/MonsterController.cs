using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Scripts.Contents.Controllers.Monster
{
    /*
     * 몬스터 공통 컨트롤러 (abstract). 타입별 공격은 ZombieController / ExploderController가 구현.
     * 공통: 틱 루프, 동료 피격 전파, 음성, NavMesh 속도, 컴포넌트 참조
     */
    public abstract class MonsterController : MonoBehaviour
    {
        // 살아있는 몬스터 목록 (동료 피격 전파용)
        public static readonly List<MonsterController> ActiveMonsters = new();

        [SerializeField] float _tickInterval = 0.15f;
        [SerializeField] string _voicePrefix = "Voice/Zombie_";
        [SerializeField] AudioSource _voiceSource;

        [Header("Reaction")]
        [SerializeField] float _reactionDelayMin = 0.4f;
        [SerializeField] float _reactionDelayMax = 0.9f;
        [SerializeField] float _hitFlinchSec = 0.35f;
        [SerializeField] float _alertDelayMin = 0.6f;
        [SerializeField] float _alertDelayMax = 1.8f;
        [SerializeField] float _alertPositionErrorM = 4f;

        [Header("Patrol")]
        [SerializeField] float _patrolRadius = 12f;

        public float ReactionDelayMin => _reactionDelayMin;
        public float ReactionDelayMax => _reactionDelayMax;
        public float HitFlinchSec => _hitFlinchSec;
        public float PatrolRadius => _patrolRadius;
        public float AttackInterval => _stat != null ? _stat.AttackInterval : 1.2f;
        public float BaseSpeed { get; private set; } = 3.5f;

        // ---- 타입별 구현 지점 ----
        /// <summary>이 거리 안이면 Attack 상태로 전환 (MonsterDecision이 사용)</summary>
        public abstract float AttackRange { get; }

        void Awake()
        {
            if (spawnPos == Vector3.zero) spawnPos = transform.position;

            NavMeshAgent agent = GetComponent<NavMeshAgent>();
            if (agent == null)
            {
                agent = gameObject.AddComponent<NavMeshAgent>();
                agent.height = 2f;
                agent.radius = 0.4f;
            }

            _health = GetComponent<MonsterHealth>();

            Animator animator = GetComponentInChildren<Animator>();

            // 이동은 NavMeshAgent가 담당한다. 프리팹의 Apply Root Motion이 켜져 있으면 클립의 루트 이동과
            // 에이전트 이동이 겹칠 수 있어, 코드에서도 확실히 꺼 둔다.
            if (animator != null) animator.applyRootMotion = false;

            MonsterAnim = new MonsterAnimator(animator);

            // MonsterStat은 [DefaultExecutionOrder(-100)]이라 이미 시트 값이 적용된 상태.
            TryGetComponent(out _stat);
            if (_stat != null && _stat.MoveSpeed > 0f) BaseSpeed = _stat.MoveSpeed;
            agent.speed = BaseSpeed;

            if (_voiceSource == null && !TryGetComponent(out _voiceSource))
                _voiceSource = gameObject.AddComponent<AudioSource>();

            _voiceSource.playOnAwake = false;
            _voiceSource.spatialBlend = 1f;
            _voiceSource.rolloffMode = AudioRolloffMode.Linear;
            _voiceSource.minDistance = 2f;
            _voiceSource.maxDistance = 18f;
            _voiceSource.dopplerLevel = 0f;
            _voiceSource.pitch = Random.Range(0.9f, 1.1f);

            Context = new MonsterContext(this, transform, agent, animator, new MonsterVoice(_voicePrefix, _voiceSource));
            Perception = new MonsterPerception(Context);
            Memory = new MonsterMemory();
            Decision = new MonsterDecision(Context, Memory, Perception);
            StateMachine = new MonsterStateMachine(Context, Memory);

            _nextTickTime = Time.time + Random.Range(0f, _tickInterval);
            OnInit();
        }

        void OnEnable() => ActiveMonsters.Add(this);
        void OnDisable() => ActiveMonsters.Remove(this);

        void Update()
        {
            // 플레이어가 쓰러지면 몬스터는 추적/공격을 멈추고 제자리에 선다.
            if (Managers.Game != null && Managers.Game.IsPlayerDown)
            {
                HaltForPlayerDown();
                return;
            }

            MonsterAnim.SetSpeed(Context.Agent.velocity.magnitude);

            if (TickOverride()) return;

            if (Time.time < _nextTickTime) return;
            _nextTickTime = Time.time + _tickInterval;

            Perception.Tick();
            Memory.UpdateFromPerception(Perception);
            ApplyPendingAlert();
            Decision.Tick();
            StateMachine.Tick(Decision.CurrentDecision);
        }

        void LateUpdate() { NoiseAlertSystem.ClearFrame(); }

        void HaltForPlayerDown()
        {
            NavMeshAgent agent = Context.Agent;

            if (agent.enabled && agent.isOnNavMesh && agent.isStopped == false)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            MonsterAnim.SetSpeed(0f);
        }

        void OnDestroy() { StateMachine?.Dispose(); }

        /// <summary>Attack 상태에서 매 틱 호출. nextAttackTime은 상태가 관리하는 다음 공격 가능 시각.</summary>
        public abstract void AttackTick(ref float nextAttackTime);
        public virtual void AttackReset() { }
        /// <summary>사망 시 폭발해야 하는지 (점화 중 사망)</summary>
        public virtual bool WillExplodeOnDeath => false;
        public virtual void ExplodeOnDeath() { }
        /// <summary>Awake 끝에서 호출 (시트 값 적용 후). 타입별 초기화용.</summary>
        protected virtual void OnInit() { }
        /// <summary>true를 반환하면 이번 프레임의 AI 틱을 건너뜀 (예: 점화 중)</summary>
        protected virtual bool TickOverride() => false;

        public float FireBlockedUntil { get; private set; }
        public void DelayFire(float sec) { FireBlockedUntil = Mathf.Max(FireBlockedUntil, Time.time + sec); }

        // 동료 피격 소식(지연 후 적용)
        bool _hasPendingAlert;
        float _pendingAlertTime;
        Vector3 _pendingAlertPos;

        public void ReceiveAlert(Vector3 sourcePos)
        {
            if (_hasPendingAlert) return;
            if (_health != null && _health.IsDead) return;

            _hasPendingAlert = true;
            _pendingAlertTime = Time.time + Random.Range(_alertDelayMin, _alertDelayMax);
            _pendingAlertPos = sourcePos;
        }

        void ApplyPendingAlert()
        {
            if (!_hasPendingAlert || Time.time < _pendingAlertTime) return;
            _hasPendingAlert = false;
            Memory.AlertToPosition(_pendingAlertPos, _alertPositionErrorM);
        }

        float _nextTickTime;
        protected MonsterHealth _health;
        protected MonsterStat _stat;

        public Vector3 spawnPos; // MonsterSpawningPool이 기록. 배회 중심점.

        #region Component Ref
        public MonsterContext Context { get; set; }
        public MonsterPerception Perception { get; set; }
        public MonsterMemory Memory { get; set; }
        public MonsterDecision Decision { get; set; }
        public MonsterStateMachine StateMachine { get; set; }
        public MonsterAnimator MonsterAnim { get; private set; }
        #endregion

        public void PlayHitVoice() => Context?.Voice.OnHitTaken();
        public void PlayDeathVoice() => Context?.Voice.OnDeath();

    }
}