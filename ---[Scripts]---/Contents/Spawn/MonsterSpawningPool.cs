using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/*
 * File :   MonsterSpawningPool.cs
 * Desc :   몬스터 생성
 */
public class MonsterSpawningPool : MonoBehaviour
{
    public GameObject _spawnMonsterNumber;

    [SerializeField] Vector3 _spawnPos;              // 스폰 위치

    [SerializeField] float _spawnRadius = 5f;      // 스폰 최대 거리

    [SerializeField] float _spawnDelayMin = 0.2f;
    [SerializeField] float _spawnDelayMax = 1.0f;

    [SerializeField] int _monsterCount = 0;      // 현재 몬스터 수

    [SerializeField] int _keepMonsterCount = 0;  // 최대 몬스터 수

    // NavMesh 상에서 유효한 스폰 위치를 찾기 위한 최대 시도 횟수.
    [SerializeField] int _maxAttempts = 20;

    int _oldCount = 0;      // 임시 변수 (에러 방지)

    [Header("Scene View (에디터 전용 표시)")]
    [SerializeField] bool _drawSpawnGizmo = true;
    [SerializeField] Color _gizmoColor = new Color(1f, 0.35f, 0.1f, 1f);

    // 몬스터가 죽은 뒤 이 시간(초)이 지나야 슬롯이 비워져 다시 스폰된다. 0이면 즉시 리필.
    [SerializeField] float _refillDelaySec = 0f;

    // 최대 몬스터 지정
    public void SetKeepMonsterCount(int count) => this._keepMonsterCount = count;

    void Start()
    {
        Managers.Game.OnSpawnEvent -= AddMonsterCount;
        Managers.Game.OnSpawnEvent += AddMonsterCount;
    }

    void Update()
    {
        // 최대 몬스터 수 만큼 생성
        while ((_oldCount + _monsterCount) < _keepMonsterCount)
            StartCoroutine(ReserveSpawn(_spawnDelayMin, _spawnDelayMax));
    }

    void OnDestroy()
    {
        // 씬 전환/스포너 파괴 시 이벤트 구독 해제. 
        if (Managers.Game.IsNull() == false) Managers.Game.OnSpawnEvent -= AddMonsterCount;
    }

    /// 몬스터 수 증가/감소.
    public void AddMonsterCount(Transform parent, int value)
    {
        // 스포너 부모 체크
        if (transform != parent) return;

        // 감소(사망)는 리필 지연 후 반영한다.
        if (value < 0 && _refillDelaySec > 0f)
        {
            StartCoroutine(CoDelayedCountChange(value, _refillDelaySec));
            return;
        }

        this._monsterCount += value;
    }
    IEnumerator CoDelayedCountChange(int value, float delaySec)
    {
        yield return new WaitForSeconds(delaySec);
        this._monsterCount += value;
    }

    /// 몬스터 스폰 설정
    IEnumerator ReserveSpawn(float delayMin, float delayMax)
    {
        _oldCount++;

        yield return new WaitForSeconds(Random.Range(delayMin, delayMax));

        // 몬스터 생성
        GameObject prefab = PickMonsterPrefab();
        if (prefab == null)
        {
            Debug.LogWarning($"[SpawningPool] {name} : 스폰할 몬스터 프리팹이 지정되지 않았습니다.");
            _oldCount--;
            yield break;
        }

        GameObject obj = Managers.Game.Spawn(Define.WorldObject.Monster, prefab, transform);
        NavMeshAgent nav = obj.GetOrAddComponent<NavMeshAgent>();

        Vector3 randPos = _spawnPos;
        bool foundValidPos = false;

        // 시도마다 새로 할당하지 않고 재사용
        NavMeshPath path = new NavMeshPath();

        // 소환 가능한 위치를 찾을 때까지 루프 (기존 while(true) -> 시도 횟수 제한으로 변경)
        for (int attempt = 0; attempt < _maxAttempts; attempt++)
        {
            Vector3 randDir = Random.insideUnitSphere * _spawnRadius;
            randDir.y = 0;
            Vector3 candidate = _spawnPos + randDir;

            if (nav.CalculatePath(candidate, path) && path.status == NavMeshPathStatus.PathComplete)
            {
                randPos = candidate;
                foundValidPos = true;
                break;
            }
        }

        // 시도 횟수를 다 채우도록 유효한 위치를 못 찾은 경우, 원래 스폰 기준점(_spawnPos)으로
        // 폴백한다. 프리즈보다는 다소 부자연스러운 위치에 스폰되는 편이 낫다.
        if (!foundValidPos)
            Debug.LogWarning
                ($"[SpawningPool] {name} : {_maxAttempts}회 시도했지만 유효한 NavMesh 위치를 찾지 못해 _spawnPos로 폴백합니다.");

        obj.transform.position = randPos;

        // 위치 설정
        nav.nextPosition = randPos;

        // 순찰 앵커(spawnPos) 기록.
        if (obj.TryGetComponent(out Scripts.Contents.Controllers.Monster.MonsterController controller))
            controller.spawnPos = randPos;

        // while의 에러 예방 목적인 변수이므로 코루틴이 끝날땐 --를 해준다.
        _oldCount--;
    }

    // ---- 씬 뷰 표시 ----
    // 스폰 범위: _spawnPos(월드 좌표)를 중심으로 반지름 _spawnRadius인 XZ 평면 원 안에서 위치를 뽑는다.
    // (ReserveSpawn이 randDir.y = 0으로 높이를 없애므로 구가 아니라 원판이다)
    // 주의: 중심은 이 오브젝트의 transform이 아니라 _spawnPos 값이다.
    void OnDrawGizmos()
    {
        if (!_drawSpawnGizmo) return;

        Gizmos.color = _gizmoColor;
        DrawCircleXZ(_spawnPos, _spawnRadius, 64);

#if UNITY_EDITOR
        // 스폰 면적: 반투명 원판 (선택 시 더 진하게) + 반지름/최대 수 라벨
        bool selected = UnityEditor.Selection.Contains(gameObject);
        Color fill = _gizmoColor; fill.a = selected ? 0.22f : 0.07f;
        UnityEditor.Handles.color = fill;
        UnityEditor.Handles.DrawSolidDisc(_spawnPos, Vector3.up, _spawnRadius);
        UnityEditor.Handles.Label(_spawnPos + Vector3.up * 0.6f, $"{name}\n반경 {_spawnRadius:0.#}m / 최대 {_keepMonsterCount}마리");
#endif

        // 중심점 십자 표시
        float cross = Mathf.Max(0.25f, _spawnRadius * 0.05f);
        Gizmos.DrawLine(_spawnPos + Vector3.left * cross, _spawnPos + Vector3.right * cross);
        Gizmos.DrawLine(_spawnPos + Vector3.back * cross, _spawnPos + Vector3.forward * cross);

        // 풀 오브젝트와 _spawnPos가 떨어져 있으면 점선 대신 얇은 선으로 연결해서 어긋남을 바로 알 수 있게 한다.
        Color link = _gizmoColor; link.a = 0.35f;
        Gizmos.color = link;
        Gizmos.DrawLine(transform.position, _spawnPos);
    }

    static void DrawCircleXZ(Vector3 center, float radius, int segments)
    {
        if (radius <= 0f) return;

        Vector3 prev = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            Vector3 next = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }

    // 스폰에 사용할 프리팹.
    GameObject PickMonsterPrefab()
    {
        return _spawnMonsterNumber;
    }

    // ---- 봇 스폰 밀도 조절 ----
    // 레이드 경과 시간에 따라 목표 동시 생존 몬스터 수(_keepMonsterCount)를 startCount에서
    // endCount까지 durationSec에 걸쳐 단계적으로 올린다. 
    // 호출 예: spawningPool.RampDensityOverTime(startCount: 2, endCount: 8, durationSec: 300f, stepIntervalSec: 30f);
    public void RampDensityOverTime(int startCount, int endCount, float durationSec, float stepIntervalSec = 30f)
    {
        StopCoroutine(nameof(DensityRampCoroutine));
        StartCoroutine(nameof(DensityRampCoroutine), new Vector4(startCount, endCount, durationSec, stepIntervalSec));
    }

    /// <summary>
    /// 몬스터 수를 단계적으로 증가
    /// </summary>
    IEnumerator DensityRampCoroutine(Vector4 args)
    {
        int startCount = (int)args.x;
        int endCount = (int)args.y;
        float durationSec = args.z;
        float stepIntervalSec = Mathf.Max(1f, args.w);

        SetKeepMonsterCount(startCount);

        float elapsed = 0f;
        while (elapsed < durationSec)
        {
            yield return new WaitForSeconds(stepIntervalSec);
            elapsed += stepIntervalSec;

            float t = Mathf.Clamp01(elapsed / durationSec);
            int nextCount = Mathf.RoundToInt(Mathf.Lerp(startCount, endCount, t));
            SetKeepMonsterCount(nextCount);
        }

        SetKeepMonsterCount(endCount);
    }
}