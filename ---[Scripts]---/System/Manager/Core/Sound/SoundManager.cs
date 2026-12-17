using System.Collections.Generic;
using UnityEngine;

public class SoundManager
{
    AudioSource[] _audioSources = new AudioSource[(int)Define.Sound.MaxCount];
    Dictionary<string, AudioClip> _audioClips = new Dictionary<string, AudioClip>();
    float _bgmVolume = 1f; // 설정(음악 음량) 값. Init() 이전에 들어와도 보관했다가 재생 때 적용한다.

    // 사망 연출 중인가. true인 동안은 월드 소리(효과음/3D 소리)를 새로 재생하지 않는다.
    bool _isDeathAudio;
    AudioSource _deathSource;   // 사망 BGM 전용 소스

    // 사망 BGM (Resources/Sounds/ 기준). 한 번만 재생하려면 false, 반복하려면 true.
    const string DeathBgmPath = "BGM/BGM2";
    const bool DeathBgmLoop = false;


    public void Init()
    {
        GameObject root = GameObject.Find("@Sound");
        if (root == null)
        {
            root = new GameObject { name = "@Sound" };
            Object.DontDestroyOnLoad(root);
        }

        // 플레이어 카메라(AudioListener)가 없는 씬(레이드 결과/치료 화면 등)에서도 BGM이 들리게 하는 예비 리스너
        if (root.GetComponent<AudioListenerFallback>() == null)
            root.AddComponent<AudioListenerFallback>();

        string[] soundNames = System.Enum.GetNames(typeof(Define.Sound));
        for (int i = 0; i < soundNames.Length - 1; i++)
        {
            Transform child = root.transform.Find(soundNames[i]);
            GameObject go = child != null ? child.gameObject : new GameObject { name = soundNames[i] };
            go.transform.SetParent(root.transform);

            AudioSource src = go.GetComponent<AudioSource>();
            if (src == null) src = go.AddComponent<AudioSource>(); // ?? 는 유니티 null 체크를 우회하므로 사용 금지
            _audioSources[i] = src;
            _audioSources[i].playOnAwake = false;
        }

        _audioSources[(int)Define.Sound.Bgm].loop = true;

        // 사망 연출(AudioListener.pause) 중에도 BGM과 UI 소리는 계속 들려야 한다.
        // ignoreListenerPause는 코드로만 설정할 수 있고 직렬화되지 않아서 Init마다 설정한다.
        _audioSources[(int)Define.Sound.Bgm].ignoreListenerPause = true;
        _audioSources[(int)Define.Sound.UI].ignoreListenerPause = true;
    }

    public void Clear()
    {
        ResetDeathAudio();

        foreach (AudioSource audioSource in _audioSources)
        {
            if (audioSource == null) continue;
            audioSource.clip = null;
            audioSource.Stop();
        }
        _audioClips.Clear();
    }

    public void Play(string path, Define.Sound type = Define.Sound.Effect, float pitch = 1.0f)
    {
        AudioClip audioClip = GetOrAddAudioClip(path, type);
        Play(audioClip, type, pitch);
    }

    public void Play(AudioClip audioClip, Define.Sound type = Define.Sound.Effect, float pitch = 1.0f)
    {
        if (audioClip == null) return;

        // 사망 연출 중에는 효과음을 내지 않는다. (UI/BGM 채널은 허용)
        if (_isDeathAudio && type == Define.Sound.Effect) return;

        if (type == Define.Sound.Bgm)
        {
            AudioSource audioSource = _audioSources[(int)Define.Sound.Bgm];
            if (audioSource.isPlaying)
                audioSource.Stop();

            audioSource.pitch = pitch;
            audioSource.clip = audioClip;
            audioSource.Play();
        }
        else if (type == Define.Sound.UI)
        {
            // 이전 소리를 끊고 하나만 재생
            AudioSource audioSource = _audioSources[(int)Define.Sound.UI];
            audioSource.Stop();
            audioSource.pitch = pitch;
            audioSource.clip = audioClip;
            audioSource.Play();
        }
        else
        {
            // 뇌진탕(헬멧 도탄) 상태면 이명으로 소리가 먹먹해지는 느낌을 내기 위해 효과음(Effect) 볼륨만 줄인다. 
            float volumeScale = Managers.Game != null ? Managers.Game.Health.ConcussionHearingMultiplier : 1f;

            AudioSource audioSource = _audioSources[(int)Define.Sound.Effect];
            audioSource.pitch = pitch;
            audioSource.PlayOneShot(audioClip, volumeScale);
        }
    }

    // BGM 재생. 같은 곡이 이미 재생 중이면 다시 시작하지 않는다.
    // (@Sound는 DontDestroyOnLoad라서 씬이 바뀌어도 곡이 끊기지 않고 이어진다)
    public void PlayBgm(string path, bool loop = true)
    {
        AudioSource src = _audioSources[(int)Define.Sound.Bgm];
        if (src == null) return;

        AudioClip clip = GetOrAddAudioClip(path, Define.Sound.Bgm);
        if (clip == null) return;

        // 압축 오디오는 처음 재생 때 디코딩이 늦어질 수 있어 미리 로드를 요청한다.
        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();

        src.volume = _bgmVolume;
        if (src.isPlaying && src.clip == clip) return;

        src.Stop();
        src.clip = clip;
        src.loop = loop;
        src.Play();
    }

    /// <summary>
    /// 플레이어 사망 연출: 발소리/몬스터/총소리/피격음 같은 월드 소리를 모두 멈추고 사망 BGM만 재생한다.
    /// AudioListener.pause는 재생 중인 모든 AudioSource를 멈추고, 그 뒤의 재생 요청도 멈춘 상태로 시작하게 한다.
    /// BGM/UI 채널은 Init()에서 ignoreListenerPause를 켜 두었으므로 계속 재생된다.
    /// 씬이 바뀌면 BaseScene이 ResetDeathAudio()로 되돌린다.
    /// </summary>
    public void PlayDeathBgm()
    {
        if (_isDeathAudio)
        {
            Debug.LogWarning("[DeathBgm] 이미 사망 연출 중(_isDeathAudio=true)이라 재생을 건너뜀 - 이전 사망 후 ResetDeathAudio()가 호출되지 않았을 수 있음");
            return;
        }
        _isDeathAudio = true;

        // 공용 Effect 채널(@Sound)은 씬이 바뀌어도 남으므로 재생 중이던 소리를 비운다.
        AudioSource effect = _audioSources[(int)Define.Sound.Effect];
        if (effect != null) effect.Stop();

        AudioListener.pause = true;

        // BGM/UI 채널이 일시정지 대상에서 빠지도록 매번 다시 확실히 설정한다. (Init 이후 다른 곳에서 바뀌어도 안전)
        AudioSource bgm = _audioSources[(int)Define.Sound.Bgm];
        if (bgm != null)
        {
            bgm.ignoreListenerPause = true;
            bgm.enabled = true;
            bgm.mute = false;
            bgm.spatialBlend = 0f;
        }

        AudioSource ui = _audioSources[(int)Define.Sound.UI];
        if (ui != null) ui.ignoreListenerPause = true;

        // 일반 BGM 채널은 씬 BGM 로직(BaseScene, StopBgm 등)과 상태를 공유해서 사망 BGM이 묻힐 수 있다.
        // 사망 BGM은 전용 AudioSource(2D, 리스너 일시정지 무시)로 따로 재생한다.
        if (bgm != null) { bgm.Stop(); bgm.clip = null; }

        AudioClip clip = GetOrAddAudioClip(DeathBgmPath, Define.Sound.Bgm);
        if (clip == null)
        {
            Debug.LogWarning($"[DeathBgm] 클립을 불러오지 못함: {DeathBgmPath}");
            return;
        }

        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();

        if (_deathSource == null)
        {
            GameObject go = new GameObject("@DeathBgm");
            Object.DontDestroyOnLoad(go);
            _deathSource = go.AddComponent<AudioSource>();
            _deathSource.playOnAwake = false;
            _deathSource.spatialBlend = 0f;
            _deathSource.priority = 0;
            _deathSource.ignoreListenerPause = true;
        }

        _deathSource.Stop();
        _deathSource.clip = clip;
        _deathSource.loop = DeathBgmLoop;
        _deathSource.volume = _bgmVolume;
        _deathSource.Play();

        Debug.Log($"[DeathBgm] clip={clip.name} len={clip.length:0.0}s playing={_deathSource.isPlaying} vol={_deathSource.volume} " +
                  $"listeners={Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Length} listenerVol={AudioListener.volume} paused={AudioListener.pause}");
    }

    /// <summary>사망 연출을 해제한다. 새 씬이 시작될 때 호출한다. (사망 연출 중이 아니면 아무것도 하지 않음)</summary>
    public void ResetDeathAudio()
    {
        if (_isDeathAudio == false) return;

        _isDeathAudio = false;
        AudioListener.pause = false;
        if (_deathSource != null) { _deathSource.Stop(); _deathSource.clip = null; }
    }

    public void StopBgm()
    {
        AudioSource src = _audioSources[(int)Define.Sound.Bgm];
        if (src == null) return;

        src.Stop();
        src.clip = null;
    }

    // 0~1. SettingService.ApplyVolume()에서 호출 (음악 음량 슬라이더).
    public void SetBgmVolume(float volume01)
    {
        _bgmVolume = Mathf.Clamp01(volume01);

        AudioSource src = _audioSources[(int)Define.Sound.Bgm];
        if (src != null) src.volume = _bgmVolume;
    }

    // 3D 소스(몬스터 등)에서 재생. 소스의 pitch/3D 설정은 건드리지 않는다.
    public void PlayAt(AudioSource source, string path)
    {
        if (source == null || _isDeathAudio) return;
        AudioClip clip = GetOrAddAudioClip(path);
        if (clip == null) return;

        float volumeScale = Managers.Game != null ? Managers.Game.Health.ConcussionHearingMultiplier : 1f;
        source.PlayOneShot(clip, volumeScale);
    }

    // 오브젝트가 사라지는 경우(폭발 등)를 위한 월드 좌표 재생
    public void PlayAtPoint(string path, Vector3 position, float volume = 1f)
    {
        if (_isDeathAudio) return;

        AudioClip clip = GetOrAddAudioClip(path);
        if (clip == null) return;

        float volumeScale = Managers.Game != null ? Managers.Game.Health.ConcussionHearingMultiplier : 1f;
        AudioSource.PlayClipAtPoint(clip, position, volume * volumeScale);
    }

    AudioClip GetOrAddAudioClip(string path, Define.Sound type = Define.Sound.Effect)
    {
        if (path.Contains("Sounds/") == false)
            path = $"Sounds/{path}";

        AudioClip audioClip = null;

        if (type == Define.Sound.Bgm)
        {
            audioClip = Managers.Resource.Load<AudioClip>(path);
        }
        else
        {
            if (_audioClips.TryGetValue(path, out audioClip) == false)
            {
                audioClip = Managers.Resource.Load<AudioClip>(path);
                if (audioClip != null)
                    _audioClips.Add(path, audioClip);
            }
        }

        if (audioClip == null)
            Debug.Log($"AudioClip Missing ! {path}");

        return audioClip;
    }
}