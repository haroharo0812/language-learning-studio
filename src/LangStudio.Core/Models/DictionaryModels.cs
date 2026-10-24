namespace LangStudio.Core.Models;

/// <summary>語彙辞書の 1 語。</summary>
public sealed class Lexeme
{
    public int Id { get; set; }
    public Lang Lang { get; set; }
    public string Lemma { get; set; } = "";
    public string LemmaKey { get; set; } = "";
    public string PosJa { get; set; } = "";
    public string? Reading { get; set; }
    public string? Traditional { get; set; }
    public string? GlossJa { get; set; }
    public string? GlossEn { get; set; }
    public string? EtymologyJa { get; set; }
    public string? EtymologyEn { get; set; }
    public string? EtymologyChain { get; set; }
    public string? GlyphOrigin { get; set; }

    /// <summary>語源の記述から読み取った成り立ちの種類（補充形・文法化・借用など）。改行区切り。</summary>
    public string? OriginNotes { get; set; }

    /// <summary>利用者が書いたメモ（Web 更新では上書きしない）。</summary>
    public string? UserNote { get; set; }
    public string? Aspect { get; set; }
    public string? AspectPartner { get; set; }
    public string? Gender { get; set; }
    public string Sources { get; set; } = "";
    public bool IsUserEdited { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int? FrequencyRank { get; set; }
    public List<Sense> Senses { get; } = [];

    /// <summary>画面・解説で使う「いちばん分かりやすい意味」。日本語があれば日本語。</summary>
    public string BestGloss => !string.IsNullOrWhiteSpace(GlossJa) ? GlossJa! : GlossEn ?? "";
}

/// <summary>語義 1 つ。</summary>
public sealed class Sense
{
    public int Seq { get; set; }
    public string PosJa { get; set; } = "";
    public string GlossLang { get; set; } = "ja";
    public string Gloss { get; set; } = "";
    public string? Reading { get; set; }
    public string? Example { get; set; }
    public string? ExampleTranslation { get; set; }
    public string SourceCode { get; set; } = "";
}

/// <summary>変化形 → 見出し語の対応（タグは grammar の t: と同じ語彙。例: gen+s、past+m+s+impf）。</summary>
public sealed record FormEntry(Lang Lang, string Form, string Lemma, string PosJa, string Tags, string SourceCode)
{
    public IReadOnlySet<string> TagSet { get; } = new HashSet<string>(Tags.Split('+', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
}

/// <summary>取得元。</summary>
public sealed record SourceInfo(string Code, string NameJa, string BaseUrl, string License, string LicenseUrl, string UsageJa);

/// <summary>Web から取ってきた 1 ページ。</summary>
public sealed class WikiPage
{
    public required string Site { get; init; }
    public required string RequestedTitle { get; init; }
    public string Title { get; init; } = "";
    public long RevisionId { get; init; }
    public DateTime? Timestamp { get; init; }
    public string Content { get; init; } = "";
    public bool Missing { get; init; }
}

/// <summary>文法辞書の 1 項目。</summary>
public sealed class GrammarItem
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public Lang Lang { get; set; }
    public string NameJa { get; set; } = "";
    public string CategoryJa { get; set; } = "";
    public string LevelJa { get; set; } = "初級";

    /// <summary>検出パターン（行ごとに 1 つ、どれかに当たれば検出）。書き方は <see cref="Grammar.PatternMatcher"/>。</summary>
    public string Pattern { get; set; } = "";

    /// <summary>和訳にこの文法が表れたときに出やすい日本語（正規表現）。</summary>
    public string JaMarkers { get; set; } = "";
    public string SummaryJa { get; set; } = "";
    public string ExplanationJa { get; set; } = "";
    public string OriginJa { get; set; } = "";
    public string TranslationTipJa { get; set; } = "";
    public string Example { get; set; } = "";
    public string ExampleJa { get; set; } = "";
    public bool IsBuiltIn { get; set; } = true;
    public bool IsUserEdited { get; set; }
    public int CatalogVersion { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<GrammarReference> References { get; } = [];
}

/// <summary>文法項目の根拠にする Web ページ（節）。</summary>
public sealed class GrammarReference
{
    public int Id { get; set; }
    public string GrammarCode { get; set; } = "";
    public string Site { get; set; } = "";
    public string Title { get; set; } = "";
    public string Section { get; set; } = "";
    public string Url { get; set; } = "";
    public string? Excerpt { get; set; }
    public long RevisionId { get; set; }
    public string ContentHash { get; set; } = "";
    public string Status { get; set; } = "pending";
    public DateTime? FetchedAt { get; set; }
}

/// <summary>取得の記録 1 件。</summary>
public sealed class FetchLog
{
    public int Id { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public string KindJa { get; set; } = "";
    public string Target { get; set; } = "";
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int Failed { get; set; }
    public string ResultJa { get; set; } = "実行中";
    public string? Message { get; set; }
}

/// <summary>変更の履歴 1 件。</summary>
public sealed record ChangeRecord(DateTime ChangedAt, string EntityJa, string EntityKey, string Field, string? OldValue, string? NewValue, string ReasonJa, string SourceCode);
