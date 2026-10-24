using System.Text;
using System.Text.RegularExpressions;
using LangStudio.Core.Analysis;
using LangStudio.Core.Import;
using LangStudio.Core.Models;
using LangStudio.Core.Repositories;
using LangStudio.Core.Text;
using LangStudio.Core.Web;
using LangStudio.Core.Wikitext;

namespace LangStudio.Core.Services;

/// <summary>取得・更新 1 回の結果。</summary>
public sealed class UpdateResult
{
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int Failed { get; set; }
    public List<string> Messages { get; } = [];

    public override string ToString() => $"追加 {Added}・更新 {Updated}・変化なし {Unchanged}・失敗 {Failed}";
}

/// <summary>
/// Web から辞書を取り込み、SQL Server に保存・更新する。
/// ・語彙: 英語版ウィクショナリー（語義・語源・変化形）＋日本語版ウィクショナリー（和訳・日本語の語源）
/// ・中国語の語彙一式: CC-CEDICT
/// ・頻度表: FrequencyWords（どの語から取り込むかの順番）
/// ・文法: 文法辞書の Web 参照（ウィキペディア・ウィクショナリーの節）の原文抜粋
/// 取ったページは版番号と本文のハッシュを保存し、「更新の確認」で Web 側の版と比べて変わったものだけ取り直す。
/// </summary>
public sealed partial class DictionaryUpdater
{
    public const string EnWiktionary = "enwiktionary";
    public const string JaWiktionary = "jawiktionary";
    public const string Cedict = "cedict";

    private readonly IWikiClient _client;
    private readonly DictionaryRepository _dictionary;
    private readonly GrammarRepository _grammar;
    private readonly LogRepository _log;

    public DictionaryUpdater(IWikiClient client, DictionaryRepository dictionary, GrammarRepository grammar, LogRepository log)
    {
        _client = client;
        _dictionary = dictionary;
        _grammar = grammar;
        _log = log;
    }

    /// <summary>取得元の一覧（ライセンス表示用。DB にも入れる）。</summary>
    public static IReadOnlyList<SourceInfo> Sources { get; } =
    [
        new(EnWiktionary, "英語版ウィクショナリー", "https://en.wiktionary.org/", "CC BY-SA 4.0", "https://creativecommons.org/licenses/by-sa/4.0/", "語の意味（英語）・語源・変化形と見出し語の対応・ロシア語の体・中国語の字源"),
        new(JaWiktionary, "日本語版ウィクショナリー", "https://ja.wiktionary.org/", "CC BY-SA 4.0", "https://creativecommons.org/licenses/by-sa/4.0/", "和訳（日本語の語義）・用例の和訳・日本語で書かれた語源"),
        new(Cedict, "CC-CEDICT（MDBG 配布）", "https://www.mdbg.net/chinese/dictionary?page=cc-cedict", "CC BY-SA 4.0", "https://creativecommons.org/licenses/by-sa/4.0/", "中国語の語彙（簡体・繁体・ピンイン・英語の語義）と分かち書きの辞書"),
        new("freqwords", "FrequencyWords（hermitdave）", "https://github.com/hermitdave/FrequencyWords", "CC BY-SA 4.0（データ）", "https://creativecommons.org/licenses/by-sa/4.0/", "よく使う語の順番（取り込む語の優先度）"),
        new("enwikipedia", "英語版ウィキペディア", "https://en.wikipedia.org/", "CC BY-SA 4.0", "https://creativecommons.org/licenses/by-sa/4.0/", "文法項目の根拠（原文の抜粋）"),
        new("builtin", "同梱の文法辞書・基本語", "https://github.com/haroharo0812", "このソフトの一部", "https://github.com/haroharo0812", "文法の解説・成り立ち・和訳のコツ、機能語の意味"),
    ];

    // ===== 語彙（ウィクショナリー） =====

    /// <summary>
    /// 語を取り込む。変化形のページなら見出し語のページもたどって取る。force=false なら取得済みのページは飛ばす。
    /// </summary>
    public async Task<UpdateResult> FetchWordsAsync(Lang lang, IReadOnlyCollection<string> words, bool force, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var result = new UpdateResult();
        var logId = _log.Start(force ? "語彙の取り直し" : "語彙の取得", lang.NameJa() + ": " + TextKeys.Truncate(string.Join(" ", words.Take(30)), 300));
        try
        {
            await FetchWordsCoreAsync(lang, words, force, result, progress, cancellationToken).ConfigureAwait(false);
            _log.Finish(logId, result.Added, result.Updated, result.Unchanged, result.Failed, "完了", string.Join("\n", result.Messages.Take(50)));
        }
        catch (OperationCanceledException)
        {
            _log.Finish(logId, result.Added, result.Updated, result.Unchanged, result.Failed, "中止", "利用者が中止しました。");
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or Microsoft.Data.SqlClient.SqlException or InvalidOperationException or System.Text.Json.JsonException)
        {
            _log.Finish(logId, result.Added, result.Updated, result.Unchanged, result.Failed + 1, "失敗", ex.Message);
            throw;
        }

        return result;
    }

    private async Task FetchWordsCoreAsync(Lang lang, IReadOnlyCollection<string> words, bool force, UpdateResult result, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var fetchedEn = force ? [] : _dictionary.GetFetchedTitles(EnWiktionaryParser.Site, lang);
        var requested = new List<string>();
        foreach (var word in words.Select(w => w.Trim()).Where(w => w.Length > 0))
        {
            var clean = TextKeys.StripStress(word);
            foreach (var title in TitleCandidates(lang, clean))
            {
                if (!requested.Contains(title) && !fetchedEn.Contains(title))
                {
                    requested.Add(title);
                }
            }
        }

        // 中国語は CC-CEDICT の繁体字で英語版を引く（簡体字のページは繁体字への転送になっていることが多い）
        var enTitleFor = new Dictionary<string, string>(StringComparer.Ordinal);
        if (lang == Lang.Zh)
        {
            var known = _dictionary.FindLexemes(Lang.Zh, requested);
            foreach (var title in requested)
            {
                enTitleFor[title] = known.TryGetValue(title, out var l) && !string.IsNullOrEmpty(l.Traditional) ? l.Traditional! : title;
            }
        }

        if (requested.Count == 0)
        {
            result.Messages.Add("取得済みの語ばかりでした（取り直すときは「更新の確認」を使います）。");
            return;
        }

        // 1 巡目: 求められた語のページ（英語版）
        var lemmaEntries = new Dictionary<string, ParsedEntry?>(StringComparer.Ordinal);
        var pending = new Queue<string>(requested);
        var round = 0;
        var processed = new HashSet<string>(StringComparer.Ordinal);
        while (pending.Count > 0 && round < 3)
        {
            round++;
            var batch = new List<string>();
            while (pending.Count > 0)
            {
                var title = pending.Dequeue();
                if (processed.Add(title))
                {
                    batch.Add(title);
                }
            }

            if (batch.Count == 0)
            {
                break;
            }

            progress?.Report($"{lang.NameJa()}: 英語版ウィクショナリーから {batch.Count} ページを取得しています（{round} 巡目）…");
            var titles = batch.Select(t => enTitleFor.TryGetValue(t, out var mapped) ? mapped : t).ToList();
            var pages = await _client.GetPagesAsync(EnWiktionaryParser.Site, titles, cancellationToken).ConfigureAwait(false);
            for (var i = 0; i < batch.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var requestedTitle = batch[i];
                var page = pages.FirstOrDefault(p => p.RequestedTitle == titles[i]);
                if (page is null)
                {
                    continue;
                }

                SavePageAs(page, requestedTitle, lang);
                if (page.Missing)
                {
                    continue;
                }

                var entry = EnWiktionaryParser.Parse(requestedTitle, page.Content, lang);
                if (entry is null || entry.IsEmpty)
                {
                    continue;
                }

                if (entry.SeeTitle is not null && entry.PosBlocks.Count == 0)
                {
                    // 简体 → 繁體 への転送
                    var see = await _client.GetPagesAsync(EnWiktionaryParser.Site, [entry.SeeTitle], cancellationToken).ConfigureAwait(false);
                    var seePage = see.FirstOrDefault();
                    if (seePage is not null && !seePage.Missing)
                    {
                        _dictionary.SavePage(seePage, lang);
                        entry = EnWiktionaryParser.Parse(requestedTitle, seePage.Content, lang) ?? entry;
                    }
                }

                // 変化形 → 見出し語（取り直しで無くなった対応も消えるよう、毎回書き直す）
                var forms = entry.FormOf.Select(f => new FormEntry(lang, requestedTitle, TextKeys.StripStress(f.Lemma), f.PosJa, string.Join("+", f.Tags), EnWiktionary)).ToList();
                _dictionary.SaveForms(lang, requestedTitle, forms, EnWiktionary);
                if (forms.Count > 0)
                {
                    foreach (var lemma in forms.Select(f => f.Lemma).Distinct(StringComparer.Ordinal))
                    {
                        if (!processed.Contains(lemma) && !lemmaEntries.ContainsKey(lemma) && (force || !fetchedEn.Contains(lemma)))
                        {
                            pending.Enqueue(lemma);
                        }
                    }
                }

                // 本来の語義を持つページは、その語自身も見出し語として保存する
                if (entry.FormOf.Count == 0 || entry.PosBlocks.Any(b => b.OwnDefinitions > 0))
                {
                    lemmaEntries[requestedTitle] = entry;
                }
            }
        }

        if (lemmaEntries.Count == 0)
        {
            result.Messages.Add("見出し語として保存できる項目が見つかりませんでした。");
            result.Unchanged += requested.Count;
            return;
        }

        // 2) 日本語版（和訳）
        progress?.Report($"{lang.NameJa()}: 日本語版ウィクショナリーから {lemmaEntries.Count} ページを取得しています…");
        var jaPages = await _client.GetPagesAsync(JaWiktionaryParser.Site, lemmaEntries.Keys.ToList(), cancellationToken).ConfigureAwait(false);
        var jaEntries = new Dictionary<string, ParsedEntry?>(StringComparer.Ordinal);
        foreach (var page in jaPages)
        {
            SavePageAs(page, page.RequestedTitle, lang);
            jaEntries[page.RequestedTitle] = page.Missing ? null : JaWiktionaryParser.Parse(page.RequestedTitle, page.Content, lang);
        }

        // 3) 保存
        foreach (var (title, en) in lemmaEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            jaEntries.TryGetValue(title, out var ja);
            var lexeme = BuildLexeme(lang, title, en, ja);
            var sources = new List<string>();
            if (en is not null)
            {
                sources.Add(EnWiktionary);
            }

            if (ja is not null)
            {
                sources.Add(JaWiktionary);
            }

            var outcome = _dictionary.SaveLexeme(lexeme, sources, force ? "Web 更新" : "Web 取得");
            Count(result, outcome);
            if (outcome != "unchanged")
            {
                result.Messages.Add($"{outcome}: {title}");
            }
        }
    }

    private void SavePageAs(WikiPage page, string requestedTitle, Lang lang) =>
        _dictionary.SavePage(new WikiPage
        {
            Site = page.Site,
            RequestedTitle = requestedTitle,
            Title = page.Title,
            RevisionId = page.RevisionId,
            Timestamp = page.Timestamp,
            Content = page.Content,
            Missing = page.Missing,
        }, lang);

    /// <summary>ページ名の候補。英語・ロシア語は小文字の形と元の形（固有名詞）の両方を試す。</summary>
    internal static IEnumerable<string> TitleCandidates(Lang lang, string word)
    {
        if (lang == Lang.Zh)
        {
            yield return word;
            yield break;
        }

        var lower = word.ToLowerInvariant();
        yield return lower;
        if (lower != word)
        {
            yield return word;
        }
    }

    /// <summary>英語版・日本語版の読み取り結果から、保存する 1 語を作る。</summary>
    internal static Lexeme BuildLexeme(Lang lang, string title, ParsedEntry? en, ParsedEntry? ja)
    {
        var lexeme = new Lexeme { Lang = lang, Lemma = title, Sources = string.Join(",", new[] { en is null ? null : EnWiktionary, ja is null ? null : JaWiktionary }.Where(s => s is not null)) };
        var pos = (en?.PosBlocks ?? []).Concat(ja?.PosBlocks ?? []).Select(b => b.PosJa).Where(p => p is not "語義").Distinct().ToList();
        lexeme.PosJa = string.Join("・", pos);

        if (ja is not null)
        {
            var glosses = ja.PosBlocks.SelectMany(b => b.Definitions.Take(3)).Distinct().Take(6).ToList();
            lexeme.GlossJa = glosses.Count == 0 ? null : TextKeys.Truncate(string.Join("；", glosses), 1000);
            lexeme.EtymologyJa = ja.Etymologies.Count == 0 ? null : string.Join("\n\n", ja.Etymologies);
            lexeme.Aspect ??= ja.Aspect;
            lexeme.AspectPartner ??= ja.AspectPartner;
            lexeme.Reading ??= ja.Reading;
            var seq = 0;
            foreach (var block in ja.PosBlocks)
            {
                for (var i = 0; i < block.Definitions.Count && seq < 20; i++)
                {
                    var example = i < block.Examples.Count ? block.Examples[i] : default;
                    lexeme.Senses.Add(new Sense
                    {
                        Seq = ++seq, PosJa = block.PosJa, GlossLang = "ja", Gloss = block.Definitions[i], SourceCode = JaWiktionary,
                        Example = example.Text, ExampleTranslation = example.Translation,
                    });
                }
            }
        }

        if (en is not null)
        {
            var definitions = en.PosBlocks.SelectMany(b => b.Definitions.Take(4)).Distinct().Take(8).ToList();

            // 中国語の英語の語義は CC-CEDICT を正とし、ウィクショナリーの語義は t_sense にだけ入れる
            lexeme.GlossEn = lang == Lang.Zh || definitions.Count == 0 ? null : TextKeys.Truncate(string.Join("; ", definitions), 2000);
            lexeme.EtymologyEn = en.Etymologies.Count == 0 ? null : TextKeys.Truncate(string.Join("\n\n", en.Etymologies), 8000);
            lexeme.EtymologyChain = en.EtymologyChains.Count == 0 ? null : string.Join("\n", en.EtymologyChains);
            lexeme.OriginNotes = en.OriginKinds.Count == 0 ? null : string.Join("\n", en.OriginKinds);
            lexeme.GlyphOrigin = en.GlyphOrigin;
            lexeme.Reading = lang == Lang.Zh ? null : en.Reading ?? lexeme.Reading;
            lexeme.Aspect = en.Aspect ?? lexeme.Aspect;
            lexeme.AspectPartner = en.AspectPartner ?? lexeme.AspectPartner;
            lexeme.Gender = en.Gender;
            lexeme.Traditional = lang == Lang.Zh ? en.Traditional is not null && en.Traditional != title ? en.Traditional : null : null;
            var seq = 0;
            foreach (var block in en.PosBlocks)
            {
                for (var i = 0; i < block.Definitions.Count && seq < 20; i++)
                {
                    var example = i < block.Examples.Count ? block.Examples[i] : default;
                    lexeme.Senses.Add(new Sense
                    {
                        Seq = ++seq, PosJa = block.PosJa, GlossLang = "en", Gloss = block.Definitions[i], SourceCode = EnWiktionary,
                        Example = example.Text, ExampleTranslation = example.Translation,
                    });
                }
            }
        }

        if (lexeme.Reading is not null && lang == Lang.Ru)
        {
            lexeme.Reading = lexeme.Reading.Split(',')[0].Trim();
        }

        return lexeme;
    }

    private static void Count(UpdateResult result, string outcome)
    {
        switch (outcome)
        {
            case "added":
                result.Added++;
                break;
            case "updated":
                result.Updated++;
                break;
            default:
                result.Unchanged++;
                break;
        }
    }

    /// <summary>
    /// 保存済みのページを Web の最新版と比べ（版番号だけを軽く取る）、変わった語だけ取り直す。
    /// </summary>
    public async Task<UpdateResult> CheckUpdatesAsync(Lang lang, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var result = new UpdateResult();
        var logId = _log.Start("更新の確認", lang.NameJa());
        try
        {
            var changed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var site in new[] { EnWiktionaryParser.Site, JaWiktionaryParser.Site })
            {
                var pages = _dictionary.GetPages(site, lang);
                if (pages.Count == 0)
                {
                    continue;
                }

                progress?.Report($"{lang.NameJa()}: {site} の {pages.Count} ページの版を確認しています…");
                var latest = await _client.GetLatestRevisionsAsync(site, pages.Select(p => p.Title).ToList(), cancellationToken).ConfigureAwait(false);
                foreach (var (title, revision, _) in pages)
                {
                    if (latest.TryGetValue(title, out var now) && now != revision)
                    {
                        changed.Add(title);
                    }
                    else
                    {
                        result.Unchanged++;
                    }
                }
            }

            if (changed.Count > 0)
            {
                progress?.Report($"{lang.NameJa()}: 変わった {changed.Count} ページを取り直します…");
                var refetched = await FetchWordsAsync(lang, changed, force: true, progress, cancellationToken).ConfigureAwait(false);
                result.Added += refetched.Added;
                result.Updated += refetched.Updated;
                result.Failed += refetched.Failed;
                result.Messages.AddRange(refetched.Messages);
                result.Messages.Insert(0, "Web 側の版が変わったページ: " + string.Join("、", changed.Take(50)));
            }
            else
            {
                result.Messages.Add("Web 側で変わったページはありませんでした。");
            }

            _log.Finish(logId, result.Added, result.Updated, result.Unchanged, result.Failed, "完了", string.Join("\n", result.Messages.Take(50)));
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or Microsoft.Data.SqlClient.SqlException or System.Text.Json.JsonException)
        {
            _log.Finish(logId, result.Added, result.Updated, result.Unchanged, result.Failed, ex is OperationCanceledException ? "中止" : "失敗", ex.Message);
            throw;
        }

        return result;
    }

    // ===== 頻度表 =====

    public async Task<UpdateResult> ImportFrequencyAsync(Lang lang, int limit, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var result = new UpdateResult();
        var logId = _log.Start("頻度表の取得", lang.NameJa() + $"（上位 {limit} 語）");
        try
        {
            progress?.Report($"{lang.NameJa()}: 頻度表を取得しています…");
            var bytes = await _client.DownloadAsync(FrequencyList.UrlFor(lang), cancellationToken, progress).ConfigureAwait(false);
            var items = FrequencyList.Parse(lang, Encoding.UTF8.GetString(bytes), limit);
            _dictionary.SaveFrequency(lang, items);
            result.Added = items.Count;
            result.Messages.Add($"{items.Count} 語の順位を保存しました（先頭: {string.Join(" ", items.Take(10).Select(i => i.Word))}）。");
            _log.Finish(logId, result.Added, 0, 0, 0, "完了", result.Messages[0]);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or Microsoft.Data.SqlClient.SqlException)
        {
            _log.Finish(logId, 0, 0, 0, 1, ex is OperationCanceledException ? "中止" : "失敗", ex.Message);
            throw;
        }

        return result;
    }

    /// <summary>頻度順の上位から、まだ取っていない語を count 語取り込む。</summary>
    public async Task<UpdateResult> FetchTopWordsAsync(Lang lang, int count, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        if (_dictionary.CountFrequency(lang) == 0)
        {
            await ImportFrequencyAsync(lang, 20000, progress, cancellationToken).ConfigureAwait(false);
        }

        var words = _dictionary.GetTopUnfetchedWords(lang, count, EnWiktionaryParser.Site);
        if (words.Count == 0)
        {
            return new UpdateResult { Messages = { "頻度表の語はすべて取得済みです。" } };
        }

        return await FetchWordsAsync(lang, words, force: false, progress, cancellationToken).ConfigureAwait(false);
    }

    // ===== CC-CEDICT =====

    public async Task<UpdateResult> ImportCedictAsync(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var result = new UpdateResult();
        var logId = _log.Start("CC-CEDICT の取り込み", CedictParser.DownloadUrl.ToString());
        try
        {
            progress?.Report("CC-CEDICT をダウンロードしています（約 4 MB）…");
            var bytes = await _client.DownloadAsync(CedictParser.DownloadUrl, cancellationToken, progress).ConfigureAwait(false);
            progress?.Report("CC-CEDICT を読み込んでいます…");
            var parsed = CedictParser.ParseZip(bytes);
            var previous = _log.GetSetting("cedict.version");
            var (added, updated, unchanged) = await Task.Run(() => _dictionary.ImportCedict(parsed.Words, Cedict, progress), cancellationToken).ConfigureAwait(false);
            _log.SetSetting("cedict.version", parsed.Version);
            result.Added = added;
            result.Updated = updated;
            result.Unchanged = unchanged;
            result.Messages.Add($"CC-CEDICT {parsed.Version}（{parsed.Lines:N0} 行・{parsed.Words.Count:N0} 語）。前回の版: {previous ?? "なし"}");
            _log.Finish(logId, added, updated, unchanged, 0, "完了", result.Messages[0]);

            // 中国語の分かち書きは頻度表を使うので、まだ無ければ一緒に取る
            if (_dictionary.CountFrequency(Lang.Zh) == 0)
            {
                var frequency = await ImportFrequencyAsync(Lang.Zh, 50000, progress, cancellationToken).ConfigureAwait(false);
                result.Messages.AddRange(frequency.Messages);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or Microsoft.Data.SqlClient.SqlException or InvalidDataException)
        {
            _log.Finish(logId, result.Added, result.Updated, result.Unchanged, 1, ex is OperationCanceledException ? "中止" : "失敗", ex.Message);
            throw;
        }

        return result;
    }

    // ===== 文法の Web 参照 =====

    /// <summary>文法辞書の各項目の根拠ページ（節）を取り、原文の抜粋を保存する。変わっていれば履歴に残す。</summary>
    public async Task<UpdateResult> UpdateGrammarReferencesAsync(Lang? lang, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var result = new UpdateResult();
        var logId = _log.Start("文法の Web 参照の更新", lang?.NameJa() ?? "全言語");
        try
        {
            var items = _grammar.GetAll(lang);
            var references = items.SelectMany(i => i.References.Select(r => (Item: i, Ref: r))).ToList();
            var plainCache = new Dictionary<(string, string), WikiPage>();
            var wikiCache = new Dictionary<(string, string), WikiPage>();

            // ウィクショナリーはまとめて取る
            foreach (var group in references.Where(r => r.Ref.Site.EndsWith("wiktionary.org", StringComparison.Ordinal)).GroupBy(r => r.Ref.Site))
            {
                var titles = group.Select(r => r.Ref.Title).Distinct(StringComparer.Ordinal).ToList();
                progress?.Report($"{group.Key} から {titles.Count} ページを取得しています…");
                foreach (var page in await _client.GetPagesAsync(group.Key, titles, cancellationToken).ConfigureAwait(false))
                {
                    wikiCache[(group.Key, page.RequestedTitle)] = page;
                }
            }

            var done = 0;
            foreach (var (item, reference) in references)
            {
                cancellationToken.ThrowIfCancellationRequested();
                done++;
                string? excerpt;
                long revision;
                if (reference.Site.EndsWith("wiktionary.org", StringComparison.Ordinal))
                {
                    var page = wikiCache.GetValueOrDefault((reference.Site, reference.Title));
                    excerpt = page is null || page.Missing ? null : WiktionaryExcerpt(page.Content, reference.Section);
                    revision = page?.RevisionId ?? 0;
                }
                else
                {
                    if (!plainCache.TryGetValue((reference.Site, reference.Title), out var page))
                    {
                        progress?.Report($"{done}/{references.Count}: {reference.Site} の「{reference.Title}」を取得しています…");
                        page = await _client.GetPlainTextAsync(reference.Site, reference.Title, cancellationToken).ConfigureAwait(false);
                        plainCache[(reference.Site, reference.Title)] = page;
                    }

                    excerpt = page.Missing ? null : SectionExcerpt(page.Content, reference.Section);
                    revision = page.RevisionId;
                }

                var outcome = _grammar.SaveReferenceFetch(reference, excerpt, revision, excerpt is null ? "missing" : "ok");
                switch (outcome)
                {
                    case "added":
                        result.Added++;
                        break;
                    case "updated":
                        result.Updated++;
                        result.Messages.Add($"更新: {item.Code} / {reference.Title} {reference.Section}");
                        break;
                    case "unchanged":
                        result.Unchanged++;
                        break;
                    default:
                        result.Failed++;
                        result.Messages.Add($"見つからない: {item.Code} / {reference.Title} {reference.Section}");
                        break;
                }
            }

            _log.Finish(logId, result.Added, result.Updated, result.Unchanged, result.Failed, "完了", string.Join("\n", result.Messages.Take(50)));
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or Microsoft.Data.SqlClient.SqlException or System.Text.Json.JsonException)
        {
            _log.Finish(logId, result.Added, result.Updated, result.Unchanged, result.Failed, ex is OperationCanceledException ? "中止" : "失敗", ex.Message);
            throw;
        }

        return result;
    }

    /// <summary>
    /// TextExtracts の平文（== 見出し == つき）から節を取り出す。section が空なら冒頭（最初の見出しまで）。
    /// 子の見出し（より深い ===）の中身も含め、同じか浅い見出しで終わる。
    /// </summary>
    public static string? SectionExcerpt(string text, string section, int max = 1600)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var builder = new StringBuilder();
        if (section.Length == 0)
        {
            foreach (var line in lines)
            {
                if (HeadingRegex().IsMatch(line))
                {
                    break;
                }

                builder.AppendLine(line);
            }

            return Clean(builder.ToString(), max);
        }

        var level = -1;
        foreach (var line in lines)
        {
            var match = HeadingRegex().Match(line);
            if (match.Success)
            {
                var depth = match.Groups[1].Length;
                if (level < 0 && match.Groups[2].Value.Trim().Equals(section, StringComparison.OrdinalIgnoreCase))
                {
                    level = depth;
                    continue;
                }

                if (level >= 0 && depth <= level)
                {
                    break;
                }

                if (level >= 0)
                {
                    builder.AppendLine("【" + match.Groups[2].Value.Trim() + "】");
                }

                continue;
            }

            if (level >= 0)
            {
                builder.AppendLine(line);
            }
        }

        return level < 0 ? null : Clean(builder.ToString(), max);
    }

    /// <summary>ウィクショナリーの言語の節から、語源と最初の語義を平文にする。</summary>
    public static string? WiktionaryExcerpt(string wikitext, string languageHeading, int max = 1600)
    {
        var body = WikiSections.FindLevel2(wikitext, h => h.Equals(languageHeading, StringComparison.OrdinalIgnoreCase));
        if (body is null)
        {
            return null;
        }

        var builder = new StringBuilder();
        foreach (var section in WikiSections.Split(body))
        {
            var name = section.Heading;
            if (name.StartsWith("Etymology", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Glyph origin", StringComparison.OrdinalIgnoreCase))
            {
                var text = WikitextRenderer.Render(section.Body);
                if (text.Trim('.', ' ', '。').Length > 0)
                {
                    builder.Append('【').Append(name).Append('】').AppendLine(text);
                }
            }
            else if (name is "Definitions" or "Verb" or "Noun" or "Particle" or "Preposition" or "Conjunction" or "Phrase" or "Suffix" or "Adverb")
            {
                var definitions = section.Body.Replace("\r\n", "\n").Split('\n').Where(l => Regex.IsMatch(l, @"^#{1,2}(?![:*#])\s*\S", RegexOptions.None, TimeSpan.FromSeconds(1)))
                    .Select(l => WikitextRenderer.Render(l.TrimStart('#'))).Where(l => l.Length > 0).Take(5).ToList();
                if (definitions.Count > 0)
                {
                    builder.Append('【').Append(name).Append('】').AppendLine(string.Join(" / ", definitions));
                }
            }
        }

        return Clean(builder.ToString(), max);
    }

    private static string? Clean(string text, int max)
    {
        // 中身の無い小見出し（【Examples】のすぐ後が次の見出しや終わり）は消す
        var tidy = TextKeys.TidyLines(EmptySubheadingRegex().Replace(TextKeys.TidyLines(text) + "\n", ""));
        return tidy.Length == 0 ? null : TextKeys.Truncate(tidy, max);
    }

    [GeneratedRegex(@"^(={2,6})\s*(.*?)\s*={2,6}\s*$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^【[^】\n]+】[ \t]*\n(?=\s*(【|\z))", RegexOptions.Multiline)]
    private static partial Regex EmptySubheadingRegex();
}
