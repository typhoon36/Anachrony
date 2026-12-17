using KINEMATION.KShooterCore.Runtime.Camera;
using KINEMATION.KShooterCore.Runtime.Weapon;
using KINEMATION.ProceduralRecoilAnimationSystem.Runtime;
using KINEMATION.Shared.KAnimationCore.Runtime.Core;
using Scripts.Utils;
using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Scripts.Contents.Controllers.Player.Weapon
{
    /*
     * File : WeaponController.cs
     * Desc : 모든 무기의 공통 로직(KShooterWeapon 확장).
     * 발사, 재장전, 탄창 탈착, 챔버링, 잼, 내구도 마모, 히트스캔, 소음기를 담당한다.
     * 포함 타입: BoneVisibility(무기 본 숨김 설정 구조체), WeaponController
     */
    [Serializable]
    public struct BoneVisibility
    {
        public Transform bone;
        public bool isHidden;
    }

    public class WeaponController : KShooterWeapon
    {
        [Header("UI Display (QuickSlotBar)")]
        [Tooltip("퀵슬롯바에 표시할 무기 이름 - WeaponItemData.itemName과 맞춰서 채워두면 됨")]
        [SerializeField] string _displayName;
        [Tooltip("퀵슬롯바에 표시할 무기 아이콘 - WeaponItemData.itemIcon과 동일 스프라이트 권장")]
        [SerializeField] Sprite _displayIcon;
        public string DisplayName => _displayName;
        public Sprite DisplayIcon => _displayIcon;


        [Tooltip("이 WeaponController가 어떤 WeaponItemData.id(구글시트 WeaponId)에 해당하는지. " +
          "3인칭 바디의 charEquipment 비주얼과 매칭시키는 데 사용됨 (CharacterWeaponVisualSync).")]
        [SerializeField] int _weaponItemId;
        public int WeaponItemId => _weaponItemId;

        public FireMode FireMode => fireMode;
        public bool IsFiring => _isFiring;
        public bool IsOneHanded => tacWeaponSettings._isOneHanded;
        // 인체공학(Ergonomics) 반영: 무기 부착물 + 장착 방어구 페널티 합산치 10당 에임 속도 5% 가감 (최대 ±50%).
        // 옵틱/전방손잡이는 보통 +값, 무거운 개머리판/소음기·중갑 방어구는 -값을 가져 서로 상쇄되도록 데이터로 설계한다.
        public float AimingSpeed
        {
            get
            {
                WeaponItemData weaponData = Managers.Game.CurrentWeapon;
                float weaponErgo = weaponData != null ? weaponData.baseErgonomics : 0f;
                float totalErgo = weaponErgo + Managers.Game.TotalArmorErgonomics;

                float ergoMultiplier = 1f + Mathf.Clamp(totalErgo / 10f * 0.05f, -0.5f, 0.5f);
                return tacWeaponSettings.aimingSpeed * ergoMultiplier;
            }
        }
        public AnimationClip BaseIdlePose => _idlePose;

        public WeaponSettings tacWeaponSettings;
        [HideInInspector] public KTransform gunRightHandPose = KTransform.Identity;

        [SerializeField] protected Transform aimPoint;
        [SerializeField] protected FireMode fireMode;
        // 소음기 장착 여부. 소음기 모드 아이템 시스템이 아직 없어서 이 플래그가 유일한 입력이다
        // (프리팹 인스펙터 값, 또는 AttachSuppressor()/DetachSuppressor() 호출).
        [SerializeField] protected bool isSuppressed = false;

        // 게임플레이에서 참조하는 억제 여부. 소음기 모드 시스템을 만들면 이 한 곳만 바꾸면 된다.
        protected bool EffectiveSuppressed => isSuppressed;


        [SerializeField] protected bool isAttachmentDeployed;

        [SerializeField] protected List<BoneVisibility> bonesToHide = new List<BoneVisibility>();

        [SerializeField] protected ParticleSystem muzzleFlash;
        [SerializeField] protected ParticleSystem muzzleFlashSuppressed;
        [SerializeField] protected ParticleSystem emptyCasing;

        protected Animator _characterAnimator;
        protected RecoilAnimation _recoilAnimation;
        protected FPSCameraAnimator _fpsCamera;

        protected Animator _weaponAnimator;
        protected int _activeAmmo;
        protected int _burstsLeft;

        protected AnimationClip _idlePose;
        protected AnimationClip _draw;
        protected AnimationClip _holster;
        protected AnimationClip _quickHolster;

        protected bool _isFiring;
        protected AudioSource _audioSource;

        protected float _lastShotTime;

        // 발사당 내구도 소모 소수점 누적치. WeaponItemData.durability가 int라
        // 매 발 그대로 깎으면 너무 거칠어서, 1 이상 모일 때만 실제 감소를 반영한다.
        protected float _durabilityWearAccumulator;

        // 잼(고장) 상태. true인 동안엔 발사(StartFiring/Fire)가 막히고, Reload()/ReloadWeapon()로만 풀린다.
        // (요청사항: 확률 적용 -> 메시지 표시 -> 재장전으로 해제, 순서로 구현)
        protected bool _isJammed;
        public bool IsJammed => _isJammed;

        // 내구도 저하로 인한 최대 탄퍼짐 각도(도). 내구도 0%일 때 이 값까지 선형 증가.
        [SerializeField] protected float maxDurabilitySpreadDegrees = 4f;

        // 발사 판정에 필요 - 누가 쐈는지(DamageInfo.attacker), 카메라 기준으로 레이캐스트하기 위함.
        protected GameObject _owner;

        /// 약실 및 탄창에 들어있는 실제 탄 종류 -> 탄창 장착으로 변경
        protected MagazineItemData loadedMagazine; // 장착된 탄창 (없으면 null)
        protected AmmoItemData chamberedRound;     // 약실에 물린 1발 (없으면 null)

        // InventoryService.GetTotalCarryWeight()가 "현재 무기에 물려있는 탄창"의 무게(탄약 포함)를
        // 계산에 포함시키기 위해 필요한 읽기 전용 접근자. 탄창은 인벤토리 그리드가 아니라
        // 이 필드에 임시로 들어가 있는 상태라, 그리드 순회만으로는 무게를 알 수 없다.
        public MagazineItemData LoadedMagazine => loadedMagazine;

        public virtual Transform GetWeaponRoot()
        {
            return transform.parent;
        }

        public void PlayEmptyCasing()
        {
            if (emptyCasing == null) return;
            emptyCasing.Play();
        }

        protected void SetBoneVisibility(string boneName, bool isVisible)
        {
            int index = bonesToHide.FindIndex(t => t.bone.name.Equals(boneName));
            if (index < 0) return;

            var boneVisibility = bonesToHide[index];
            boneVisibility.isHidden = !isVisible;
            bonesToHide[index] = boneVisibility;
        }

        public void HideBoneByName(string boneName)
        {
            SetBoneVisibility(boneName, false);
        }

        public void UnhideBoneByName(string boneName)
        {
            SetBoneVisibility(boneName, true);
        }

        protected void PlayCharacterWeaponAnimation(int hash, float bledInTime = 0.15f)
        {
            _characterAnimator.CrossFadeInFixedTime(hash, bledInTime, -1);
            _weaponAnimator.Play(hash, -1, 0f);
        }

        protected void ProcessAnimationClips()
        {
            var clips = tacWeaponSettings._playerAnim.animationClips;
            foreach (var clip in clips)
            {
                if (_idlePose == null && clip.name.Contains(FpsUtil.anim_Idle._name))
                {
                    _idlePose = clip;
                    continue;
                }

                if (_draw == null && clip.name.Contains(FpsUtil.anim_Draw._name))
                {
                    _draw = clip;
                    continue;
                }

                if (_holster == null && clip.name.Contains(FpsUtil.anim_Holster._name))
                {
                    _holster = clip;
                    continue;
                }

                if (_quickHolster == null && clip.name.Contains(FpsUtil.anim_QuickHolster._name))
                {
                    _quickHolster = clip;
                }
            }
        }

        public virtual void Initialize(GameObject owner, Transform rightHand)
        {
            _owner = owner;
            _characterAnimator = owner.GetComponentInChildren<Animator>();
            _recoilAnimation = owner.GetComponent<RecoilAnimation>();
            _fpsCamera = owner.transform.root.GetComponentInChildren<FPSCameraAnimator>();

            _weaponAnimator = transform.GetComponentInChildren<Animator>();
            _burstsLeft = tacWeaponSettings.burstRounds - 1;

            _audioSource = owner.GetComponentInChildren<AudioSource>();

            RestoreMagazineFromData(); // 스태시/인벤토리에서 꽂아 둔 탄창과 약실 탄 복원

            ProcessAnimationClips();
            if (_idlePose == null || !tacWeaponSettings._isOneHanded) return;

            _idlePose.SampleAnimation(_characterAnimator.gameObject, 0f);
            gunRightHandPose = new KTransform(rightHand).GetRelativeTransform(new KTransform(transform), false);
        }

        public void RestoreWeaponVisibility()
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                transform.GetChild(i).gameObject.SetActive(true);
            }
        }

        public void HideWeapon()
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                transform.GetChild(i).gameObject.SetActive(false);
            }
        }

        public virtual float Draw(bool playAnimation, bool updateController = true, float visibilityDelay = -1f)
        {
            if (visibilityDelay > 0f) Invoke(nameof(RestoreWeaponVisibility), visibilityDelay);
            if (_recoilAnimation != null) _recoilAnimation.Init(tacWeaponSettings.recoilData,
                tacWeaponSettings.fireRate, fireMode);

            if (updateController)
            {
                _characterAnimator.runtimeAnimatorController = tacWeaponSettings._playerAnim;
                _weaponAnimator.runtimeAnimatorController = tacWeaponSettings._weaponAnim;
            }

            if (!playAnimation) return 0f;

            _characterAnimator.SetFloat(FpsUtil.anim_DrawSpeed._hash, tacWeaponSettings._drawSpeed);

            // 기존: _activeAmmo (선언 후 어디서도 대입되지 않는 죽은 필드, 항상 0)
            // -> 항상 QuickDraw만 재생되던 버그. 실제 탄약 보유 여부는 GetActiveAmmo()(챔버+탄창)로 판단해야 함.
            if (GetActiveAmmo() == 0)
            {
                PlaySound(tacWeaponSettings.quickDrawSound);
                PlayCharacterWeaponAnimation(FpsUtil.anim_QuickDraw._hash, 0f);
                _weaponAnimator.Play(FpsUtil.anim_FireOut._hash, -1, 0f);
            }
            else
            {
                PlaySound(tacWeaponSettings.drawSound);
                PlayCharacterWeaponAnimation(FpsUtil.anim_Draw._hash, 0f);
            }

            return _draw.length;
        }

        public virtual float Holster(bool playAnimation, float visibilityDelay = -1f)
        {
            float delay = -1f;

            if (playAnimation)
            {
                // 기존 _activeAmmo는 항상 0인 죽은 필드라 항상 QuickHolster로 빠지던 버그.
                // GetActiveAmmo()로 실제 챔버+탄창 잔탄을 확인하도록 교체.
                bool isEmpty = GetActiveAmmo() == 0;

                PlayCharacterWeaponAnimation(isEmpty
                    ? FpsUtil.anim_QuickHolster._hash
                    : FpsUtil.anim_Holster._hash);
                PlaySound(isEmpty ? tacWeaponSettings.quickHolsterSound : tacWeaponSettings.holsterSound);

                delay = isEmpty && _quickHolster != null ? _quickHolster.length : _holster.length;
            }

            if (visibilityDelay > 0f) Invoke(nameof(HideWeapon), visibilityDelay);
            return delay;
        }

        public virtual void Inspect()
        {
            PlayCharacterWeaponAnimation(FpsUtil.anim_Inspect._hash);
            PlaySound(tacWeaponSettings.inspectSound);
        }

        public virtual void DoMagCheck()
        {
            PlayCharacterWeaponAnimation(FpsUtil.anim_MagCheck._hash);
            PlaySound(tacWeaponSettings.magCheckSound);

            // 잔탄 확인 결과를 HUD(탄약 카운터 옆)에 잠깐 표시
            if (loadedMagazine == null)
            {
                ShowMagCheck(Loc.Get("탄창 없음"), Color.red);
            }
            else
            {
                float ratio = (float)loadedMagazine.currentAmmoCount / loadedMagazine.capacity;
                string magStatus = Loc.Get("비었음");
                Color textColor = Color.red;

                if (ratio >= 1.0f) { magStatus = Loc.Get("가득 참"); textColor = Color.white; }
                else if (ratio >= 0.7f) { magStatus = Loc.Get("거의 가득 참"); textColor = Color.yellow; }
                else if (ratio >= 0.3f) { magStatus = Loc.Get("반 정도 남음"); textColor = new Color(1f, 0.5f, 0f); }
                else if (ratio > 0.0f) { magStatus = Loc.Get("거의 없음"); textColor = Color.red; }

                string ammoName = loadedMagazine.loadedAmmoId > 0 ? Loc.Get(Managers.Data.CallItem(loadedMagazine.loadedAmmoId).itemName) : Loc.Get("탄 없음");
                ShowMagCheck(Loc.Format("탄창 확인: {0} ({1})", magStatus, ammoName), textColor);
            }
        }

        // 탄창 확인 결과를 플레이 HUD에 보여준다. HUD가 아직 없으면(씬 단독 실행 등) 기존 안내 문구로 대신한다.
        void ShowMagCheck(string message, Color color)
        {
            // 탄창 확인은 Guide 토스트를 띄우지 않는다. HUD가 없으면 표시하지 않는다.
            Managers.Game._playScene?.ShowMagCheck(message, color);
        }

        public virtual void ToggleAttachment()
        {
            isAttachmentDeployed = !isAttachmentDeployed;
            PlayCharacterWeaponAnimation(isAttachmentDeployed
                ? FpsUtil.anim_DeployAttachment._hash
                : FpsUtil.anim_StowAttachment._hash);

            PlaySound(isAttachmentDeployed
                ? tacWeaponSettings.deployAttachmentSound
                : tacWeaponSettings.stowAttachmentSound);
        }

        protected virtual void Fire()
        {
            if (!_isFiring || chamberedRound == null) return;

            // 마지막 발사 시각 기록. StartFiring()의 fireRate 쿨다운 체크가 이 값을 참조하므로,
            // 실제 발사가 확정되는 이 시점에 반드시 갱신해야 함 (연사 중 Invoke(nameof(Fire))로
            // 재귀 호출되는 경로에서도 이 라인이 매번 실행되어 쿨다운이 정확히 유지된다).
            _lastShotTime = Time.time;

            bool suppressed = EffectiveSuppressed;
            if (muzzleFlash != null && !suppressed) muzzleFlash.Play();
            if (muzzleFlashSuppressed != null && suppressed) muzzleFlashSuppressed.Play();

            if (_recoilAnimation != null) _recoilAnimation.Play();
            if (_fpsCamera != null) _fpsCamera.PlayCameraShake(tacWeaponSettings.recoilShake);
            PlayFireSound();

            PerformHitscan();

            RaidStats.AddAmmoFired();

            ApplyDurabilityWear();

            // 내구도가 임계값 밑이면 이번 발에 잼이 걸릴 수 있다.
            // 잼이 나면 여기서 즉시 발사 시퀀스를 끊는다 (다음 발 급탄/연사 예약 모두 스킵).
            if (RollJam())
            {
                _isJammed = true;
                StopFiring();
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("무기 고장!", Color.red);
                return;
            }

            // 총소리가 몬스터에게 들리는 반경. 소음기를 단 무기는 더 좁은 반경을 쓴다.
            // 반경은 무기 설정(WeaponSettings.fireNoiseRadius / suppressedFireNoiseRadius)에서 무기마다 조절한다.
            // MonsterPerception이 이미 NoiseAlertSystem을 듣고 있어서, 쏘는 것만으로
            // 근처 몬스터가 반응하게 된다 - 별도 AI 쪽 수정 없이 바로 연결된다.
            float noiseRadius = suppressed
                ? tacWeaponSettings.suppressedFireNoiseRadius
                : tacWeaponSettings.fireNoiseRadius;
            NoiseAlertSystem.Emit(transform.position, noiseRadius);

            chamberedRound = null;
            ChamberNextRound(); // 탄창에서 다음 발 자동 급탄 (아래 신규 메서드)

            PlayCharacterWeaponAnimation(chamberedRound != null
                    ? FpsUtil.anim_Fire._hash
                    : FpsUtil.anim_FireOut._hash);

            if (chamberedRound == null || fireMode == FireMode.Semi || fireMode == FireMode.Burst && _burstsLeft == 0)
            {
                StopFiring();
                return;
            }

            if (fireMode == FireMode.Burst) _burstsLeft--;
            Invoke(nameof(Fire), 60f / tacWeaponSettings.fireRate);
        }


        // 발사 1회당 내구도를 소모시킨다. 소수점 누적치가 1 이상이 되면 정수 1을 실제로 깎는다.
        protected void ApplyDurabilityWear()
        {
            WeaponItemData weaponData = Managers.Game.CurrentWeapon;
            if (weaponData == null || weaponData.IsNull() || weaponData.durability <= 0) return;

            _durabilityWearAccumulator += WeaponItemData.DURABILITY_LOSS_PER_SHOT;
            if (_durabilityWearAccumulator < 1f) return;

            int wholeLoss = Mathf.FloorToInt(_durabilityWearAccumulator);
            _durabilityWearAccumulator -= wholeLoss;
            Managers.Game.DamageWeaponDurability(wholeLoss);
        }

        // 내구도가 JAM_THRESHOLD_RATIO 밑일 때만 확률 계산. 그 이상이면 잼 자체가 발생하지 않는다.
        protected bool RollJam()
        {
            WeaponItemData weaponData = Managers.Game.CurrentWeapon;
            if (weaponData == null || weaponData.IsNull()) return false;

            float ratio = weaponData.DurabilityRatio;
            if (ratio >= WeaponItemData.JAM_THRESHOLD_RATIO) return false;

            float degradeAmount = (WeaponItemData.JAM_THRESHOLD_RATIO - ratio) / WeaponItemData.JAM_THRESHOLD_RATIO;
            float jamChance = degradeAmount * WeaponItemData.JAM_MAX_CHANCE_PER_SHOT;
            return Random.value < jamChance;
        }

        // 내구도 93% 초과: 0도(영향 없음). 그 이하부터 0%일 때 maxDurabilitySpreadDegrees까지 선형 증가.
        // 내구도가 낮을수록 MOA가 커짐 -> 여기선 잼 없이 탄퍼짐 각도로만 단순화
        protected float GetDurabilitySpreadDegrees()
        {
            WeaponItemData weaponData = Managers.Game.CurrentWeapon;
            if (weaponData == null || weaponData.IsNull()) return 0f;

            float ratio = weaponData.DurabilityRatio;
            if (ratio >= WeaponItemData.ACCURACY_DEGRADE_THRESHOLD) return 0f;

            float degradeAmount = (WeaponItemData.ACCURACY_DEGRADE_THRESHOLD - ratio) / WeaponItemData.ACCURACY_DEGRADE_THRESHOLD;
            float baseSpread = degradeAmount * maxDurabilitySpreadDegrees;

            // 인체공학이 높을수록(예: 전방손잡이) 내구도 저하로 인한 탄퍼짐도 일부 상쇄된다.
            // 반대로 인체공학이 음수(무거운 소음기, 중갑 방어구 등)면 탄퍼짐이 더 커진다.
            float totalErgo = weaponData.baseErgonomics + Managers.Game.TotalArmorErgonomics;
            float ergoSpreadMultiplier = 1f - Mathf.Clamp(totalErgo / 10f * 0.05f, -0.5f, 0.5f);
            return baseSpread * Mathf.Max(0f, ergoSpreadMultiplier);
        }

        protected virtual void PerformHitscan()
        {
            if (_fpsCamera == null) return;


            Vector3 origin = _fpsCamera.transform.position;
            Vector3 direction = _fpsCamera.transform.forward;

            // 내구도 저하로 인한 탄퍼짐. 93% 초과 구간에서는 spreadDegrees가 0이라 기존과 동일하게 완전 정조준 유지.
            float spreadDegrees = GetDurabilitySpreadDegrees();
            if (spreadDegrees > 0f)
            {
                Vector2 randomCone = Random.insideUnitCircle * spreadDegrees;
                direction = Quaternion.AngleAxis(randomCone.x, _fpsCamera.transform.up) *
                            Quaternion.AngleAxis(randomCone.y, _fpsCamera.transform.right) *
                            direction;
            }

            if (Physics.Raycast(origin, direction, out RaycastHit hit, tacWeaponSettings.range, tacWeaponSettings.hitMask))
            {
                // 자기 자신(플레이어 몸통 콜라이더)은 무시.
                if (_owner != null && hit.collider.transform.root == _owner.transform.root) return;

                IDamageable target = hit.collider.GetComponentInParent<IDamageable>();


                GameObject effectPrefab = (target != null) ? tacWeaponSettings.bloodEffectPrefab : tacWeaponSettings.impactEffectPrefab;
                if (effectPrefab != null)
                {
                    Instantiate(effectPrefab, hit.point, Quaternion.LookRotation(hit.normal));
                }

                if (target == null) return;

                BodyPartTag partTag = hit.collider.GetComponentInParent<BodyPartTag>();
                Define.BodyPart hitPart = partTag != null ? partTag.part : Define.BodyPart.Thorax;
                float multiplier = partTag != null ? partTag.damageMultiplier : 1f;

                if (chamberedRound == null) return;

                DamageInfo info = new DamageInfo
                {
                    amount = Mathf.RoundToInt(chamberedRound.damage * multiplier),
                    hitPart = hitPart,

                    penetration = chamberedRound.penetration,
                    armorDamage = chamberedRound.armorDamage,
                    bleedChance = chamberedRound.bleedChance,
                    heavyBleedChance = chamberedRound.heavyBleedChance,

                    attacker = _owner,
                    hitPoint = hit.point,
                    hitDirection = direction,
                    distance = hit.distance,
                };

                target.TakeDamage(info);
            }
        }

        public virtual void StartFiring()
        {

            if (_isJammed)
            {
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("무기가 고장난 상태입니다. 재장전하세요.", Color.red);
                return;
            }

            if (chamberedRound == null)
            {
                PlaySound(tacWeaponSettings.fireModeSwitchSound); //
                return;
            }

            if (Time.time - _lastShotTime < 60f / tacWeaponSettings.fireRate) return;

            _isFiring = true;
            if (fireMode == FireMode.Burst) _burstsLeft = tacWeaponSettings.burstRounds - 1;

            Fire();
        }

        public virtual void StopFiring()
        {
            _isFiring = false;
            if (_recoilAnimation != null) _recoilAnimation.Stop();
            CancelInvoke(nameof(Fire));
        }

        // 탄창에서 1발 꺼내 약실에 채운다 (급탄)
        protected void ChamberNextRound()
        {
            if (chamberedRound == null && loadedMagazine != null && !loadedMagazine.IsEmpty
                           && loadedMagazine.TryEjectRound(out int ammoId))
            {
                chamberedRound = Managers.Data.CallItem(ammoId) as AmmoItemData;
                if (chamberedRound == null) Debug.LogWarning($"[Fire] 급탄 실패: ammoId={ammoId}가 AmmoItemData로 조회되지 않음"); // TODO(디버그)
            }
            SyncChamberToData(); // 약실 상태는 매 급탄/발사 후 무기 데이터에 기록 (조기 return 경로 포함)
        }

        // 이 컨트롤러가 담당하는 무기 아이템 데이터. WeaponItemId로 주무기/보조무기/권총 슬롯에서 찾는다.
        // (예전엔 항상 CurrentWeapon을 써서, 권총·보조무기 컨트롤러가 엉뚱한 무기 데이터를 읽었다.)
        protected WeaponItemData ResolveWeaponData()
        {
            WeaponItemData[] equipped =
            {
                Managers.Game.CurrentWeapon, Managers.Game.SecondaryWeapon, Managers.Game.PistolWeapon,
            };

            foreach (WeaponItemData w in equipped)
            {
                if (w != null && !w.IsNull() && w.id == _weaponItemId) return w;
            }

            // WeaponItemId를 프리팹에 안 채운 경우에만 기존 동작(CurrentWeapon)으로 되돌린다.
            return _weaponItemId <= 0 ? Managers.Game.CurrentWeapon : null;
        }

        void SyncChamberToData()
        {
            WeaponItemData data = ResolveWeaponData();
            if (data == null || data.IsNull() || !data.SupportsMagazine) return;
            data.chamberedAmmoId = chamberedRound != null ? chamberedRound.id : -1;
        }

        // 시작 시: 데이터에 저장된 탄창을 "같은 객체"로 물려받는다 -> 사격으로 줄어든 잔탄이 곧바로 데이터에 남는다.
        void RestoreMagazineFromData()
        {
            WeaponItemData data = ResolveWeaponData();
            if (data == null || data.IsNull() || !data.SupportsMagazine) return;

            loadedMagazine = data.AttachedMag;
            chamberedRound = data.chamberedAmmoId > 0
                ? Managers.Data.CallItem(data.chamberedAmmoId) as AmmoItemData
                : null;

            // 스태시에서 막 장전한 탄창은 chamberedAmmoId가 -1이라 약실이 비어 있다.
            // 탄창에 탄이 있는데 약실이 비면 카운터엔 탄이 보이지만 StartFiring이 막혀 발사가 안 되므로 급탄한다.
            ChamberNextRound();
        }

        // 레이드 중 인벤토리 UI에서 탄창을 꽂거나 뺐을 때 호출 - 실제 총에 즉시 반영한다.
        public void RefreshMagazineFromData()
        {
            WeaponItemData data = ResolveWeaponData();
            if (data == null || data.IsNull() || !data.SupportsMagazine) return;

            loadedMagazine = data.AttachedMag;
            ChamberNextRound(); // 약실이 비어 있으면 새 탄창에서 1발 급탄, 아니면 상태만 기록
        }

        // 탄창 장착 - 구경 불일치 또는 무기별 화이트리스트 불일치면 거부
        public bool AttachMagazine(MagazineItemData mag)
        {
            WeaponItemData weaponData = ResolveWeaponData();
            if (weaponData.IsNull() || mag == null) return false;
            if (mag.caliber != weaponData.caliber) return false; // 구경 불일치
            if (!mag.IsCompatibleWith(weaponData.id)) return false; // CompatibleWeaponIds 화이트리스트 불일치(비어있으면 항상 통과)

            loadedMagazine = mag;
            if (weaponData.SupportsMagazine) weaponData.SetAttachedMag(mag);
            ChamberNextRound(); // 약실이 비어있었다면 장착 즉시 1발 급탄
            return true;
        }

        // 탄창 분리 - 약실의 1발은 그대로 유지된 채 반환
        public MagazineItemData DetachMagazine()
        {
            var mag = loadedMagazine;
            loadedMagazine = null;

            WeaponItemData weaponData = ResolveWeaponData();
            if (weaponData != null && !weaponData.IsNull() && weaponData.SupportsMagazine) weaponData.SetAttachedMag(null);

            return mag;
        }

        /// <summary>
        /// 지금 재장전을 시작할 수 있는지 (이미 꽉 참 / 쓸 수 있는 탄창 없음이면 false).
        /// PlayerController가 _pendingReload를 걸기 전에 확인해, 애니만 돌고 장전이 안 되는 상황을 막는다.
        /// </summary>
        public virtual bool CanReload()
        {
            if (_isJammed) return true;   // 잼 해제는 항상 가능
            if (loadedMagazine != null && loadedMagazine.IsFull && chamberedRound != null) return false;

            WeaponItemData data = ResolveWeaponData();
            if (data.IsNull()) return false;
            return Managers.Game.HasReloadableMagazine(data.caliber, data.id);
        }

        // true인 동안엔 이미 가득 차 있어도 재장전 애니메이션을 재생한다. (드래그한 탄창으로 교체하는 경우)
        protected bool _forceReload;

        public void ReloadForced()
        {
            _forceReload = true;
            try { Reload(); }
            finally { _forceReload = false; }
        }

        /// <summary>
        /// 재장전 애니메이션이 재생 중(블렌드 진입 포함)이고 아직 끝나지 않았는지.
        /// 상태 이름이 다른 무기(LMG/샷건/리볼버)는 override해서 해시를 추가한다.
        /// </summary>
        public virtual bool IsReloadAnimPlaying()
        {
            if (_characterAnimator == null) return false;

            if (_characterAnimator.IsInTransition(0) &&
                IsReloadStateHash(_characterAnimator.GetNextAnimatorStateInfo(0).shortNameHash))
                return true;

            AnimatorStateInfo cur = _characterAnimator.GetCurrentAnimatorStateInfo(0);
            return IsReloadStateHash(cur.shortNameHash) && cur.normalizedTime < 0.95f;
        }

        protected virtual bool IsReloadStateHash(int hash)
        {
            return hash == FpsUtil.anim_ReloadEmpty._hash
                || hash == FpsUtil.anim_ReloadTac._hash;
        }

        public virtual void Reload()
        {
            // 잼 상태가 아니고, 이미 탄창/약실이 꽉 차있으면 재장전할 필요 없음.
            // (탄창 유무는 PlayerController가 CanReload()로 시작 전에 확인한다)
            if (!_forceReload && !_isJammed && loadedMagazine != null && loadedMagazine.IsFull && chamberedRound != null) return;

            PlayCharacterWeaponAnimation(chamberedRound == null
               ? FpsUtil.anim_ReloadEmpty._hash
                : FpsUtil.anim_ReloadTac._hash);

            PlaySound(chamberedRound == null ? tacWeaponSettings.reloadEmptySound : tacWeaponSettings.reloadTacSound);

            // 잼 해제는 애니메이션/사운드가 시작된 이 시점에서 바로 풀어준다.
            // (실제 급탄 결과가 반영되는 ReloadWeapon()에서도 한 번 더 방어적으로 해제)
            if (_isJammed)
            {
                _isJammed = false;
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("고장 해결됨.", Color.white);
            }
        }

        public virtual void ChangeFireMode()
        {
            var prevFireMode = fireMode;

            if (fireMode == FireMode.Semi)
            {
                fireMode = tacWeaponSettings.burstRounds > 0 ? FireMode.Burst :
                    tacWeaponSettings.supportsFullAuto ? FireMode.Auto : FireMode.Semi;
            }
            else if (fireMode == FireMode.Burst)
            {
                fireMode = tacWeaponSettings.supportsFullAuto ? FireMode.Auto : FireMode.Semi;
            }
            else
            {
                fireMode = FireMode.Semi;
            }

            if (prevFireMode != fireMode)
            {
                _recoilAnimation.fireMode = fireMode;
                PlaySound(tacWeaponSettings.fireModeSwitchSound);
            }
        }

        public virtual void ReloadWeapon()
        {
            WeaponItemData weaponData = ResolveWeaponData();
            if (weaponData.IsNull()) return;

            MagazineItemData newMag = Managers.Game.FindReloadableMagazine(weaponData.caliber, weaponData.id);
            if (newMag == null) return; // 쓸 수 있는 탄창 없음

            MagazineItemData oldMag = DetachMagazine();

            if (!AttachMagazine(newMag))
            {
                if (oldMag != null) AttachMagazine(oldMag); // 방어 코드: 실패 시 원복
                return;
            }

            if (oldMag != null && !Managers.Game.ReturnMagazineToInventory(oldMag))
            {
                // 빼낸 탄창을 넣을 자리가 없으면 탄창이 사라지므로, 교체를 되돌리고 새 탄창을 인벤토리에 돌려놓는다.
                DetachMagazine();
                AttachMagazine(oldMag);
                Managers.Game.ReturnMagazineToInventory(newMag);
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("탄창을 보관할 공간이 없습니다.", Color.red);
                return;
            }

            _isJammed = false; // 방어적 해제 (Reload()를 안 거치고 이 메서드만 직접 호출되는 경로 대비)
        }

        public virtual void OnAiming(bool isAiming)
        {
            if (_recoilAnimation != null) _recoilAnimation.isAiming = isAiming;
            PlaySound(isAiming ? tacWeaponSettings.aimInSound : tacWeaponSettings.aimOutSound);
        }

        public override string GetWeaponName()
        {
            return tacWeaponSettings._name;
        }

        public override int GetActiveAmmo()
        {
            int chamber = chamberedRound != null ? 1 : 0;
            int mag = loadedMagazine != null ? loadedMagazine.currentAmmoCount : 0;
            return chamber + mag;
        }

        public override int GetMaxAmmo()
        {
            return (loadedMagazine != null ? loadedMagazine.capacity : 0) + 1; // +1은 약실
        }

        // ── HUD 표시 전용 (타르코프 방식) ───────────────────────────────────
        // 약실의 1발은 표시에서 뺀다. 30발 탄창이면 "29/30" + 약실 1발. (예전: 31/31, 101/101)
        // GetActiveAmmo/GetMaxAmmo는 재장전 애니·LMG 탄띠 등 내부 로직이 쓰므로 그대로 두고, 표시용을 따로 둔다.
        public virtual int GetDisplayAmmo()
        {
            return loadedMagazine != null ? loadedMagazine.currentAmmoCount : 0;
        }

        public virtual int GetDisplayMaxAmmo()
        {
            return loadedMagazine != null ? loadedMagazine.capacity : 0;
        }

        public override FireMode GetFireMode()
        {
            return fireMode;
        }

        public Transform GetAimPoint()
        {
            return aimPoint;
        }

        protected void LateUpdate()
        {
            foreach (var visibility in bonesToHide)
            {
                if (!visibility.isHidden) continue;
                visibility.bone.localScale = new Vector3(0.001f, 0.001f, 0.001f);
            }
        }

        protected void PlaySound(AudioClip clip, float pitch = 1f, float volume = 1f)
        {
            if (_audioSource == null)
            {
                Debug.LogWarning($"Failed to play weapon sound: invalid Audio Source!");
                return;
            }

            _audioSource.pitch = pitch;
            _audioSource.volume = volume;
            _audioSource.PlayOneShot(clip);
        }

        protected void PlayFireSound()
        {
            var sounds = EffectiveSuppressed
                ? tacWeaponSettings.suppressedFireSounds
                : tacWeaponSettings.fireSounds;

            if (sounds == null || sounds.Count == 0) return;

            int index = Random.Range(0, sounds.Count);
            AudioClip audioClip = sounds[index];
            float pitch = Random.Range(tacWeaponSettings.firePitchRange.x, tacWeaponSettings.firePitchRange.y);
            float volume = Random.Range(tacWeaponSettings.fireVolumeRange.x, tacWeaponSettings.fireVolumeRange.y);
            PlaySound(audioClip, pitch, volume);
        }

        public void AttachSuppressor()
        {
            isSuppressed = true;
        }

        public void DetachSuppressor()
        {
            isSuppressed = false;
        }
    }
}