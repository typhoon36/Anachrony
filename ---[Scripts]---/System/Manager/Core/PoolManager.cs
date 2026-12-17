using System.Collections;
using System.Collections.Generic;
using UnityEngine;



public class PoolManager
{
    class Pool
    {
        public GameObject Original { get; set; }
        public Transform Root { get; set; }

        Stack<Poolable> _poolStack = new Stack<Poolable>();

        // Pool 초기 설정
        public void Init(GameObject original, int count = 5)
        {
            Original = original;
            // Pool을 담을 Root Object 
            Root = new GameObject().transform;
            Root.name = $"{original.name}_Root";

            // count 만큼 pool Object 생성 후 Stack에 push
            for (int i = 0; i < count; i++)
                Push(Create());
        }

        Poolable Create()
        {
            // Original 복제
            GameObject go = Object.Instantiate<GameObject>(Original);
            go.name = Original.name;

            // Poolable 컴포넌트 생성
            Poolable poolable = go.GetOrAddComponent<Poolable>();

            // UI는 재사용 시 원본 레이아웃으로 되돌릴 수 있게 프리팹 상태를 저장해 둔다.
            poolable.CaptureRectSnapshot();

            return poolable;
        }

        // UI(RectTransform)인지 여부. UI는 SetParent의 worldPositionStays를 false로 써야 한다.
        // (true면 월드 기준 위치/스케일을 유지하려고 크기·스케일·앵커 값이 바뀌어 레이아웃이 틀어진다)
        static bool IsUi(Transform target) => target is RectTransform;

        public void PushCreate(int count = 5)
        {
            for (int i = 0; i < count; i++)
                Push(Create());
        }

        // 객체 생성 메소드
        public void Push(Poolable poolable)
        {
            if (poolable.IsNull() == true)
                return;

            // IPoolable을 구현한 컴포넌트가 있으면 반납 시점에 스스로 정리(코루틴 중지,
            // 이벤트 구독 해제, 타겟/타이머 초기화 등)하도록 위임한다.
            foreach (var p in poolable.GetComponents<IPoolable>())
                p.OnReturnToPool();

            poolable.transform.SetParent(Root, IsUi(poolable.transform) == false);
            poolable.gameObject.SetActive(false);
            poolable.IsUsing = false;

            _poolStack.Push(poolable);
        }

        // 객체 반환 메소드
        public Poolable Pop(Transform parent = null)
        {
            Poolable poolable = null;

            // 파괴된 항목은 건너뛴다. (유니티 == 연산자로 파괴 여부 확인)
            while (_poolStack.Count > 0)
            {
                Poolable candidate = _poolStack.Pop();
                if (candidate != null)
                {
                    poolable = candidate;
                    break;
                }
            }

            if (poolable == null)
                poolable = Create();

            poolable.gameObject.SetActive(true);

            // DontDestroyOnLoad 해제 용도 (SceneManager 객체를 이용).
            if (parent.IsNull())
            {
                var scene = Managers.Scene.CurrentScene;
                parent = scene != null ? scene.transform : null;
            }

            // UI는 worldPositionStays=false (3D 오브젝트는 기존처럼 월드 위치 유지)
            poolable.transform.SetParent(parent, IsUi(poolable.transform) == false);

            // 이전 사용에서 남은 앵커/크기/위치/스케일 잔여값을 프리팹 원본으로 복원 (부모에 붙인 뒤에 해야 한다)
            poolable.RestoreRectSnapshot();

            poolable.IsUsing = true;

            // IPoolable을 구현한 컴포넌트가 있으면 재사용 시점의 상태 리셋을 위임한다.
            foreach (var p in poolable.GetComponents<IPoolable>())
                p.OnSpawnFromPool();

            return poolable;
        }
    }

    // pool 객체 저장
    Dictionary<string, Pool> _pool = new Dictionary<string, Pool>();
    // 오브젝트 생성 경로
    Transform _root;

    public void Init()
    {
        // Pool Object를 담을 부모 객체(_root) 경로 설정
        if (_root == null)
        {
            _root = new GameObject { name = "@Pool_Root" }.transform;
            Object.DontDestroyOnLoad(_root);
        }
    }

    // 새로운 pool 생성 후 저장
    public void CreatePool(GameObject original, int count = 5)
    {
        // 이미 풀에 존재하면 생성 취소
        if (_pool.ContainsKey(original.name) == true)
            return;

        AddCreatePool(original, count);
    }

    public void AddCreatePool(GameObject original, int count = 5)
    {
        if (_pool.ContainsKey(original.name) == true)
        {
            _pool[original.name].PushCreate(count);
            return;
        }

        Pool pool = new Pool();

        // Pool 생성
        pool.Init(original, count);


        // _root(@Pool_Root)를 부모 객체로 설정
        pool.Root.SetParent(_root);

        _pool.Add(original.name, pool);
    }

    // 기존 pool 저장 메소드
    public void Push(Poolable poolable)
    {
        string name = poolable.gameObject.name;

        if (_pool.ContainsKey(name) == false)
        {
            GameObject.Destroy(poolable.gameObject);
            return;
        }

        _pool[name].Push(poolable);
    }

    // pool 반환 메소드
    public Poolable Pop(GameObject original, Transform parent = null)
    {
        // 이전 세션/씬에서 원본 또는 루트가 파괴된 풀은 버리고 다시 만든다.
        if (_pool.TryGetValue(original.name, out Pool existing) &&
            (existing.Original == null || existing.Root == null))
        {
            _pool.Remove(original.name);
        }

        // Poolable 컴포넌트가 붙은 객체인데 저장된 Key가 없을 경우 생성
        if (_pool.ContainsKey(original.name) == false)
            CreatePool(original);

        return _pool[original.name].Pop(parent);
    }

    // pool 객체 읽기 메소드
    public GameObject GetOriginal(string name)
    {
        if (_pool.ContainsKey(name) == false)
            return null;

        return _pool[name].Original;
    }


    public void Clear()
    {

        foreach (Transform child in _root)
            GameObject.Destroy(child.gameObject);

        _pool.Clear();
    }
}