using System;
using System.Collections.Generic;
using UnityEngine;

namespace Scripts.Contents.Controllers.Monster
{
    /*
     * File : MonsterAnimator
     *
     * Desc :
     * - 몬스터 애니메이터 파라미터 헬퍼
     * - Animator Controller에 없는 파라미터는 호출을 건너뜁니다.
     * - Trigger는 소비되기 전까지 남아 있으므로, 서로 충돌하는 Trigger(Attack/Hit/Death)는 새로 걸기 전에 지운다.
     *   (안 지우면 피격 직후 뒤늦게 공격 모션이 나오거나, 사망 전이가 밀리는 현상이 생긴다)
     * - Speed는 Damp로 부드럽게 넘겨 Idle/Walk가 프레임마다 깜빡이지 않게 한다.
     *
     * 코드 규칙: 몬스터 관련은 sealed로 외부 접근 차단해야 코드혼동을 줄임.
     */
    public sealed class MonsterAnimator
    {
        static readonly int SpeedHash = Animator.StringToHash("Speed");
        static readonly int AttackHash = Animator.StringToHash("Attack");
        static readonly int HitHash = Animator.StringToHash("Hit");
        static readonly int DeathHash = Animator.StringToHash("Death");
        static readonly int IsDeadHash = Animator.StringToHash("IsDead");

        const float SpeedDampTimeSec = 0.1f;
        const string DeathClipKeyword = "Death";

        static readonly List<AnimatorClipInfo> s_clipBuffer = new List<AnimatorClipInfo>(4);

        readonly Animator _animator;
        readonly HashSet<int> _params = new HashSet<int>();

        public MonsterAnimator(Animator animator)
        {
            _animator = animator;
            if (_animator == null || _animator.runtimeAnimatorController == null) return;

            foreach (AnimatorControllerParameter parameter in _animator.parameters)
            {
                _params.Add(parameter.nameHash);
            }
        }

        public void SetSpeed(float speed)
        {
            if (_animator.IsNull() == true || !_params.Contains(SpeedHash)) return;

            _animator.SetFloat(SpeedHash, speed, SpeedDampTimeSec, Time.deltaTime);
        }

        public void PlayAttack()
        {
            ResetTriggerSafe(HitHash);
            Trigger(AttackHash);
        }

        public void PlayHit()
        {
            ResetTriggerSafe(AttackHash);
            Trigger(HitHash);
        }

        public void PlayDeath()
        {
            ResetTriggerSafe(AttackHash);
            ResetTriggerSafe(HitHash);
            Trigger(DeathHash);

            if (_animator.IsNull() == false && _params.Contains(IsDeadHash))
            {
                _animator.SetBool(IsDeadHash, true);
            }
        }

        /// <summary>
        /// 사망 클립(이름에 "Death" 포함)이 재생 중이거나 곧 재생될 예정인가.
        /// normalizedTime이 1 이상이면 클립이 끝까지 재생된 것이다. 전이 중이면 목적 상태를 기준으로 0을 돌려준다.
        /// </summary>
        public bool TryGetDeathClipProgress(out float normalizedTime)
        {
            normalizedTime = 0f;
            if (_animator == null || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null) return false;

            bool inTransition = _animator.IsInTransition(0);

            s_clipBuffer.Clear();
            if (inTransition) _animator.GetNextAnimatorClipInfo(0, s_clipBuffer);
            else _animator.GetCurrentAnimatorClipInfo(0, s_clipBuffer);

            if (!ContainsDeathClip(s_clipBuffer)) return false;

            normalizedTime = inTransition ? 0f : _animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            return true;
        }

        static bool ContainsDeathClip(List<AnimatorClipInfo> clips)
        {
            foreach (AnimatorClipInfo info in clips)
            {
                if (info.clip != null && info.clip.name.IndexOf(DeathClipKeyword, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        void Trigger(int hash)
        {
            if (_animator == null || !_params.Contains(hash)) return;

            _animator.SetTrigger(hash);
        }

        void ResetTriggerSafe(int hash)
        {
            if (_animator == null || !_params.Contains(hash)) return;

            _animator.ResetTrigger(hash);
        }
    }
}
