using UnityEngine;

namespace Scripts.Contents.Controllers.Monster
{
    /* 
     * 근접 공격 좀비: 
     * - 휘두르기 시작 -> windup 후 판정 -> AttackInterval 대기 
     */
    [AddComponentMenu("Scripts/Monster/ZombieController")]
    public class ZombieController : MonsterController
    {
        [Header("Melee")]
        [SerializeField] float _meleeRange = 1.8f;
        [SerializeField] float _meleeWindupSec = 0.6f;
        [SerializeField] float _meleeHitAngleDeg = 60f;
        [SerializeField] float _meleeBleedChance = 0.25f;
        [SerializeField] int _attackDamage = 15;
        [SerializeField] int _attackPenetration = 10;
        [Tooltip("근접 공격의 최소 관통력. 총알용 관통력(_attackPenetration)이 낮으면 방어등급 2 이상 방어구에 거의 막혀 " +
                 "둔기 전달률(15%)만 들어가므로, 근접 공격은 이 값 이상으로 판정한다. 방어구 감쇠(최대 30%)는 그대로 적용된다.")]
        [SerializeField, Min(0)] int _minMeleePenetration = 100;
        [Tooltip("플레이어 콜라이더에 BodyPartTag가 없을 때 맞는 부위를 무작위로 정한다. 끄면 항상 흉부.")]
        [SerializeField] bool _randomHitPartWhenUntagged = true;
        [SerializeField] float _aimHeight = 1.2f;
        [SerializeField] LayerMask _hitMask = ~0;

        static readonly RaycastHit[] s_hits = new RaycastHit[8];
        float _swingHitTime;

        public override float AttackRange => _meleeRange;

        protected override void OnInit()
        {
            if (_stat != null && _stat.AttackDamage > 0) _attackDamage = _stat.AttackDamage;
        }

        public override void AttackReset() => _swingHitTime = 0f;

        public override void AttackTick(ref float nextAttackTime)
        {
            if (_swingHitTime > 0f)
            {
                if (Time.time < _swingHitTime) return;
                _swingHitTime = 0f;
                ApplyMeleeHit();
                nextAttackTime = Time.time + AttackInterval;
                return;
            }

            if (Time.time < nextAttackTime) return;
            if (Time.time < FireBlockedUntil) return; // 피격 경직

            MonsterAnim.PlayAttack();
            Context.Voice.OnAttack();
            _swingHitTime = Time.time + _meleeWindupSec;
        }

        // BodyPartTag가 없는 대상(CharacterController 등)은 부위를 알 수 없어서 전부 흉부로 처리되고,
        // 흉부 방어구에 계속 막히는 문제가 있었다. 근접 공격 기준의 대략적인 피격 부위 분포로 정한다.
        Define.BodyPart PickUntaggedHitPart()
        {
            if (!_randomHitPartWhenUntagged) return Define.BodyPart.Thorax;

            float roll = Random.value;
            if (roll < 0.30f) return Define.BodyPart.Thorax;
            if (roll < 0.45f) return Define.BodyPart.Stomach;
            if (roll < 0.60f) return Define.BodyPart.LeftArm;
            if (roll < 0.75f) return Define.BodyPart.RightArm;
            if (roll < 0.88f) return Define.BodyPart.LeftLeg;
            if (roll < 0.98f) return Define.BodyPart.RightLeg;
            return Define.BodyPart.Head;
        }

        // 근접 판정. 범위 밖/몸이 안 돌아감/벽 뒤면 헛스윙. 다른 몬스터는 투과, 벽은 차단.
        void ApplyMeleeHit()
        {
            if (_health != null && _health.IsDead) return;
            if (Managers.Game.IsPlayerDown) return;   // 휘두르는 중에 플레이어가 쓰러졌다면 헛스윙
            if (Memory == null || !Memory.HasTarget) return;

            Transform target = Memory.CurrentTarget;
            Vector3 origin = transform.position + Vector3.up * _aimHeight;
            Vector3 to = target.position + Vector3.up * _aimHeight - origin;
            float dist = to.magnitude;
            float reach = _meleeRange + 0.3f;
            if (dist < 0.03f || dist > reach) return;

            Vector3 flat = to; flat.y = 0f;
            if (flat.sqrMagnitude > 0.001f && Vector3.Angle(transform.forward, flat) > _meleeHitAngleDeg) return;

            // 휘두르는 도중에 벽 뒤로 들어갔을 수도 있으므로 타격 순간에 벽(Block)을 한 번 더 확인한다.
            if (Physics.Linecast(origin, target.position + Vector3.up * _aimHeight, 1 << (int)Define.Layer.Block, QueryTriggerInteraction.Ignore)) return;

            Vector3 dir = to / dist;
            int n = Physics.RaycastNonAlloc(origin, dir, s_hits, reach, _hitMask, QueryTriggerInteraction.Ignore);

            bool found = false;
            RaycastHit best = default;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = s_hits[i];
                if (h.collider.transform.root == transform.root) continue;
                if (h.collider.GetComponentInParent<MonsterHealth>() != null) continue;
                if (!found || h.distance < best.distance) { best = h; found = true; }
            }
            if (!found) return;

            IDamageable damageable = best.collider.GetComponentInParent<IDamageable>();
            if (damageable == null) return;

            BodyPartTag partTag = best.collider.GetComponentInParent<BodyPartTag>();
            Define.BodyPart hitPart = partTag != null ? partTag.part : PickUntaggedHitPart();

            damageable.TakeDamage(new DamageInfo
            {
                amount = _attackDamage,
                hitPart = hitPart,
                penetration = Mathf.Max(_attackPenetration, _minMeleePenetration),
                armorDamage = 0,
                bleedChance = _meleeBleedChance,
                heavyBleedChance = 0f,
                attacker = gameObject,
                hitPoint = best.point,
                hitDirection = dir,
                distance = best.distance,
            });
        }
    }
}