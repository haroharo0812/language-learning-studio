using System.Text;
using System.Text.RegularExpressions;

namespace LangStudio.Core.Wikitext;

/// <summary>
/// ウィキテキストを読める平文にする。テンプレートは「語義・語源の説明に必要なもの」だけ展開し、
/// 分からないテンプレートは消す（でたらめに展開しない）。英語版・日本語版の両方のテンプレートを扱う。
/// </summary>
public static partial class WikitextRenderer
{
    // 語源の連鎖を作るテンプレート（言語名 + 語形 + 意味）
    private static readonly HashSet<string> EtymologyTemplates = new(StringComparer.OrdinalIgnoreCase)
    {
        "inh", "inh+", "inh-lite", "der", "der+", "der-lite", "bor", "bor+", "lbor", "slbor", "obor", "ubor", "uder", "cal", "cal+",
        "calque", "sl", "semantic loan", "psm", "translit", "learned borrowing", "borrowed", "inherited", "derived", "cog", "cognate",
        "ncog", "noncog", "noncognate", "desc",
    };

    // 意味を持たないので消すテンプレート
    private static readonly HashSet<string> Dropped = new(StringComparer.OrdinalIgnoreCase)
    {
        "root", "etymon", "wikidata lexeme", "swp", "wp", "wikipedia", "also", "minitoc", "picdic", "rfe", "rfv", "rfd", "rfc",
        "attention", "senseno", "audio", "音声", "IPA", "IPAchar", "SAMPA", "X-SAMPA", "AHD", "enPR", "rhymes", "hyph", "hyphenation",
        "homophones", "homophone", "a", "accent", "stub", "-", "top", "bottom", "mid", "rel-top", "rel-bottom", "der-top", "der-bottom",
        "kana-DEFAULTSORT", "DEFAULTSORT", "zh-forms", "zh-wp", "Han etym", "zh-pron", "cmn-pron", "ru-IPA", "zh-cat", "ref",
        "C", "c", "topics", "cln", "catlangname", "defdate", "dated", "nb...", "rfdef", "rfex", "rfquote", "rfquotek", "no entry",
    };

    /// <summary>平文にする。</summary>
    public static string Render(string wikitext)
    {
        if (string.IsNullOrEmpty(wikitext))
        {
            return "";
        }

        var text = CommentRegex().Replace(wikitext, "");
        text = RefRegex().Replace(text, "");
        text = RefSelfClosingRegex().Replace(text, "");
        text = BreakRegex().Replace(text, " ");
        text = RenderTemplates(text);
        text = RenderLinks(text);
        text = HtmlTagRegex().Replace(text, "");
        text = text.Replace("'''", "", StringComparison.Ordinal).Replace("''", "", StringComparison.Ordinal);
        text = text.Replace("&nbsp;", " ", StringComparison.Ordinal).Replace("&amp;", "&", StringComparison.Ordinal)
            .Replace("&lt;", "<", StringComparison.Ordinal).Replace("&gt;", ">", StringComparison.Ordinal);
        text = EmptyParenRegex().Replace(text, "");
        text = SpacesRegex().Replace(text, " ");
        text = SpaceBeforePunctuationRegex().Replace(text, "$1");
        text = LonePeriodRegex().Replace(text, "$1");
        return text.Trim();
    }

    private static string RenderTemplates(string text)
    {
        if (!text.Contains("{{", StringComparison.Ordinal))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        var last = 0;
        foreach (var (start, length, template) in Template.FindAll(text))
        {
            builder.Append(text, last, start - last);
            builder.Append(RenderTemplate(template));
            last = start + length;
        }

        builder.Append(text, last, text.Length - last);
        return builder.ToString();
    }

    private static string R(string text) => Render(text);

    private static string RenderTemplate(Template t)
    {
        var name = t.Name.Trim();
        if (name.Length == 0 || name.StartsWith('#'))
        {
            return "";
        }

        if (Dropped.Contains(name) || name.StartsWith("quote-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("R:", StringComparison.Ordinal) || name.StartsWith("cite", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("-IPA", StringComparison.Ordinal) || name.EndsWith("-pron", StringComparison.Ordinal)
            || name.EndsWith("-cat", StringComparison.Ordinal))
        {
            return "";
        }

        if (EtymologyTemplates.Contains(name))
        {
            return RenderEtymologyLink(t, name);
        }

        switch (name)
        {
            case "m" or "l" or "l-self" or "ll" or "mention" or "link" or "m-self":
                // {{m|言語|語|表示|意味}}
                return R(FirstNonEmpty(t.Arg(2), t.Arg(1))) + Gloss(FirstNonEmpty(t.Named_("t"), t.Named_("gloss"), t.Arg(3)));

            case "zh-l" or "och-l" or "ltc-l" or "ja-l":
            {
                // {{zh-l|*了戾}} {{zh-l|了/le}}：1 番目が語（* は「この語形の項目へのリンク」の印）
                var word = t.Arg(0).TrimStart('*');
                var slash = word.IndexOf('/', StringComparison.Ordinal);
                return R(slash > 0 ? word[..slash] : word);
            }

            case "m+" or "l+":
                return LanguageNames.NameJa(t.Arg(0)) + " " + R(FirstNonEmpty(t.Arg(2), t.Arg(1))) + Gloss(FirstNonEmpty(t.Named_("t"), t.Arg(3)));

            case "lb" or "lbl" or "label" or "tlb" or "タグ" or "ラベル" or "context" or "cx" or "term-label" or "tag":
            {
                var labels = (name is "context" or "cx" ? t.Positional : t.Positional.Skip(1))
                    .Select(a => a.Trim())
                    .Where(a => a.Length > 0 && a is not ("_" or "or" or "and" or "," or "lang") && !a.Contains('='))
                    .Select(R);
                var joined = string.Join("・", labels);
                return joined.Length == 0 ? "" : "（" + joined + "）";
            }

            case "gloss" or "gl" or "q" or "qual" or "qualifier" or "i" or "qf" or "sense" or "s" or "n-g" or "ngd" or "n-g-lite" or "non-gloss" or "non-gloss definition":
            {
                var inner = R(string.Join(", ", t.Positional.Where(p => p.Trim().Length > 0)));
                if (inner.Length == 0)
                {
                    return "";
                }

                return name is "n-g" or "ngd" or "n-g-lite" or "non-gloss" or "non-gloss definition" ? inner : "（" + inner + "）";
            }

            case "w" or "pedia" or "lw" or "W":
            {
                if (name == "lw")
                {
                    return R(FirstNonEmpty(t.Arg(2), t.Arg(1)));
                }

                return R(FirstNonEmpty(t.Arg(1), t.Arg(0)));
            }

            case "lang" or "zh-ts" or "ZHsim" or "ZHtra" or "zhchars" or "nowrap" or "small" or "smallcaps" or "sup" or "sub":
                return name is "lang" ? R(t.Arg(1)) : R(t.Arg(0));

            case "ux" or "uxi" or "usex" or "zh-x" or "zh-q" or "zh-co" or "ja-usex":
                return name is "zh-x" or "zh-q" or "zh-co" ? R(t.Arg(0)).Replace(" ", "", StringComparison.Ordinal) : R(t.Arg(1));

            case "zh-mw":
                return "";

            case "zh-see" or "zh-alt-form" or "zh-altname":
                return R(t.Arg(0));

            case "おくりがな" or "おくりがな2" or "okurigana":
                return t.Arg(0) + t.Arg(2);

            case "ruby" or "ふりがな" or "rubyH":
                return R(t.Arg(0));

            case "etyl":
                return LanguageNames.NameJa(t.Arg(0));

            case "L":
                return LanguageNames.NameJa(t.Arg(0));

            case "kyujitai of":
                return R(t.Arg(0)) + " の旧字体";

            case "taxlink" or "vern" or "taxfmt":
                return R(t.Arg(0));

            case "abbreviation of" or "abbr of" or "initialism of" or "acronym of":
                return R(FirstNonEmpty(t.Arg(2), t.Arg(1))) + " の略";

            case "alternative form of" or "alt form" or "alt form of" or "alternative spelling of" or "alt sp" or "standard spelling of":
                return R(FirstNonEmpty(t.Arg(2), t.Arg(1))) + " の異形";

            case "synonym of" or "syn of":
                return R(FirstNonEmpty(t.Arg(2), t.Arg(1))) + " の同義語";

            case "short for" or "clipping of":
                return R(FirstNonEmpty(t.Arg(2), t.Arg(1))) + " の短縮形";

            case "diminutive of" or "dim of":
                return R(FirstNonEmpty(t.Arg(2), t.Arg(1))) + " の指小形";

            case "contraction of" or "contr of":
                return R(FirstNonEmpty(t.Arg(2), t.Arg(1))) + " の縮約形";

            case "compound" or "com" or "af" or "affix" or "suffix" or "prefix" or "confix" or "blend":
                return string.Join(" + ", t.Positional.Skip(1).Where(p => p.Trim().Length > 0).Select(R));

            case "doublet":
                return "（" + string.Join("、", t.Positional.Skip(1).Where(p => p.Trim().Length > 0).Select(R)) + " と二重語）";

            case "onomatopoeic" or "onom":
                return "擬音語";
        }

        var formOf = FormOf.Describe(t);
        if (formOf is not null)
        {
            return formOf;
        }

        // {{en}} {{ru}} のような言語名のテンプレート（日本語版）
        if (LanguageNames.IsKnown(name))
        {
            return LanguageNames.NameJa(name);
        }

        // 品詞名のテンプレート（日本語版 {{verb}} など）は見出しで別に扱うので、本文では消す
        return "";
    }

    private static string RenderEtymologyLink(Template t, string name)
    {
        string lang;
        string word;
        string alt;
        string gloss;
        if (name is "cog" or "cognate" or "ncog" or "noncog" or "noncognate" or "desc")
        {
            lang = t.Arg(0);
            word = t.Arg(1);
            alt = t.Arg(2);
            gloss = FirstNonEmpty(t.Named_("t"), t.Named_("gloss"), t.Arg(3));
        }
        else
        {
            lang = t.Arg(1);
            word = t.Arg(2);
            alt = t.Arg(3);
            gloss = FirstNonEmpty(t.Named_("t"), t.Named_("gloss"), t.Arg(4));
        }

        var shown = R(FirstNonEmpty(alt, word));
        var langName = LanguageNames.NameJa(lang);
        if (shown.Length == 0 || shown == "-")
        {
            return langName;
        }

        return langName + " " + shown + Gloss(gloss);
    }

    private static string Gloss(string gloss)
    {
        var text = R(gloss);
        return text.Length == 0 ? "" : "（“" + text + "”）";
    }

    internal static string FirstNonEmpty(params string[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";

    /// <summary>[[…]] のリンクと [http… 表示] の外部リンクを表示文字にする。ファイル・カテゴリは消す。</summary>
    public static string RenderLinks(string text)
    {
        if (!text.Contains('[', StringComparison.Ordinal))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        var i = 0;
        while (i < text.Length)
        {
            if (i + 1 < text.Length && text[i] == '[' && text[i + 1] == '[')
            {
                var end = FindLinkEnd(text, i);
                if (end < 0)
                {
                    builder.Append(text, i, text.Length - i);
                    break;
                }

                var inner = text.Substring(i + 2, end - i - 2);
                builder.Append(RenderLink(inner));
                i = end + 2;
                continue;
            }

            if (text[i] == '[' && i + 5 < text.Length && text.AsSpan(i + 1).StartsWith("http", StringComparison.Ordinal))
            {
                var close = text.IndexOf(']', i);
                if (close > 0)
                {
                    var inner = text.Substring(i + 1, close - i - 1);
                    var space = inner.IndexOf(' ', StringComparison.Ordinal);
                    builder.Append(space > 0 ? inner[(space + 1)..] : "");
                    i = close + 1;
                    continue;
                }
            }

            builder.Append(text[i]);
            i++;
        }

        return builder.ToString();
    }

    private static string RenderLink(string inner)
    {
        var lower = inner.TrimStart().ToLowerInvariant();
        if (lower.StartsWith("file:", StringComparison.Ordinal) || lower.StartsWith("image:", StringComparison.Ordinal)
            || lower.StartsWith("category:", StringComparison.Ordinal) || lower.StartsWith("ファイル:", StringComparison.Ordinal)
            || lower.StartsWith("画像:", StringComparison.Ordinal) || lower.StartsWith("カテゴリ:", StringComparison.Ordinal)
            || lower.StartsWith("thesaurus:", StringComparison.Ordinal))
        {
            return "";
        }

        var parts = Template.SplitTopLevel(inner, '|');
        var shown = parts.Count > 1 ? parts[^1] : parts[0];
        if (parts.Count == 1)
        {
            // [[w:ja:英語|…]] でない単純なリンクの「#English」などを外す
            var hash = shown.IndexOf('#', StringComparison.Ordinal);
            if (hash > 0)
            {
                shown = shown[..hash];
            }

            var colon = shown.LastIndexOf(':');
            if (colon > 0 && colon < shown.Length - 1 && shown[..colon].All(c => char.IsLetter(c) || c == ':'))
            {
                shown = shown[(colon + 1)..];
            }
        }

        return RenderLinks(shown);
    }

    private static int FindLinkEnd(string text, int start)
    {
        var depth = 0;
        for (var i = start; i < text.Length - 1; i++)
        {
            if (text[i] == '[' && text[i + 1] == '[')
            {
                depth++;
                i++;
            }
            else if (text[i] == ']' && text[i + 1] == ']')
            {
                depth--;
                if (depth == 0)
                {
                    return i;
                }

                i++;
            }
        }

        return -1;
    }

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentRegex();

    [GeneratedRegex(@"<ref[^>/]*>.*?</ref>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex RefRegex();

    [GeneratedRegex(@"<ref[^>]*/>", RegexOptions.IgnoreCase)]
    private static partial Regex RefSelfClosingRegex();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakRegex();

    [GeneratedRegex(@"</?[a-zA-Z][^>]*>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"[ \t ]{2,}")]
    private static partial Regex SpacesRegex();

    [GeneratedRegex(@"\s+([,.;:、。）])")]
    private static partial Regex SpaceBeforePunctuationRegex();

    [GeneratedRegex(@"[（(]\s*[）)]")]
    private static partial Regex EmptyParenRegex();

    // テンプレートを消した跡に残る「。.」「 .」（文末の句点の重なり）
    [GeneratedRegex(@"([。.])\s*\.(?=\s|$)")]
    private static partial Regex LonePeriodRegex();
}
