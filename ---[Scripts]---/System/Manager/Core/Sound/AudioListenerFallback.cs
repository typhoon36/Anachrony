using UnityEngine;

/*
 * File : AudioListenerFallback.cs
 * Desc : 씬의 AudioListener를 "정확히 1개"로 유지하는 관리자 (@Sound 오브젝트에 붙는다).
 *        - 활성 리스너가 여러 개면(플레이어 FPCamera + 씬 Main Camera + CharacterCustom 카메라 등)
 *          우선순위가 높은 1개만 남기고 나머지를 끈다. ("There are 2 audio listeners" 경고 방지)
 *        - 활성 리스너가 하나도 없으면(플레이어 파괴 후 결과/사망 화면) 자신의 예비 리스너를 켠다.
 *        우선순위: 이름에 "FPCamera"가 들어간 리스너 > 그 외 첫 번째 활성 리스너.
 */
[DisallowMultipleComponent]
public class AudioListenerFallback : MonoBehaviour
{
    AudioListener _fallback;
    float _nextCheck;
    const float CheckInterval = 0.1f;

    void Awake()
    {
        _fallback = GetComponent<AudioListener>();
        if (_fallback == null) _fallback = gameObject.AddComponent<AudioListener>();
        _fallback.enabled = false;
    }

    void Update()
    {
        if (Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + CheckInterval;

        AudioListener keep = null;

        foreach (AudioListener l in FindObjectsByType<AudioListener>())
        {
            if (l == _fallback || !l.enabled) continue;

            if (keep == null) { keep = l; continue; }

            // 우선순위 비교: FPCamera 쪽을 남긴다.
            bool lIsFp = l.name.Contains("FPCamera");
            bool keepIsFp = keep.name.Contains("FPCamera");

            AudioListener loser = (lIsFp && !keepIsFp) ? keep : l;
            if (loser == keep) keep = l;

            loser.enabled = false;
        }

        bool needFallback = keep == null;
        if (_fallback.enabled != needFallback) _fallback.enabled = needFallback;
    }
}