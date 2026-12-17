using System;
using System.Collections.Generic;
using KINEMATION.KShooterCore.Runtime;
using KINEMATION.KShooterCore.Runtime.Camera;
using KINEMATION.KShooterCore.Runtime.Character;
using KINEMATION.KShooterCore.Runtime.Weapon;
using KINEMATION.Shared.KAnimationCore.Runtime.Core;
using Scripts.Contents.Controllers.Player.Animation;
using Scripts.Contents.Controllers.Player.Weapon;
using Scripts.Utils;
using UnityEngine;


namespace Scripts.Controller.Player
{
    /*
     * File : PlayerController.cs
     * Desc : 플레이어 메인 컨트롤러.
     *        무기 장착/교체/발사 입력 처리, 조준, 상호작용(대상 탐색, 지속 상호작용, 다중 옵션), 퀵슬롯 단축키를 총괄한다.
     *        이동은 PlayerMotor, 시점은 PlayerLook, 입력은 PlayerInputHandler에 위임한다.
     */
    [AddComponentMenu("Scripts/Player/Player Controller")]
    public class PlayerController : KShooterCharacter
    {
        [Header("Sub-controllers")]
        [SerializeField] protected PlayerLook _look;
        [SerializeField] protected PlayerMotor _motor;
        [SerializeField] protected PlayerInputHandler _input;

        [Header("Weapons")]
        [SerializeField] protected GameObject[] weaponPrefabs;

        [Header("Animation")]
        [SerializeField] protected IKMotion aimIkMotion;
        [SerializeField] protected IKMotion fireModeIkMotion;

        [Header("Sounds")]
        [SerializeField] protected AudioClip quickDrawSound;
        [SerializeField] protected AudioClip quickHolsterSound;

        [Header("Interaction")]
        [SerializeField, Min(0f)] protected float _interactDistance = 3f;
        [SerializeField, Min(0f)] protected float _interactNearRadius = 0.35f;
        [SerializeField, Min(0f)] protected float _multiOptionCloseDistance = 1.2f;

        protected WeaponSettings _weaponSettings;
        protected List<WeaponController> _weapons;
        protected int _activeWeaponIndex;

        // 장착한 무기(주무기1/주무기2/권총)가 하나도 없는 상태. 이때는 무기 오브젝트를 숨기고 전투 입력을 막는다.
        protected bool _isUnarmed;
        public bool IsUnarmed => _isUnarmed;

        // 무기 슬롯 번호: 0=주무기1, 1=주무기2, 2=권총 (퀵슬롯 1/2/3번과 대응)
        public const int WeaponSlotCount = 3;
        readonly List<int> _ownedScratch = new List<int>(WeaponSlotCount);
        int _lastOwnedSignature = int.MinValue;
        protected int _quickDrawWeaponIndex;
        protected bool _quickDrawPistol;
        protected bool _isAiming;
        protected bool _hasActiveAction;
        protected bool _pendingReload;

        protected Animator _animator;
        protected AudioSource _audioSource;
        protected PlayerProceduralAnimation _proceduralAnimation;
        protected FPSCameraAnimator _fpsCamera;

        public Define.State State = Define.State.Idle;
        public IReadOnlyList<WeaponController> Weapons => _weapons;
        public int ActiveWeaponIndex => _activeWeaponIndex;

        #region Events
        // 무기
        public static event Action<int> OnActiveWeaponChanged;

        //상호작용 events
        public static event Action<float> OnInteractProgress;
        public static event System.Action OnInteractCanceled;
        public static event Action<bool> OnInteractNear;
        public static event Action<string, string> OnInteractFocusSingle;
        public static event Action<IReadOnlyList<string>, int> OnInteractFocusMulti;
        public static event Action OnInteractUnfocus;

        // 재장전 애니메이션이 끝난 뒤 실행할 실제 급탄 동작 (null이면 ReloadWeapon())
        Action _pendingReloadAction;
        #endregion

        public void OnActionStarted()
        {
            _hasActiveAction = true;
            _motor.SetSprintWanted(false);
        }

        public void OnActionEnded()
        {
            _hasActiveAction = false;

            // 재장전은 애니메이션이 끝난 시점에 실제로 반영된다.
            // (R키/인벤토리 재장전 공통)
            // 클립 이벤트(ActionEnded)는 이전 클립의 블렌드 아웃이나 재장전 클립 중간에서도 올 수 있어,
            // 이벤트 시점에 바로 반영하면 애니메이션이 끝나기 전에 UI/탄창이 갱신된다.
            // 재장전 애니메이션이 실제로 끝날 때까지 기다렸다가 반영한다.
            if (_pendingReload && _reloadApplyRoutine == null)
                _reloadApplyRoutine = StartCoroutine(ApplyPendingReloadAfterAnim());
        }

        Coroutine _reloadApplyRoutine;
        float _reloadRequestTime;
        const float ReloadMinWait = 0.3f;    // 재장전 요청 직후 크로스페이드가 자리 잡을 때까지의 최소 대기
        const float ReloadMaxWait = 8f;      // 애니메이션 상태를 못 읽는 무기 대비 안전 타임아웃

        System.Collections.IEnumerator ApplyPendingReloadAfterAnim()
        {
            WeaponController weapon = GetActiveWeapon();

            while (Time.time - _reloadRequestTime < ReloadMinWait) yield return null;

            float timeout = Time.time + ReloadMaxWait;
            while (weapon != null && weapon.IsReloadAnimPlaying() && Time.time < timeout)
            {
                if (GetActiveWeapon() != weapon) break;   // 재장전 도중 무기 교체
                yield return null;
            }

            _reloadApplyRoutine = null;
            if (!_pendingReload) yield break;

            _pendingReload = false;
            Action apply = _pendingReloadAction;
            _pendingReloadAction = null;

            if (GetActiveWeapon() != weapon) yield break;   // 무기가 바뀌었으면 취소

            if (apply != null) apply();
            else weapon?.ReloadWeapon();
        }

        public override KShooterWeapon GetActiveShooterWeapon()
        {
            return GetActiveWeapon();
        }

        public WeaponController GetActiveWeapon()
        {
            if (_weapons == null || _weapons.Count == 0) return null;
            return _weapons[_activeWeaponIndex];
        }

        // UI/외부용: 맨손이면 null (HUD가 "무기 없음"으로 표시하도록)
        public WeaponController GetActiveWeaponOrNull()
        {
            return _isUnarmed ? null : GetActiveWeapon();
        }

        #region 장착 무기 판정 (스태시에서 장착한 무기만 사용 가능)
        static WeaponItemData GetEquippedWeaponData(int slot)
        {
            switch (slot)
            {
                case 0: return Managers.Game.CurrentWeapon;
                case 1: return Managers.Game.SecondaryWeapon;
                case 2: return Managers.Game.PistolWeapon;
                default: return null;
            }
        }

        // 해당 슬롯에 장착된 무기의 _weapons 인덱스. 비어 있거나 프리팹에 없으면 -1.
        public int FindWeaponIndexForSlot(int slot)
        {
            WeaponItemData data = GetEquippedWeaponData(slot);
            if (data == null || data.IsNull() || _weapons == null) return -1;

            return _weapons.FindIndex(w => w.IsNull() == false && w.WeaponItemId == data.id);
        }

        public WeaponController GetWeaponForSlot(int slot)
        {
            int index = FindWeaponIndexForSlot(slot);
            return index >= 0 ? _weapons[index] : null;
        }

        // 장착된 무기들의 인덱스를 슬롯 순서(주무기1, 주무기2, 권총)로 모은다.
        void CollectOwnedWeaponIndices(List<int> result)
        {
            result.Clear();
            for (int slot = 0; slot < WeaponSlotCount; slot++)
            {
                int index = FindWeaponIndexForSlot(slot);
                if (index >= 0 && result.Contains(index) == false) result.Add(index);
            }
        }

        bool IsWeaponIndexOwned(int index)
        {
            CollectOwnedWeaponIndices(_ownedScratch);
            return _ownedScratch.Contains(index);
        }

        int FindFirstOwnedWeaponIndex()
        {
            CollectOwnedWeaponIndices(_ownedScratch);
            return _ownedScratch.Count > 0 ? _ownedScratch[0] : -1;
        }

        public void SelectWeaponSlot(int slot)
        {
            int index = FindWeaponIndexForSlot(slot);
            if (index >= 0) OnSelectWeapon(index);
        }

        // 인벤토리에서 장비를 바꾸면(해제/교체/드래그) 매 프레임 확인해서 활성 무기를 맞춘다.
        // 장착하지 않은 무기는 절대 들고 있지 않고, 장착한 무기가 하나도 없으면 맨손 상태가 된다.
        void SyncEquippedWeapons()
        {
            if (_weapons == null || _weapons.Count == 0) return;

            // 퀵슬롯 HUD는 장비가 바뀔 때마다 갱신
            CollectOwnedWeaponIndices(_ownedScratch);
            int signature = 17;
            for (int slot = 0; slot < WeaponSlotCount; slot++)
                signature = signature * 31 + FindWeaponIndexForSlot(slot);

            if (signature != _lastOwnedSignature)
            {
                _lastOwnedSignature = signature;
                OnActiveWeaponChanged?.Invoke(_isUnarmed ? -1 : _activeWeaponIndex);
            }

            if (_hasActiveAction || _quickDrawPistol) return;

            if (_isUnarmed)
            {
                if (_ownedScratch.Count > 0) SwitchToWeapon(_ownedScratch[0]);
                return;
            }

            if (_ownedScratch.Contains(_activeWeaponIndex)) return;

            if (_ownedScratch.Count > 0) SwitchToWeapon(_ownedScratch[0]);
            else EnterUnarmed();
        }

        void SwitchToWeapon(int index)
        {
            WeaponController current = GetActiveWeapon();
            if (current != null) current.HideWeapon();

            _activeWeaponIndex = index;
            _isUnarmed = false;

            EquipWeapon(true);
            GetActiveWeapon().RestoreWeaponVisibility();
        }

        void EnterUnarmed()
        {
            if (_isUnarmed) return;

            WeaponController weapon = GetActiveWeapon();
            if (weapon != null)
            {
                if (weapon.IsFiring) weapon.StopFiring();
                weapon.HideWeapon();
            }

            _isUnarmed = true;
            _isAiming = false;

            OnActiveWeaponChanged?.Invoke(-1);
        }
        #endregion

        public WeaponController GetPrimaryWeapon()
        {
            return _quickDrawPistol ? _weapons[_quickDrawWeaponIndex] : GetActiveWeapon();
        }

        void Start()
        {
            Application.targetFrameRate = 120;

            State = Define.State.Idle;

            _proceduralAnimation = GetComponent<PlayerProceduralAnimation>();
            _audioSource = GetComponent<AudioSource>();
            _animator = GetComponentInChildren<Animator>();
            _fpsCamera = GetComponentInChildren<FPSCameraAnimator>();

            _weapons = new List<WeaponController>();
            var bones = _proceduralAnimation.bones;

            foreach (var prefab in weaponPrefabs)
            {
                var weapon = Instantiate(prefab, bones.ikHandGun).GetComponentInChildren<WeaponController>();
                weapon.Initialize(gameObject, bones.rightHand);
                weapon.HideWeapon();

                _weapons.Add(weapon);
            }

            // 스태시에서 장착한 무기만 사용한다. (이전에는 항상 weaponPrefabs[0] = AK를 들고 시작했다)
            int firstOwned = FindFirstOwnedWeaponIndex();
            _activeWeaponIndex = firstOwned >= 0 ? firstOwned : 0;

            EquipWeapon(firstOwned >= 0);

            if (firstOwned < 0)
            {
                // 장착한 무기가 없으면 맨손: 무기 오브젝트를 숨기고 전투 입력을 막는다.
                _isUnarmed = false;
                EnterUnarmed();
            }
        }
        // 메뉴(ESC)가 열려 있는지. UIManager가 팝업을 열고 닫을 때 isPopups를 갱신하고,
        // 설정 창을 메뉴 위에 띄워도 메뉴는 열린 상태로 유지된다. 씬이 바뀌면 팝업 정리로 false가 된다.
        bool InputBlockedByMenu =>
            Managers.Game.isPopups != null
            && Managers.Game.isPopups.TryGetValue(Define.Popup.Menu, out bool menuOpen)
            && menuOpen;

        // 인벤토리가 열려 있는지. 열려 있으면 이동/사격/조준을 막는다. (메뉴와 달리 장비/퀵슬롯 조작은 허용)
        bool InventoryOpen =>
            Managers.Game.isPopups != null
            && Managers.Game.isPopups.TryGetValue(Define.Popup.Inventory, out bool invOpen)
            && invOpen;

        bool _dbgFireHeld; // TODO(디버그): 발사 입력 진단용 임시 필드. 원인 확인 후 제거.

        void Update()
        {
            UnityEngine.Profiling.Profiler.BeginSample("PC.DebugLog");
            // TODO(디버그): 클릭 시 발사 경로를 막는 조건 확인용 임시 로그. 원인 확인 후 제거.
            if (_input != null && _input.FireHeld != _dbgFireHeld)
            {
                _dbgFireHeld = _input.FireHeld;
                if (_dbgFireHeld)
                    Debug.Log($"[Fire] 클릭 감지 unarmed={_isUnarmed} action={_hasActiveAction} quickDraw={_quickDrawPistol} " +
                              $"cursorFree={Managers.Cursor.IsCursorFree} menu={InputBlockedByMenu} " +
                              $"weapons={(_weapons != null ? _weapons.Count : -1)} active={_activeWeaponIndex} " +
                              $"primary={(GetPrimaryWeapon() != null ? $"{GetPrimaryWeapon().name} isFiring={GetPrimaryWeapon().IsFiring}" : "null")}");
            }
            UnityEngine.Profiling.Profiler.EndSample();

            // 메뉴가 열려 있어도 월드 시간은 계속 흐른다 (Time.timeScale로 멈추지 않음. 멀티플레이 대비).
            // 대신 플레이어의 조작 입력만 막는다. 인벤토리와 달리 메뉴는 이동/조준/사격/상호작용을 모두 막는다.
            bool menuOpen = InputBlockedByMenu;
            if (menuOpen) BlockInputForMenu();

            // 인벤토리: 이동/사격/조준만 막는다. 눌러 둔 발사 입력은 비워서 닫을 때 갑자기 발사되지 않게 한다.
            bool inventoryOpen = InventoryOpen;
            if (inventoryOpen && !menuOpen)
            {
                var invWeapon = GetPrimaryWeapon();
                if (invWeapon != null && invWeapon.IsFiring) invWeapon.StopFiring();
                _input.ConsumeFire();
            }
            bool moveBlocked = menuOpen || inventoryOpen;

            UnityEngine.Profiling.Profiler.BeginSample("PC.Sync");
            SyncEquippedWeapons();
            UnityEngine.Profiling.Profiler.EndSample();

            UnityEngine.Profiling.Profiler.BeginSample("PC.Aim");
            UpdateAiming();
            UpdateAimPoint();
            UpdateCurveAnimIntensity(_weaponSettings.idleIntensity, FpsUtil.anim_IdleIntensity);
            UpdateCurveAnimIntensity(_weaponSettings.walkIntensity, FpsUtil.anim_WalkIntensity);
            UnityEngine.Profiling.Profiler.EndSample();

            //카메라
            UnityEngine.Profiling.Profiler.BeginSample("PC.Look");
            _look.UpdateFreeLook(!menuOpen && _input.FreeLookHeld);
            if (!Managers.Cursor.IsCursorFree)
            {
                _look.UpdateLook(_input.LookInput);
            }
            _look.UpdateLean(menuOpen ? 0f : _input.LeanInput);
            _look.SyncCameraLook();
            UnityEngine.Profiling.Profiler.EndSample();

            //움직임
            UnityEngine.Profiling.Profiler.BeginSample("PC.Move");
            _motor.SetSprintWanted(!moveBlocked && _input.SprintHeld);
            _motor.UpdateMove(moveBlocked ? Vector2.zero : _input.MoveInput);
            UnityEngine.Profiling.Profiler.EndSample();

            //총기
            UnityEngine.Profiling.Profiler.BeginSample("PC.Fire");
            if (!Managers.Cursor.IsCursorFree && !inventoryOpen)
            {
                HandleFiring();
            }
            UnityEngine.Profiling.Profiler.EndSample();

            if (!menuOpen)
            {
                UnityEngine.Profiling.Profiler.BeginSample("PC.OneShot");
                HandleOneShotActions();
                UnityEngine.Profiling.Profiler.EndSample();

                UnityEngine.Profiling.Profiler.BeginSample("PC.Interact");
                HandleInteraction();
                UnityEngine.Profiling.Profiler.EndSample();

                //퀵슬롯
                UnityEngine.Profiling.Profiler.BeginSample("PC.QuickSlot");
                HandleQuickSlotHotkeys();
                UnityEngine.Profiling.Profiler.EndSample();
            }
            else
            {
                // 메뉴/인벤토리가 열린 동안은 HandleInteraction()이 돌지 않아 마지막 "문/시체" 문구가 남는다.
                ClearInteractFocus();
            }
        }

        // 마지막으로 보낸 포커스 UI를 한 번만 정리한다.
        void ClearInteractFocus()
        {
            if (!_wasFocused) return;

            _wasFocused = false;
            _multiOptionTarget = null;
            _selectedOptionIndex = 0;

            OnInteractNear?.Invoke(false);
            OnInteractUnfocus?.Invoke();
        }

        // 메뉴가 열려 있는 동안: 사격 중지, 진행 중인 홀드 상호작용 취소,
        // 눌려 있던 입력을 비워서 메뉴를 닫을 때 한꺼번에 실행되지 않게 한다.
        void BlockInputForMenu()
        {
            var weapon = GetPrimaryWeapon();
            if (weapon != null && weapon.IsFiring) weapon.StopFiring();

            if (_durationTarget != null) CancelDurationInteract();

            _input.ConsumeFire();
            _input.ConsumeReload();
            _input.ConsumeJump();
            _input.ConsumeCrouch();
            _input.ConsumeInteract();
            _input.ConsumeQuickDraw();
            _input.ConsumeInspect();
            _input.ConsumeMagCheck();
            _input.ConsumeChangeFireMode();
            _input.ConsumeToggleAttachment();
            _input.ConsumeHotkey();
        }

        void UpdateAiming()
        {
            bool wasAiming = _isAiming;
            _isAiming = _input.ADSHeld && !InputBlockedByMenu && !InventoryOpen && !_isUnarmed;

            float aimingSpeed = GetPrimaryWeapon().AimingSpeed * (_isAiming ? 1f : -1f);
            _proceduralAnimation.aimWeight =
                Mathf.Clamp01(_proceduralAnimation.aimWeight + Time.deltaTime * aimingSpeed);

            if (_isAiming == wasAiming) return;

            GetPrimaryWeapon().OnAiming(_isAiming);
            _proceduralAnimation.PlayIkMotion(aimIkMotion);
            _look.SetAimFov(_isAiming, GetPrimaryWeapon().tacWeaponSettings.aimFov);
        }

        void UpdateAimPoint()
        {
            Transform aimPoint = GetPrimaryWeapon().GetAimPoint();
            KTransform aimTransform = KTransform.Identity;

            if (aimPoint != null)
            {
                aimTransform = new KTransform(GetPrimaryWeapon().transform);
                aimTransform = aimTransform.GetRelativeTransform(new KTransform(aimPoint), false);
                aimTransform.position *= -1f;
            }

            _proceduralAnimation.UpdateAimPoint(aimTransform);
        }

        void UpdateCurveAnimIntensity(CurveAnimIntensity intensity, AnimStateName stateName)
        {
            float value = _animator.GetFloat(stateName._hash);
            float target = GetActiveWeapon().IsFiring ? intensity._fire : intensity._stand;
            target = Mathf.Lerp(target, intensity._aim, _proceduralAnimation.aimWeight);
            _animator.SetFloat(stateName._hash, KMath.FloatInterp(value, target, 8f, Time.deltaTime));
        }

        void HandleFiring()
        {
            if (_isUnarmed) return;

            var weapon = GetPrimaryWeapon();

            if (_hasActiveAction)
            {
                if (weapon.IsFiring) weapon.StopFiring();
                return;
            }

            if (_input.FireHeld && !weapon.IsFiring) weapon.StartFiring();
            else if (!_input.FireHeld && weapon.IsFiring) weapon.StopFiring();
        }

        /// <summary>손에 든 무기인지 (인벤토리 UI가 재장전을 애니메이션으로 처리할지 판단용)</summary>
        public bool IsActiveWeapon(WeaponController weapon)
        {
            return weapon != null && !_isUnarmed && GetActiveWeapon() == weapon;
        }

        /// <summary>
        /// 재장전을 요청한다. 애니메이션을 먼저 재생하고, 끝나는 시점(OnActionEnded)에 실제 급탄이 반영된다.
        /// </summary>
        /// <param name="applyOnEnd">끝난 뒤 실행할 동작. null이면 인벤토리에서 탄창/탄약을 찾아 급탄(ReloadWeapon).</param>
        /// <param name="force">이미 가득 찼어도 애니메이션을 재생한다. (드래그한 탄창으로 교체할 때)</param>
        public bool RequestReload(System.Action applyOnEnd = null, bool force = false)
        {
            if (_hasActiveAction || _quickDrawPistol || _isUnarmed)
            {
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("지금은 재장전할 수 없습니다.", Color.red);
                return false;
            }

            WeaponController weapon = GetActiveWeapon();
            if (weapon == null) return false;

            if (applyOnEnd == null && !weapon.CanReload())
            {
                Managers.UI.MakeSubItem<UI_Guide>().SetInfo("재장전할 탄창/탄약이 없습니다.", Color.red);
                return false;
            }

            if (_pendingReload) return false;   // 이미 재장전 대기 중
            _pendingReload = true;
            _pendingReloadAction = applyOnEnd;
            _reloadRequestTime = Time.time;

            if (force) weapon.ReloadForced();
            else weapon.Reload();
            return true;
        }

        void HandleOneShotActions()
        {
            bool blocked = _hasActiveAction || _quickDrawPistol || _isUnarmed;

            if (_input.ReloadPressed)
            {
                _input.ConsumeReload();
                if (!blocked) RequestReload();
            }

            if (_input.InspectPressed)
            {
                _input.ConsumeInspect();
                if (!blocked) GetActiveWeapon().Inspect();
            }

            if (_input.MagCheckPressed)
            {
                _input.ConsumeMagCheck();
                if (!blocked) GetActiveWeapon().DoMagCheck();
            }

            if (_input.QuickDrawPressed)
            {
                _input.ConsumeQuickDraw();
                if (!_isUnarmed) OnQuickPistolDraw();
            }

            if (_input.JumpPressed)
            {
                _input.ConsumeJump();
                if (!Managers.Cursor.IsCursorFree) _motor.TryJump();   // 인벤토리 등이 열려 있으면 무시
            }

            if (_input.CrouchPressed)
            {
                _input.ConsumeCrouch();
                if (!Managers.Cursor.IsCursorFree) _motor.ToggleCrouch();
            }

            if (_input.ChangeFireModePressed)
            {
                _input.ConsumeChangeFireMode();
                OnChangeFireMode();
            }

            if (_input.ToggleAttachmentPressed)
            {
                _input.ConsumeToggleAttachment();
                OnToggleAttachment();
            }
        }


        protected void EquipWeapon(bool playDraw = true)
        {
            Transform weaponTransform = GetActiveWeapon().GetWeaponRoot();
            weaponTransform.parent = _proceduralAnimation.bones.ikHandGun;
            weaponTransform.localPosition = Vector3.zero;
            weaponTransform.localRotation = Quaternion.identity;

            _weaponSettings = GetActiveWeapon().tacWeaponSettings;
            _proceduralAnimation.UpdateAnimationSettings(GetActiveWeapon());

            GetActiveWeapon().Draw(playDraw, true, playDraw ? 0.03f : -1f);


            OnActiveWeaponChanged?.Invoke(_activeWeaponIndex);
        }

        // 휠/키로 무기를 바꿀 때는 장착한 무기만 슬롯 순서(주무기1 → 주무기2 → 권총)로 순환한다.
        protected void ChangeWeapon(int direction)
        {
            if (_isUnarmed || _weapons == null || _weapons.Count == 0) return;

            CollectOwnedWeaponIndices(_ownedScratch);
            int count = _ownedScratch.Count;
            if (count == 0) return;

            int position = _ownedScratch.IndexOf(_activeWeaponIndex);
            int nextPosition = position < 0 ? 0 : (position + (direction > 0 ? 1 : -1) + count) % count;
            int next = _ownedScratch[nextPosition];
            if (next == _activeWeaponIndex) return;

            GetActiveWeapon().HideWeapon();
            _activeWeaponIndex = next;
            EquipWeapon(direction > 0);
            GetActiveWeapon().RestoreWeaponVisibility();
        }


        public void OnChangeWeapon(int direction)
        {
            if (_hasActiveAction || _quickDrawPistol) return;
            ChangeWeapon(direction);
        }


        public void OnSelectWeapon(int index)
        {
            if (_hasActiveAction || _quickDrawPistol) return;
            if (_weapons == null || index < 0 || index >= _weapons.Count) return;
            if (index == _activeWeaponIndex && !_isUnarmed) return;
            if (!IsWeaponIndexOwned(index)) return;   // 장착하지 않은 무기는 선택할 수 없다

            SwitchToWeapon(index);
        }

        // 인벤토리 UI(UI_WeaponSlot)에서 무기를 장착했을 때 호출.
        // weaponPrefabs로 미리 스폰해둔 _weapons 중 같은 WeaponItemId를 가진 항목을 찾아
        // 실제 활성 무기로 전환한다(=1인칭에 들리고, 3인칭에서도 같은 오브젝트이므로 자동으로 동기화됨).
        public bool SelectWeaponByItemId(int weaponItemId)
        {
            if (_weapons == null) return false;

            int index = _weapons.FindIndex(w => w.IsNull() == false && w.WeaponItemId == weaponItemId);
            if (index < 0) return false;

            if (index == _activeWeaponIndex && !_isUnarmed) return true;

            OnSelectWeapon(index);
            return _activeWeaponIndex == index && !_isUnarmed;
        }

        // 인벤토리 UI에서 탄창을 꽂거나 뺄 때, 미리 스폰해 둔 무기 컨트롤러를 아이템 id로 찾는다.
        public WeaponController FindWeaponByItemId(int weaponItemId)
        {
            return _weapons?.Find(w => w.IsNull() == false && w.WeaponItemId == weaponItemId);
        }

        public void OnChangeFireMode()
        {
            if (_hasActiveAction || _quickDrawPistol || _isUnarmed) return;

            var prevFireMode = GetActiveWeapon().FireMode;
            GetActiveWeapon().ChangeFireMode();

            if (GetActiveWeapon().FireMode != prevFireMode) _proceduralAnimation.PlayIkMotion(fireModeIkMotion);
        }

        public void OnToggleAttachment()
        {
            if (_hasActiveAction || _quickDrawPistol || _isUnarmed) return;
            GetActiveWeapon().ToggleAttachment();
        }

        void OnQuickPistolDraw()
        {
            if (_hasActiveAction && !_quickDrawPistol) return;
            if (GetActiveWeapon().tacWeaponSettings._isOneHanded) return;

            if (!_quickDrawPistol)
            {
                _quickDrawWeaponIndex = FindHolsteredPistolIndex();

                if (_quickDrawWeaponIndex < 0)
                {
                    Managers.UI.MakeSubItem<UI_Guide>().SetInfo("권총이 없습니다.", Color.red);
                    return;
                }

                _quickDrawPistol = true;


                GetPrimaryWeapon().Draw(false, false, 0.2f);


                _proceduralAnimation.UpdateRightHandPose(GetPrimaryWeapon().gunRightHandPose);

                Transform weaponTransform = GetPrimaryWeapon().GetWeaponRoot();
                weaponTransform.parent = _proceduralAnimation.bones.ikHandGun.parent;
                weaponTransform.localPosition = Vector3.zero;
                weaponTransform.localRotation = Quaternion.identity;
            }
            else
            {
                GetPrimaryWeapon().Holster(false, 0.35f);
                GetActiveWeapon().Draw(false);
                _quickDrawPistol = false;
                _quickDrawWeaponIndex = -1;
            }

            if (_audioSource != null)
            {
                _audioSource.PlayOneShot(_quickDrawPistol ? quickDrawSound : quickHolsterSound);
            }

            _animator.SetBool(FpsUtil.anim_UseQuickDraw._hash, _quickDrawPistol);
        }


        // 권총집(Managers.Game.PistolWeapon)에 실제로 장착된 권총만 빠르게 뽑을 수 있다.
        // 권총집이 비어 있으면 -1.
        int FindHolsteredPistolIndex()
        {
            WeaponItemData holstered = Managers.Game.PistolWeapon;

            if (holstered == null || holstered.IsNull()) return -1;

            for (int i = 0; i < _weapons.Count; i++)
            {
                if (i == _activeWeaponIndex) continue;

                var weapon = _weapons[i];

                if (weapon.IsNull() == false && weapon.IsOneHanded && weapon.WeaponItemId == holstered.id)
                {
                    return i;
                }
            }

            return -1;
        }



        IInteractable _durationTarget;
        float _durationTimer;


        object _multiOptionTarget;
        int _selectedOptionIndex;
        bool _wasFocused;

        // 살아있는 몬스터는 상호작용 대상이 아니다("확인 / 시체" 문구 및 루팅 차단).
        static IInteractable FindInteractable(Collider col)
        {
            IInteractable target = col.GetComponentInParent<IInteractable>();
            if (target is Scripts.Contents.Controllers.Monster.MonsterHealth mh && !mh.IsDead)
                return null;
            return target;
        }

        protected virtual void HandleInteraction()
        {
            if (_input == null || _fpsCamera == null) return;

            Vector3 origin = _fpsCamera.transform.position;
            Vector3 direction = _fpsCamera.transform.forward;


            bool isNear = Physics.SphereCast(origin, _interactNearRadius, direction, out RaycastHit nearHit, _interactDistance)
                               && (FindInteractable(nearHit.collider) != null
                                   || nearHit.collider.GetComponentInParent<IInteractOptions>() != null);
            OnInteractNear?.Invoke(isNear);


            IInteractable currentTarget = null;
            IInteractDuration currentDuration = null;
            IInteractOptions currentOptions = null;

            if (Physics.Raycast(origin, direction, out RaycastHit hit, _interactDistance))
            {
                currentTarget = FindInteractable(hit.collider);
                currentOptions = hit.collider.GetComponentInParent<IInteractOptions>();

                if (currentTarget != null)
                    currentDuration = hit.collider.GetComponentInParent<IInteractDuration>();
            }

            IReadOnlyList<InteractOptionData> options = currentOptions?.GetInteractOptions(gameObject);
            bool hasOptionsData = options != null && options.Count > 0;
            bool isCloseEnoughForMenu = hasOptionsData && hit.distance <= _multiOptionCloseDistance;
            bool isFocused = currentTarget != null || hasOptionsData;

            if (isCloseEnoughForMenu)
            {
                HandleMultiOptionFocus(currentOptions, options);
            }
            else
            {
                _multiOptionTarget = null;
                _selectedOptionIndex = 0;

                if (hasOptionsData)
                {
                    OnInteractFocusSingle?.Invoke(options[0].Label, null);

                    if (_input.InteractPressed)
                    {
                        _input.ConsumeInteract();
                        options[0].Execute?.Invoke(gameObject);
                    }
                }
                else if (currentTarget != null)
                {
                    var label = hit.collider.GetComponentInParent<IInteractLabel>();
                    string verb = label?.InteractionVerb ?? Loc.Get("상호작용");
                    string targetName = label?.InteractionTargetName;
                    OnInteractFocusSingle?.Invoke(verb, targetName);
                }


                if (_input.InteractPressed)
                {
                    _input.ConsumeInteract();

                    if (currentTarget != null && currentDuration == null && !hasOptionsData)
                    {
                        currentTarget.Interact(gameObject);
                    }
                }


                if (currentTarget != null && currentDuration != null)
                {
                    bool sameTargetAsBefore = ReferenceEquals(currentTarget, _durationTarget);

                    if (_input.InteractHeld)
                    {
                        if (!sameTargetAsBefore)
                        {
                            _durationTarget = currentTarget;
                            _durationTimer = 0f;
                        }

                        _durationTimer += Time.deltaTime;
                        float duration = Mathf.Max(0.01f, currentDuration.InteractDuration);
                        OnInteractProgress?.Invoke(Mathf.Clamp01(_durationTimer / duration));

                        if (_durationTimer >= duration)
                        {
                            currentTarget.Interact(gameObject);
                            CancelDurationInteract();
                        }
                    }
                    else
                    {
                        if (sameTargetAsBefore && _durationTimer > 0f) CancelDurationInteract();
                    }
                }
                else if (_durationTarget != null)
                {

                    CancelDurationInteract();
                }
            }

            if (!isFocused && _wasFocused)
                OnInteractUnfocus?.Invoke();

            _wasFocused = isFocused;
        }

        //
        void HandleMultiOptionFocus(IInteractOptions ownerRef, IReadOnlyList<InteractOptionData> options)
        {
            if (!ReferenceEquals(_multiOptionTarget, ownerRef))
            {
                _multiOptionTarget = ownerRef;
                _selectedOptionIndex = 0;
            }

            float scroll = _input.InteractScrollInput;
            if (scroll > 0.01f)
                _selectedOptionIndex = (_selectedOptionIndex - 1 + options.Count) % options.Count;
            else if (scroll < -0.01f)
                _selectedOptionIndex = (_selectedOptionIndex + 1) % options.Count;

            _selectedOptionIndex = Mathf.Clamp(_selectedOptionIndex, 0, options.Count - 1);

            var labels = new string[options.Count];

            for (int i = 0; i < options.Count; i++)
                labels[i] = options[i].Label;

            OnInteractFocusMulti?.Invoke(labels, _selectedOptionIndex);

            if (_input.InteractPressed)
            {
                _input.ConsumeInteract();
                options[_selectedOptionIndex].Execute?.Invoke(gameObject);
            }
        }

        //퀵슬롯
        void HandleQuickSlotHotkeys()
        {
            if (_input == null) return;

            int pressed = _input.HotkeyPressedIndex;
            if (pressed < 0) return;

            _input.ConsumeHotkey();

            // 1/2/3번 = 주무기1/주무기2/권총. 장착된 무기가 있는 슬롯만 무기 선택으로 처리하고,
            // 비어 있거나 4번 이후는 퀵슬롯 아이템(의료품 등) 사용으로 넘긴다.
            int slot = pressed - 1;
            if (slot >= 0 && slot < WeaponSlotCount)
            {
                int weaponIndex = FindWeaponIndexForSlot(slot);
                if (weaponIndex >= 0)
                {
                    OnSelectWeapon(weaponIndex);
                    return;
                }
            }

            if (Managers.Game._playScene != null)
                Managers.Game._playScene.UseQuickSlotItem(pressed);
        }

        //상호작용 취소
        void CancelDurationInteract()
        {
            _durationTarget = null;
            _durationTimer = 0f;
            OnInteractCanceled?.Invoke();
        }
    }
}