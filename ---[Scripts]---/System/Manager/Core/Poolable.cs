using UnityEngine;


/*
 * File : Poolable.cs
 * Desc : 풀링 대상 표시 + UI 프리팹의 RectTransform 원본값 보관.
 *        UI는 풀에서 꺼낼 때마다 이전 사용에서 남은 앵커/크기/위치/스케일(잔여값)을 원본값으로 되돌려야
 *        레이드 이후 재사용된 상점/퀘스트 슬롯의 레이아웃이 틀어지지 않는다.
 */
public class Poolable : MonoBehaviour
{
    public bool IsUsing;

    struct RectSnapshot
    {
        public Vector2 AnchorMin;
        public Vector2 AnchorMax;
        public Vector2 Pivot;
        public Vector2 SizeDelta;
        public Vector3 AnchoredPosition3D;
        public Quaternion LocalRotation;
        public Vector3 LocalScale;
    }

    RectSnapshot _snapshot;
    bool _hasSnapshot;

    /// <summary>
    /// 프리팹에서 막 만들어진 상태의 RectTransform 값을 저장한다. (풀이 Create 직후 한 번만 호출)
    /// 루트 Canvas(팝업/씬 UI)의 RectTransform은 Canvas가 직접 제어하므로 저장하지 않는다.
    /// </summary>
    public void CaptureRectSnapshot()
    {
        if (_hasSnapshot) return;
        if (transform is not RectTransform rect) return;

        Canvas canvas = GetComponent<Canvas>();
        if (canvas != null && canvas.isRootCanvas) return;

        _snapshot = new RectSnapshot
        {
            AnchorMin = rect.anchorMin,
            AnchorMax = rect.anchorMax,
            Pivot = rect.pivot,
            SizeDelta = rect.sizeDelta,
            AnchoredPosition3D = rect.anchoredPosition3D,
            LocalRotation = rect.localRotation,
            LocalScale = rect.localScale,
        };
        _hasSnapshot = true;
    }

    /// <summary>
    /// 저장해 둔 원본값으로 되돌린다. 새 부모에 붙인 "뒤"에 호출해야 부모 기준 값이 정확하다.
    /// 앵커 → 피벗 → 크기/위치 순서로 넣는다. (앵커/피벗을 바꾸면 Unity가 크기/위치를 같이 보정하기 때문)
    /// </summary>
    public void RestoreRectSnapshot()
    {
        if (!_hasSnapshot) return;
        if (transform is not RectTransform rect) return;

        rect.anchorMin = _snapshot.AnchorMin;
        rect.anchorMax = _snapshot.AnchorMax;
        rect.pivot = _snapshot.Pivot;
        rect.sizeDelta = _snapshot.SizeDelta;
        rect.anchoredPosition3D = _snapshot.AnchoredPosition3D;
        rect.localRotation = _snapshot.LocalRotation;
        rect.localScale = _snapshot.LocalScale;
    }
}

// 풀에서 꺼내지거나(재사용) 반납될 때 내부 상태를 리셋하기 위한 훅.
public interface IPoolable
{
    void OnSpawnFromPool();
    void OnReturnToPool();
}