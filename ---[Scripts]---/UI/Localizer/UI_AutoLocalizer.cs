using System.Collections.Generic;
using TMPro;
using UnityEngine;

/*
 * File: UI_AutoLocalizer.cs
 * Desc : UI_Base.Init()에서 자동으로 붙는 번역 컴포넌트. 프리팹에 직접 붙이지 않는다.
 *       - 자기 UI_Base 아래의 TMP 텍스트 중 StringData에 번역이 있는 것만 추적한다.
 *       - 언어가 바뀌면(SettingService.OnLanguageChanged) 추적 중인 글자를 바꾼다.
 *       - 코드가 나중에 바꾼 글자(수량, 이름 등)는 덮어쓰지 않는다.
 */
public class UI_AutoLocalizer : MonoBehaviour
{
    class Entry
    {
        public TMP_Text text;
        public string ko;               // 프리팹에 있던 한국어 원문 (키)
        public TMP_FontAsset koFont;    // 원래 폰트
        public string applied;          // 마지막으로 이 컴포넌트가 넣은 글자

        // 영어는 한글보다 길어 한글 기준 크기/박스에서 넘치므로, 영어일 때만 자동 크기 축소를 켠다.
        public float koSize;
        public bool koAutoSize;
        public float koMin;
        public float koMax;
    }

    // 영어일 때 최소 글자 크기 비율 (원래 크기 기준). 박스에 들어갈 때까지 이 범위에서 줄어든다.
    const float EnglishMinScale = 0.55f;

    readonly List<Entry> _entries = new List<Entry>();

    public static void Register(UI_Base owner)
    {
        if (owner == null) return;

        UI_AutoLocalizer localizer = owner.GetComponent<UI_AutoLocalizer>();
        if (localizer == null)
            localizer = owner.gameObject.AddComponent<UI_AutoLocalizer>();

        localizer.Collect(owner);
    }

    void Collect(UI_Base owner)
    {
        foreach (TMP_Text t in owner.GetComponentsInChildren<TMP_Text>(true))
        {
            // 하위 UI_Base(서브아이템 등)의 텍스트는 그쪽 Init에서 등록한다.
            if (t.GetComponentInParent<UI_Base>(true) != owner) continue;
            if (Loc.Has(t.text) == false) continue;

            _entries.Add(new Entry
            {
                text = t,
                ko = t.text.Replace("\r\n", "\n"),
                koFont = t.font,
                applied = t.text,
                koSize = t.fontSize,
                koAutoSize = t.enableAutoSizing,
                koMin = t.fontSizeMin,
                koMax = t.fontSizeMax,
            });
        }

        Refresh(Loc.CurrentLanguage);
    }

    void OnEnable()
    {
        SettingService.OnLanguageChanged += Refresh;
        // 비활성 동안 놓친 언어 변경을 따라잡는다.
        if (_entries.Count > 0) Refresh(Loc.CurrentLanguage);
    }

    void OnDisable()
    {
        SettingService.OnLanguageChanged -= Refresh;
    }

    void Refresh(GameLanguage language)
    {
        foreach (Entry e in _entries)
        {
            if (e.text == null) continue;

            // 코드가 이 글자를 바꿨다면(동적 텍스트) 건드리지 않는다.
            if (e.text.text != e.applied) continue;

            string next = language == GameLanguage.Korean ? e.ko : Loc.Get(e.ko, language);
            e.text.text = next;
            e.applied = e.text.text;

            TMP_FontAsset font = language == GameLanguage.Korean
                ? e.koFont
                : (Loc.EnglishFont != null ? Loc.EnglishFont : e.koFont);
            if (font != null) e.text.font = font;

            ApplySize(e, language);
        }
    }

    // 한국어: 프리팹 원래 설정 복원 / 영어: 원래 크기를 상한으로 두고 박스에 맞게 자동 축소
    static void ApplySize(Entry e, GameLanguage language)
    {
        TMP_Text t = e.text;
        if (language == GameLanguage.Korean)
        {
            t.enableAutoSizing = e.koAutoSize;
            t.fontSizeMin = e.koMin;
            t.fontSizeMax = e.koMax;
            t.fontSize = e.koSize;
            return;
        }

        float max = e.koAutoSize ? e.koMax : e.koSize;
        t.enableAutoSizing = true;
        t.fontSizeMax = max;
        t.fontSizeMin = Mathf.Max(1f, max * EnglishMinScale);
    }
}