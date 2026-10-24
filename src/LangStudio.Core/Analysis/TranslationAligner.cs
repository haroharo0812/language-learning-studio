using System.Text.RegularExpressions;
using LangStudio.Core.Models;
using LangStudio.Core.Text;

namespace LangStudio.Core.Analysis;

/// <summary>原文の 1 語と、和訳の中で対応していそうな部分。</summary>
public sealed record WordAlignment(int TokenIndex, string JapaneseText, int JapaneseStart, string Method);

/// <summary>
/// 原文の語と和訳の対応を探す。辞書の日本語の語義（日本語版ウィクショナリー由来）や同梱の基本語の意味を和訳の中から探し、
/// 中国語は漢字の対応（简体字 → 日本の字）も使う。見つかった位置から語順の入れ替えや助詞を読み取るのに使う。
/// </summary>
public static partial class TranslationAligner
{
    public static List<WordAlignment> Align(AnalyzedSentence sentence, string japanese)
    {
        var results = new List<WordAlignment>();
        var used = new bool[japanese.Length];
        var words = sentence.Words.Where(t => t.Analyses.Count > 0 || t.Lexeme is not null).ToList();

        // 長い候補から先に当てる（「学習する」が「学」より先）
        var candidates = new List<(Token Token, string Key, string Method)>();
        foreach (var token in words)
        {
            foreach (var (key, method) in KeysFor(sentence.Lang, token))
            {
                candidates.Add((token, key, method));
            }
        }

        // 同じ長さなら、辞書の和訳 → 基本語の意味 → 漢字の対応 の順に確かなものを先に当てる
        static int Priority(string method) => method switch
        {
            "辞書の和訳" => 0,
            "同梱の基本語の意味" => 1,
            _ => 2,
        };

        foreach (var (token, key, method) in candidates.OrderByDescending(c => c.Key.Length).ThenBy(c => Priority(c.Method)).ThenBy(c => c.Token.Index))
        {
            if (results.Any(r => r.TokenIndex == token.Index))
            {
                continue;
            }

            var index = FindFree(japanese, key, used);
            if (index < 0)
            {
                continue;
            }

            for (var i = index; i < index + key.Length; i++)
            {
                used[i] = true;
            }

            results.Add(new WordAlignment(token.Index, key, index, method));
        }

        return results.OrderBy(r => r.TokenIndex).ToList();
    }

    /// <summary>この語について和訳の中で探す文字列（長いもの・確かなものから）。</summary>
    internal static IEnumerable<(string Key, string Method)> KeysFor(Lang lang, Token token)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // 中国語: 同じ漢字の語（简体字を日本の字にして探す）。訳語の候補より先に出し、同じ文字列なら「漢字の対応」とする
        if (lang == Lang.Zh && token.Surface.All(TextKeys.IsHan))
        {
            var japaneseForm = KanjiMap.ToJapanese(token.Surface);
            if (seen.Add(japaneseForm))
            {
                yield return (japaneseForm, "漢字の対応");
            }
        }

        var glosses = new List<(string Gloss, string Method)>();
        if (token.Lexeme is not null)
        {
            foreach (var sense in token.Lexeme.Senses.Where(s => s.GlossLang == "ja"))
            {
                glosses.Add((sense.Gloss, "辞書の和訳"));
            }

            if (!string.IsNullOrEmpty(token.Lexeme.GlossJa))
            {
                glosses.Add((token.Lexeme.GlossJa!, "辞書の和訳"));
            }
        }

        foreach (var analysis in token.Analyses.Where(a => a.GlossJa is not null))
        {
            glosses.Add((analysis.GlossJa!, "同梱の基本語の意味"));
        }

        var lemmaGloss = token.Best is null ? null : CoreLexicon.GlossOfLemma(lang, token.Best.LemmaKey);
        if (lemmaGloss is not null)
        {
            glosses.Add((lemmaGloss, "同梱の基本語の意味"));
        }

        foreach (var (gloss, method) in glosses)
        {
            foreach (var term in SplitGloss(gloss))
            {
                foreach (var key in Variants(term))
                {
                    if (seen.Add(key))
                    {
                        yield return (key, method);
                    }
                }
            }
        }
    }

    /// <summary>「走る、駆ける；（液体が）流れる」→ 走る / 駆ける / 流れる。</summary>
    internal static IEnumerable<string> SplitGloss(string gloss)
    {
        var text = ParenRegex().Replace(gloss, "");
        foreach (var part in SeparatorRegex().Split(text))
        {
            var term = part.Trim().Trim('〜', '～', '…', '。', ' ', '　', '「', '」').Replace("〜", "", StringComparison.Ordinal).Replace("～", "", StringComparison.Ordinal);
            // 仮名 1 字（「に」「を」など）は助詞と区別できないので探さない
            if (term.Length > 0 && term.Length <= 12 && term.Any(c => TextKeys.IsHan(c) || TextKeys.IsKana(c)) && !(term.Length < 2 && term.All(TextKeys.IsKana)))
            {
                yield return term;
            }
        }
    }

    /// <summary>
    /// 1 つの日本語の語義から、和訳の中で探す形を作る。
    /// 走る → 走る・走（活用しても当たるように語幹の漢字）、学習する → 学習する・学習、きれい → きれい。
    /// </summary>
    internal static IEnumerable<string> Variants(string term)
    {
        yield return term;
        foreach (var suffix in new[] { "する", "です", "だ", "な", "の", "に" })
        {
            if (term.Length > suffix.Length + 1 && term.EndsWith(suffix, StringComparison.Ordinal))
            {
                yield return term[..^suffix.Length];
            }
        }

        // 先頭の漢字の並び（送り仮名を外した語幹）
        var stem = new string(term.TakeWhile(TextKeys.IsHan).ToArray());
        if (stem.Length > 0 && stem.Length < term.Length)
        {
            yield return stem;
        }

        // 平仮名だけの動詞（する以外）は、最後の 1 字を外して活用に備える（たべる → たべ）
        if (stem.Length == 0 && term.Length >= 3 && term.All(c => c is >= 'ぁ' and <= 'ゖ') && "うくぐすつぬぶむるい".Contains(term[^1], StringComparison.Ordinal))
        {
            yield return term[..^1];
        }
    }

    private static int FindFree(string text, string key, bool[] used)
    {
        var start = 0;
        while (start <= text.Length - key.Length)
        {
            var index = text.IndexOf(key, start, StringComparison.Ordinal);
            if (index < 0)
            {
                return -1;
            }

            var free = true;
            for (var i = index; i < index + key.Length; i++)
            {
                if (used[i])
                {
                    free = false;
                    break;
                }
            }

            if (free)
            {
                return index;
            }

            start = index + 1;
        }

        return -1;
    }

    [GeneratedRegex(@"[（(][^）)]*[）)]")]
    private static partial Regex ParenRegex();

    [GeneratedRegex(@"[、，,;；/／・]")]
    private static partial Regex SeparatorRegex();
}
