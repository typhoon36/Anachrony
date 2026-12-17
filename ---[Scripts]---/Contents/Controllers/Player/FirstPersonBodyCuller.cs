using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/*
 * File : FirstPersonBodyCuller.cs
 * Desc : 1인칭에서 팔이 겹쳐 보이다가 사라지는 문제 해결용. Player 프리팹 루트에 붙인다.
 *   1) 모든 SkinnedMeshRenderer의 updateWhenOffscreen을 켠다.
 *      (KINEMATION 샘플 프리팹이 전부 켜 둔 설정. 바운딩 박스가 pelvis 기준의 작은 고정값이라
 *       IK로 앞으로 뻗은 팔이 박스 밖으로 나가면 프러스텀 컬링으로 통째로 사라진다.)
 *   2) 팔(장갑/소매)만 1인칭 카메라에 보이게 하고, 몸통/다리/머리/방어구는 그림자만 드리운다.
 *      (카메라 바로 아래의 몸통 안쪽 면, 겹친 의상 메시가 팔과 겹쳐 보이는 것을 막는다.)
 */
[DefaultExecutionOrder(100)]
public class FirstPersonBodyCuller : MonoBehaviour
{
    [Tooltip("1인칭에서 그대로 보일 SkinnedMeshRenderer 이름 일부 (대소문자 무시)")]
    [SerializeField] string[] _visibleNameContains = { "Glove", "Shirt" };

    [Tooltip("true면 위 이름이 아닌 몸/의상/방어구를 그림자만 남기고 숨긴다. 방어구 소매까지 보이게 하려면 끈다.")]
    [SerializeField] bool _hideRestOfBody = true;

    [Tooltip("장비 장착으로 새로 켜진 메시도 처리하기 위한 점검 주기(초)")]
    [SerializeField] float _refreshInterval = 0.5f;

    readonly List<SkinnedMeshRenderer> _renderers = new List<SkinnedMeshRenderer>();
    float _next;

    void Awake()
    {
        GetComponentsInChildren(true, _renderers);
        Apply();
    }

    void Update()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + _refreshInterval;
        Apply();
    }

    void Apply()
    {
        foreach (SkinnedMeshRenderer smr in _renderers)
        {
            if (smr == null) continue;

            smr.updateWhenOffscreen = true;

            if (!_hideRestOfBody || IsWeaponPart(smr.transform)) continue;

            bool keep = IsVisibleName(smr.name);
            ShadowCastingMode wanted = keep ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            if (smr.shadowCastingMode != wanted) smr.shadowCastingMode = wanted;
        }
    }

    bool IsVisibleName(string n)
    {
        foreach (string key in _visibleNameContains)
        {
            if (!string.IsNullOrEmpty(key) && n.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    // 총기/부착물은 weapon_*, ik_hand_* 본 아래에 붙으므로 건드리지 않는다.
    static bool IsWeaponPart(Transform t)
    {
        for (; t != null; t = t.parent)
        {
            if (t.name.StartsWith("weapon_") || t.name.StartsWith("ik_hand")) return true;
        }
        return false;
    }
}