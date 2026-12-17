using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Scripts.Contents.Controllers.Monster
{
    /*
     * File : MonsterHealth.cs
     * Desc : 몬스터 체력 
     */
    [DisallowMultipleComponent]
    public class MonsterHealth : MonoBehaviour, IDamageable, IInteractable, IInteractLabel
    {
        List<ItemData> _lootItems;
        bool _isLootGenerated;

        [Header("Zombie Corpse")]
        [SerializeField, Min(0f)] float _searchDuration = 4f;
        [SerializeField] float _fallDurationSec = 0.7f;
        [Tooltip("사망 클립이 끝나기를 기다리는 최대 시간. 넘으면 그 시점의 자세로 고정한다.")]
        [SerializeField, Min(0.1f)] float _deathClipTimeoutSec = 2.5f;
        [Tooltip("사망 Trigger를 건 뒤 이 시간 안에 사망 클립이 시작되지 않으면 클립이 없는 것으로 보고 직접 눕힌다.")]
        [SerializeField, Min(0f)] float _deathClipDetectGraceSec = 0.4f;

        // 시체 안착(SettleCorpse) 상수
        const float UprightHeightM = 1.0f;       // 메시 세로 길이가 이보다 크면 아직 서 있는 자세로 본다
        const float GroundClearanceM = 0.02f;    // 바닥에 파묻히지 않게 띄우는 여유
        const float MaxGroundSnapM = 1.5f;       // 한 번에 보정할 수 있는 최대 높이 (엉뚱한 곳으로 튀는 것 방지)
        const float GroundRayStartHeightM = 1.0f;
        const float GroundRayLengthM = 4.0f;

        static readonly int GroundProbeMask = ~((1 << (int)Define.Layer.Monster)
                                                | (1 << (int)Define.Layer.DeadBody)
                                                | (1 << (int)Define.Layer.Item)
                                                | (1 << (int)Define.Layer.Npc)
                                                | (1 << (int)Define.Layer.UIWorldSpace));
        static readonly RaycastHit[] s_groundHits = new RaycastHit[8];
        static readonly List<Vector3> s_vertexBuffer = new List<Vector3>(8192);
        static Mesh s_bakedMesh;

        MonsterAnimator _deathAnim;

        int _currentHp;
        bool _isDead;
        bool _isZombie;

        // 시체 무한 축적 방지용 정적 레지스트리 
        static readonly List<MonsterHealth> s_activeCorpses = new List<MonsterHealth>();
        const int MaxCorpseCount = 12;

        GameObject _lastAttacker;
        DamageInfo _lastDamageInfo;
        bool _spawnSlotReleased; // 스포너 슬롯 반환 여부 (중복 방지)

        #region Health Variuables
        [SerializeField] int _maxHp = 100;
        public int CurrentHP => _currentHp;
        public int MaxHP => _maxHp;
        public bool IsDead => _isDead;
        #endregion

        public string InteractionVerb => Loc.Get("확인");
        public string InteractionTargetName => Loc.Get("시체");

        static readonly Define.Currency[] DropCurrencies =
        {
           Define.Currency.Credit,
           Define.Currency.TetherCoin,
           Define.Currency.ChronoChip,
        };

        void Awake()
        {
            TryGetComponent(out MonsterStat stat);

            if (stat != null)
            {
                _maxHp = stat.MaxHp;
            }

            _isZombie = stat != null;

            _currentHp = _maxHp;

            EnsureCollider();
        }

        void OnEnable()
        {
            UI_GridContainer.OnItemRemovedGlobal += HandleItemRemovedFromAnyGrid;
        }

        void OnDisable()
        {
            UI_GridContainer.OnItemRemovedGlobal -= HandleItemRemovedFromAnyGrid;
        }

        void OnDestroy() { s_activeCorpses.Remove(this); }

        void HandleItemRemovedFromAnyGrid(ItemData item) => _lootItems?.Remove(item);

        void EnsureCollider()
        {
            if (GetComponentInChildren<Collider>() != null) return;

            var capsule = gameObject.AddComponent<CapsuleCollider>();
            capsule.height = 2f;
            capsule.center = new Vector3(0f, 1f, 0f);
            capsule.radius = 0.4f;
        }

        public void TakeDamage(DamageInfo info)
        {
            if (_isDead) return;

            int finalDamage = info.amount;
            _currentHp = Mathf.Max(0, _currentHp - finalDamage);

            RaidStats.AddDamageDealt(finalDamage);

            if (info.attacker.IsNull() == false)
            {
                _lastAttacker = info.attacker;
            }

            _lastDamageInfo = info; // 킬로그에 정보 보내기


            if (TryGetComponent(out MonsterController controller))
            {
                // Hit 애니메이션은 죽지 않은 피격에만 재생
                if (_currentHp > 0)
                {
                    controller.MonsterAnim?.PlayHit();
                    controller.PlayHitVoice();
                    controller.DelayFire(controller.HitFlinchSec);
                }

                if (info.attacker != null)
                {
                    controller.Memory.SetTarget(info.attacker.transform);
                    controller.Memory.NotifyDamaged();

                    // 10m 이내 동료 좀비에게 지연 + 위치 오차를 두고 전파
                    Vector3 alertPos = info.attacker.transform.position;
                    float alertRangeSqr = 10f * 10f;

                    foreach (MonsterController other in MonsterController.ActiveMonsters)
                    {
                        if (other == null || other == controller) continue;
                        if ((other.transform.position - transform.position).sqrMagnitude > alertRangeSqr) continue;

                        other.ReceiveAlert(alertPos);
                    }
                }
            }

            if (_currentHp > 0) return;

            _isDead = true;

            OnDeath();
        }

        public void OnDeath()
        {
            // 점화된 상태에서 죽으면 그대로 폭발한다 (사살해도 폭발을 막을 수 없음)
            bool wasFusing = false;
            MonsterController deadController = null;
            if (TryGetComponent(out deadController))
            {
                _deathAnim = deadController.MonsterAnim;
                _deathAnim?.PlayDeath();
                deadController.PlayDeathVoice();
                wasFusing = deadController.WillExplodeOnDeath; // 점화 중 사망 → 폭발
                deadController.enabled = false;
            }

            if (TryGetComponent(out UnityEngine.AI.NavMeshAgent agent))
            {
                agent.enabled = false;
            }

            //상호작용이 되는 레이어로 변경(살아있는 몬스터와 구분)
            gameObject.layer = (int)Define.Layer.DeadBody;

            IgnorePlayerBodyCollision();

            // 부위별 자식 콜라이더(머리/팔/다리 등)도 DeadBody로 바꾼다.
            // 안 바꾸면 Monster 레이어로 남아 시체가 총알을 막고, 상호작용 레이도 부위에 따라 어긋난다.
            foreach (Collider col in GetComponentsInChildren<Collider>(true))
            {
                col.gameObject.layer = (int)Define.Layer.DeadBody;
            }

            // 스포너에 슬롯 반환 (죽은 뒤 스포너가 다시 채우도록). OnDeath 중복 호출 시 한 번만 반환.
            if (!_spawnSlotReleased)
            {
                _spawnSlotReleased = true;
                Managers.Game.ReleaseSpawnSlot(transform.parent);
            }

            if (TryGetComponent(out MonsterStat stat))
            {
                QuestManager.NotifyMonsterKilled(stat.Id);

                string mapName = "Unknown";
                foreach (var m in Managers.Data.Map.Values) { mapName = m.mapName; break; }

                string weaponName = Managers.Game.CurrentWeapon.IsNull() == false ?
                    Managers.Game.CurrentWeapon.itemName : "???";

                string statusText = BuildKillStatusText(_lastDamageInfo, weaponName);
                string factionLabel = GetFactionLabel(stat.MonsterType);

                RaidStats.AddKill(mapName, stat.Name, statusText, factionLabel, weaponName);

                // 스캐브 카르마 회복: 플레이어가 직접 처치한 경우만 (다른 좀비의 폭발 등으로 죽은 건 제외)
                if (_lastAttacker != null
                    && _lastAttacker.GetComponentInParent<Scripts.Controller.Player.PlayerController>() != null)
                {
                    Managers.Game.RegisterKillKarma(stat.MonsterType);
                }

                if (stat.DropExp > 0)
                {
                    Managers.Game.Exp += stat.DropExp;
                    RaidStats.AddExp(stat.DropExp);
                }

                if (stat.DropGold > 0)
                {
                    // 3개 통화 중 하나를 균등 확률로 골라 즉시 지급 (오브젝트 드롭 없음)
                    // DropGold는 Credit 기준 가치이므로, 선택된 통화로 환산해 가치가 같게 지급
                    Define.Currency currency = DropCurrencies[Random.Range(0, DropCurrencies.Length)];
                    int amount = CurrencyExchange.ConvertFromRub(stat.DropGold, currency);

                    Managers.Game.AddCurrency(currency, amount);
                    RaidStats.AddGold(stat.DropGold);
                }
            }

            if (wasFusing)
            {
                deadController.ExplodeOnDeath();
                return;
            }

            // 좀비: 사망 클립이 있으면 그 자세를, 없으면 직접 눕힌 자세를 바닥에 맞춰 고정 (어떤 경우에도 바닥에 눕는다)
            if (_isZombie)
            {
                StartCoroutine(SettleCorpse());
                RegisterCorpseAndEvictIfNeeded();
                return;
            }

            RegisterCorpseAndEvictIfNeeded();
        }

        // 시체 콜라이더를 끄면 상호작용 레이캐스트(확인/시체)도 맞지 않게 된다.
        // 그래서 콜라이더는 살려 두고, 플레이어의 CharacterController와의 물리 충돌만 무시한다.
        void IgnorePlayerBodyCollision()
        {
            GameObject player = Managers.Game.GetPlayer();
            if (player == null) return;

            CharacterController controller = player.GetComponent<CharacterController>();
            if (controller == null || controller.enabled == false) return;

            foreach (Collider col in GetComponentsInChildren<Collider>())
            {
                if (col == null || col.isTrigger) continue;
                Physics.IgnoreCollision(controller, col, true);
            }
        }


        // 사망 클립(Zombie@Death01_A)은 몸을 스스로 눕히므로, 끝난 자세를 그대로 두고 바닥에 맞춘다.
        // 예전에는 클립과 별개로 루트를 +90° 더 눕혀서, 클립이 눕힌 몸이 다시 세워지며 공중에 떴다.
        // 사망 클립이 재생되지 않거나(전이 누락) 여전히 서 있으면 루트를 직접 눕힌다.
        IEnumerator SettleCorpse()
        {
            bool clipPlayed = false;
            float elapsed = 0f;

            while (elapsed < _deathClipTimeoutSec)
            {
                float progress = 0f;
                bool isPlaying = _deathAnim != null && _deathAnim.TryGetDeathClipProgress(out progress);

                if (isPlaying)
                {
                    clipPlayed = true;
                    if (progress >= 1f) break;
                }
                else if (clipPlayed || elapsed >= _deathClipDetectGraceSec)
                {
                    break;
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            FreezeAnimators();
            yield return null; // 멈춘 최종 포즈가 반영되도록 한 프레임 대기

            if (!clipPlayed || IsStillUpright())
                yield return LieDownProcedurally();

            SnapToGround();
        }

        void FreezeAnimators()
        {
            foreach (Animator anim in GetComponentsInChildren<Animator>())
                anim.enabled = false;
        }

        // 서 있는 자세에서 루트를 앞으로 90° 눕힌다. 높이는 이후 SnapToGround가 맞춘다.
        IEnumerator LieDownProcedurally()
        {
            Quaternion from = transform.rotation;
            Quaternion to = from * Quaternion.Euler(90f, 0f, 0f);

            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / Mathf.Max(_fallDurationSec, 0.01f);
                transform.rotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)));
                yield return null;
            }
        }

        bool IsStillUpright()
        {
            return TryMeasureVerticalRange(out float lowestY, out float highestY)
                   && highestY - lowestY > UprightHeightM;
        }

        // 메시의 가장 낮은 점이 바닥에 닿도록 루트를 위/아래로 옮긴다.
        void SnapToGround()
        {
            if (!TryMeasureVerticalRange(out float lowestY, out _)) return;
            if (!TryFindGroundY(out float groundY)) return;

            float lift = Mathf.Clamp(groundY - lowestY + GroundClearanceM, -MaxGroundSnapM, MaxGroundSnapM);
            transform.position += Vector3.up * lift;
        }

        // 현재 포즈 기준 스킨 메시 정점의 월드 Y 최저/최고. (Renderer.bounds는 리깅 기준 고정 영역이라 포즈를 반영하지 않는다)
        // 몬스터 스케일이 (1,1,1)임을 전제로 한다.
        bool TryMeasureVerticalRange(out float lowestY, out float highestY)
        {
            lowestY = float.MaxValue;
            highestY = float.MinValue;

            if (s_bakedMesh == null) s_bakedMesh = new Mesh();

            foreach (SkinnedMeshRenderer smr in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!smr.enabled || smr.sharedMesh == null) continue;

                smr.BakeMesh(s_bakedMesh);
                s_bakedMesh.GetVertices(s_vertexBuffer);

                Matrix4x4 toWorld = smr.transform.localToWorldMatrix;
                for (int i = 0; i < s_vertexBuffer.Count; i++)
                {
                    float y = toWorld.MultiplyPoint3x4(s_vertexBuffer[i]).y;
                    if (y < lowestY) lowestY = y;
                    if (y > highestY) highestY = y;
                }
            }

            return lowestY <= highestY;
        }

        // 루트 위쪽에서 아래로 쏴서 가장 가까운 바닥을 찾는다. 자기 자신/플레이어/아이템/다른 몬스터는 무시.
        bool TryFindGroundY(out float groundY)
        {
            groundY = 0f;

            Vector3 origin = transform.position + Vector3.up * GroundRayStartHeightM;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, s_groundHits, GroundRayLengthM,
                                                GroundProbeMask, QueryTriggerInteraction.Ignore);

            float nearest = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = s_groundHits[i];
                if (hit.collider.transform.IsChildOf(transform)) continue;
                if (hit.collider.GetComponentInParent<CharacterController>() != null) continue;
                if (hit.distance >= nearest) continue;

                nearest = hit.distance;
                groundY = hit.point.y;
                found = true;
            }

            return found;
        }

        // 시체 등록 + 초과 시 가장 오래된 시체 정리.
        void RegisterCorpseAndEvictIfNeeded()
        {
            s_activeCorpses.Add(this);

            while (s_activeCorpses.Count > MaxCorpseCount)
            {
                MonsterHealth oldest = s_activeCorpses[0];
                s_activeCorpses.RemoveAt(0);

                if (oldest != null && oldest != this)
                {
                    Destroy(oldest.gameObject);
                }
            }
        }

        // 헤드샷이면 "헤드샷 (무기, 거리)", 아니면 "사살 (무기, 부위, 거리)".
        string BuildKillStatusText(DamageInfo info, string weaponName)
        {
            string distanceText = $"{info.distance:F1}m";

            if (info.hitPart == Define.BodyPart.Head)
            {
                return Loc.Format("헤드샷 ({0}, {1})", weaponName, distanceText);
            }

            return Loc.Format("사살 ({0}, {1}, {2})", weaponName, GetBodyPartLabel(info.hitPart), distanceText);
        }

        /// <summary>
        /// 킬로그 표기용 부위 이름 
        /// </summary>
        /// <param name="part"></param>
        /// <returns></returns>
        string GetBodyPartLabel(Define.BodyPart part) => part switch
        {
            Define.BodyPart.Head => Loc.Get("머리"),
            Define.BodyPart.Thorax => Loc.Get("흉부"),
            Define.BodyPart.Stomach => Loc.Get("복부"),
            Define.BodyPart.LeftArm => Loc.Get("왼쪽팔"),
            Define.BodyPart.RightArm => Loc.Get("오른쪽팔"),
            Define.BodyPart.LeftLeg => Loc.Get("왼쪽다리"),
            Define.BodyPart.RightLeg => Loc.Get("오른쪽다리"),
            _ => Loc.Get("몸통"),
        };

        /// <summary>
        /// 킬로그용 팩션  
        /// </summary>
        /// <param name="type"></param>
        string GetFactionLabel(Define.MonsterType type) => type switch
        {
            Define.MonsterType.CommonInfected => "ZOMBIE",
            Define.MonsterType.Exploder => "EXPLODER",
            _ => "???",
        };


        /// 드롭 아이템을 처음 확인할 때 한 번만 굴린다.
        /// MonsterStat.DropItemId가 가리키는 DropItem 시트 테이블 결과를 리스트로 만든다.
        void GenerateLootIfNeeded()
        {
            if (_isLootGenerated) return;
            _isLootGenerated = true;
            _lootItems = new List<ItemData>();

            if (!TryGetComponent(out MonsterStat stat))
            {
                Debug.LogWarning($"[MonsterLoot] {name}: MonsterStat 컴포넌트가 없어 드롭을 굴리지 못했습니다.");
                return;
            }

            // 시체가 비는 원인 진단: DropItemId가 0이거나 DropItem 시트에 해당 테이블이 없으면 여기서 바로 보인다.
            if (!Managers.Data.TryGetDropTable(stat.DropItemId, out _))
                Debug.LogWarning($"[MonsterLoot] {name}: DropItem 시트에 테이블 {stat.DropItemId}가 없습니다. " +
                                 "(MonsterData의 DropItemNumber 열 / DropItem 시트의 DropTableId 확인)");

            foreach (var drop in Managers.Data.RollDrop(stat.DropItemId))
            {
                ItemData item = Managers.Data.CallItem(drop.itemId);

                if (item.IsNull() == true)
                {
                    Debug.LogWarning($"[MonsterLoot] 드롭 아이템 {drop.itemId}가 아이템 테이블에 없어 건너뜁니다.");
                    continue;
                }

                item.itemCount = drop.count;
                _lootItems.Add(item);
            }
        }

        public void Interact(GameObject interactor)
        {
            if (!_isDead) return;

            GenerateLootIfNeeded();

            var invenPopup = Managers.UI.ShowPopupUI<UI_InvenPopup>();
            if (invenPopup == null) return;

            string corpseName = Loc.Get("시체");

            var single = new LootContainer(corpseName, _searchDuration, _lootItems);
            invenPopup.OpenLoot(corpseName, null, new List<LootContainer> { single }, isCorpse: false);
            Managers.Game.IsInteract = true;
        }
    }
}