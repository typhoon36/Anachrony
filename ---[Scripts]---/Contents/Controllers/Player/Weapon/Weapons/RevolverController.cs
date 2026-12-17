using System.Collections.Generic;
using UnityEngine;

namespace Scripts.Contents.Controllers.Player.Weapon
{
    /*
     * File : RevolverController.cs
     * Desc : 리볼버 컨트롤러.
     * 실린더를 '탈착 불가 내장 탄창(MagazineItemData)'으로 모델링해
     * WeaponController의 발사 파이프라인을 그대로 사용한다.
     */
    [AddComponentMenu("FPS/Cotents/Revolver")]
    public class RevolverController : WeaponController
    {
        [SerializeField] protected AnimationClip[] reloadAnims;
        [SerializeField] protected List<AudioClip> reloadSounds;

        protected int[] _reloadHashes;
        protected MagazineItemData cylinder; // 탈부착 불가 실린더(내장 탄창)

        // 마지막으로 무기 데이터와 맞춘 값. 다르면 인벤토리 UI(드래그&드롭 장전)가 데이터를 바꾼 것이다.
        int _syncedCount = -1;
        int _syncedAmmoId = -1;

        /// <summary>
        /// 리볼버 재장전 애니메이션 이벤트 수신. 이름은 FBX 임포트 설정의 이벤트 함수명(PlayRevolverSound)과
        /// 정확히 같아야 한다. 매개변수(string)는 이벤트의 Data 값(OpenCylinder/Eject_01/Insert/CloseCylinder 등)이며
        /// reloadSounds에서 이름에 그 문자열이 포함된 클립을 재생한다.
        /// </summary>
        public void PlayRevolverSound(string soundName)
        {
            if (string.IsNullOrEmpty(soundName) || reloadSounds == null) return;

            AudioClip clip = reloadSounds.Find(c => c != null && c.name.ToLower().Contains(soundName.ToLower()));
            if (clip == null)
            {
                Debug.LogWarning($"[RevolverController] reloadSounds에 '{soundName}'에 해당하는 클립이 없습니다.", this);
                return;
            }

            PlaySound(clip);
        }

        public void RevolverSoundPlay(string soundName)
        {
            if (string.IsNullOrEmpty(soundName)) return;
            PlaySound(reloadSounds.Find(clip => clip.name.ToLower().Contains(soundName.ToLower())));
        }

        public override void Initialize(GameObject owner, Transform rightHand)
        {
            base.Initialize(owner, rightHand);

            _reloadHashes = new int[reloadAnims.Length];
            for (int i = 0; i < reloadAnims.Length; i++)
            {
                _reloadHashes[i] = Animator.StringToHash($"Reload_0{i + 1}");
            }

            WeaponItemData weaponData = ResolveWeaponData(); // 리볼버는 권총 슬롯이라 CurrentWeapon(주무기)을 보면 안 된다

            if (weaponData == null || weaponData.IsNull()) return;

            weaponData.cylinderCapacity = tacWeaponSettings.ammoCapacity; // 예: 6발 실린더

            cylinder = new MagazineItemData
            {
                caliber = weaponData.caliber,
                capacity = weaponData.cylinderCapacity,
                loadedAmmoId = weaponData.cylinderAmmoCount > 0 ? weaponData.cylinderAmmoId : -1,
                currentAmmoCount = weaponData.cylinderAmmoCount, // 스태시에서 드래그&드롭으로 장전한 탄 복원
            };
            AttachMagazine(cylinder); // 잔탄이 있으면 장착 즉시 1발 챔버링
            WriteBackToData(weaponData);
        }

        // 리볼버는 약실(챔버)이 실린더의 한 칸이므로 따로 빼지 않고 합산해 "6/6"으로 표시한다.
        public override int GetDisplayAmmo() => GetActiveAmmo();

        public override int GetDisplayMaxAmmo() => loadedMagazine != null ? loadedMagazine.capacity : 0;

        // 샷건/리볼버: 구경이 맞는 낱탄이 인벤토리에 있어야 재장전 가능
        public override bool CanReload()
        {
            if (_isJammed) return true;
            if (loadedMagazine != null && loadedMagazine.IsFull && chamberedRound != null) return false;

            WeaponItemData data = ResolveWeaponData();
            return !data.IsNull() && Managers.Game.HasAmmo(data.caliber);
        }

        public override void Reload()
        {
            if (!_isJammed && loadedMagazine != null && loadedMagazine.IsFull && chamberedRound != null) return;

            // 인덱스 기반 리로드 애니(칸별로 다른 클립)는 실제 잔탄 수(GetActiveAmmo)로 계산해야
            // 정확하다 - 기존엔 항상 0인 _activeAmmo라 index가 매번 GetMaxAmmo()-1로 고정되던 버그였음.
            int index = GetMaxAmmo() - GetActiveAmmo() - 1;
            if (index < 0 || index > _reloadHashes.Length - 1) return;
            PlayCharacterWeaponAnimation(_reloadHashes[index]);
        }

        // 실제 급탄: 인벤토리 낱개 탄약을 실린더에 채우고 약실 챔버링까지 수행.
        public override void ReloadWeapon()
        {
            if (cylinder == null) return;

            int need = cylinder.capacity - cylinder.currentAmmoCount;
            if (need > 0)
            {
                Managers.Game.LoadMagazine(cylinder, cylinder.caliber, need);
            }

            ChamberNextRound();
            _isJammed = false;
        }

        // 실린더 잔탄을 무기 데이터와 양방향으로 맞춘다.
        //  - 데이터가 외부(스태시/인벤토리 드래그&드롭 장전)에서 바뀌었으면 실린더에 반영
        //  - 아니면 사격으로 줄어든 잔탄을 데이터에 저장 (레이드 종료/씬 전환 후에도 유지)

        void Update()
        {
            WeaponItemData weaponData = ResolveWeaponData();
            if (cylinder == null || weaponData == null || weaponData.IsNull()) return;

            if (weaponData.cylinderAmmoCount != _syncedCount || weaponData.cylinderAmmoId != _syncedAmmoId)
                ApplyDataToCylinder(weaponData);

            WriteBackToData(weaponData);
        }

        void ApplyDataToCylinder(WeaponItemData weaponData)
        {
            int total = Mathf.Clamp(weaponData.cylinderAmmoCount, 0, weaponData.cylinderCapacity);
            cylinder.loadedAmmoId = total > 0 ? weaponData.cylinderAmmoId : -1;

            if (chamberedRound == null && total > 0)
            {
                chamberedRound = Managers.Data.CallItem(weaponData.cylinderAmmoId) as AmmoItemData;
                total -= chamberedRound != null ? 1 : 0;
            }
            else if (chamberedRound != null)
            {
                total -= 1;
            }

            cylinder.currentAmmoCount = Mathf.Max(0, total);
        }

        void WriteBackToData(WeaponItemData weaponData)
        {
            int count = cylinder.currentAmmoCount + (chamberedRound != null ? 1 : 0);
            weaponData.cylinderAmmoCount = Mathf.Min(count, weaponData.cylinderCapacity);
            weaponData.cylinderAmmoId = weaponData.cylinderAmmoCount <= 0 ? -1
                : (cylinder.loadedAmmoId > 0 ? cylinder.loadedAmmoId : chamberedRound != null ? chamberedRound.id : -1);

            _syncedCount = weaponData.cylinderAmmoCount;
            _syncedAmmoId = weaponData.cylinderAmmoId;
        }
    }
}