using System.Collections.Generic;
using UnityEngine;

/*
 * File : WorldContainerSpawner.cs
 * Desc : 레이드 시작 시 맵에 상자(WorldContainer)를 랜덤 배치한다.
 *        - 월드에 아이템을 직접 뿌리는 방식 대신, 시체처럼 열어서 파밍하는 상자를 쓴다.
 *        - 상자는 시체와 달리 제거되지 않는다. (한 번 연 뒤에도 남은 아이템이 유지됨)
 *        - 스폰 포인트: _spawnPoints에 지정하거나, 비워두면 이 오브젝트의 자식 Transform 전체를 사용한다.
 *        - 포인트 수보다 _spawnCount가 크면 포인트 수만큼만 생성한다. (한 포인트에 1개)
 */
public class WorldContainerSpawner : MonoBehaviour
{
    [Header("Spawn")]
    [Tooltip("상자 프리팹. 비워두면 임시 상자(큐브)를 만든다. 프리팹에 WorldContainer가 없으면 자동으로 붙는다.")]
    [SerializeField] GameObject _containerPrefab;
    [Tooltip("비어 있으면 이 오브젝트의 자식 Transform 전체를 스폰 포인트로 쓴다.")]
    [SerializeField] Transform[] _spawnPoints;
    [SerializeField, Min(0)] int _spawnCount = 10;

    [Header("Loot (DropItem 시트의 DropTableId)")]
    [SerializeField] int[] _dropTableIds = { 1, 2 };
    [Tooltip("_dropTableIds와 같은 순서의 가중치. 비어 있으면 모두 동일 확률.")]
    [SerializeField] float[] _tableWeights = { 3f, 1f };
    [SerializeField] string _containerName = "상자";

    [Header("Placeholder (프리팹 없을 때)")]
    [SerializeField] Vector3 _placeholderSize = new Vector3(0.9f, 0.5f, 0.5f);
    [SerializeField] Color _placeholderColor = new Color(0.45f, 0.32f, 0.18f);

    readonly List<GameObject> _spawned = new List<GameObject>();

    void Start() => SpawnAll();

    void OnDestroy()
    {
        foreach (GameObject go in _spawned)
            if (go != null) Destroy(go);
        _spawned.Clear();
    }

    void SpawnAll()
    {
        List<Transform> points = CollectPoints();
        Shuffle(points);

        int count = Mathf.Min(_spawnCount, points.Count);
        for (int i = 0; i < count; i++)
            SpawnOne(points[i]);
    }

    List<Transform> CollectPoints()
    {
        var points = new List<Transform>();

        if (_spawnPoints != null && _spawnPoints.Length > 0)
        {
            foreach (Transform t in _spawnPoints)
                if (t != null) points.Add(t);
        }
        else
        {
            foreach (Transform child in transform)
                points.Add(child);
        }

        return points;
    }

    void SpawnOne(Transform point)
    {
        Vector3 pos = SnapToGround(point.position);
        GameObject go;

        if (_containerPrefab != null)
        {
            go = Instantiate(_containerPrefab, pos, point.rotation);
        }
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.SetPositionAndRotation(pos + Vector3.up * (_placeholderSize.y * 0.5f), point.rotation);
            go.transform.localScale = _placeholderSize;

            if (go.TryGetComponent(out Renderer rend))
                rend.material.color = _placeholderColor;
        }

        go.name = $"WorldContainer_{_spawned.Count}";

        // 상호작용 레이캐스트가 맞도록 콜라이더 보장
        if (go.GetComponentInChildren<Collider>() == null)
            go.AddComponent<BoxCollider>();

        WorldContainer container = go.GetComponent<WorldContainer>();
        if (container == null) container = go.AddComponent<WorldContainer>();

        container.Setup(_containerName, PickDropTable());
        _spawned.Add(go);
    }

    static Vector3 SnapToGround(Vector3 pos)
    {
        // 위에서 아래로 쏴서 바닥에 맞춘다. 못 찾으면 포인트 위치 그대로.
        if (Physics.Raycast(pos + Vector3.up * 1f, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;
        return pos;
    }

    int PickDropTable()
    {
        if (_dropTableIds == null || _dropTableIds.Length == 0) return 1;

        bool useWeights = _tableWeights != null && _tableWeights.Length == _dropTableIds.Length;
        if (!useWeights) return _dropTableIds[Random.Range(0, _dropTableIds.Length)];

        float total = 0f;
        foreach (float w in _tableWeights) total += Mathf.Max(0f, w);
        if (total <= 0f) return _dropTableIds[0];

        float roll = Random.value * total;
        for (int i = 0; i < _dropTableIds.Length; i++)
        {
            roll -= Mathf.Max(0f, _tableWeights[i]);
            if (roll <= 0f) return _dropTableIds[i];
        }
        return _dropTableIds[_dropTableIds.Length - 1];
    }

    static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}