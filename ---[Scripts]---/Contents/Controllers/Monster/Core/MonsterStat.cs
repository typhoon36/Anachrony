using UnityEngine;

namespace Scripts.Contents.Controllers.Monster
{
    /*
     * 몬스터의 기본 정보와 전투용 능력치를 관리합니다.
     * 
     * 시트 값 적용이 MonsterController/MonsterHealth의 Awake보다 먼저 끝나도록 DefaultExecutionOrder 사용
     */
    [DefaultExecutionOrder(-100)]
    public class MonsterStat : MonoBehaviour
    {
        [SerializeField] protected int _id;

        [SerializeField] protected string _name = "";

        [SerializeField] protected int _maxHp;

        [SerializeField] protected int _dropExp;

        [SerializeField] protected int _dropGold;

        [SerializeField] protected int _dropItemId;

        [SerializeField] protected float _moveSpeed = 1.0f;


        [SerializeField] protected Define.MonsterType _monsterType = Define.MonsterType.CommonInfected;

        [SerializeField] protected int _attackDamage;

        [Header("AI Tuning (타입별 차등)")]
        [SerializeField] protected float _attackInterval = 1.2f;


        [SerializeField] protected float _viewDistance = 15f;

        [SerializeField] protected float _viewAngle = 100f;

        [SerializeField] protected float _eyeHeight = 1.6f;

        #region Stat Propety
        /// <summary>
        /// 몬스터 ID입니다.
        /// </summary>
        public int Id
        {
            get { return _id; }
        }

        /// <summary>
        /// 몬스터 이름입니다.
        /// </summary>
        public string Name
        {
            get { return string.IsNullOrEmpty(_name) ? "Unknown" : _name; }
        }

        /// <summary>
        /// 마스터 데이터의 원본 이름입니다.
        /// </summary>
        public string RawName
        {
            get { return _name; }
        }

        /// <summary>
        /// 몬스터 최대 체력입니다.
        /// </summary>
        public int MaxHp
        {
            get { return _maxHp; }
        }

        /// <summary>
        /// 몬스터 드롭 경험치입니다.
        /// </summary>
        public int DropExp
        {
            get { return _dropExp; }
        }

        /// <summary>
        /// 몬스터 드롭 골드입니다.
        /// </summary>
        public int DropGold
        {
            get { return _dropGold; }
        }

        /// <summary>
        /// 몬스터 드롭 테이블 ID입니다.
        /// </summary>
        public int DropItemId
        {
            get { return _dropItemId; }
        }

        /// <summary>
        /// 몬스터 이동 속도입니다.
        /// </summary>
        public float MoveSpeed
        {
            get { return _moveSpeed; }
        }

        /// <summary>
        /// 몬스터 타입입니다.
        /// </summary>
        public Define.MonsterType MonsterType
        {
            get { return _monsterType; }
        }

        /// <summary>
        /// 몬스터 진영입니다.
        /// </summary>
        public Define.Faction Faction
        {
            get { return FactionUtil.ToFaction(_monsterType); }
        }

        /// <summary>
        /// 몬스터 공격력입니다.
        /// </summary>
        public int AttackDamage
        {
            get { return _attackDamage; }
        }

        /// <summary>
        /// 공격 간격입니다.
        /// </summary>
        public float AttackInterval
        {
            get { return _attackInterval; }
        }

        /// <summary>
        /// 시야 거리입니다.
        /// </summary>
        public float ViewDistance
        {
            get { return _viewDistance; }
        }

        /// <summary>
        /// 시야 각도입니다.
        /// </summary>
        public float ViewAngle
        {
            get { return _viewAngle; }
        }

        /// <summary>
        /// 눈높이입니다.
        /// </summary>
        public float EyeHeight
        {
            get { return _eyeHeight; }
        }
        #endregion

        void Awake()
        {
            // 프리팹의 _id가 0이면 시트(MonsterData)를 하나도 못 찾아 이름/드롭이 전부 비게 된다.
            // 인스펙터를 빠뜨려도 동작하도록 프리팹 이름 끝 숫자(Monster_1 -> 1)로 보정한다.
            if (_id <= 0)
            {
                var m = System.Text.RegularExpressions.Regex.Match(name, @"(\d+)(?:\s*\(Clone\))?\s*$");
                if (m.Success && int.TryParse(m.Groups[1].Value, out int parsed) && parsed > 0)
                {
                    _id = parsed;
                    Debug.LogWarning($"[MonsterStat] {name}: 프리팹 _id가 0이라 이름에서 {_id}로 보정했습니다. 프리팹의 Id를 직접 지정하세요.");
                }
            }

            MonsterDataAccessor accessor = Managers.Data.MonsterData;

            MonsterStat masterStat = null;

            if (accessor.TryGetMonster(_id, out GameObject template))
            {
                masterStat = template.GetComponent<MonsterStat>();
            }

            if (masterStat != null)
            {
                CopyFromMaster(masterStat);
            }

            ResolveBaseStats(accessor);

            NameInfo(accessor);
        }

        /// <summary>
        /// 몬스터 프리팹의 기본 능력치를 복사합니다.
        /// </summary>
        /// <param name="masterStat">
        /// 복사할 마스터 몬스터 데이터입니다.
        /// </param>
        void CopyFromMaster(MonsterStat masterStat)
        {
            _name = masterStat.RawName;

            _maxHp = masterStat.MaxHp;

            _dropExp = masterStat.DropExp;

            _dropGold = masterStat.DropGold;

            _dropItemId = masterStat.DropItemId;

            _moveSpeed = masterStat.MoveSpeed;

            _monsterType = masterStat.MonsterType;

            _attackDamage = masterStat.AttackDamage;

            _attackInterval = masterStat.AttackInterval;

            _viewDistance = masterStat.ViewDistance;

            _viewAngle = masterStat.ViewAngle;

            _eyeHeight = masterStat.EyeHeight;
        }

        /// <summary>
        /// 시트의 몬스터 기본 정보를 적용합니다.
        /// </summary>
        /// <param name="accessor">
        /// 몬스터 데이터 조회 객체입니다.
        /// </param>
        void ResolveBaseStats(MonsterDataAccessor accessor)
        {
            if (accessor.TryGetName(_id, out string sheetName))
            {
                _name = sheetName;
            }

            if (accessor.TryGetFactionType(_id, out Define.MonsterType sheetType))
            {
                _monsterType = sheetType;
            }

            if (accessor.TryGetMaxHp(_id, out int sheetMaxHp))
            {
                _maxHp = sheetMaxHp;
            }

            if (accessor.TryGetAttack(_id, out int sheetAttack))
            {
                _attackDamage = sheetAttack;
            }

            if (accessor.TryGetSpeed(_id, out float sheetSpeed))
            {
                _moveSpeed = sheetSpeed;
            }

            if (accessor.TryGetDropExp(_id, out int sheetDropExp))
            {
                _dropExp = sheetDropExp;
            }

            if (accessor.TryGetDropGold(_id, out int sheetDropGold))
            {
                _dropGold = sheetDropGold;
            }

            if (accessor.TryGetDropItemId(_id, out int sheetDropItemId))
            {
                _dropItemId = sheetDropItemId;
            }
        }

        /// <summary>
        /// 몬스터 이름 풀에서 이름을 선택합니다.
        /// </summary>
        /// <param name="accessor">
        /// 몬스터 데이터 조회 객체입니다.
        /// </param>
        void NameInfo(MonsterDataAccessor accessor)
        {
            if (string.IsNullOrEmpty(_name) == false)
            {
                return;
            }

            if (accessor.TryGetNamePool(_id, out string[] sheetPool) == false)
            {
                return;
            }

            _name = RaidStats.PickUnusedName(sheetPool);
        }
    }
}