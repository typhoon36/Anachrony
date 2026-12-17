using KINEMATION.Shared.KAnimationCore.Runtime.Core;
using Scripts.Contents.Controllers.Player.Animation;
using Scripts.Utils;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Scripts.Controller.Player
{
    /*
    * File : PlayerMotor.cs
    * Desc : 플레이어 이동 처리(CharacterController 기반).
    *        걷기/달리기/앉기/점프를 처리하며, 스태미나와 소지 무게에 따른 이동 속도 보정을 반영한다.
    */
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField, Min(0f)] float _walkSpeed = 3.5f;
        [SerializeField, Min(0f)] float _sprintSpeed = 6.5f;
        [SerializeField] float _gravity = -18f;
        [SerializeField, Min(0f)] float _gaitSmoothing = 6f;
        [SerializeField, Min(0f)] float _walkDelayTime = .4f;
        [SerializeField, Min(0f)] float _sprintDelayTime = .4f;

        [Header("Jump")]
        [SerializeField, Min(0f)] float _jumpHeight = 0.8f;
        [SerializeField, Min(0)] int _jumpStaminaCost = 5;

        [Header("Fall Damage")]
        [Tooltip("낙하 높이(m)가 이 값 이하면 피해가 없습니다. 점프(0.8m)는 항상 안전합니다.")]
        [SerializeField, Min(0f)] float _safeFallHeight = 3f;
        [Tooltip("착지마다 안전 높이에 ±이 값만큼 무작위 오차를 줍니다. 같은 높이라도 가끔 피해가 없거나 생깁니다.")]
        [SerializeField, Min(0f)] float _fallHeightJitter = 0.5f;
        [Tooltip("피해가 시작되는 순간의 기본 피해량(양 다리 합계)")]
        [SerializeField, Min(0)] int _minFallDamage = 5;
        [Tooltip("임계 높이를 넘은 1m당 추가되는 피해량(양 다리 합계)")]
        [SerializeField, Min(0f)] float _fallDamagePerMeter = 12f;
        [Tooltip("과체중일 때 낙하 피해 배율")]
        [SerializeField, Min(1f)] float _overweightFallMultiplier = 1.25f;
        [Tooltip("이 높이(m) 이상 떨어지면 다리 골절 굴림을 합니다.")]
        [SerializeField, Min(0f)] float _fractureFallHeight = 5f;
        [SerializeField, Range(0f, 1f)] float _legFractureChance = 0.6f;
        [Tooltip("씬 시작 직후 스폰 위치에서 떨어지는 착지를 무시하는 시간(초)")]
        [SerializeField, Min(0f)] float _spawnFallGrace = 1.5f;

        [Header("Landing / Pain Sounds")]
        [Tooltip("일반 착지음. 점프나 낮은 낙하 후 재생됩니다.")]
        [SerializeField] List<AudioClip> _landSounds;
        [Tooltip("피해를 입은 강한 착지음. 비어 있으면 일반 착지음을 씁니다.")]
        [SerializeField] List<AudioClip> _hardLandSounds;
        [Tooltip("낙하 피해를 입었을 때의 신음")]
        [SerializeField] List<AudioClip> _painSounds;
        [Tooltip("다리가 골절됐을 때의 뼈 부러지는 소리")]
        [SerializeField] List<AudioClip> _fractureSounds;
        [Tooltip("이 높이(m) 미만의 낙하(계단 등)에서는 착지음을 내지 않습니다.")]
        [SerializeField, Min(0f)] float _landSoundMinHeight = 0.3f;
        [Tooltip("착지음 이후 신음이 나오기까지의 지연(초)")]
        [SerializeField, Min(0f)] float _painSoundDelay = 0.2f;

        [Header("Crouch")]
        [Tooltip("CharacterController 반지름이 0.6이면 최소 1.2 이상이어야 합니다.")]
        [SerializeField, Min(1.2f)] float _crouchHeight = 1.3f;
        [SerializeField, Range(0.1f, 1f)] float _crouchSpeedMultiplier = 0.5f;
        [SerializeField, Min(0f)] float _crouchTransitionSpeed = 4f;
        [Tooltip("카메라(FPCamera)가 달린 스켈레톤 루트(Military_2). 앉을 때 이 오브젝트를 내려 시점을 낮춥니다.")]
        [SerializeField] Transform _bodyRoot;
        [SerializeField, Min(0f)] float _crouchBodyDrop = 0.5f;
        [Tooltip("일어설 때 머리 위 천장으로 인정할 레이어. 플레이어/히트박스 레이어는 빼세요.")]
        [SerializeField] LayerMask _ceilingMask = ~0;

        [Header("Stamina/Weight")]
        [SerializeField, Min(0f)] float _staminaDrainPerSec = 15f;
        [SerializeField, Min(0f)] float _staminaRegenPerSec = 10f;
        [Tooltip("스태미나가 0이 되면 탈진 상태가 되어, 이 값 이상 회복될 때까지 달리기·점프를 할 수 없습니다(걷기만 가능).")]
        [SerializeField, Min(1)] int _exhaustRecoverStamina = 20;
        [SerializeField, Min(0f)] float _overweightThreshold = 1.0f;

        [Header("Skill Growth")]
        [SerializeField, Min(0f)] float _strExpPerSecOverweight = 1f;
        [SerializeField, Min(0f)] float _enduranceExpPerSecSprint = 1f;

        [Header("Footstep Sounds")]
        [SerializeField] List<AudioClip> _walkSounds;
        [SerializeField] List<AudioClip> _sprintSounds;

        CharacterController _controller;
        Animator _animator;
        AudioSource _audioSource;
        PlayerProceduralAnimation _proceduralAnimation;

        float _verticalVelocity;
        float _soundPlayback;

        // 낙하 판정용: 공중에 뜬 뒤 도달한 가장 높은 Y와 직전 프레임의 접지 여부
        float _airPeakY;
        bool _wasGrounded;
        float _fallGraceEnd;
        bool _wantsToSprint;

        float _standHeight;
        float _feetOffset;      // 피벗 기준 캡슐 바닥의 높이 (보통 0)
        float _standBodyY;
        float _crouchBlend;     // 0 = 서 있음, 1 = 앉음
        bool _isCrouching;

        public bool IsCrouching => _isCrouching;

        float WeightRatio => Managers.Game.MaxCarryWeight <= 0f ? 0f
            : Managers.Game.TotalCarryWeight / Managers.Game.MaxCarryWeight;

        bool IsOverweight => WeightRatio >= _overweightThreshold;

        bool CanSprintWithLegs
        {
            get
            {
                if (Managers.Game.Health.IsPainKillerActive) return true;

                var leftLeg = Managers.Game.Health.GetPart(Define.BodyPart.LeftLeg);
                var rightLeg = Managers.Game.Health.GetPart(Define.BodyPart.RightLeg);

                if (leftLeg.IsDestroyed || rightLeg.IsDestroyed) return false;
                if (leftLeg.HasState(Define.BodyState.Fracture) || rightLeg.HasState(Define.BodyState.Fracture)) return false;

                return true;
            }
        }

        // 탈진: 스태미나가 0이 되면 true, _exhaustRecoverStamina 이상 회복되면 false.
        // (이게 없으면 0 -> 1만 회복돼도 'Stamina > 0'이 되어 곧바로 다시 달려 버린다)
        bool _isExhausted;
        public bool IsExhausted => _isExhausted;

        public bool IsSprinting => _wantsToSprint && _controller.isGrounded && !_isCrouching
            && _proceduralAnimation.moveInput.y > 0f && Managers.Game.Stamina > 0
            && !_isExhausted
            && !IsOverweight && CanSprintWithLegs;


        void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _standHeight = _controller.height;
            _feetOffset = _controller.center.y - _standHeight * 0.5f;

            if (_bodyRoot != null) _standBodyY = _bodyRoot.localPosition.y;

            _animator = GetComponentInChildren<Animator>();
            _audioSource = GetComponent<AudioSource>();
            _proceduralAnimation = GetComponent<PlayerProceduralAnimation>();

            _airPeakY = transform.position.y;
            _wasGrounded = false;
            _fallGraceEnd = Time.time + _spawnFallGrace;
        }


        public void SetSprintWanted(bool wantsToSprint) => _wantsToSprint = wantsToSprint;

        // 점프: 땅에 있고, 서 있고, 과체중/다리 부상이 아니며 스태미나가 충분할 때만
        public bool TryJump()
        {
            if (!_controller.isGrounded || _isCrouching) return false;
            if (IsOverweight || !CanSprintWithLegs) return false;
            if (_isExhausted) return false;
            if (Managers.Game.Stamina < _jumpStaminaCost) return false;

            Managers.Game.Stamina -= _jumpStaminaCost;
            _verticalVelocity = Mathf.Sqrt(_jumpHeight * -2f * _gravity);
            return true;
        }

        // 앉기 토글 (C). 천장이 막혀 있으면 일어서지 못한다.
        public void ToggleCrouch()
        {
            if (_isCrouching)
            {
                if (!CanStandUp()) return;
                _isCrouching = false;
                return;
            }

            _isCrouching = true;
            _wantsToSprint = false;
        }

        bool CanStandUp()
        {
            float radius = _controller.radius * 0.9f;
            float extra = _standHeight - _controller.height;
            if (extra <= 0f) return true;

            Vector3 origin = transform.position + Vector3.up * (_controller.height - radius);
            return !Physics.SphereCast(origin, radius, Vector3.up, out _, extra + 0.05f,
                _ceilingMask, QueryTriggerInteraction.Ignore);
        }

        void UpdateCrouch()
        {
            float target = _isCrouching ? 1f : 0f;
            _crouchBlend = Mathf.MoveTowards(_crouchBlend, target, _crouchTransitionSpeed * Time.deltaTime);

            float height = Mathf.Lerp(_standHeight, _crouchHeight, _crouchBlend);
            _controller.height = height;
            _controller.center = new Vector3(_controller.center.x, _feetOffset + height * 0.5f, _controller.center.z);

            if (_bodyRoot != null)
            {
                Vector3 p = _bodyRoot.localPosition;
                p.y = _standBodyY - _crouchBodyDrop * _crouchBlend;
                _bodyRoot.localPosition = p;
            }
        }

        public void UpdateMove(Vector2 moveInput)
        {
            UpdateCrouch();
            _proceduralAnimation.moveInput = moveInput;

            UpdateExhaustion();   // 달리기 가능 여부(IsSprinting)를 쓰는 GetDesiredGait보다 먼저 갱신
            float desiredGait = GetDesiredGait(moveInput);

            UpdateStamina(desiredGait);
            ApplyMovement(moveInput, desiredGait);
            UpdateGaitParameter(desiredGait);
            PlayMovementSounds(desiredGait);
        }

        // 스태미나는 정수라서 프레임당 변화량(예: 15/초 x 0.016초 = 0.25)을 그대로 반올림하면 0이 되어
        // 소모/회복이 거의 일어나지 않는다. 소수 부분을 모아 정수 단위가 될 때마다 반영한다.
        float _staminaRemainder;

        void ChangeStamina(float amount)
        {
            _staminaRemainder += amount;

            int whole = (int)_staminaRemainder;

            if (whole == 0)
            {
                return;
            }

            _staminaRemainder -= whole;
            Managers.Game.Stamina += whole;
        }

        // 스태미나 0 -> 탈진 시작. 임계값 이상으로 회복되면 해제.
        // 임계값은 최대 스태미나를 넘지 않게 제한한다(최대치가 작은 경우에도 해제되도록).
        void UpdateExhaustion()
        {
            int stamina = Managers.Game.Stamina;

            if (_isExhausted == false)
            {
                if (stamina <= 0) _isExhausted = true;
                return;
            }

            int maxStamina = Managers.Game.Stats != null ? Managers.Game.Stats.MaxStamina : _exhaustRecoverStamina;
            int recoverAt = Mathf.Min(_exhaustRecoverStamina, Mathf.Max(1, maxStamina));

            if (stamina >= recoverAt) _isExhausted = false;
        }

        void UpdateStamina(float desiredGait)
        {
            bool sprinting = desiredGait >= 2f && IsSprinting;
            bool walking = desiredGait > 0f && !sprinting;

            if (sprinting)
            {
                ChangeStamina(-_staminaDrainPerSec * Time.deltaTime);


                Managers.Game.AddEnduranceSkillExp(_enduranceExpPerSecSprint * Time.deltaTime);
            }
            else
            {
                if (walking && IsOverweight)
                {

                    float overWeightPenalty = (WeightRatio - _overweightThreshold) * (_staminaDrainPerSec * 0.5f);
                    ChangeStamina(-overWeightPenalty * Time.deltaTime);


                    Managers.Game.AddStrSkillExp(_strExpPerSecOverweight * Time.deltaTime);
                }
                else
                {

                    if (Managers.Game.Hunger > 0 && Managers.Game.Thirst > 0)
                    {
                        ChangeStamina(
                            (_staminaRegenPerSec + Managers.Game.Health.StimStaminaRecoveryBonus) * Time.deltaTime);
                    }
                }
            }
        }

        float GetDesiredGait(Vector2 moveInput)
        {
            float desiredGait = moveInput.magnitude > 0f ? 1f : 0f;

            if (_wantsToSprint)
            {
                if (moveInput.y > 0f)
                    desiredGait = IsSprinting ? 2f : 1f;
                else _wantsToSprint = false;
            }

            return desiredGait;
        }

        float WeightSpeedMultiplier
        {
            get
            {
                float ratio = WeightRatio;
                if (ratio <= 0.8f) return 1f;
                if (ratio >= _overweightThreshold) return 0.5f;
                return Mathf.Lerp(1f, 0.7f, (ratio - 0.8f) / (_overweightThreshold - 0.8f));
            }
        }

        void ApplyMovement(Vector2 moveInput, float gait)
        {
            Vector3 direction = transform.TransformDirection(new Vector3(moveInput.x, 0f, moveInput.y));
            float speed = (gait >= 2f ? _sprintSpeed : _walkSpeed) * WeightSpeedMultiplier
                * Mathf.Lerp(1f, _crouchSpeedMultiplier, _crouchBlend)
                * Managers.Game.Health.MoveSpeedModifier * Managers.Game.TotalMoveSpeedMultiplier;

            if (_controller.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
            _verticalVelocity += _gravity * Time.deltaTime;

            Vector3 velocity = direction.normalized * speed + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);

            UpdateFall();

            // 파밍 통계용 이동거리 누적 - 수직 성분(낙하/점프)은 제외하고 수평 이동량만 집계.
            float horizontalDistance = (direction.normalized * speed * Time.deltaTime).magnitude;
            RaidStats.AddDistance(horizontalDistance);

            _animator.SetBool(FpsUtil.anim_IsInAir._hash, !_controller.isGrounded);
        }

        // ── 낙하 피해 ─────────────────────────────────────────────────────────
        // 공중에 있는 동안 가장 높았던 Y를 기록해 두고, 착지하는 프레임에 (최고점 - 착지 Y)를 낙하 높이로 쓴다.
        // 제자리 점프는 높이가 _jumpHeight(0.8m)라 임계값 아래이므로 피해가 없다.
        void UpdateFall()
        {
            bool grounded = _controller.isGrounded;
            float y = transform.position.y;

            if (!grounded)
            {
                _airPeakY = _wasGrounded ? y : Mathf.Max(_airPeakY, y);
            }
            else if (!_wasGrounded)
            {
                float fallHeight = _airPeakY - y;

                if (Time.time >= _fallGraceEnd && fallHeight > 0f)
                {
                    bool damaged = ApplyFallDamage(fallHeight, out bool fractured);
                    PlayLandingAudio(fallHeight, damaged, fractured);
                }
            }

            _wasGrounded = grounded;
        }

        // 피해가 들어갔으면 true. fractured는 이번 낙하로 골절이 생겼는지.
        bool ApplyFallDamage(float fallHeight, out bool fractured)
        {
            fractured = false;
            if (Managers.Game.IsDead) return false;

            // 같은 높이라도 착지마다 임계값이 조금씩 달라서 경계 구간에서는 피해가 날 수도, 안 날 수도 있다.
            float threshold = _safeFallHeight + Random.Range(-_fallHeightJitter, _fallHeightJitter);
            if (fallHeight <= threshold) return false;

            float total = _minFallDamage + (fallHeight - threshold) * _fallDamagePerMeter;
            if (IsOverweight) total *= _overweightFallMultiplier;

            // 피해는 양 다리에 나눠 들어간다. 다리 HP를 넘는 피해는 HealthService가 다른 부위로 넘긴다.
            int perLeg = Mathf.Max(1, Mathf.CeilToInt(total * 0.5f));

            PlayerHealth.LastHitTime = Time.time;   // 탈출 카운트다운/치료 채널링 취소 판정용

            bool leftFractured = ApplyFallDamageToLeg(Define.BodyPart.LeftLeg, perLeg, fallHeight);
            bool rightFractured = !Managers.Game.IsDead
                && ApplyFallDamageToLeg(Define.BodyPart.RightLeg, perLeg, fallHeight);

            fractured = leftFractured || rightFractured;
            return true;
        }

        // 이 다리에 골절이 새로 생겼으면 true
        bool ApplyFallDamageToLeg(Define.BodyPart leg, int amount, float fallHeight)
        {
            DamageInfo info = new DamageInfo
            {
                amount = amount,
                hitPart = leg,
                penetration = 999,          // 낙하는 방어구와 무관
                armorDamage = 0,
                bleedChance = 0f,
                heavyBleedChance = 0f,
                attacker = null,
                hitPoint = transform.position,
                hitDirection = Vector3.down,
                distance = 0f,
            };

            // armorClass = 0 이므로 방어구 판정 없이 전체 피해가 들어간다.
            Managers.Game.OnAttacked(info);
            RaidStats.AddDamageTaken(amount);

            if (Managers.Game.IsDead) return false;

            // 충분히 높은 곳에서 떨어지면 다리 골절 굴림 (부상 방어 스킬의 골절 확률 감소 반영)
            if (fallHeight >= _fractureFallHeight
                && Random.value < _legFractureChance * Managers.Game.Stats.FractureChanceMultiplier)
            {
                BodyPartHealth part = Managers.Game.GetPart(leg);

                if (!part.HasState(Define.BodyState.Fracture))
                {
                    part.AddState(Define.BodyState.Fracture);
                    RaidStats.AddFractureEvent();
                    return true;
                }
            }

            return false;
        }

        // 착지음 + (피해가 있으면) 골절음/신음. 높이가 클수록 착지음이 커진다.
        void PlayLandingAudio(float fallHeight, bool damaged, bool fractured)
        {
            if (_audioSource == null || fallHeight < _landSoundMinHeight) return;

            float volume = Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(fallHeight / Mathf.Max(0.01f, _safeFallHeight * 2f)));

            List<AudioClip> landClips = damaged && _hardLandSounds != null && _hardLandSounds.Count > 0
                ? _hardLandSounds : _landSounds;
            PlayRandomClip(landClips, volume);

            if (!damaged) return;

            if (fractured) PlayRandomClip(_fractureSounds, 1f);
            StartCoroutine(PlayDelayed(_painSounds, _painSoundDelay, 1f));
        }

        IEnumerator PlayDelayed(List<AudioClip> clips, float delay, float volume)
        {
            yield return new WaitForSeconds(delay);
            PlayRandomClip(clips, volume);
        }

        void UpdateGaitParameter(float desiredGait)
        {
            float gait = _animator.GetFloat(FpsUtil.anim_Gait._hash);
            gait = KMath.FloatInterp(gait, desiredGait, _gaitSmoothing, Time.deltaTime);
            _animator.SetFloat(FpsUtil.anim_Gait._hash, gait);
        }


        void PlayMovementSounds(float gait, float error = 0.4f)
        {
            if (_audioSource == null) return;

            if (Mathf.Approximately(gait, 0f) || !_controller.isGrounded)
            {
                _soundPlayback = 0f;
                return;
            }

            _soundPlayback += Time.deltaTime;

            if (gait >= error && gait <= 1f + error)
            {
                if (_soundPlayback >= _walkDelayTime)
                {
                    PlayRandomClip(_walkSounds);
                    _soundPlayback = 0f;
                }
                return;
            }

            if (gait >= 1f + error && gait <= 2f + error)
            {
                if (_soundPlayback >= _sprintDelayTime)
                {
                    PlayRandomClip(_sprintSounds);
                    _soundPlayback = 0f;
                }
            }
        }

        void PlayRandomClip(List<AudioClip> clips, float volume = 1f)
        {
            if (_audioSource == null || clips == null || clips.Count == 0) return;

            _audioSource.PlayOneShot(clips[Random.Range(0, clips.Count)], volume);
        }
    }
}