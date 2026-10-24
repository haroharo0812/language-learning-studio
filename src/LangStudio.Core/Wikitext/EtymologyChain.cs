using System.Text;

namespace LangStudio.Core.Wikitext;

/// <summary>
/// 語源の節のテンプレート（inh / der / bor …）を順にたどって、「語の来歴」を日本語の言語名で並べる。
/// 例: run ← 中英語 runnen〔継承〕 ← 古英語 rinnan〔継承〕 ← ゲルマン祖語 *rinnaną “to run”〔継承〕
/// </summary>
public static class EtymologyChain
{
    private static readonly Dictionary<string, string> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["inh"] = "継承", ["inh+"] = "継承", ["inh-lite"] = "継承", ["inherited"] = "継承",
        ["der"] = "由来", ["der+"] = "由来", ["der-lite"] = "由来", ["derived"] = "由来", ["uder"] = "由来",
        ["bor"] = "借用", ["bor+"] = "借用", ["borrowed"] = "借用", ["obor"] = "借用", ["ubor"] = "借用",
        ["lbor"] = "学術借用", ["learned borrowing"] = "学術借用", ["slbor"] = "半学術借用",
        ["cal"] = "翻訳借用", ["cal+"] = "翻訳借用", ["calque"] = "翻訳借用",
        ["sl"] = "意味借用", ["semantic loan"] = "意味借用", ["psm"] = "音意借用",
    };

    /// <summary>語源の本文から来歴の連鎖を作る（同系語 cog などは入れない）。</summary>
    public static string Build(string title, string etymologyWikitext)
    {
        // 段落の最初（空行まで）が来歴の本筋。同系語の段落は含めない
        var paragraph = etymologyWikitext.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .FirstOrDefault(p => !p.StartsWith("{{etymon", StringComparison.Ordinal) || p.Contains('\n', StringComparison.Ordinal)) ?? "";

        var steps = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (_, _, t) in Template.FindAll(paragraph))
        {
            if (!Kinds.TryGetValue(t.Name, out var kind))
            {
                continue;
            }

            var lang = t.Arg(1);
            var word = WikitextRenderer.Render(WikitextRenderer.FirstNonEmpty(t.Arg(3), t.Arg(2)));
            var gloss = WikitextRenderer.Render(WikitextRenderer.FirstNonEmpty(t.Named_("t"), t.Named_("gloss"), t.Arg(4)));
            var key = lang + "|" + word;
            if (lang.Length == 0 || !seen.Add(key))
            {
                continue;
            }

            var step = new StringBuilder(LanguageNames.NameJa(lang));
            if (word.Length > 0 && word != "-")
            {
                step.Append(' ').Append(word);
            }

            if (gloss.Length > 0)
            {
                step.Append(" “").Append(gloss).Append('”');
            }

            step.Append('〔').Append(kind).Append('〕');
            steps.Add(step.ToString());
        }

        return steps.Count == 0 ? "" : title + " ← " + string.Join(" ← ", steps);
    }

    /// <summary>
    /// 語源の本文（英文）から、成り立ちの種類を見つけて日本語で説明する。
    /// 本文に書かれている言葉を手掛かりにするだけなので、断定ではなく「辞書の記述による」と表示する。
    /// </summary>
    public static IEnumerable<string> DetectOriginKinds(string etymologyWikitext)
    {
        var text = etymologyWikitext.ToLowerInvariant();
        if (text.Contains("suppleti", StringComparison.Ordinal))
        {
            yield return "補充形（suppletion）: 本来は別の語だった形を、変化形の一つとして取り込んだもの。go と went、good と better のような不規則な対応はこの仕組みでできることが多い。";
        }

        if (text.Contains("grammaticali", StringComparison.Ordinal))
        {
            yield return "文法化（grammaticalization）: 具体的な意味を持つ語が、使われるうちに意味が薄まり、時制・相・格などを表す文法的な部品に変わったもの。";
        }

        if (text.Contains("{{bor", StringComparison.Ordinal) || text.Contains("borrowed from", StringComparison.Ordinal) || text.Contains("{{lbor", StringComparison.Ordinal))
        {
            yield return "借用語: 他の言語から取り入れた語。";
        }

        if (text.Contains("{{cal", StringComparison.Ordinal) || text.Contains("calque", StringComparison.Ordinal))
        {
            yield return "翻訳借用（calque）: 外国語の語を部分ごとに自分の言語の語へ置き換えて作った語。";
        }

        if (text.Contains("contraction of", StringComparison.Ordinal) || text.Contains("{{contraction", StringComparison.Ordinal))
        {
            yield return "縮約: 2 つ以上の語が続けて発音されるうちに縮まって 1 語になったもの。";
        }

        if (text.Contains("back-formation", StringComparison.Ordinal) || text.Contains("{{back-form", StringComparison.Ordinal))
        {
            yield return "逆成: 派生語に見える語から、もとの形を逆算して作った語。";
        }

        if (text.Contains("onomatopo", StringComparison.Ordinal) || text.Contains("{{onom", StringComparison.Ordinal))
        {
            yield return "擬音語: 音をまねて作った語。";
        }

        if (text.Contains("{{compound", StringComparison.Ordinal) || text.Contains("{{com|", StringComparison.Ordinal) || text.Contains("compound of", StringComparison.Ordinal))
        {
            yield return "複合語: 2 つ以上の語を組み合わせて作った語。";
        }

        if (text.Contains("sound loan", StringComparison.Ordinal) || text.Contains("phonetic loan", StringComparison.Ordinal))
        {
            yield return "仮借: 音が同じ（近い）ことから、別の意味の語を書くのに字を借りたもの。";
        }

        if (text.Contains("{{doublet", StringComparison.Ordinal))
        {
            yield return "二重語: 同じ語源から別々の道筋で入ってきた、形の違う語がある。";
        }

        if (text.Contains("{{clipping", StringComparison.Ordinal) || text.Contains("clipping of", StringComparison.Ordinal))
        {
            yield return "短縮: 長い語の一部を切り取って作った語。";
        }
    }

    /// <summary>{{Han compound|手|alt1=扌|巴|ls=psc|c1=s|c2=p}} を「形声: 手（意符）+ 巴（音符）」にする。</summary>
    public static string DescribeHanCompound(Template t)
    {
        var parts = t.Positional.Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (parts.Count == 0)
        {
            return "";
        }

        var kind = t.Named_("ls") switch
        {
            "psc" => "形声",
            "ic" => "会意",
            "pic" => "象形",
            "id" or "ind" => "指事",
            "sl" => "仮借",
            _ => "合成",
        };

        var pieces = new List<string>();
        for (var i = 0; i < parts.Count; i++)
        {
            var role = t.Named_("c" + (i + 1)) switch
            {
                "s" => "意符",
                "p" => "音符",
                "sp" or "ps" => "意符・音符",
                _ => "",
            };
            var meaning = t.Named_("t" + (i + 1));
            var piece = parts[i];
            if (role.Length > 0 || meaning.Length > 0)
            {
                piece += "（" + string.Join("、", new[] { role, meaning.Length > 0 ? "“" + meaning + "”" : "" }.Where(s => s.Length > 0)) + "）";
            }

            pieces.Add(piece);
        }

        return kind + ": " + string.Join(" + ", pieces) + "。";
    }
}
