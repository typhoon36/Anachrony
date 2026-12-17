using UnityEngine;


namespace Scripts.Contents.Controllers.Monster
{
    /*
     * File: MonsterDecision.cs
     * Desc: 몬스터 행동 결정 시스템
     */
    public sealed class MonsterDecision
    {
        readonly MonsterMemory _memory;
        readonly MonsterContext _context;
        readonly MonsterPerception _perception;
        readonly MonsterHealth _health;

        const float AttackMaxHeightDiff = 1.6f;   // 이보다 층 차이가 나면 공격하지 않는다
        const float AttackTargetHeight = 1.2f;    // 시야 확인에 쓰는 목표 높이(가슴)

        public MonsterDecisionType CurrentDecision { get; set; }

        public MonsterDecision(MonsterContext context, MonsterMemory memory, MonsterPerception perception)
        {
            _memory = memory;
            _context = context;
            _perception = perception;
            _context.Monster.TryGetComponent(out _health);
        }

        /// <summary>
        /// 매 프레임마다 현재 상태를 평가하고 결정
        /// </summary>
        public void Tick() { CurrentDecision = Evaluate(); }

        /// <summary>
        /// 현재 상태를 평가하고 결정
        /// </summary>
        MonsterDecisionType Evaluate() => EvaluateMelee();

        // 스캐브런: 카르마가 높을수록 타겟을 놓친 뒤 수색/배회 없이 제자리에 머무는 개체가 늘어난다. 개체당 1회만 굴린다.
        readonly float _stayRoll = Random.value;

        // 근접 거리 안이면 Attack, 아니면 끝까지 Chase.
        MonsterDecisionType EvaluateMelee()
        {
            if (_memory.HasTarget)
            {
                Transform target = _memory.CurrentTarget;
                Vector3 toTarget = target.position - _context.Transform.position;
                float dist = toTarget.magnitude;

                // 거리만 보면 벽/바닥 너머의 플레이어에게도 공격/점화를 시작한다.
                // 같은 층(높이 차 제한) + 사이에 벽(Block)이 없을 때만 공격하고, 아니면 계속 추적한다.
                bool inRange = dist <= _context.Monster.AttackRange
                               && Mathf.Abs(toTarget.y) <= AttackMaxHeightDiff
                               && _perception.HasLineOfSight(target.position + Vector3.up * AttackTargetHeight);

                return inRange ? MonsterDecisionType.Attack : MonsterDecisionType.Chase;
            }

            if (MissionManager.Mode == RaidMode.Scav && _stayRoll < Managers.Game.Trader.GetScavStayChance())
                return MonsterDecisionType.Idle;

            if (_memory.HasLastKnownPosition) return MonsterDecisionType.Search;

            return MonsterDecisionType.Patrol;
        }
    }
}