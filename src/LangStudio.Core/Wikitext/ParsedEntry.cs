using LangStudio.Core.Models;

namespace LangStudio.Core.Wikitext;

/// <summary>ウィクショナリーの 1 ページから、1 言語分を読み取った結果。</summary>
public sealed class ParsedEntry
{
    public required Lang Lang { get; init; }
    public required string Title { get; init; }
    public required string Site { get; init; }

    /// <summary>品詞ごとの語義。</summary>
    public List<ParsedPos> PosBlocks { get; } = [];

    /// <summary>語源（平文。英語版は英文、日本語版は日本語）。</summary>
    public List<string> Etymologies { get; } = [];

    /// <summary>語源テンプレートから作った「語の来歴」（日本語の言語名で並べたもの）。</summary>
    public List<string> EtymologyChains { get; } = [];

    /// <summary>語源の本文から読み取った、成り立ちの種類（補充形・文法化・借用など）。</summary>
    public List<string> OriginKinds { get; } = [];

    public string? GlyphOrigin { get; set; }
    public string? Reading { get; set; }
    public string? Aspect { get; set; }
    public string? AspectPartner { get; set; }
    public string? Gender { get; set; }

    /// <summary>簡体字のページが繁体字のページへ転送している場合（{{zh-see|學習}}）の転送先。</summary>
    public string? SeeTitle { get; set; }
    public string? Traditional { get; set; }
    public string? Simplified { get; set; }

    /// <summary>このページが変化形のページなら、その見出し語とタグ。</summary>
    public List<ParsedFormOf> FormOf { get; } = [];

    public bool IsEmpty => PosBlocks.Count == 0 && Etymologies.Count == 0 && FormOf.Count == 0 && SeeTitle is null && GlyphOrigin is null;
}

public sealed class ParsedPos
{
    public string PosJa { get; set; } = "";
    public List<string> Definitions { get; } = [];

    /// <summary>変化形の説明（〜の過去形 など）ではない、本来の語義の数。</summary>
    public int OwnDefinitions { get; set; }
    public List<(string Text, string Translation)> Examples { get; } = [];
}

public sealed record ParsedFormOf(string Lemma, IReadOnlyList<string> Tags, string PosJa);
