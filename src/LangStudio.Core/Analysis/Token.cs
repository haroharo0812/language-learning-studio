using LangStudio.Core.Models;

namespace LangStudio.Core.Analysis;

/// <summary>文を区切った 1 語（記号も 1 つの Token）。</summary>
public sealed class Token
{
    public int Index { get; set; }
    public required string Surface { get; init; }
    public required string Key { get; init; }
    public int Start { get; init; }
    public bool IsWord { get; init; }

    /// <summary>この語の解釈の候補（先頭が採用した解釈）。</summary>
    public List<TokenAnalysis> Analyses { get; } = [];

    public TokenAnalysis? Best => Analyses.Count > 0 ? Analyses[0] : null;

    /// <summary>採用した解釈の見出し語の辞書項目（取り込んでいれば）。</summary>
    public Lexeme? Lexeme { get; set; }

    /// <summary>前置詞の支配などで解釈を絞ったときの理由。</summary>
    public string? DisambiguationNote { get; set; }

    public bool HasTag(string tag) => Analyses.Any(a => a.Tags.Contains(tag));

    public bool HasAllTags(IEnumerable<string> tags) => Analyses.Any(a => tags.All(a.Tags.Contains));

    public bool HasLemma(string lemmaKey) => Analyses.Any(a => a.LemmaKey == lemmaKey);

    public override string ToString() => Surface + (Best is null ? "" : "/" + Best.Lemma + "[" + string.Join("+", Best.Tags) + "]");
}

/// <summary>語の解釈 1 つ。Source は「辞書」「同梱の基本語」「規則（推定）」のどれか。</summary>
public sealed class TokenAnalysis
{
    public TokenAnalysis(string lemma, string lemmaKey, IEnumerable<string> tags, string source, string? glossJa = null)
    {
        Lemma = lemma;
        LemmaKey = lemmaKey;
        Tags = new HashSet<string>(tags, StringComparer.Ordinal);
        Source = source;
        GlossJa = glossJa;
    }

    public string Lemma { get; }
    public string LemmaKey { get; }
    public HashSet<string> Tags { get; }
    public string Source { get; }

    /// <summary>同梱の基本語にある日本語の意味（辞書を取り込んでいないときの補い）。</summary>
    public string? GlossJa { get; }

    public bool IsEstimated => Source == AnalysisSource.Rule;
}

public static class AnalysisSource
{
    public const string Dictionary = "辞書";
    public const string Core = "同梱の基本語";
    public const string Rule = "規則（推定）";
}
