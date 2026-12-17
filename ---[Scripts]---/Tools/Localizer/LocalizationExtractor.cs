#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/*
 * File: LocalizationExtractor.cs
 * Desc : 모든 프리팹의 TMP 텍스트 중 한국어가 들어 있는 글자를 모아
 *        Assets/Resources/Localization/StringData.csv 를 만든다 (또는 갱신한다).
 *       - 이미 입력한 en 번역은 유지하고, 새 원문만 아래에 추가한다.
 *       - 열: ko, en, source (source는 번역 참고용이며 런타임에서는 쓰지 않는다)
 */
public static class LocalizationExtractor
{
    const string OutputDir = "Assets/Resources/Localization";
    const string OutputPath = OutputDir + "/StringData.csv";
    static readonly Regex Hangul = new Regex("[\uAC00-\uD7A3]");

    // SetInfo("...") 처럼 따옴표로 바로 시작하는 리터럴 ($"..." 보간 문자열은 제외)
    static readonly Regex CodeCall = new Regex("(?:SetInfo|ShowGuide|Guide|Loc\\.Get|Loc\\.Format)\\(\\s*\"((?:[^\"\\\\\r\n]|\\\\.)*)\"");
    static readonly Regex CodeInterpolated = new Regex("(?:SetInfo|ShowGuide|Guide|Loc\\.Get|Loc\\.Format)\\(\\s*\\$\"[^\"\r\n]*[\uAC00-\uD7A3]");

    // 씬에 배치된 오브젝트가 인스펙터로 들고 있는 한글 이름 필드 (탈출구/상자/문/퀘스트 지점 등)
    static readonly string[] SceneStringFields = { "extractName", "_containerName", "_doorName", "_spotName", "_itemNameOverride" };

    static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\\"", "\"");

    [MenuItem("Tools/Localization/Extract Korean Strings")]
    public static void Extract()
    {
        // ko -> (en, source). 입력 순서를 유지하려고 리스트를 같이 쓴다.
        var order = new List<string>();
        var en = new Dictionary<string, string>();
        var source = new Dictionary<string, string>();

        // 기존 CSV의 번역 유지
        if (File.Exists(OutputPath))
        {
            var rows = Loc.ParseCsv(File.ReadAllText(OutputPath, Encoding.UTF8));
            if (rows.Count > 0)
            {
                int k = rows[0].IndexOf("ko"), e = rows[0].IndexOf("en"), s = rows[0].IndexOf("source");
                for (int i = 1; i < rows.Count && k >= 0 && e >= 0; i++)
                {
                    var r = rows[i];
                    if (r.Count <= k) continue;
                    string ko = r[k].Replace("\r\n", "\n");
                    if (en.ContainsKey(ko)) continue;
                    order.Add(ko);
                    en[ko] = r.Count > e ? r[e] : "";
                    source[ko] = (s >= 0 && r.Count > s) ? r[s] : "";
                }
            }
        }

        int added = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;

            foreach (TMP_Text t in prefab.GetComponentsInChildren<TMP_Text>(true))
            {
                string ko = t.text == null ? "" : t.text.Replace("\r\n", "\n");
                if (Hangul.IsMatch(ko) == false) continue;
                if (en.ContainsKey(ko)) continue;

                order.Add(ko);
                en[ko] = "";
                source[ko] = Path.GetFileNameWithoutExtension(path);
                added++;
            }
        }

        // 코드 문구: SetInfo / ShowGuide / Guide / Loc.Get / Loc.Format 의 첫 인자가 "한국어 리터럴"인 것만 모은다.
        int skippedInterpolated = 0;
        foreach (string file in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            if (file.Replace('\\', '/').Contains("/Editor/")) continue;

            string code = File.ReadAllText(file, Encoding.UTF8);
            string name = Path.GetFileNameWithoutExtension(file);

            foreach (Match m in CodeCall.Matches(code))
            {
                string ko = Unescape(m.Groups[1].Value);
                if (Hangul.IsMatch(ko) == false || en.ContainsKey(ko)) continue;

                order.Add(ko);
                en[ko] = "";
                source[ko] = name + ".cs";
                added++;
            }
            skippedInterpolated += CodeInterpolated.Matches(code).Count;
        }

        // 상인 ScriptableObject (이름/설명은 에셋에 들어 있어 프리팹·코드 검색에 안 잡힌다)
        foreach (string guid in AssetDatabase.FindAssets("t:TraderData", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            TraderData trader = AssetDatabase.LoadAssetAtPath<TraderData>(path);
            if (trader == null) continue;

            added += AddIfNew(order, en, source, trader.traderName, "TraderData.Name");
            added += AddIfNew(order, en, source, trader.traderDescription, "TraderData.Description");
        }

        // 씬: TMP 글자 + 인스펙터 한글 이름 필드
        added += ExtractScenes(order, en, source);

        Directory.CreateDirectory(OutputDir);
        var sb = new StringBuilder();
        sb.Append("ko,en,source\n");
        foreach (string ko in order)
            sb.Append(Quote(ko)).Append(',').Append(Quote(en[ko])).Append(',').Append(Quote(source[ko])).Append('\n');

        // BOM 포함 UTF-8: 엑셀에서 한글이 깨지지 않는다 (Loc.ParseCsv가 BOM을 제거한다)
        File.WriteAllText(OutputPath, sb.ToString(), new UTF8Encoding(true));
        AssetDatabase.ImportAsset(OutputPath);
        Loc.Reload();

        Debug.Log($"[Localization] 총 {order.Count}개 (새로 추가 {added}개) -> {OutputPath}\n" +
                  $"보간 문자열($\"...\") {skippedInterpolated}곳은 키로 쓸 수 없어 제외했습니다. Loc.Format(\"...{{0}}...\", 값) 으로 바꿔야 합니다.");
    }

    static int AddIfNew(List<string> order, Dictionary<string, string> en, Dictionary<string, string> source, string ko, string from)
    {
        if (string.IsNullOrEmpty(ko)) return 0;
        ko = ko.Replace("\r\n", "\n");
        if (Hangul.IsMatch(ko) == false || en.ContainsKey(ko)) return 0;

        order.Add(ko);
        en[ko] = "";
        source[ko] = from;
        return 1;
    }

    static int ExtractScenes(List<string> order, Dictionary<string, string> en, Dictionary<string, string> source)
    {
        string[] guids = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" });
        if (guids.Length == 0) return 0;

        // 씬을 열었다 닫으므로, 저장 안 된 변경이 있으면 먼저 묻는다. 취소하면 씬 검색만 건너뛴다.
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo() == false) return 0;

        SceneSetup[] setup = EditorSceneManager.GetSceneManagerSetup();
        int added = 0;
        try
        {
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Scene scene = SceneManager.GetSceneByPath(path);
                bool wasLoaded = scene.IsValid() && scene.isLoaded;
                if (wasLoaded == false) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);

                string from = Path.GetFileNameWithoutExtension(path) + ".unity";
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (TMP_Text t in root.GetComponentsInChildren<TMP_Text>(true))
                        added += AddIfNew(order, en, source, t.text, from);

                    foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (mb == null) continue; // 스크립트가 빠진 컴포넌트
                        var so = new SerializedObject(mb);
                        foreach (string field in SceneStringFields)
                        {
                            SerializedProperty p = so.FindProperty(field);
                            if (p != null && p.propertyType == SerializedPropertyType.String)
                                added += AddIfNew(order, en, source, p.stringValue, from);
                        }
                    }
                }

                if (wasLoaded == false) EditorSceneManager.CloseScene(scene, true);
            }
        }
        finally
        {
            EditorSceneManager.RestoreSceneManagerSetup(setup);
        }
        return added;
    }

    static string Quote(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
#endif