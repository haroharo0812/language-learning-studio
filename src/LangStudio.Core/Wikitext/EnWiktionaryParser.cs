using System.Text.RegularExpressions;
using LangStudio.Core.Models;

namespace LangStudio.Core.Wikitext;

/// <summary>英語版ウィクショナリー（en.wiktionary.org）の 1 ページから、指定言語の節を読み取る。</summary>
public static partial class EnWiktionaryParser
{
    public const string Site = "en.wiktionary.org";

    private static readonly Dictionary<string, string> PosNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Noun"] = "名詞", ["Proper noun"] = "固有名詞", ["Verb"] = "動詞", ["Adjective"] = "形容詞", ["Adverb"] = "副詞",
        ["Pronoun"] = "代名詞", ["Preposition"] = "前置詞", ["Postposition"] = "後置詞", ["Conjunction"] = "接続詞",
        ["Particle"] = "助詞", ["Interjection"] = "間投詞", ["Numeral"] = "数詞", ["Number"] = "数詞", ["Determiner"] = "限定詞",
        ["Article"] = "冠詞", ["Classifier"] = "量詞", ["Phrase"] = "成句", ["Prepositional phrase"] = "前置詞句", ["Idiom"] = "慣用句",
        ["Proverb"] = "ことわざ", ["Contraction"] = "縮約形", ["Suffix"] = "接尾辞", ["Prefix"] = "接頭辞", ["Participle"] = "分詞",
        ["Predicative"] = "述語", ["Definitions"] = "語義", ["Affix"] = "接辞", ["Letter"] = "文字", ["Symbol"] = "記号",
        ["Abbreviation"] = "略語", ["Initialism"] = "略語", ["Acronym"] = "略語", ["Interfix"] = "接合辞", ["Circumfix"] = "接周辞",
    };

    /// <summary>ページ本文から言語の節を読み取る。節が無ければ null。</summary>
    public static ParsedEntry? Parse(string title, string wikitext, Lang lang)
    {
        var heading = lang.WiktionaryHeading();
        var body = WikiSections.FindLevel2(wikitext, h => h.Equals(heading, StringComparison.OrdinalIgnoreCase));
        if (body is null)
        {
            return null;
        }

        var entry = new ParsedEntry { Lang = lang, Title = title, Site = Site };
        foreach (var (_, template) in TopTemplates(body))
        {
            ReadHeadTemplate(entry, template);
        }

        foreach (var section in WikiSections.Split(body))
        {
            var name = NumberSuffixRegex().Replace(section.Heading, "").Trim();
            if (name.Length == 0)
            {
                continue;
            }

            if (name.Equals("Etymology", StringComparison.OrdinalIgnoreCase))
            {
                ReadEtymology(entry, section.Body);
            }
            else if (name.Equals("Glyph origin", StringComparison.OrdinalIgnoreCase))
            {
                entry.GlyphOrigin ??= RenderGlyphOrigin(section.Body);
            }
            else if (name.Equals("Pronunciation", StringComparison.OrdinalIgnoreCase))
            {
                ReadPronunciation(entry, section.Body);
            }
            else if (PosNames.TryGetValue(name, out var posJa))
            {
                ReadPos(entry, posJa, section.Body);
            }
        }

        return entry;
    }

    private static IEnumerable<(int Start, Template Template)> TopTemplates(string body)
    {
        foreach (var (start, _, template) in Template.FindAll(body))
        {
            yield return (start, template);
        }
    }

    private static void ReadHeadTemplate(ParsedEntry entry, Template t)
    {
        switch (t.Name)
        {
            case "zh-see":
                entry.SeeTitle ??= t.Arg(0);
                break;
            case "zh-forms":
                var simplified = t.Named_("s");
                if (simplified.Length > 0)
                {
                    entry.Simplified ??= simplified;
                    entry.Traditional ??= entry.Title;
                }

                var traditional = t.Named_("t");
                if (traditional.Length > 0)
                {
                    entry.Traditional ??= traditional;
                }

                break;
            case "ru-verb":
                entry.Reading ??= t.Arg(0);
                var aspect = t.Arg(1);
                if (aspect is "impf" or "pf" or "both")
                {
                    entry.Aspect ??= aspect;
                    var partner = aspect == "impf" ? t.Named_("pf") : t.Named_("impf");
                    if (partner.Length > 0)
                    {
                        entry.AspectPartner ??= partner.Replace(",", "、", StringComparison.Ordinal);
                    }
                }

                break;
            case "ru-noun+" or "ru-proper noun+" or "ru-adj" or "ru-adv" or "ru-noun":
                var head = t.Arg(0);
                if (head.Length > 0 && !head.Contains('<', StringComparison.Ordinal))
                {
                    entry.Reading ??= head;
                }

                break;
            case "head":
                var stressed = t.Named_("head");
                if (stressed.Length > 0 && entry.Lang == Lang.Ru)
                {
                    entry.Reading ??= stressed;
                }

                var gender = t.Named_("g");
                if (gender.Length > 0)
                {
                    entry.Gender ??= gender.Split('-')[0];
                }

                break;
        }
    }

    private static void ReadEtymology(ParsedEntry entry, string body)
    {
        var text = WikitextRenderer.Render(body);
        if (text.Length > 0)
        {
            entry.Etymologies.Add(text);
        }

        var chain = EtymologyChain.Build(entry.Title, body);
        if (chain.Length > 0)
        {
            entry.EtymologyChains.Add(chain);
        }

        foreach (var kind in EtymologyChain.DetectOriginKinds(body))
        {
            if (!entry.OriginKinds.Contains(kind))
            {
                entry.OriginKinds.Add(kind);
            }
        }
    }

    private static string RenderGlyphOrigin(string body)
    {
        var parts = new List<string>();
        foreach (var (_, _, t) in Template.FindAll(body))
        {
            if (t.Name is "Han compound" or "Han simp" or "Han simplification")
            {
                var described = EtymologyChain.DescribeHanCompound(t);
                if (described.Length > 0)
                {
                    parts.Add(described);
                }
            }
        }

        var text = WikitextRenderer.Render(body);
        if (text.Length > 0)
        {
            parts.Add(text);
        }

        return string.Join(" ", parts).Trim();
    }

    private static void ReadPronunciation(ParsedEntry entry, string body)
    {
        foreach (var (_, _, t) in Template.FindAll(body))
        {
            switch (t.Name)
            {
                case "zh-pron":
                    var mandarin = t.Named_("m");
                    if (mandarin.Length > 0 && entry.Reading is null)
                    {
                        entry.Reading = string.Join(", ", mandarin.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0 && !p.Contains('=')));
                    }

                    break;
                case "ru-IPA":
                    if (entry.Reading is null && t.Arg(0).Length > 0)
                    {
                        entry.Reading = t.Arg(0);
                    }

                    break;
                case "IPA":
                    if (entry.Lang == Lang.En && entry.Reading is null)
                    {
                        var ipa = t.Arg(1);
                        if (ipa.StartsWith('/'))
                        {
                            entry.Reading = ipa;
                        }
                    }

                    break;
            }
        }
    }

    private static void ReadPos(ParsedEntry entry, string posJa, string body)
    {
        var block = new ParsedPos { PosJa = posJa };
        foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.StartsWith('{') && block.Definitions.Count == 0)
            {
                foreach (var (_, _, t) in Template.FindAll(line))
                {
                    ReadHeadTemplate(entry, t);
                }

                continue;
            }

            if (line.StartsWith("#:", StringComparison.Ordinal) || line.StartsWith("##:", StringComparison.Ordinal))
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
            var marginal = IsMarginal(content);
            foreach (var (_, _, t) in Template.FindAll(content))
            {
                var formOf = Wikitext.FormOf.Read(t);
                if (formOf is not null)
                {
                    // 古語・方言・非標準の変化形（book が bake の方言の過去形、など）は解析に使わない
                    isForm = true;
                    if (marginal)
                    {
                        continue;
                    }

                    foreach (var set in formOf.Value.TagSets)
                    {
                        entry.FormOf.Add(new ParsedFormOf(formOf.Value.Lemma, set, posJa));
                    }
                }
            }

            var text = WikitextRenderer.Render(content);

            // 古語・方言だけの語義は「本来の語義」に数えない（went の古い名詞「道」など）
            if (!isForm && !marginal)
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

    private static (string, string)? ReadExample(string line)
    {
        foreach (var (_, _, t) in Template.FindAll(line))
        {
            if (t.Name is "ux" or "uxi" or "usex")
            {
                var text = WikitextRenderer.Render(t.Arg(1));
                var translation = WikitextRenderer.Render(WikitextRenderer.FirstNonEmpty(t.Named_("t"), t.Named_("translation"), t.Arg(2)));
                return text.Length > 0 ? (text, translation) : null;
            }

            if (t.Name is "zh-x")
            {
                var text = WikitextRenderer.Render(t.Arg(0)).Replace(" ", "", StringComparison.Ordinal);
                return text.Length > 0 ? (text, WikitextRenderer.Render(t.Arg(1))) : null;
            }
        }

        return null;
    }

    private static readonly HashSet<string> MarginalLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "obsolete", "archaic", "dialectal", "dialect", "nonstandard", "non-standard", "rare", "eye dialect", "misspelling", "proscribed",
        "Scotland", "Northern England", "Southern US", "AAVE", "Early Modern", "poetic", "pre-reform", "historical",
    };

    /// <summary>語義の行に古語・方言などのラベルが付いているか。</summary>
    internal static bool IsMarginal(string definition)
    {
        foreach (var (_, _, t) in Template.FindAll(definition))
        {
            if (t.Name is "lb" or "lbl" or "label" or "tlb" && t.Positional.Skip(1).Any(l => MarginalLabels.Contains(l.Trim())))
            {
                return true;
            }

            if (t.Name.StartsWith("obsolete", StringComparison.OrdinalIgnoreCase) || t.Name.StartsWith("archaic", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // "# 定義"・"## 下位の定義"（"#:" "#*" は例文・引用）
    [GeneratedRegex(@"^#{1,2}(?![:*#])\s*\S")]
    private static partial Regex DefinitionLineRegex();

    [GeneratedRegex(@"\s+\d+$")]
    private static partial Regex NumberSuffixRegex();
}
