namespace LangStudio.Core.Wikitext;

/// <summary>
/// 変化形を表すテンプレート（{{inflection of}} {{plural of}} {{past of}} など）を読み解く。
/// 「どの見出し語の、どの形か」を取り出し、日本語の説明にもする。
/// </summary>
public static class FormOf
{
    /// <summary>テンプレート名 → 決まったタグ（inflection of のように引数でタグを持つものは含めない）。</summary>
    private static readonly Dictionary<string, string[]> Fixed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["plural of"] = ["pl"],
        ["en-plural of"] = ["pl"],
        ["past of"] = ["past"],
        ["simple past of"] = ["past"],
        ["en-simple past of"] = ["past"],
        ["en-past of"] = ["past", "pp"],
        ["past participle of"] = ["pp"],
        ["en-past participle of"] = ["pp"],
        ["present participle of"] = ["ing"],
        ["en-ing form of"] = ["ing"],
        ["third-person singular of"] = ["3sg"],
        ["en-third-person singular of"] = ["3sg"],
        ["en-third person singular of"] = ["3sg"],
        ["comparative of"] = ["cmp"],
        ["en-comparative of"] = ["cmp"],
        ["superlative of"] = ["sup"],
        ["en-superlative of"] = ["sup"],
        ["genitive of"] = ["gen"],
        ["gerund of"] = ["ger"],
        ["participle of"] = ["part"],
        ["imperfective form of"] = ["impf"],
        ["perfective form of"] = ["pf"],
        ["pf"] = ["pf"],
        ["impf"] = ["impf"],
    };

    private static readonly HashSet<string> Inflection = new(StringComparer.OrdinalIgnoreCase)
    {
        "inflection of", "infl of", "inflected form of", "ru-inflection of",
    };

    /// <summary>変化形テンプレートなら（見出し語, 解釈ごとのタグ）を返す。違えば null。</summary>
    public static (string Lemma, List<List<string>> TagSets)? Read(Template t)
    {
        var name = t.Name.Trim();
        if (Inflection.Contains(name))
        {
            var lemma = CleanLemma(t.Arg(1));
            if (lemma.Length == 0)
            {
                return null;
            }

            var raw = t.Positional.Skip(3).Select(p => p.Trim());
            var sets = GrammarTags.ExpandInflectionTags(raw);

            // 英語の {{inflection of|en|write||past|part}} は過去分詞
            if (t.Arg(0) == "en")
            {
                sets = sets.Select(s => s.Contains("past") && s.Contains("part") ? ["pp"] : s).ToList();
            }

            // 体は g=impf のように名前付きで来ることがある
            var aspect = t.Named_("g");
            if (aspect is "impf" or "pf")
            {
                foreach (var set in sets.Where(s => !s.Contains(aspect)))
                {
                    set.Add(aspect);
                }
            }

            return (lemma, sets.Count == 0 ? [[]] : sets);
        }

        if (Fixed.TryGetValue(name, out var tags))
        {
            var lemma = CleanLemma(name.StartsWith("en-", StringComparison.OrdinalIgnoreCase) ? t.Arg(0) : t.Arg(1));
            if (lemma.Length == 0)
            {
                return null;
            }

            // {{comparative of|en|good,well}} のように複数の見出し語が , で並ぶことがある（先頭を採る）
            var comma = lemma.IndexOf(',', StringComparison.Ordinal);
            if (comma > 0)
            {
                lemma = lemma[..comma];
            }

            return (lemma, [tags.ToList()]);
        }

        return null;
    }

    // [[#Etymology 1|read]] のようにリンクで書かれた見出し語を語だけにする
    private static string CleanLemma(string lemma) => lemma.Contains("[[", StringComparison.Ordinal) ? WikitextRenderer.RenderLinks(lemma).Trim() : lemma.Trim();

    /// <summary>「кни́га の生格・単数」のような日本語の説明。変化形テンプレートでなければ null。</summary>
    public static string? Describe(Template t)
    {
        var read = Read(t);
        if (read is null)
        {
            return null;
        }

        var (lemma, sets) = read.Value;
        var lemmaShown = t.Name.Equals("comparative of", StringComparison.OrdinalIgnoreCase) ? t.Arg(1).Replace(",", ", ", StringComparison.Ordinal) : lemma;
        var described = sets.Select(s => GrammarTags.Describe(s)).Where(s => s.Length > 0).Distinct().ToList();
        return described.Count == 0 ? lemmaShown + " の変化形" : lemmaShown + " の" + string.Join("／", described);
    }
}
