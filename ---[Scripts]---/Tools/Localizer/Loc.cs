using System.Collections.Generic;
using System.Text;
using UnityEngine;

/*
 * File: Loc.cs
 * Desc : 번역 조회 (자체 번역 파이프라인)
 *       - Resources/Localization/StringData.csv 를 읽는다. 열: ko, en (, source)
 *       - 한국어 원문(ko)이 곧 키다. 번역이 없거나 비어 있으면 원문을 그대로 돌려준다.
 *       - 프리팹 텍스트는 UI_AutoLocalizer가 자동 처리하고,
 *         코드에서 만드는 문구는 Loc.Get("원문")으로 감싸서 쓴다.
 */
public static class Loc
{
    public const string ResourcePath = "Localization/StringData";
    const string EnglishFontPath = "Localization/Font_EN"; // 선택: 영어용 TMP_FontAsset (없으면 폰트 교체 안 함)

    static Dictionary<string, string> s_en;
    static TMPro.TMP_FontAsset s_enFont;
    static bool s_enFontLoaded;
    static readonly HashSet<string> s_missingLogged = new HashSet<string>(); // 누락 경고를 문구당 한 번만 찍기 위한 기록

    public static GameLanguage CurrentLanguage => Managers.Game.Setting.Language;

    /// <summary>
    /// 값이 들어가는 문장용. 원문에 {0}, {1} 자리표시자를 쓰고 string.Format처럼 호출한다.
    /// 예) Loc.Format("수리: {0}", item.itemName)  -> CSV의 ko 열에는 "수리: {0}" 를 넣는다.
    /// </summary>
    public static string Format(string ko, params object[] args)
    {
        return string.Format(Get(ko), args);
    }

    /// <summary>영어 번역이 비어 있지 않게 등록된 원문인지.</summary>
    public static bool Has(string ko)
    {
        if (string.IsNullOrEmpty(ko)) return false;
        EnsureLoaded();
        return s_en.ContainsKey(Normalize(ko));
    }

    /// <summary>현재 언어 기준 문장을 돌려준다. 번역이 없으면 원문.</summary>
    public static string Get(string ko)
    {
        return Get(ko, CurrentLanguage);
    }

    public static string Get(string ko, GameLanguage language)
    {
        if (language == GameLanguage.Korean || string.IsNullOrEmpty(ko)) return ko;

        EnsureLoaded();
        if (s_en.TryGetValue(Normalize(ko), out string en)) return en;

        ReportMissing(ko);
        return ko;
    }

    /// <summary>
    /// 개발 중에만 동작: 영어인데 번역표에 없는 "한글 문구"를 콘솔에 문구당 한 번씩 알려준다.
    /// 릴리즈 빌드에서는 호출 자체가 컴파일에서 빠진다. 숫자/영문만 있는 문자열은 무시한다.
    /// </summary>
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    static void ReportMissing(string ko)
    {
        if (ContainsHangul(ko) == false) return;
        if (s_missingLogged.Add(ko) == false) return;

        Debug.LogWarning($"[Loc] 영어 번역 누락: \"{ko}\"  ->  StringData.csv 에 추가하세요. (Tools > Localization > Extract Korean Strings)");
    }

    static bool ContainsHangul(string s)
    {
        for (int i = 0; i < s.Length; i++)
            if (s[i] >= '\uAC00' && s[i] <= '\uD7A3') return true;
        return false;
    }

    /// <summary>영어 표시용 폰트. 지정하지 않았으면 null.</summary>
    public static TMPro.TMP_FontAsset EnglishFont
    {
        get
        {
            if (!s_enFontLoaded)
            {
                s_enFontLoaded = true;
                s_enFont = Resources.Load<TMPro.TMP_FontAsset>(EnglishFontPath);
            }
            return s_enFont;
        }
    }

    /// <summary>CSV를 다시 읽는다. (에디터에서 CSV를 고친 직후 등)</summary>
    public static void Reload()
    {
        s_en = null;
        s_enFontLoaded = false;
        s_enFont = null;
        s_missingLogged.Clear();
    }

    static string Normalize(string s) => s.Replace("\r\n", "\n");

    static void EnsureLoaded()
    {
        if (s_en != null) return;

        s_en = new Dictionary<string, string>();

        TextAsset asset = Resources.Load<TextAsset>(ResourcePath);
        if (asset == null)
        {
            Debug.LogWarning($"[Loc] Resources/{ResourcePath}.csv 가 없습니다. 에디터 메뉴 Tools > Localization > Extract Korean Strings 로 만드세요.");
            return;
        }

        List<List<string>> rows = ParseCsv(asset.text);
        if (rows.Count == 0) return;

        int koCol = rows[0].IndexOf("ko");
        int enCol = rows[0].IndexOf("en");
        if (koCol < 0 || enCol < 0)
        {
            Debug.LogError("[Loc] StringData.csv 첫 줄(헤더)에 ko, en 열이 필요합니다.");
            return;
        }

        for (int i = 1; i < rows.Count; i++)
        {
            List<string> row = rows[i];
            if (row.Count <= koCol || row.Count <= enCol) continue;

            string ko = Normalize(row[koCol]);
            string en = Normalize(row[enCol]);
            if (string.IsNullOrEmpty(ko) || string.IsNullOrEmpty(en)) continue;

            s_en[ko] = en;
        }
    }

    /// <summary>
    /// 따옴표, 따옴표 안의 줄바꿈, "" 이스케이프를 지원하는 최소 CSV 파서.
    /// 에디터 추출 도구도 같이 쓴다.
    /// </summary>
    public static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;

        if (!string.IsNullOrEmpty(text) && text[0] == '\uFEFF') text = text.Substring(1);

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else field.Append(c);
                continue;
            }

            if (c == '"') inQuotes = true;
            else if (c == ',') { row.Add(field.ToString()); field.Length = 0; }
            else if (c == '\r') { /* 무시 */ }
            else if (c == '\n')
            {
                row.Add(field.ToString()); field.Length = 0;
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = new List<string>();
            }
            else field.Append(c);
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }
}