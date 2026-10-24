namespace LangStudio.Core.Wikitext;

/// <summary>
/// ウィクショナリーの変化形テンプレートの文法タグ（gen / s / past / pfv など）を、
/// このソフトの共通タグ（文法パターンの t: で使う）と日本語の名前に揃える。
/// </summary>
public static class GrammarTags
{
    // ウィクショナリーの書き方 → 共通タグ
    private static readonly Dictionary<string, string> Normalize = new(StringComparer.OrdinalIgnoreCase)
    {
        ["nom"] = "nom", ["nominative"] = "nom",
        ["gen"] = "gen", ["genitive"] = "gen",
        ["dat"] = "dat", ["dative"] = "dat",
        ["acc"] = "acc", ["accusative"] = "acc",
        ["ins"] = "ins", ["instrumental"] = "ins", ["inst"] = "ins",
        ["pre"] = "pre", ["prep"] = "pre", ["prepositional"] = "pre",
        ["loc"] = "loc", ["locative"] = "loc",
        ["par"] = "par", ["partitive"] = "par",
        ["voc"] = "voc",
        ["s"] = "s", ["sg"] = "s", ["singular"] = "s",
        ["p"] = "p", ["pl"] = "p", ["plural"] = "p",
        ["m"] = "m", ["f"] = "f", ["n"] = "n",
        ["an"] = "an", ["in"] = "inan",
        ["1"] = "1", ["2"] = "2", ["3"] = "3",
        ["pres"] = "pres", ["present"] = "pres",
        ["past"] = "past", ["spast"] = "past",
        ["fut"] = "fut", ["future"] = "fut",
        ["imp"] = "imp", ["impr"] = "imp", ["imperative"] = "imp",
        ["inf"] = "inf", ["infinitive"] = "inf",
        ["pfv"] = "pf", ["pf"] = "pf", ["perfective"] = "pf",
        ["impfv"] = "impf", ["impf"] = "impf", ["imperfective"] = "impf",
        ["part"] = "part", ["participle"] = "part",
        ["act"] = "act", ["pass"] = "pass", ["pasv"] = "pass",
        ["short"] = "short", ["sf"] = "short",
        ["pp"] = "pp", ["ing"] = "ing", ["3sg"] = "3sg",
        ["comd"] = "cmp", ["comparative"] = "cmp", ["supd"] = "sup", ["superlative"] = "sup",
        ["adv"] = "adv",
        ["ind"] = "ind",
        ["ger"] = "ger", ["gerund"] = "ger",
    };

    private static readonly Dictionary<string, string> Japanese = new(StringComparer.Ordinal)
    {
        ["nom"] = "主格", ["gen"] = "生格", ["dat"] = "与格", ["acc"] = "対格", ["ins"] = "造格", ["pre"] = "前置格",
        ["loc"] = "位格（第二前置格）", ["par"] = "分格（第二生格）", ["voc"] = "呼格",
        ["s"] = "単数", ["p"] = "複数", ["m"] = "男性", ["f"] = "女性", ["n"] = "中性", ["an"] = "活動体", ["inan"] = "不活動体",
        ["1"] = "1人称", ["2"] = "2人称", ["3"] = "3人称",
        ["pres"] = "現在", ["past"] = "過去", ["fut"] = "未来", ["imp"] = "命令形", ["inf"] = "不定形",
        ["pf"] = "完了体", ["impf"] = "不完了体", ["part"] = "分詞", ["act"] = "能動", ["pass"] = "受動", ["short"] = "短語尾",
        ["cmp"] = "比較級", ["sup"] = "最上級", ["ger"] = "副動詞",
        ["pp"] = "過去分詞", ["ing"] = "-ing 形", ["3sg"] = "3人称単数現在", ["base"] = "原形", ["pl"] = "複数形",
        ["refl"] = "再帰（-ся）",
        ["verb"] = "動詞", ["noun"] = "名詞", ["adj"] = "形容詞", ["adv"] = "副詞", ["pron"] = "代名詞", ["prep"] = "前置詞",
        ["conj"] = "接続詞", ["part_"] = "助詞", ["num"] = "数詞", ["cl"] = "量詞", ["aux"] = "助動詞", ["modal"] = "法助動詞",
        ["det"] = "限定詞", ["punct"] = "記号", ["particle"] = "助詞", ["neg"] = "否定", ["wh"] = "疑問詞",
    };

    // 「ind（直説法）」などは解説の役に立たないので落とす
    private static readonly HashSet<string> Dropped = new(StringComparer.Ordinal) { "ind", "act", "form" };

    /// <summary>
    /// {{inflection of|ru|кни́га||gen|s|;|nom//acc|p}} の 4 番目以降を、解釈ごとのタグの組に展開する。
    /// ; は別の解釈、// はどちらか（組を増やす）。
    /// </summary>
    public static List<List<string>> ExpandInflectionTags(IEnumerable<string> rawTags)
    {
        var groups = new List<List<string>> { new() };
        var results = new List<List<string>>();
        // 英語の ed-form は「過去形かつ過去分詞」（walked など）
        foreach (var raw in rawTags.Select(t => t.Trim() == "ed-form" ? "past pp" : t.Trim()).Where(t => t.Length > 0))
        {
            if (raw == ";")
            {
                results.AddRange(groups.Where(g => g.Count > 0));
                groups = [new()];
                continue;
            }

            var alternatives = raw.Split("//", StringSplitOptions.RemoveEmptyEntries);
            var next = new List<List<string>>();
            foreach (var group in groups)
            {
                foreach (var alternative in alternatives)
                {
                    var copy = new List<string>(group);
                    foreach (var piece in alternative.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var tag = NormalizeTag(piece);
                        if (tag is not null && !copy.Contains(tag))
                        {
                            copy.Add(tag);
                        }
                    }

                    next.Add(copy);
                }
            }

            groups = next;
        }

        results.AddRange(groups.Where(g => g.Count > 0));
        return results;
    }

    public static string? NormalizeTag(string raw)
    {
        var key = raw.Trim();
        if (key.Length == 0 || Dropped.Contains(key))
        {
            return null;
        }

        // 英語の変化形の書き方
        switch (key)
        {
            case "ed-form":
                return "past";
            case "s-verb-form":
                return "3sg";
            case "ing-form":
                return "ing";
        }

        return Normalize.TryGetValue(key, out var tag) ? tag : null;
    }

    public static string JapaneseName(string tag) => Japanese.TryGetValue(tag, out var name) ? name : tag;

    /// <summary>タグの組を「生格・単数」のような日本語にする。</summary>
    public static string Describe(IEnumerable<string> tags) =>
        string.Join("・", tags.Where(t => t is not ("verb" or "noun" or "adj" or "pron")).Select(JapaneseName));
}
