using System.Text.RegularExpressions;
using LangStudio.Core.Models;

namespace LangStudio.Core.Wikitext;

/// <summary>
/// 日本語版ウィクショナリー（ja.wiktionary.org）の 1 ページから、指定言語の節を読み取る。
/// 主な目的は「日本語の語義（和訳）」「用例の和訳」「日本語で書かれた語源」。
/// </summary>
public static partial class JaWiktionaryParser
{
    public const string Site = "ja.wiktionary.org";

    // 品詞の見出し（テンプレート名・日本語の見出しの両方）→ 日本語の品詞名
    private static readonly Dictionary<string, string> PosNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["noun"] = "名詞", ["名詞"] = "名詞", ["verb"] = "動詞", ["動詞"] = "動詞", ["adj"] = "形容詞", ["adjective"] = "形容詞",
        ["形容詞"] = "形容詞", ["adv"] = "副詞", ["adverb"] = "副詞", ["副詞"] = "副詞", ["pronoun"] = "代名詞", ["代名詞"] = "代名詞",
        ["prep"] = "前置詞", ["preposition"] = "前置詞", ["前置詞"] = "前置詞", ["conj"] = "接続詞", ["conjunction"] = "接続詞",
        ["接続詞"] = "接続詞", ["interj"] = "間投詞", ["interjection"] = "間投詞", ["間投詞"] = "間投詞", ["感動詞"] = "間投詞",
        ["num"] = "数詞", ["numeral"] = "数詞", ["数詞"] = "数詞", ["article"] = "冠詞", ["冠詞"] = "冠詞", ["particle"] = "助詞",
        ["助詞"] = "助詞", ["aux"] = "助動詞", ["助動詞"] = "助動詞", ["classifier"] = "量詞", ["measure"] = "量詞", ["量詞"] = "量詞",
        ["det"] = "限定詞", ["determiner"] = "限定詞", ["限定詞"] = "限定詞", ["phrase"] = "成句", ["idiom"] = "成句", ["成句"] = "成句",
        ["prefix"] = "接頭辞", ["接頭辞"] = "接頭辞", ["suffix"] = "接尾辞", ["接尾辞"] = "接尾辞", ["abbr"] = "略語", ["略語"] = "略語",
        ["proper noun"] = "固有名詞", ["固有名詞"] = "固有名詞", ["participle"] = "分詞", ["分詞"] = "分詞", ["意義"] = "語義",
    };

    private static readonly HashSet<string> EtymologyHeadings = new(StringComparer.OrdinalIgnoreCase) { "etym", "語源", "字源" };

    public static ParsedEntry? Parse(string title, string wikitext, Lang lang)
    {
        var code = lang.Code();
        var nameJa = lang.NameJa();
        var body = WikiSections.FindLevel2(wikitext, heading => IsLanguageHeading(heading, code, nameJa));
        if (body is null)
        {
            return null;
        }

        var entry = new ParsedEntry { Lang = lang, Title = title, Site = Site };
        foreach (var section in WikiSections.Split(body))
        {
            var key = HeadingKey(section.Heading);
            if (key.Length == 0)
            {
                continue;
            }

            if (EtymologyHeadings.Contains(key))
            {
                var text = WikitextRenderer.Render(StripLists(section.Body));
                if (text.Length > 0)
                {
                    entry.Etymologies.Add(text);
                }
            }
            else if (PosNames.TryGetValue(key, out var posJa))
            {
                ReadPos(entry, posJa, section.Body);
            }
        }

        return entry;
    }

    /// <summary>言語の見出し: {{L|en}} / {{en}} / 英語 のどれか。</summary>
    internal static bool IsLanguageHeading(string heading, string code, string nameJa)
    {
        var compact = heading.Replace(" ", "", StringComparison.Ordinal);
        return compact.Equals("{{L|" + code + "}}", StringComparison.OrdinalIgnoreCase)
            || compact.Equals("{{" + code + "}}", StringComparison.OrdinalIgnoreCase)
            || compact.Equals(nameJa, StringComparison.Ordinal)
            || (code == "zh" && (compact is "漢語" or "{{L|cmn}}" or "標準中国語"));
    }

    /// <summary>見出し「{{verb}}」「{{etym}} 1」「助詞」などから、判定用の名前を取り出す。</summary>
    internal static string HeadingKey(string heading)
    {
        var text = NumberSuffixRegex().Replace(heading.Trim(), "");
        var match = TemplateHeadingRegex().Match(text);
        if (match.Success)
        {
            return match.Groups["name"].Value.Trim();
        }

        return text.Trim();
    }

    private static void ReadPos(ParsedEntry entry, string posJa, string body)
    {
        var block = new ParsedPos { PosJa = posJa };
        foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.StartsWith('{'))
            {
                ReadHeadTemplate(entry, line);
                continue;
            }

            if (line.StartsWith("#*", StringComparison.Ordinal) || line.StartsWith("##*", StringComparison.Ordinal) || line.StartsWith("#:", StringComparison.Ordinal))
            {
                var example = ReadExample(line);
                if (example is not null && block.Examples.Count < 6)
                {
                    block.Examples.Add(example.Value);
                }

                continue;
            }

            if (!DefinitionLineRegex().IsMatch(line))
            {
                continue;
            }

            var content = line.TrimStart('#').Trim();
            var isForm = false;
            foreach (var (_, _, t) in Template.FindAll(content))
            {
                var formOf = Wikitext.FormOf.Read(t);
                if (formOf is not null)
                {
                    isForm = true;
                    foreach (var set in formOf.Value.TagSets)
                    {
                        entry.FormOf.Add(new ParsedFormOf(formOf.Value.Lemma, set, posJa));
                    }
                }
            }

            // 「走る。cf.walk.」の参照部分は語義ではないので落とす
            var text = SeeAlsoRegex().Replace(WikitextRenderer.Render(content), "").TrimEnd('。', ' ');
            if (!isForm)
            {
                block.OwnDefinitions++;
            }

            if (text.Length > 0 && block.Definitions.Count < 12)
            {
                block.Definitions.Add(text);
            }
        }

        if (block.Definitions.Count > 0)
        {
            entry.PosBlocks.Add(block);
        }
    }

    private static void ReadHeadTemplate(ParsedEntry entry, string line)
    {
        foreach (var (_, _, t) in Template.FindAll(line))
        {
            if (t.Name == "ru-verb")
            {
                entry.Reading ??= t.Arg(0);
                var aspect = t.Arg(1);
                if (aspect is "impf" or "pf")
                {
                    entry.Aspect ??= aspect;
                    var partner = aspect == "impf" ? t.Named_("pf") : t.Named_("impf");
                    if (partner.Length > 0)
                    {
                        entry.AspectPartner ??= partner;
                    }
                }
            }
        }
    }

    private static (string, string)? ReadExample(string line)
    {
        foreach (var (_, _, t) in Template.FindAll(line))
        {
            if (t.Name is "ux" or "uxi" or "usex")
            {
                var text = WikitextRenderer.Render(t.Arg(1));
                var translation = WikitextRenderer.Render(t.Arg(2));
                return text.Length > 0 ? (text, translation) : null;
            }

            if (t.Name is "ZHsim" or "ZHtra" or "zh-x")
            {
                // {{ZHsim|我昨天去'''了'''公园。}}　きのう公園に行った。
                var text = WikitextRenderer.Render(t.Arg(0));
                var after = line[(line.IndexOf(t.Raw, StringComparison.Ordinal) + t.Raw.Length)..];
                var translation = WikitextRenderer.Render(after).Trim('　', ' ');
                return text.Length > 0 ? (text, translation) : null;
            }
        }

        return null;
    }

    private static string StripLists(string body) =>
        string.Join('\n', body.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimStart('*', ':', ' ')));

    [GeneratedRegex(@"^#{1,2}(?![:*#])\s*\S")]
    private static partial Regex DefinitionLineRegex();

    [GeneratedRegex(@"[。\s]*(cf\.|参照[:：]|→).*$", RegexOptions.IgnoreCase)]
    private static partial Regex SeeAlsoRegex();

    [GeneratedRegex(@"\s*\d+$")]
    private static partial Regex NumberSuffixRegex();

    [GeneratedRegex(@"^\{\{(?<name>[^|}]+)(\|[^}]*)?\}\}$")]
    private static partial Regex TemplateHeadingRegex();
}
