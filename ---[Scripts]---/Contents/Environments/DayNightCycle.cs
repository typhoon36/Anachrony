using UnityEngine;

/*
 * File : DayNightCycle.cs
 * Desc : 
 * - 레이드 맵(야외) 씬에 배치하는 순수 조명용 밤낮 사이클. 날씨(비/안개 등)는 범위 밖 - 이 스크립트는 오직
 *   "시간에 따라 해가 뜨고 진다"만 담당한다.
 * - 이전 세션 메모에 "골격만 만듦, 실제 조명 반영 코드는 없음"으로 남아있던 것을 이번에 실제 구현으로 채움.
 *   기존 코드베이스에 조명/RenderSettings를 건드리는 곳이 전혀 없어서 완전 신규 작성.
 *  - MissionManager/RaidStats(레이드 경과 시간)와는 의도적으로 분리했다: 레이드 제한시간과 엮으면
 *   레이드 시간이 바뀔 때마다 낮/밤 길이도 같이 흔들리게 되어 튜닝이 어려워짐.
 *   대신 이 스크립트 자체의 timeSpeed(실제 시간 대비 배율)로 독립 운용한다.
 * - 기본값 1배속 = 실제 시간과 같은 속도. 주간/야간 레이드 모두 시작 시각부터 똑같이 흐르므로
 *   20분 레이드면 게임 내 시각도 20분만 지난다 (야간 레이드가 도중에 밝아지지 않음).
 *
 * 사용법(에디터 작업):
 *   1) 레이드 맵 씬에 빈 오브젝트(예: "DayNightCycle") 생성 후 이 스크립트 부착.
 *   2) 기존 Directional Light를 sunLight 필드에 드래그.
 *   3) startHour24로 레이드 시작 시각(예: 9 = 오전 9시) 지정, timeSpeed로 시간 흐름 배율 지정(1 = 실제 시간).
 */
public class DayNightCycle : MonoBehaviour
{
    [Header("필수 참조")]
    [SerializeField] Light sunLight;

    [Header("시간 설정")]
    [Tooltip("레이드 시작 시각(0~24, 소수점 가능). 예: 9 = 오전 9시.")]
    [SerializeField, Range(0f, 24f)] float startHour24 = 9f;

    [Tooltip("게임 내 시간이 실제 시간 대비 흐르는 배율. 1 = 실제 시간과 같은 속도(기본), 0 = 정지, 60 = 1분에 게임 1시간.")]
    [SerializeField, Min(0f)] float timeSpeed = 1f;


    [Header("광량/색온도 커브 (X: 0~24시, Y: 0~1)")]
    [Tooltip("시간대별 직사광 세기 배율. 기본 커브가 없으면 코드에서 사인 곡선으로 자동 생성.")]
    [SerializeField] AnimationCurve intensityCurve;
    [SerializeField] Gradient sunColorGradient;

    [Header("최대 광량 / 앰비언트")]
    [SerializeField] float maxSunIntensity = 1.2f;
    [SerializeField, Range(0f, 1f)] float minAmbientIntensity = 0.05f; // 자정 최소 환경광(완전 암전 방지)
    [SerializeField, Range(0f, 1f)] float maxAmbientIntensity = 1f;    // 정오 환경광

    [Header("하늘/안개/반사 (밤에 어두워지게)")]
    [Tooltip("켜면 밤에 Skybox 노출·안개 색·반사 세기도 함께 낮춘다. (태양 세기만으로는 하늘이 계속 밝게 보임)")]
    [SerializeField] bool dimSkyAndFog = true;
    [SerializeField, Range(0f, 1f)] float minSkyExposure = 0.03f;   // 한밤 Skybox 노출 배율
    [SerializeField, Range(0f, 1f)] float minFogBrightness = 0.04f; // 한밤 안개 밝기 배율
    [SerializeField, Range(0f, 1f)] float minReflection = 0.05f;    // 한밤 환경 반사 세기

    public float CurrentHour24 { get; private set; }

    bool _envCaptured;
    bool _hourOverridden;   // SetHour()가 Awake()보다 먼저 불려도 선택한 시각이 startHour24로 덮이지 않게 한다.
    Material _skyInstance;
    float _baseSkyExposure = 1f;
    bool _hasExposure;
    Color _baseFogColor;
    float _baseReflection = 1f;

    // 씬 시작 시 값(낮 기준)을 한 번만 저장한다. 스카이박스는 에셋을 건드리지 않도록 런타임 복제본을 쓴다.
    void CaptureEnvironment()
    {
        if (_envCaptured) return;
        _envCaptured = true;

        _baseFogColor = RenderSettings.fogColor;
        _baseReflection = RenderSettings.reflectionIntensity;

        if (RenderSettings.skybox != null)
        {
            _skyInstance = new Material(RenderSettings.skybox);
            RenderSettings.skybox = _skyInstance;
            _hasExposure = _skyInstance.HasProperty("_Exposure");
            if (_hasExposure) _baseSkyExposure = _skyInstance.GetFloat("_Exposure");
        }
    }

    // 씬에 저장된 커브/그라디언트가 Unity 기본값(0~1, 흰색 2키)이면 0~24시 기준이 아니라서
    // 22시에도 값이 1(=낮)로 평가된다. 이런 값은 무시하고 기본 곡선으로 교체한다.
    void EnsureCurves()
    {
        bool curveInvalid = intensityCurve == null || intensityCurve.length < 3
                            || intensityCurve[intensityCurve.length - 1].time < 12f;
        if (curveInvalid) intensityCurve = BuildDefaultIntensityCurve();

        bool gradientInvalid = sunColorGradient == null || sunColorGradient.colorKeys.Length < 3;
        if (gradientInvalid) sunColorGradient = BuildDefaultColorGradient();
    }

    void OnDestroy()
    {
        if (_skyInstance != null) Destroy(_skyInstance);
    }

    // GameScene에서 맵 선택 화면(UI_MapSelectScene)이 정한 시각(Managers.Game.RaidHour)을
    // 반영할 때 호출. Awake() 이후(=startHour24로 이미 초기화된 뒤)에 덮어쓰는 용도라 별도 메서드로 분리.
    public void SetHour(float hour24)
    {
        // GameScene 실행 순서상 이 스크립트의 Awake()보다 먼저 불릴 수도 있어서 여기서도 보장한다.
        EnsureCurves();
        CaptureEnvironment();

        _hourOverridden = true;
        CurrentHour24 = Mathf.Repeat(hour24, 24f);
        Apply();
    }

    void Awake()
    {
        if (!_hourOverridden) CurrentHour24 = Mathf.Repeat(startHour24, 24f);

        EnsureCurves();
        CaptureEnvironment();
    }

    void Update()
    {
        if (sunLight == null) return;

        // 실시간 deltaTime -> 게임 내 시간(시) 증가량. timeSpeed 1이면 실제 1시간(3600초)에 게임 1시간이 흐른다.
        float hoursPerSecond = timeSpeed / 3600f;
        CurrentHour24 = Mathf.Repeat(CurrentHour24 + Time.deltaTime * hoursPerSecond, 24f);

        Apply();
    }

    void Apply()
    {
        if (sunLight == null) return;

        float t01 = CurrentHour24 / 24f; // 0~1 정규화

        // 태양 회전
        float sunAngle = (CurrentHour24 - 6f) / 24f * 360f;
        sunLight.transform.rotation = Quaternion.Euler(sunAngle, 170f, 0f);

        float intensity01 = Mathf.Clamp01(intensityCurve.Evaluate(CurrentHour24));
        sunLight.intensity = intensity01 * maxSunIntensity;
        sunLight.color = sunColorGradient.Evaluate(t01);

        // 방향광이 지평선 아래로 내려가면(밤) 실제 그림자/조도도 0에 가깝게
        // intensity01이 이미 반영하지만 완전히 꺼두면 밤에 아예 안 보이므로 최소 앰비언트를 유지한다.
        float ambient = Mathf.Lerp(minAmbientIntensity, maxAmbientIntensity, intensity01);
        RenderSettings.ambientIntensity = ambient;

        if (!dimSkyAndFog) return;

        // 하늘/안개/반사도 같은 비율로 어둡게
        if (_hasExposure && _skyInstance != null)
            _skyInstance.SetFloat("_Exposure", _baseSkyExposure * Mathf.Lerp(minSkyExposure, 1f, intensity01));

        float fogK = Mathf.Lerp(minFogBrightness, 1f, intensity01);
        RenderSettings.fogColor = new Color(_baseFogColor.r * fogK, _baseFogColor.g * fogK, _baseFogColor.b * fogK, _baseFogColor.a);

        RenderSettings.reflectionIntensity = _baseReflection * Mathf.Lerp(minReflection, 1f, intensity01);
    }

    // 기본 광량 커브: 06시부터 서서히 밝아져 12시 최대, 18시부터 서서히 어두워져 24시~06시는 0.
    // (에디터에서 AnimationCurve를 직접 조정하면 이 기본값은 무시되고 그 커브를 그대로 씀)
    static AnimationCurve BuildDefaultIntensityCurve()
    {
        AnimationCurve curve = new AnimationCurve();
        curve.AddKey(0f, 0f);
        curve.AddKey(5f, 0f);
        curve.AddKey(7f, 0.6f);
        curve.AddKey(12f, 1f);
        curve.AddKey(17f, 0.6f);
        curve.AddKey(19f, 0f);
        curve.AddKey(24f, 0f);
        for (int i = 0; i < curve.length; i++)
            AnimationUtilitySmooth(curve, i);
        return curve;
    }

    // AnimationUtility.SetKeyLeftTangentMode 등은 UnityEditor 전용이라 런타임 빌드에 못 씀 -
    // 대신 각 키의 tangent를 0으로 둬서(Linear에 가까운) 무난한 형태로만 맞춘다.
    static void AnimationUtilitySmooth(AnimationCurve curve, int index)
    {
        Keyframe key = curve[index];
        key.inTangent = 0f;
        key.outTangent = 0f;
        curve.MoveKey(index, key);
    }

    // 기본 색상 그라디언트: 새벽(05시)~일출(07시)~정오(12시)~일몰(18시)~초야(20시)
    static Gradient BuildDefaultColorGradient()
    {
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.25f, 0.28f, 0.45f), 0.20f),   // 새벽(약 05시)
                new GradientColorKey(new Color(1.0f, 0.85f, 0.65f), 0.30f),    // 일출(약 07시)
                new GradientColorKey(Color.white, 0.5f),                       // 정오
                new GradientColorKey(new Color(1.0f, 0.6f, 0.35f), 0.75f),     // 일몰(약 18시)
                new GradientColorKey(new Color(0.15f, 0.18f, 0.35f), 0.85f),   // 초야
            },
            new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
        );
        return gradient;
    }
}