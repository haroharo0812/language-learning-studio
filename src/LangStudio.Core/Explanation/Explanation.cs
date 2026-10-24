using LangStudio.Core.Analysis;
using LangStudio.Core.Grammar;
using LangStudio.Core.Models;

namespace LangStudio.Core.Explanation;

/// <summary>解説の 1 行。必ず「どこから来た情報か（辞書・規則・推測・Web 原文・AI）」を持つ。</summary>
public sealed record ExplanationLine(string Label, string Text, Certainty Certainty, string? Url = null);

/// <summary>解説の 1 ブロック（1 語・1 文法項目など）。</summary>
public sealed class ExplanationBlock
{
    public required string Heading { get; init; }
    public List<ExplanationLine> Lines { get; } = [];

    public void Add(string label, string? text, Certainty certainty, string? url = null)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            Lines.Add(new ExplanationLine(label, text.Trim(), certainty, url));
        }
    }
}

/// <summary>解説の 1 章（概要・語・文法・訳出の過程…）。</summary>
public sealed class ExplanationSection
{
    public required string Title { get; init; }
    public string? Note { get; init; }
    public List<ExplanationBlock> Blocks { get; } = [];
}

/// <summary>対訳 1 組の解説。</summary>
public sealed class PairExplanation
{
    public required Lang Lang { get; init; }
    public required string Source { get; init; }
    public required string Japanese { get; init; }
    public required AnalyzedSentence Sentence { get; init; }
    public required List<GrammarHit> GrammarHits { get; init; }
    public required List<WordAlignment> Alignments { get; init; }
    public List<ExplanationSection> Sections { get; } = [];

    /// <summary>辞書（Web 取り込み分）に無かった語。取得を促すのに使う。</summary>
    public List<string> MissingWords { get; } = [];
}
