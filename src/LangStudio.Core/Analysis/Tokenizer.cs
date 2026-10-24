using System.Text;
using LangStudio.Core.Models;
using LangStudio.Core.Text;

namespace LangStudio.Core.Analysis;

/// <summary>文を語に区切る。英語・ロシア語は空白と記号で、中国語は辞書の語で最長一致（前後両方向で少ない方）。</summary>
public static class Tokenizer
{
    private static readonly string[] EnglishClitics = ["n't", "'s", "'re", "'ve", "'ll", "'d", "'m"];

    public static List<Token> Tokenize(Lang lang, string text, Func<string, bool>? isChineseWord = null, int maxChineseWordLength = 8, Func<string, long>? chineseFrequency = null)
    {
        var tokens = lang == Lang.Zh ? TokenizeChinese(text, isChineseWord ?? (_ => false), maxChineseWordLength, chineseFrequency) : TokenizeAlphabetic(lang, text);
        for (var i = 0; i < tokens.Count; i++)
        {
            tokens[i].Index = i;
        }

        return tokens;
    }

    private static List<Token> TokenizeAlphabetic(Lang lang, string text)
    {
        var normalized = text.Replace('’', '\'').Replace('‘', '\'');
        var tokens = new List<Token>();
        var i = 0;
        while (i < normalized.Length)
        {
            var ch = normalized[i];
            if (char.IsWhiteSpace(ch))
            {
                i++;
                continue;
            }

            if (IsWordChar(ch))
            {
                var start = i;
                while (i < normalized.Length && (IsWordChar(normalized[i]) || IsInnerJoiner(normalized, i)))
                {
                    i++;
                }

                var word = normalized[start..i];
                if (lang == Lang.En)
                {
                    tokens.AddRange(SplitEnglishClitics(lang, word, start));
                }
                else
                {
                    tokens.Add(new Token { Surface = word, Key = TextKeys.Key(lang, word), Start = start, IsWord = true });
                }

                continue;
            }

            // 記号は 1 文字ずつ（… や — もそのまま）
            tokens.Add(new Token { Surface = ch.ToString(), Key = ch.ToString(), Start = i, IsWord = false });
            i++;
        }

        return tokens;
    }

    private static bool IsWordChar(char ch) => char.IsLetterOrDigit(ch) || ch == '́' || ch == '̀';

    // don't / Rostov-on-Don / какой-то の ' と -
    private static bool IsInnerJoiner(string text, int i) =>
        (text[i] == '\'' || text[i] == '-') && i > 0 && i + 1 < text.Length && char.IsLetter(text[i - 1]) && char.IsLetter(text[i + 1]);

    private static IEnumerable<Token> SplitEnglishClitics(Lang lang, string word, int start)
    {
        var lower = word.ToLowerInvariant();
        foreach (var clitic in EnglishClitics)
        {
            if (lower.EndsWith(clitic, StringComparison.Ordinal) && lower.Length > clitic.Length)
            {
                var stemLength = word.Length - clitic.Length;
                var stem = word[..stemLength];
                // can't → ca + n't は can + n't に、won't → wo + n't は will + n't にする（見出しは Key で正す）
                var stemKey = TextKeys.Key(lang, stem) switch
                {
                    "ca" => "can",
                    "wo" => "will",
                    "sha" => "shall",
                    var other => other,
                };
                yield return new Token { Surface = stem, Key = stemKey, Start = start, IsWord = true };
                yield return new Token { Surface = word[stemLength..], Key = clitic, Start = start + stemLength, IsWord = true };
                yield break;
            }
        }

        yield return new Token { Surface = word, Key = TextKeys.Key(lang, word), Start = start, IsWord = true };
    }

    /// <summary>
    /// 中国語の分かち書き。前から・後ろからの最長一致を両方やり、語数の少ない方（同数なら 1 字の語が少ない方）を採る。
    /// 辞書に無い字は 1 字ずつ。数字・ラテン文字の並びはまとめる。
    /// </summary>
    private static List<Token> TokenizeChinese(string text, Func<string, bool> isWord, int maxLength, Func<string, long>? frequency)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < text.Length)
        {
            var ch = text[i];
            if (char.IsWhiteSpace(ch))
            {
                i++;
                continue;
            }

            if (TextKeys.IsHan(ch))
            {
                var start = i;
                while (i < text.Length && TextKeys.IsHan(text[i]))
                {
                    i++;
                }

                var run = text[start..i];
                var words = frequency is null ? SegmentRun(run, isWord, maxLength) : SegmentByFrequency(run, isWord, maxLength, frequency);
                foreach (var (word, offset) in SplitGrammaticalSuffixes(words, isWord))
                {
                    tokens.Add(new Token { Surface = word, Key = word, Start = start + offset, IsWord = true });
                }

                continue;
            }

            if (char.IsLetterOrDigit(ch))
            {
                var start = i;
                while (i < text.Length && char.IsLetterOrDigit(text[i]) && !TextKeys.IsHan(text[i]))
                {
                    i++;
                }

                var word = text[start..i];
                tokens.Add(new Token { Surface = word, Key = word.ToLowerInvariant(), Start = start, IsWord = true });
                continue;
            }

            tokens.Add(new Token { Surface = ch.ToString(), Key = ch.ToString(), Start = i, IsWord = false });
            i++;
        }

        return tokens;
    }

    internal static List<(string Word, int Offset)> SegmentRun(string run, Func<string, bool> isWord, int maxLength)
    {
        var forward = new List<(string, int)>();
        var i = 0;
        while (i < run.Length)
        {
            var length = Math.Min(maxLength, run.Length - i);
            while (length > 1 && !isWord(run.Substring(i, length)))
            {
                length--;
            }

            forward.Add((run.Substring(i, length), i));
            i += length;
        }

        var backward = new List<(string, int)>();
        var end = run.Length;
        while (end > 0)
        {
            var length = Math.Min(maxLength, end);
            while (length > 1 && !isWord(run.Substring(end - length, length)))
            {
                length--;
            }

            backward.Insert(0, (run.Substring(end - length, length), end - length));
            end -= length;
        }

        if (backward.Count < forward.Count)
        {
            return backward;
        }

        if (backward.Count == forward.Count)
        {
            var singlesForward = forward.Count(w => w.Item1.Length == 1);
            var singlesBackward = backward.Count(w => w.Item1.Length == 1);
            return singlesBackward < singlesForward ? backward : forward;
        }

        return forward;
    }

    /// <summary>頻度表の総数を引くためのキー。</summary>
    public const string FrequencyTotalKey = "\u0000total";

    /// <summary>
    /// 頻度による分かち書き（ビタビ法）。語のコスト = -log(出現回数 / 総数)。頻度表に無い辞書の語は出現 0.5 回として扱う
    /// （CC-CEDICT にある「我去」のような俗語より、「我」「去」と分ける方が安くなる）。辞書に無い字は 1 字ずつで高いコスト。
    /// </summary>
    internal static List<(string Word, int Offset)> SegmentByFrequency(string run, Func<string, bool> isWord, int maxLength, Func<string, long> frequency)
    {
        var total = Math.Max(frequency(FrequencyTotalKey), 1_000_000);
        double Cost(string word, bool known)
        {
            var count = frequency(word);
            if (count > 0)
            {
                return -Math.Log(count / (double)total);
            }

            return known ? -Math.Log(0.5 / total) : -Math.Log(0.1 / total);
        }

        var best = new double[run.Length + 1];
        var back = new int[run.Length + 1];
        Array.Fill(best, double.PositiveInfinity);
        best[0] = 0;
        for (var end = 1; end <= run.Length; end++)
        {
            for (var length = 1; length <= Math.Min(maxLength, end); length++)
            {
                var start = end - length;
                if (double.IsPositiveInfinity(best[start]))
                {
                    continue;
                }

                // 複数字の語は辞書にあるものだけ（頻度表は字幕を機械で分けたもので、「本书」「放在」のような句も入っている）
                var word = run.Substring(start, length);
                var known = isWord(word);
                if (length > 1 && !known)
                {
                    continue;
                }

                var cost = best[start] + Cost(word, known);
                if (cost < best[end])
                {
                    best[end] = cost;
                    back[end] = start;
                }
            }
        }

        var result = new List<(string, int)>();
        for (var end = run.Length; end > 0; end = back[end])
        {
            result.Insert(0, (run.Substring(back[end], end - back[end]), back[end]));
        }

        return result;
    }

    // 1 語として辞書にあっても、文法の上では分けて扱いたいもの（去过 → 去＋过、看看 → 看＋看）。分けない語の例外
    private static readonly HashSet<string> KeepWhole = new(StringComparer.Ordinal)
    {
        "为了", "除了", "算了", "罢了", "得了", "好了", "对了", "了了", "不过", "难过", "经过", "通过", "超过", "错过", "越过", "路过", "度过",
        "穿过", "跳过", "放过", "随着", "顺着", "沿着", "朝着", "向着", "为着", "接着", "意味着", "跟着", "本着", "睡着",
        "常常", "天天", "人人", "渐渐", "慢慢", "爸爸", "妈妈", "哥哥", "姐姐", "弟弟", "妹妹", "奶奶", "爷爷", "宝宝", "星星", "刚刚",
        "往往", "偏偏", "仅仅", "明明", "谢谢", "太太", "叔叔", "舅舅", "姥姥", "娃娃",
    };

    internal static IEnumerable<(string Word, int Offset)> SplitGrammaticalSuffixes(IEnumerable<(string Word, int Offset)> words, Func<string, bool> isWord)
    {
        foreach (var (word, offset) in words)
        {
            if (word.Length >= 2 && !KeepWhole.Contains(word))
            {
                var last = word[^1];
                var stem = word[..^1];
                if (last is '了' or '过' or '着' && (isWord(stem) || CoreLexicon.Contains(Lang.Zh, stem)))
                {
                    yield return (stem, offset);
                    yield return (last.ToString(), offset + stem.Length);
                    continue;
                }

                if (word.Length == 2 && word[0] == word[1] && CoreLexicon.Lookup(Lang.Zh, word[..1]).Any(a => a.Tags.Contains("verb")))
                {
                    yield return (word[..1], offset);
                    yield return (word[1..], offset + 1);
                    continue;
                }
            }

            yield return (word, offset);
        }
    }

    /// <summary>トークンを元の文の形に戻す（スパンの表示用）。</summary>
    public static string Join(Lang lang, IEnumerable<Token> tokens)
    {
        var builder = new StringBuilder();
        Token? previous = null;
        foreach (var token in tokens)
        {
            if (previous is not null && lang != Lang.Zh && token.IsWord && !token.Key.StartsWith('\'') && token.Key != "n't")
            {
                builder.Append(' ');
            }

            builder.Append(token.Surface);
            previous = token;
        }

        return builder.ToString();
    }
}
