using UnityEngine;
using Scripts.Utils;

namespace Scripts.Contents.Controllers.Player.Weapon
{
    /*
    * File : ShotgunController.cs
    * Desc : 산탄총 컨트롤러.
    *        튜브 탄창을 '탈착 불가 내장 탄창(MagazineItemData)'으로 모델링해
    *        WeaponController의 잼/내구도/소음/챔버링 파이프라인을 그대로 사용한다.
    */
    [AddComponentMenu("FPS/Cotents/Shotgun")]
    public class ShotgunController : WeaponController
    {
        // 튜브 탄창(탈부착 불가) 표현용 내부 전용 인스턴스. 인벤토리에서 오는 게 아니라
        // 이 무기에 고정으로 붙어있고, 낱개 산탄만 인벤토리에서 채워 넣는다.
        protected MagazineItemData tubeMagazine;

        public override void Initialize(GameObject owner, Transform rightHand)
        {
            base.Initialize(owner, rightHand);

            WeaponItemData weaponData = ResolveWeaponData(); // 보조무기 슬롯의 샷건도 자기 데이터를 찾도록
            if (weaponData == null || weaponData.IsNull()) return;

            // 튜브를 무기 데이터에 저장해 두고 "같은 객체"로 물려받는다.
            // -> 사격으로 줄어든 탄, 장전한 탄이 스태시/보험 화면/다음 레이드까지 그대로 이어진다.
            tubeMagazine = weaponData.TubeMag;
            if (tubeMagazine == null)
            {
                tubeMagazine = new MagazineItemData { caliber = weaponData.caliber };
                weaponData.SetTubeMag(tubeMagazine);
            }
            tubeMagazine.capacity = tacWeaponSettings.ammoCapacity; // 시트 balance값 재사용 (예: 8발 튜브)
            AttachMagazine(tubeMagazine); // 약실 비어있으므로 이 시점엔 챔버링 안 됨 - 정상
        }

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
            // 이미 꽉 차있고 잼도 아니면 재장전 불필요 (base와 동일 기준으로 통일)
            if (!_isJammed && loadedMagazine != null && loadedMagazine.IsFull && chamberedRound != null) return;

            bool isEmpty = GetActiveAmmo() == 0;

            PlayCharacterWeaponAnimation(isEmpty
                ? FpsUtil.anim_ReloadStartEmpty._hash
                : FpsUtil.anim_ReloadStart._hash);

            PlaySound(isEmpty ? tacWeaponSettings.reloadEmptySound : tacWeaponSettings.reloadTacSound);
        }

        // 실제 급탄은 여기서 처리 (애니메이션 이벤트/액션 종료 시 PlayerController가 호출).
        // 인벤토리의 낱개 산탄(caliber 일치)을 튜브 탄창에 채우고, 약실이 비어있으면 1발 챔버링까지 수행.
        public override void ReloadWeapon()
        {
            if (tubeMagazine == null) return;

            int need = tubeMagazine.capacity - tubeMagazine.currentAmmoCount;
            int loaded = 0;
            if (need > 0)
            {
                loaded = Managers.Game.LoadMagazine(tubeMagazine, tubeMagazine.caliber, need);
            }

            ChamberNextRound();

            // 가득 찼거나, 이번에 한 발도 못 넣었거나, 인벤토리에 더 넣을 탄이 없으면 루프를 끝낸다.
            // (이전엔 '가득 참'만 검사해서 탄이 없으면 Reload_Loop가 무한 반복됐다)
            bool isDone = tubeMagazine.IsFull || loaded <= 0 || !Managers.Game.HasAmmo(tubeMagazine.caliber);
            PlayCharacterWeaponAnimation(isDone ? FpsUtil.anim_ReloadEnd._hash : FpsUtil.anim_ReloadLoop._hash);
            PlaySound(isDone ? tacWeaponSettings.reloadEndSound : tacWeaponSettings.reloadLoopSound);

            _isJammed = false; // 방어적 해제 (base ReloadWeapon()과 동일한 관례)
        }
    }
}