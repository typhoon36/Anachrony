using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/*
 * 설정 팝업 — 그래픽 / 음향 / 조작 3개 탭.
 */
public class UI_SettingPopup : UI_Popup
{
    enum Gameobjects
    {
        // 탭 패널
        GamePanel,
        GraphicPanel,
        SoundPanel,
        ControlPanel,

        // 조작 패널 내부
        KeybindListContent,

        // 게임 패널 내부 (UI_NicknameField 프리팹 인스턴스)
        NicknameField,
    }
    // 토글 (Bind<Toggle>)
    enum Toggles
    {
        FullscreenToggle,   // 그래픽 패널
        InvertYToggle,      // 조작 패널
    }

    // 드롭다운 (Bind<TMP_Dropdown>)
    enum Dropdowns
    {
        ResolutionDropdown, // 그래픽 패널
        LanguageDropdown,   // 게임 패널
        ShowQuickSlotDropdown, // 게임 패널 (항상 보이기 / 숨기기)
        ShowStaminaDropdown,
        ShowHealthDropdown,
    }

    enum Buttons
    {
        ExitButton,
        GameTabButton,
        GraphicTabButton,
        SoundTabButton,
        ControlTabButton,
        SaveButton,
        RevertButton,
        ResetKeybindsButton,
        ChangeNicknameButton, // 게임 패널
    }

    enum Sliders
    {
        MasterVolumeSlider,
        UIVolumeSlider,
        MusicVolumeSlider,
        MouseSensitivitySlider,
    }

    enum Texts
    {
        MasterVolumeText,
        UIVolumeText,
        MusicVolumeText,
        MouseSensitivityText,
    }

    enum Tab { Game, Graphic, Sound, Control }

    Tab _currentTab = Tab.Game;

    Dictionary<Gameobjects, GameObject> _cache = new Dictionary<Gameobjects, GameObject>();

    TMP_Dropdown _resolutionDropdown;
    Toggle _fullscreenToggle;
    TMP_Dropdown _qualityDropdown;

    // 게임 탭
    TMP_Dropdown _languageDropdown;
    TMP_Dropdown _showQuickSlotDropdown;
    TMP_Dropdown _showStaminaDropdown;
    TMP_Dropdown _showHealthDropdown;
    Scripts.UI.SubItem.UI_NicknameField _nicknameField;

    Slider _masterVolumeSlider;
    TextMeshProUGUI _masterVolumeText;
    Slider _uiVolumeSlider;
    TextMeshProUGUI _uiVolumeText;
    Slider _musicVolumeSlider;
    TextMeshProUGUI _musicVolumeText;

    Slider _mouseSensitivitySlider;
    TextMeshProUGUI _mouseSensitivityText;
    Toggle _invertYToggle;

    SettingService _setting => Managers.Game.Setting;
    KeyBindingService _keyBinding => Managers.Game.KeyBinding;
    readonly List<Scripts.UI.SubItem.UI_KeyBindRow> _keyBindRows
        = new List<Scripts.UI.SubItem.UI_KeyBindRow>();

    public override bool Init()
    {
        if (base.Init() == false) return false;

        BindObject(typeof(Gameobjects));
        BindButton(typeof(Buttons));
        Bind<Slider>(typeof(Sliders));

        Bind<Toggle>(typeof(Toggles));
        Bind<TMP_Dropdown>(typeof(Dropdowns));
        BindText(typeof(Texts));

        CacheObjects();
        BindComponents();
        BindButtons();
        BuildResolutionOptions();
        BuildQualityOptions();
        BuildLanguageOptions();
        BuildVisibilityOptions();
        BuildKeyBindRows();

        RefreshAllFromService();
        _nicknameField?.SetNickname(Managers.Game.Name);
        SetTab(Tab.Game);

        return true;
    }

    void CacheObjects()
    {
        foreach (Gameobjects key in System.Enum.GetValues(typeof(Gameobjects)))
            _cache[key] = GetObject((int)key);
    }

    GameObject Obj(Gameobjects key) =>
        _cache.TryGetValue(key, out var go) ? go : null;

    void BindComponents()
    {
        _resolutionDropdown = Get<TMP_Dropdown>((int)Dropdowns.ResolutionDropdown);
        _fullscreenToggle = Get<Toggle>((int)Toggles.FullscreenToggle);

        _masterVolumeSlider = Get<Slider>((int)Sliders.MasterVolumeSlider);
        _masterVolumeText = GetText((int)Texts.MasterVolumeText);
        _uiVolumeSlider = Get<Slider>((int)Sliders.UIVolumeSlider);
        _uiVolumeText = GetText((int)Texts.UIVolumeText);
        _musicVolumeSlider = Get<Slider>((int)Sliders.MusicVolumeSlider);
        _musicVolumeText = GetText((int)Texts.MusicVolumeText);

        _mouseSensitivitySlider = Get<Slider>((int)Sliders.MouseSensitivitySlider);
        _mouseSensitivityText = GetText((int)Texts.MouseSensitivityText);
        _invertYToggle = Get<Toggle>((int)Toggles.InvertYToggle);

        _languageDropdown = Get<TMP_Dropdown>((int)Dropdowns.LanguageDropdown);
        _showQuickSlotDropdown = Get<TMP_Dropdown>((int)Dropdowns.ShowQuickSlotDropdown);
        _showStaminaDropdown = Get<TMP_Dropdown>((int)Dropdowns.ShowStaminaDropdown);
        _showHealthDropdown = Get<TMP_Dropdown>((int)Dropdowns.ShowHealthDropdown);
        _nicknameField = Obj(Gameobjects.NicknameField)?.GetComponent<Scripts.UI.SubItem.UI_NicknameField>();

        ConfigureVolumeSlider(_masterVolumeSlider);
        ConfigureVolumeSlider(_uiVolumeSlider);
        ConfigureVolumeSlider(_musicVolumeSlider);
        ConfigureMouseSensitivitySlider();

        _masterVolumeSlider?.onValueChanged.AddListener(OnMasterVolumeChanged);
        _uiVolumeSlider?.onValueChanged.AddListener(OnUIVolumeChanged);
        _musicVolumeSlider?.onValueChanged.AddListener(OnMusicVolumeChanged);
        _mouseSensitivitySlider?.onValueChanged.AddListener(OnMouseSensitivityChanged);
        _invertYToggle?.onValueChanged.AddListener(OnInvertYChanged);
        _fullscreenToggle?.onValueChanged.AddListener(OnFullscreenChanged);
        _resolutionDropdown?.onValueChanged.AddListener(OnResolutionChanged);
        _qualityDropdown?.onValueChanged.AddListener(OnQualityChanged);

        _languageDropdown?.onValueChanged.AddListener(OnLanguageChanged);
        _showQuickSlotDropdown?.onValueChanged.AddListener(OnShowQuickSlotChanged);
        _showStaminaDropdown?.onValueChanged.AddListener(OnShowStaminaChanged);
        _showHealthDropdown?.onValueChanged.AddListener(OnShowHealthChanged);
    }

    /// <summary>
    /// 음량 슬라이더를 0~100 정수 범위로 설정한다.
    /// </summary>
    static void ConfigureVolumeSlider(Slider slider)
    {
        if (slider == null) return;

        slider.minValue = 0;
        slider.maxValue = 100;
        slider.wholeNumbers = true;
    }

    /// <summary>
    /// 마우스 감도 슬라이더의 허용 범위를 설정한다.
    /// </summary>
    void ConfigureMouseSensitivitySlider()
    {
        if (_mouseSensitivitySlider == null) return;

        _mouseSensitivitySlider.minValue = 0.05f;
        _mouseSensitivitySlider.maxValue = 2f;
    }

    void BindButtons()
    {
        GetButton((int)Buttons.ExitButton)?.gameObject.BindEvent(_ => Managers.UI.ClosePopupUI(this));
        GetButton((int)Buttons.GameTabButton)?.gameObject.BindEvent(_ => SetTab(Tab.Game));
        GetButton((int)Buttons.GraphicTabButton)?.gameObject.BindEvent(_ => SetTab(Tab.Graphic));
        GetButton((int)Buttons.SoundTabButton)?.gameObject.BindEvent(_ => SetTab(Tab.Sound));
        GetButton((int)Buttons.ControlTabButton)?.gameObject.BindEvent(_ => SetTab(Tab.Control));

        GetButton((int)Buttons.ChangeNicknameButton)?.gameObject.BindEvent(_ => OnClickChangeNickname());
        GetButton((int)Buttons.SaveButton)?.gameObject.BindEvent(_ => OnClickSave());
        GetButton((int)Buttons.RevertButton)?.gameObject.BindEvent(_ => OnClickRevert());
        GetButton((int)Buttons.ResetKeybindsButton)?.gameObject.BindEvent(_ => OnClickResetKeybinds());
    }

    void BuildKeyBindRows()
    {
        Transform content = Obj(Gameobjects.KeybindListContent)?.transform;
        if (content.IsNull())
        {
            Debug.LogWarning("[UI_SettingPopup] KeybindListContent를 찾지 못했습니다. 프리팹의 오브젝트 이름을 확인하세요.");
            return;
        }

        // 플레이어가 없는 씬(스태시/타이틀)에서도 목록이 만들어지도록 필요하면 여기서 초기화한다.
        // 실패하면 이유는 EnsureReady()가 경고 로그로 남긴다.
        if (_keyBinding.EnsureReady() == false) return;

        foreach (var action in _keyBinding.GetAllActions())
        {
            if (action.expectedControlType == "Vector2") continue;

            var row = Managers.UI.MakeSubItem<Scripts.UI.SubItem.UI_KeyBindRow>(content);
            row.SetInfo(action, bindingIndex: 0, _keyBinding);
            _keyBindRows.Add(row);
        }
    }

    void OnClickResetKeybinds()
    {
        _keyBinding.ResetAllToDefault();

        // 개별 행 텍스트를 하나씩 갱신하는 대신, 목록을 지우고 다시 생성해서
        // "현재 바인딩 상태"를 항상 InputActionAsset에서 새로 읽어오도록 한다(불일치 방지).
        foreach (var row in _keyBindRows)
        {
            Destroy(row.gameObject);
        }

        _keyBindRows.Clear();
        BuildKeyBindRows();

        Managers.UI.MakeSubItem<UI_Guide>()
            .SetInfo("조작 설정을 기본값으로 되돌렸습니다.", Color.yellow);
    }

    void BuildResolutionOptions()
    {
        if (_resolutionDropdown.IsNull()) return;

        var resolutions = _setting.AvailableResolutions;
        if (resolutions == null || resolutions.Length == 0) return;

        List<string> options = new List<string>();
        foreach (var resolution in resolutions)
        {
            options.Add($"{resolution.width} x {resolution.height}");
        }

        _resolutionDropdown.ClearOptions();
        _resolutionDropdown.AddOptions(options);
        DropdownUtil.FitTemplate(_resolutionDropdown);
    }
    void BuildLanguageOptions()
    {
        if (_languageDropdown.IsNull()) return;

        _languageDropdown.ClearOptions();
        _languageDropdown.AddOptions(new List<string> { "한국어", "English" });
        DropdownUtil.FitTemplate(_languageDropdown);
    }

    // 표시 여부 드롭다운 옵션: 0 = 항상 보이기, 1 = 숨기기
    const int VisibilityShow = 0;
    const int VisibilityHide = 1;

    void BuildVisibilityOptions()
    {
        SetVisibilityOptions(_showQuickSlotDropdown, _setting.ShowQuickSlot);
        SetVisibilityOptions(_showStaminaDropdown, _setting.ShowStamina);
        SetVisibilityOptions(_showHealthDropdown, _setting.ShowHealth);
    }

    // 옵션 글자는 현재 언어로 만든다. ClearOptions가 선택값을 0으로 되돌리므로 현재 설정값을 다시 넣는다.
    static void SetVisibilityOptions(TMP_Dropdown dropdown, bool visible)
    {
        if (dropdown == null) return;

        dropdown.ClearOptions();
        dropdown.AddOptions(new List<string> { Loc.Get("항상 보이기"), Loc.Get("숨기기") });
        DropdownUtil.FitTemplate(dropdown);
        dropdown.SetValueWithoutNotify(ToVisibilityIndex(visible));
    }

    // 언어가 바뀌면 코드가 만든 드롭다운 옵션을 새 언어로 다시 만든다.
    void OnEnable() => SettingService.OnLanguageChanged += OnInterfaceLanguageChanged;
    void OnDisable() => SettingService.OnLanguageChanged -= OnInterfaceLanguageChanged;

    void OnInterfaceLanguageChanged(GameLanguage _)
    {
        if (_init == false) return;
        BuildVisibilityOptions();
    }

    static int ToVisibilityIndex(bool visible) => visible ? VisibilityShow : VisibilityHide;

    void BuildQualityOptions()
    {
        if (_qualityDropdown.IsNull()) return;

        _qualityDropdown.ClearOptions();
        _qualityDropdown.AddOptions(new List<string>(QualitySettings.names));
        DropdownUtil.FitTemplate(_qualityDropdown);
    }

    /// <summary>
    /// 탭을 전환합니다.
    /// </summary>
    void SetTab(Tab tab)
    {
        _currentTab = tab;

        Obj(Gameobjects.GamePanel)?.SetActive(tab == Tab.Game);
        Obj(Gameobjects.GraphicPanel)?.SetActive(tab == Tab.Graphic);
        Obj(Gameobjects.SoundPanel)?.SetActive(tab == Tab.Sound);
        Obj(Gameobjects.ControlPanel)?.SetActive(tab == Tab.Control);
    }

    /// <summary>
    /// 서비스 값을 UI에 반영합니다. 팝업을 열거나 되돌리기를 클릭할 때 호출합니다.
    /// </summary>
    void RefreshAllFromService()
    {
        if (_resolutionDropdown != null)
            _resolutionDropdown.SetValueWithoutNotify(_setting.ResolutionIndex);

        if (_fullscreenToggle != null)
            _fullscreenToggle.SetIsOnWithoutNotify(_setting.Fullscreen);

        if (_qualityDropdown != null)
            _qualityDropdown.SetValueWithoutNotify(_setting.QualityLevel);

        SetVolumeUI(_masterVolumeSlider, _masterVolumeText, _setting.MasterVolume);
        SetVolumeUI(_uiVolumeSlider, _uiVolumeText, _setting.UIVolume);
        SetVolumeUI(_musicVolumeSlider, _musicVolumeText, _setting.MusicVolume);

        if (_mouseSensitivitySlider != null)
            _mouseSensitivitySlider.SetValueWithoutNotify(_setting.MouseSensitivity);

        if (_mouseSensitivityText != null)
            _mouseSensitivityText.text = _setting.MouseSensitivity.ToString("0.00");

        if (_invertYToggle != null)
            _invertYToggle.SetIsOnWithoutNotify(_setting.InvertY);


        _languageDropdown?.SetValueWithoutNotify((int)_setting.Language);
        _showQuickSlotDropdown?.SetValueWithoutNotify(ToVisibilityIndex(_setting.ShowQuickSlot));
        _showStaminaDropdown?.SetValueWithoutNotify(ToVisibilityIndex(_setting.ShowStamina));
        _showHealthDropdown?.SetValueWithoutNotify(ToVisibilityIndex(_setting.ShowHealth));
    }

    /// <summary>
    /// 음량 값을 UI에 반영합니다.
    /// </summary>
    void SetVolumeUI(Slider slider, TextMeshProUGUI text, int value)
    {
        if (slider != null) slider.SetValueWithoutNotify(value);
        if (text != null) text.text = value.ToString();
    }

    /// <summary>
    /// UI 값을 서비스에 반영하고 미리 듣기를 적용합니다.
    /// 저장은 SaveButton에서 처리합니다.
    /// </summary>
    void OnMasterVolumeChanged(float v)
    {
        _setting.SetMasterVolume((int)v);
        if (_masterVolumeText != null) _masterVolumeText.text = ((int)v).ToString();
        _setting.ApplyVolume(); // 해상도/그래픽 재적용 없이 음량만
    }

    void OnUIVolumeChanged(float v)
    {
        _setting.SetUIVolume((int)v);
        if (_uiVolumeText != null) _uiVolumeText.text = ((int)v).ToString();
        _setting.ApplyVolume();
    }

    void OnMusicVolumeChanged(float v)
    {
        _setting.SetMusicVolume((int)v);
        if (_musicVolumeText != null) _musicVolumeText.text = ((int)v).ToString();
        _setting.ApplyVolume();
    }

    void OnMouseSensitivityChanged(float v)
    {
        _setting.SetMouseSensitivity(v);
        if (_mouseSensitivityText != null)
            _mouseSensitivityText.text = v.ToString("0.00");
    }

    #region ── 저장 / 되돌리기 ─────────────────────────────

    void OnInvertYChanged(bool v) => _setting.SetInvertY(v);
    // 해상도/전체화면은 값 변경 즉시 실제 화면에 반영한다. (저장은 SaveButton, 되돌리기는 RevertButton)
    void OnFullscreenChanged(bool v) { _setting.SetFullscreen(v); _setting.ApplyResolution(); }
    void OnResolutionChanged(int index) { _setting.SetResolutionIndex(index); _setting.ApplyResolution(); }
    void OnQualityChanged(int index) => _setting.SetQualityLevel(index);

    // 게임 탭: 값 변경 즉시 HUD에 미리 반영(저장은 SaveButton)
    void OnShowQuickSlotChanged(int index) { _setting.SetShowQuickSlot(index == VisibilityShow); _setting.ApplyGameUI(); }
    void OnShowStaminaChanged(int index) { _setting.SetShowStamina(index == VisibilityShow); _setting.ApplyGameUI(); }
    void OnShowHealthChanged(int index) { _setting.SetShowHealth(index == VisibilityShow); _setting.ApplyGameUI(); }
    void OnLanguageChanged(int index) { _setting.SetLanguage((GameLanguage)index); _setting.ApplyGameUI(); }

    void OnClickChangeNickname()
    {
        if (_nicknameField == null) return;

        // 레이드 중에는 세이브 스냅샷이 불완전하므로 변경 불가
        if (Managers.Scene.CurrentScene != null
            && Managers.Scene.CurrentScene.SceneType == Define.Scene.Game)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("레이드 중에는 닉네임을 변경할 수 없습니다.", Color.yellow);
            return;
        }

        string nickname = _nicknameField.CurrentNickname;

        // 현재 닉네임과 동일하면 로컬 검증이 '중복'으로 판정하므로 먼저 걸러낸다.
        if (nickname == Managers.Game.Name)
        {
            Managers.UI.MakeSubItem<UI_Guide>().SetInfo("현재 닉네임과 같습니다.", Color.yellow);
            return;
        }

        if (_nicknameField.ValidateForSubmit() == false) return;

        Managers.Game.Name = nickname;
        Managers.Game.SaveGame();

        Managers.UI.MakeSubItem<UI_Guide>()
            .SetInfo("닉네임이 변경되었습니다.", new Color(0.3f, 0.9f, 0.4f));
    }

    void OnClickSave()
    {
        _setting.Apply();
        _setting.Save();
        _keyBinding.SaveOverrides();

        Managers.UI.MakeSubItem<UI_Guide>()
            .SetInfo("설정이 저장되었습니다.", new Color(0.3f, 0.9f, 0.4f));
    }

    void OnClickRevert()
    {
        _setting.Revert();
        RefreshAllFromService();

        Managers.UI.MakeSubItem<UI_Guide>()
            .SetInfo("마지막 저장 상태로 되돌렸습니다.", Color.yellow);
    }

    #endregion
}