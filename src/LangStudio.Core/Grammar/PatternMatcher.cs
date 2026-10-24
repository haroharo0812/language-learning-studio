using System.Text.RegularExpressions;
using LangStudio.Core.Analysis;

namespace LangStudio.Core.Grammar;

/// <summary>
/// 文法パターンの小さな言語。1 行が 1 つのパターンで、どれかの行に当たれば検出。
///
///   語の条件（空白区切りで並べる。並べた順に連続して当たる必要がある）
///     w:have|has|had   語形（小文字・強勢記号なし）がどれか
///     l:be             見出し語がどれか
///     t:pp             タグを持つ（t:gen+p は同じ解釈に gen と p の両方、t:verb+3sg+-aux の -aux は「aux を持たない」）
///     b:gen            採用した解釈（いちばん確からしい解釈）がタグを持つ（格のように解釈が割れやすいものに使う）
///     any              何かの語（記号以外）
///     same             直前に当たった語と同じ語形（重ね型 看看 用）
///     条件を / でつなぐと「どれか」（例 w:not/t:neg）
///     先頭に ! で「その条件に当たらない語」、末尾に ? で「無くてもよい」
///   その他
///     *        間に 0〜3 語あってよい（*{0,5} のように数を指定できる。文末の記号はまたがない）
///     ^ / $    文の始め / 終わり（文末の記号は無視）
///   re:…       文全体への正規表現（大文字小文字は区別しない）
/// </summary>
public static class PatternMatcher
{
    public sealed record Match(int Start, int End, IReadOnlyList<int> TokenIndices);

    private abstract record Element;

    private sealed record WordElement(IReadOnlyList<Condition> AnyOf, bool Negated, bool Optional) : Element;

    private sealed record GapElement(int Min, int Max) : Element;

    private sealed record StartAnchor : Element;

    private sealed record EndAnchor : Element;

    private sealed record Condition(char Kind, IReadOnlyList<string> Values);

    private sealed record Line(IReadOnlyList<Element>? Elements, Regex? Regex);

    private static readonly HashSet<string> SentenceEnd = new(StringComparer.Ordinal) { ".", "!", "?", "。", "！", "？", ";", "；" };

    /// <summary>パターンが正しく書けているかを確かめる。誤りがあれば理由を返す。</summary>
    public static string? Validate(string pattern)
    {
        try
        {
            var lines = Parse(pattern);
            return lines.Count == 0 ? "パターンが空です。" : null;
        }
        catch (FormatException ex)
        {
            return ex.Message;
        }
        catch (ArgumentException ex)
        {
            return "正規表現の誤り: " + ex.Message;
        }
    }

    /// <summary>文に当てて、当たった箇所を返す（重ならないもの）。</summary>
    public static List<Match> FindAll(string pattern, AnalyzedSentence sentence)
    {
        var results = new List<Match>();
        foreach (var line in Parse(pattern))
        {
            var matches = line.Regex is not null ? MatchRegex(line.Regex, sentence) : MatchElements(line.Elements!, sentence.Tokens);
            foreach (var match in matches)
            {
                if (!results.Any(r => r.Start < match.End && match.Start < r.End))
                {
                    results.Add(match);
                }
            }
        }

        return results.OrderBy(m => m.Start).ToList();
    }

    private static List<Line> Parse(string pattern)
    {
        var lines = new List<Line>();
        foreach (var raw in pattern.Replace("\r\n", "\n").Split('\n'))
        {
            var text = raw.Trim();
            if (text.Length == 0 || text.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            if (text.StartsWith("re:", StringComparison.Ordinal))
            {
                lines.Add(new Line(null, new Regex(text[3..].Trim(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))));
                continue;
            }

            lines.Add(new Line(ParseElements(text), null));
        }

        return lines;
    }

    private static List<Element> ParseElements(string text)
    {
        var elements = new List<Element>();
        foreach (var part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "^")
            {
                elements.Add(new StartAnchor());
                continue;
            }

            if (part == "$")
            {
                elements.Add(new EndAnchor());
                continue;
            }

            if (part.StartsWith('*'))
            {
                elements.Add(ParseGap(part));
                continue;
            }

            var body = part;
            var negated = body.StartsWith('!');
            if (negated)
            {
                body = body[1..];
            }

            var optional = body.EndsWith('?') && body.Length > 1;
            if (optional)
            {
                body = body[..^1];
            }

            var conditions = new List<Condition>();
            foreach (var alternative in body.Split('/'))
            {
                conditions.Add(ParseCondition(alternative, part));
            }

            elements.Add(new WordElement(conditions, negated, optional));
        }

        if (!elements.Any(e => e is WordElement))
        {
            throw new FormatException("語の条件（w: / l: / t: / b: / any）が 1 つもありません: " + text);
        }

        return elements;
    }

    private static Condition ParseCondition(string text, string whole)
    {
        if (text == "any")
        {
            return new Condition('a', []);
        }

        if (text == "same")
        {
            return new Condition('s', []);
        }

        if (text.Length == 2 && text[1] == ':')
        {
            throw new FormatException($"「{whole}」の値が空です。");
        }

        if (text.Length < 3 || text[1] != ':' || text[0] is not ('w' or 'l' or 't' or 'b'))
        {
            throw new FormatException($"「{whole}」を読めません。w: / l: / t: / b: / any / same のどれかで書いてください。");
        }

        var values = text[2..].Split('|', StringSplitOptions.RemoveEmptyEntries).Select(v => v.ToLowerInvariant()).ToList();
        if (values.Count == 0)
        {
            throw new FormatException($"「{whole}」の値が空です。");
        }

        return new Condition(text[0], values);
    }

    private static GapElement ParseGap(string part)
    {
        if (part == "*")
        {
            return new GapElement(0, 3);
        }

        var match = Regex.Match(part, @"^\*\{(\d+),(\d+)\}$", RegexOptions.None, TimeSpan.FromSeconds(1));
        if (!match.Success)
        {
            throw new FormatException($"「{part}」を読めません。間の語数は *{{0,5}} のように書きます。");
        }

        var min = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var max = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        if (max < min || max > 20)
        {
            throw new FormatException($"「{part}」の範囲が正しくありません（最大 20）。");
        }

        return new GapElement(min, max);
    }

    private static IEnumerable<Match> MatchRegex(Regex regex, AnalyzedSentence sentence)
    {
        foreach (System.Text.RegularExpressions.Match m in regex.Matches(sentence.Text))
        {
            if (m.Length == 0)
            {
                continue;
            }

            var indices = sentence.Tokens.Where(t => t.Start < m.Index + m.Length && t.Start + t.Surface.Length > m.Index).Select(t => t.Index).ToList();
            if (indices.Count > 0)
            {
                yield return new Match(indices[0], indices[^1] + 1, indices);
            }
        }
    }

    private static IEnumerable<Match> MatchElements(IReadOnlyList<Element> elements, List<Token> tokens)
    {
        var anchoredStart = elements[0] is StartAnchor;
        var start = 0;
        var end = tokens.Count;
        while (start < end && !tokens[start].IsWord)
        {
            start++;
        }

        while (end > start && !tokens[end - 1].IsWord)
        {
            end--;
        }

        var position = anchoredStart ? start : 0;
        while (position < tokens.Count)
        {
            var matched = new List<int>();
            if (TryMatch(elements, 0, tokens, position, start, end, matched, out var stop) && matched.Count > 0)
            {
                yield return new Match(matched.Min(), Math.Max(stop, matched.Max() + 1), matched.ToList());
                position = Math.Max(position + 1, stop);
            }
            else
            {
                position++;
            }

            if (anchoredStart)
            {
                yield break;
            }
        }
    }

    private static bool TryMatch(IReadOnlyList<Element> elements, int e, List<Token> tokens, int i, int start, int end, List<int> matched, out int stop)
    {
        stop = i;
        if (e == elements.Count)
        {
            return true;
        }

        switch (elements[e])
        {
            case StartAnchor:
                return i == start && TryMatch(elements, e + 1, tokens, i, start, end, matched, out stop);

            case EndAnchor:
                if (i == end)
                {
                    stop = i;
                    return TryMatch(elements, e + 1, tokens, i, start, end, matched, out stop);
                }

                return false;

            case GapElement gap:
                for (var skip = gap.Min; skip <= gap.Max; skip++)
                {
                    if (i + skip > tokens.Count)
                    {
                        break;
                    }

                    if (skip > 0 && SentenceEnd.Contains(tokens[i + skip - 1].Surface))
                    {
                        break;
                    }

                    var mark = matched.Count;
                    if (TryMatch(elements, e + 1, tokens, i + skip, start, end, matched, out stop))
                    {
                        return true;
                    }

                    matched.RemoveRange(mark, matched.Count - mark);
                }

                return false;

            case WordElement word:
                if (i < tokens.Count && tokens[i].IsWord)
                {
                    var previous = matched.Count > 0 ? tokens[matched[^1]] : null;
                    var hit = word.AnyOf.Any(c => Test(c, tokens[i], previous));
                    if (hit != word.Negated)
                    {
                        if (!word.Negated)
                        {
                            matched.Add(i);
                        }

                        var mark = matched.Count;
                        if (TryMatch(elements, e + 1, tokens, i + 1, start, end, matched, out stop))
                        {
                            return true;
                        }

                        matched.RemoveRange(mark, matched.Count - mark);
                        if (!word.Negated)
                        {
                            matched.RemoveAt(matched.Count - 1);
                        }
                    }
                }

                if (word.Optional)
                {
                    return TryMatch(elements, e + 1, tokens, i, start, end, matched, out stop);
                }

                return false;
        }

        return false;
    }

    private static bool Test(Condition condition, Token token, Token? previous) => condition.Kind switch
    {
        'a' => token.IsWord,
        's' => previous is not null && previous.Key == token.Key,
        'w' => condition.Values.Contains(token.Key.ToLowerInvariant()),
        'l' => token.Analyses.Any(a => condition.Values.Contains(a.LemmaKey.ToLowerInvariant())),
        't' => condition.Values.Any(v => token.Analyses.Any(a => HasTags(a, v))),
        'b' => token.Best is not null && condition.Values.Any(v => HasTags(token.Best, v)),
        _ => false,
    };

    // "verb+3sg+-aux" → verb と 3sg を持ち、aux を持たない
    private static bool HasTags(TokenAnalysis analysis, string spec)
    {
        foreach (var part in spec.Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            var forbidden = part.StartsWith('-');
            var tag = forbidden ? part[1..] : part;
            if (analysis.Tags.Contains(tag) == forbidden)
            {
                return false;
            }
        }

        return true;
    }
}
