using System.Text.RegularExpressions;
using LangStudio.Core.Analysis;
using LangStudio.Core.Models;

namespace LangStudio.Core.Grammar;

/// <summary>文の中で見つかった文法項目 1 つ。</summary>
public sealed class GrammarHit
{
    public required GrammarItem Item { get; init; }
    public required IReadOnlyList<PatternMatcher.Match> Matches { get; init; }

    /// <summary>原文の該当箇所（複数なら「 / 」区切り）。</summary>
    public required string MatchedText { get; init; }

    /// <summary>和訳にこの文法の表れ（JaMarkers）が見つかったか。目印が定義されていなければ null。</summary>
    public bool? MarkerFound { get; init; }

    public string? MarkerText { get; init; }
}

/// <summary>文法辞書のパターンを文に当てる。</summary>
public sealed class GrammarDetector
{
    private readonly IReadOnlyList<GrammarItem> _items;

    public GrammarDetector(IEnumerable<GrammarItem> items) => _items = items.ToList();

    public List<GrammarHit> Detect(AnalyzedSentence sentence, string? japanese)
    {
        var hits = new List<GrammarHit>();
        foreach (var item in _items.Where(i => i.Lang == sentence.Lang))
        {
            List<PatternMatcher.Match> matches;
            try
            {
                matches = PatternMatcher.FindAll(item.Pattern, sentence);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or RegexMatchTimeoutException)
            {
                // 利用者が書いた誤ったパターンで解説全体を止めない（文法辞書の画面で検証できる）
                continue;
            }

            if (matches.Count == 0)
            {
                continue;
            }

            var matched = string.Join(" / ", matches.Select(m => Tokenizer.Join(sentence.Lang, sentence.Tokens.Skip(m.Start).Take(m.End - m.Start))));
            bool? found = null;
            string? markerText = null;
            if (!string.IsNullOrWhiteSpace(item.JaMarkers) && !string.IsNullOrWhiteSpace(japanese))
            {
                try
                {
                    var marker = Regex.Match(japanese, item.JaMarkers, RegexOptions.None, TimeSpan.FromSeconds(1));
                    found = marker.Success;
                    markerText = marker.Success ? marker.Value : null;
                }
                catch (ArgumentException)
                {
                    found = null;
                }
            }

            hits.Add(new GrammarHit { Item = item, Matches = matches, MatchedText = matched, MarkerFound = found, MarkerText = markerText });
        }

        return hits.OrderBy(h => h.Matches[0].Start).ToList();
    }
}
