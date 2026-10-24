using System.IO.Compression;
using System.Text;
using LangStudio.Core.Import;
using LangStudio.Core.Models;
using LangStudio.Core.Services;

namespace LangStudio.Tests;

/// <summary>本物の SQL Server（LangStudioDb_Test）と、保存した本物のページで、取得・保存・更新を通しで確かめる。</summary>
[Collection("db")]
public class DatabaseTests
{
    private readonly DatabaseFixture _db;

    public DatabaseTests(DatabaseFixture db)
    {
        _db = db;
        _db.Clear();
    }

    private AppServices Services(FixtureWikiClient client)
    {
        var services = new AppServices(_db.Config, client);
        services.EnsureReady();
        return services;
    }

    [Fact]
    public async Task 変化形から見出し語をたどって英語版と日本語版を保存する()
    {
        var client = FixtureWikiClient.Load();
        using var services = Services(client);

        var result = await services.Updater.FetchWordsAsync(Lang.En, ["went"], force: false, null, CancellationToken.None);

        // went の名詞の語義（道）は廃用なので、went 自身は見出し語にしない
        Assert.Equal(1, result.Added);
        Assert.Null(services.Dictionary.FindLexeme(Lang.En, "went"));
        var go = services.Dictionary.FindLexeme(Lang.En, "go")!;
        Assert.Contains("行く", go.GlossJa, StringComparison.Ordinal);
        Assert.Contains("中英語", go.EtymologyChain, StringComparison.Ordinal);
        Assert.Contains(go.Senses, s => s.SourceCode == DictionaryUpdater.JaWiktionary && s.Gloss.Contains("行く", StringComparison.Ordinal));
        Assert.Contains(go.Senses, s => s.SourceCode == DictionaryUpdater.EnWiktionary);
        var forms = services.Dictionary.FindForms(Lang.En, ["went"]);
        Assert.Contains(forms, f => f.Lemma == "go" && f.TagSet.Contains("past"));

        // 2 回目は取得済みなので通信しない
        client.Requests.Clear();
        var again = await services.Updater.FetchWordsAsync(Lang.En, ["went"], force: false, null, CancellationToken.None);
        Assert.Empty(client.Requests);
        Assert.Contains(again.Messages, m => m.Contains("取得済み", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ロシア語の変化形と体のペアを保存し解析に使う()
    {
        var client = FixtureWikiClient.Load();
        using var services = Services(client);
        await services.Updater.FetchWordsAsync(Lang.Ru, ["читал", "книги"], force: false, null, CancellationToken.None);

        var read = services.Dictionary.FindLexeme(Lang.Ru, "читать")!;
        Assert.Equal("impf", read.Aspect);
        Assert.Contains("прочита́ть", read.AspectPartner, StringComparison.Ordinal);
        Assert.Contains("読む", read.GlossJa, StringComparison.Ordinal);
        Assert.Contains("本", services.Dictionary.FindLexeme(Lang.Ru, "книга")!.GlossJa, StringComparison.Ordinal);

        var explanation = services.CreateExplainer().Build(Lang.Ru, "Я читал книги.", "私は本を読んでいた。");
        var verb = explanation.Sentence.Tokens.First(t => t.Surface == "читал");
        Assert.Equal("辞書", verb.Best!.Source);
        Assert.True(verb.HasAllTags(["past", "impf", "m"]));
        Assert.NotNull(verb.Lexeme);
        Assert.Contains(explanation.Alignments, a => a.JapaneseText == "読");
    }

    [Fact]
    public async Task Web_側の版が変われば取り直して履歴を残す()
    {
        var client = FixtureWikiClient.Load();
        using var services = Services(client);
        await services.Updater.FetchWordsAsync(Lang.En, ["book"], force: false, null, CancellationToken.None);
        var before = services.Dictionary.FindLexeme(Lang.En, "book")!;

        // 変化なし
        var unchanged = await services.Updater.CheckUpdatesAsync(Lang.En, null, CancellationToken.None);
        Assert.Equal(0, unchanged.Updated);
        Assert.Contains(unchanged.Messages, m => m.Contains("変わったページはありません", StringComparison.Ordinal));

        // 日本語版の「book」が書き換えられた
        var page = client.Get("ja.wiktionary.org", "book")!;
        client.SetPage("ja.wiktionary.org", "book", page.Content.Replace("#[[本]]、[[書物]]、[[書籍]]。", "#[[本]]、[[書物]]。", StringComparison.Ordinal), page.RevisionId + 1);
        var changed = await services.Updater.CheckUpdatesAsync(Lang.En, null, CancellationToken.None);

        Assert.Equal(1, changed.Updated);
        var after = services.Dictionary.FindLexeme(Lang.En, "book")!;
        Assert.NotEqual(before.GlossJa, after.GlossJa);
        Assert.Contains(services.Dictionary.GetChanges(20, "book"), c => c.Field == "gloss_ja" && c.ReasonJa == "Web 更新");
        Assert.Contains(services.Log.Recent(5), l => l.KindJa == "更新の確認" && l.ResultJa == "完了");
    }

    [Fact]
    public void 手動編集はWeb更新で上書きしない()
    {
        using var services = Services(FixtureWikiClient.Load());
        var lexeme = new Lexeme { Lang = Lang.En, Lemma = "cat", GlossJa = "猫", GlossEn = "a cat", Sources = "enwiktionary" };
        Assert.Equal("added", services.Dictionary.SaveLexeme(lexeme, [], "Web 取得"));
        Assert.Equal("unchanged", services.Dictionary.SaveLexeme(new Lexeme { Lang = Lang.En, Lemma = "cat", GlossJa = "猫", GlossEn = "a cat", Sources = "enwiktionary" }, [], "Web 取得"));

        var id = services.Dictionary.FindLexeme(Lang.En, "cat")!.Id;
        services.Dictionary.SaveManualEdit(id, "ねこ（ネコ科の動物）", "a cat", "自分のメモ");
        services.Dictionary.SaveLexeme(new Lexeme { Lang = Lang.En, Lemma = "cat", GlossJa = "猫・ネコ", GlossEn = "a cat", Sources = "enwiktionary" }, [], "Web 更新");

        var after = services.Dictionary.FindLexeme(Lang.En, "cat")!;
        Assert.Equal("ねこ（ネコ科の動物）", after.GlossJa);
        Assert.Equal("自分のメモ", after.UserNote);
        var changes = services.Dictionary.GetChanges(20, "cat");
        Assert.Contains(changes, c => c.ReasonJa == "手動編集" && c.Field == "gloss_ja");
        Assert.Contains(changes, c => c.ReasonJa.StartsWith("手動編集を優先", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CC_CEDICT_を取り込み_再取り込みで変わった語だけ更新する()
    {
        var client = FixtureWikiClient.Load();
        client.SetDownload(CedictParser.DownloadUrl, Zip("#! date=2026-10-23\n學習 学习 [xue2 xi2] /to learn; to study/\n了 了 [le5] /(completed action marker)/\n"));
        client.SetDownload(FrequencyList.UrlFor(Lang.Zh), Encoding.UTF8.GetBytes("了 200\n学习 100\n"));
        using var services = Services(client);

        var first = await services.Updater.ImportCedictAsync(null, CancellationToken.None);
        Assert.Equal(2, first.Added);
        var study = services.Dictionary.FindLexeme(Lang.Zh, "学习")!;
        Assert.Equal("學習", study.Traditional);
        Assert.Equal("xué xí", study.Reading);
        Assert.Equal("動詞", study.PosJa);
        Assert.Single(study.Senses, s => s.SourceCode == "cedict");
        Assert.NotNull(services.Dictionary.FindLexeme(Lang.Zh, "學習"));
        Assert.Contains("学习", services.Dictionary.GetChineseWordKeys());

        client.SetDownload(CedictParser.DownloadUrl, Zip("#! date=2026-10-24\n學習 学习 [xue2 xi2] /to learn; to study; to emulate/\n了 了 [le5] /(completed action marker)/\n"));
        var second = await services.Updater.ImportCedictAsync(null, CancellationToken.None);
        Assert.Equal(0, second.Added);
        Assert.Equal(1, second.Updated);
        Assert.Equal(1, second.Unchanged);
        Assert.Contains(services.Dictionary.GetChanges(10, "学习"), c => c.Field == "gloss_en" && c.NewValue!.Contains("emulate", StringComparison.Ordinal));
        Assert.Equal("2026-10-24", services.Log.GetSetting("cedict.version"));

        // 頻度表は初回だけ一緒に取る
        Assert.Equal(1, client.Requests.Count(r => r.StartsWith("download https://raw.githubusercontent.com", StringComparison.Ordinal)));
        Assert.Equal(200, services.Dictionary.GetFrequencyCounts(Lang.Zh)["了"]);
    }

    [Fact]
    public async Task 中国語は繁体字のページで語源を取り_CEDICT_の語義を残す()
    {
        var client = FixtureWikiClient.Load();
        client.SetDownload(CedictParser.DownloadUrl, Zip("學習 学习 [xue2 xi2] /to learn; to study/\n"));
        client.SetDownload(FrequencyList.UrlFor(Lang.Zh), Encoding.UTF8.GetBytes("学习 100\n"));
        using var services = Services(client);
        await services.Updater.ImportCedictAsync(null, CancellationToken.None);
        client.SetPage("en.wiktionary.org", "學習", "==Chinese==\n===Etymology===\nFrom {{com|zh|學|習}}.\n\n===Verb===\n{{head|zh|verb}}\n# to [[learn]]", 77);

        await services.Updater.FetchWordsAsync(Lang.Zh, ["学习"], force: false, null, CancellationToken.None);

        Assert.Contains(client.Requests, r => r == "en.wiktionary.org: 學習");
        var word = services.Dictionary.FindLexeme(Lang.Zh, "学习")!;
        Assert.Equal("to learn; to study", word.GlossEn);
        Assert.Contains("学習", word.GlossJa, StringComparison.Ordinal);
        Assert.Contains("學", word.EtymologyEn, StringComparison.Ordinal);
        Assert.Equal("xué xí", word.Reading);
    }

    [Fact]
    public async Task 頻度表から上位の未取得語を取る()
    {
        var client = FixtureWikiClient.Load();
        client.SetDownload(FrequencyList.UrlFor(Lang.En), Encoding.UTF8.GetBytes("went 100\nbook 90\nzzzz 1\n"));
        using var services = Services(client);
        await services.Updater.ImportFrequencyAsync(Lang.En, 100, null, CancellationToken.None);
        Assert.Equal(["went", "book"], services.Dictionary.GetTopUnfetchedWords(Lang.En, 2, "en.wiktionary.org"));

        await services.Updater.FetchTopWordsAsync(Lang.En, 2, null, CancellationToken.None);
        Assert.NotNull(services.Dictionary.FindLexeme(Lang.En, "go"));
        Assert.NotNull(services.Dictionary.FindLexeme(Lang.En, "book"));
        Assert.Equal(["zzzz"], services.Dictionary.GetTopUnfetchedWords(Lang.En, 5, "en.wiktionary.org"));
        Assert.Equal(2, services.Dictionary.FindLexeme(Lang.En, "book")!.FrequencyRank);
    }

    [Fact]
    public async Task 文法の_Web_参照を取り込み_変われば履歴を残す()
    {
        var client = FixtureWikiClient.Load();
        client.SetPage("en.wiktionary.org", "used to", "==English==\n===Etymology===\nFrom {{m|en|used|}}, past participle of {{m|en|use||to be in the habit of}} + {{m|en|to}}.\n\n===Verb===\n# to do habitually in the past", 5);
        client.SetPlain("en.wikipedia.org", "Going-to future", "Intro text.\n\n== Origin ==\nThe going-to future originated in the late 15th century.\n\n=== Detail ===\nMore.\n\n=== Empty ===\n\n== Usage ==\nUsed for plans.", 10);
        using var services = Services(client);

        var result = await services.Updater.UpdateGrammarReferencesAsync(Lang.En, null, CancellationToken.None);
        Assert.True(result.Added >= 2);
        var item = services.Grammar.Find("EN-GOING-TO")!;
        var origin = item.References.Single(r => r.Section == "Origin");
        Assert.Equal("The going-to future originated in the late 15th century.\n\n【Detail】\nMore.", origin.Excerpt);
        Assert.Equal("ok", origin.Status);
        var usedTo = services.Grammar.Find("EN-USED-TO")!.References.Single();
        Assert.Contains("use", usedTo.Excerpt ?? "", StringComparison.Ordinal);

        client.SetPlain("en.wikipedia.org", "Going-to future", "Intro.\n\n== Origin ==\nChanged text.\n\n== Usage ==\nUsed for plans.", 11);
        var second = await services.Updater.UpdateGrammarReferencesAsync(Lang.En, null, CancellationToken.None);
        Assert.True(second.Updated >= 1);
        Assert.Contains(services.Dictionary.GetChanges(20, "EN-GOING-TO"), c => c.EntityJa == "文法の Web 参照" && c.NewValue == "Changed text.");
    }

    [Fact]
    public void 文法辞書の編集と追加と同梱カタログの再投入()
    {
        using var services = Services(FixtureWikiClient.Load());
        var count = services.Grammar.Count();
        Assert.Equal(Core.Grammar.BuiltInGrammar.All.Count, count);
        Assert.Equal((0, 0), services.Grammar.SeedCatalog(Core.Grammar.BuiltInGrammar.All));

        var item = services.Grammar.Find("EN-PASSIVE")!;
        item.TranslationTipJa = "自分の覚え方: 受け身は能動に言い換える";
        services.Grammar.SaveEdit(item);
        Assert.True(services.Grammar.Find("EN-PASSIVE")!.IsUserEdited);

        services.Grammar.SaveEdit(new GrammarItem
        {
            Code = "USER-EN-1", Lang = Lang.En, NameJa = "had better", CategoryJa = "法", LevelJa = "中級", Pattern = "w:had w:better",
            SummaryJa = "〜したほうがよい", ExplanationJa = "", OriginJa = "", TranslationTipJa = "", Example = "You had better go.", ExampleJa = "行ったほうがいい。",
        });
        Assert.False(services.Grammar.Find("USER-EN-1")!.IsBuiltIn);
        var hits = services.CreateExplainer().Build(Lang.En, "You had better go.", "行ったほうがいい。").GrammarHits;
        Assert.Contains(hits, h => h.Item.Code == "USER-EN-1");
        services.Grammar.Delete("USER-EN-1");
        Assert.Null(services.Grammar.Find("USER-EN-1"));
        Assert.Contains(services.Dictionary.GetChanges(10, "EN-PASSIVE"), c => c.Field == "translation_tip_ja" && c.ReasonJa == "手動編集");
    }

    [Fact]
    public void 対訳ファイルを登録して解説を保存する()
    {
        using var services = Services(FixtureWikiClient.Load());
        var path = Path.Combine(Path.GetTempPath(), "langstudio_test_pairs.tsv");
        File.WriteAllText(path, "I walked.\t歩いた。\n我是学生。\t私は学生です。\n", new UTF8Encoding(false));
        try
        {
            var (fileId, pairs, read) = services.ImportStudyFile(path);
            Assert.Equal(2, pairs.Count);
            Assert.Equal("タブ区切り", read.FormatJa);
            Assert.Equal(fileId, services.ImportStudyFile(path).FileId);

            services.Study.SaveExplanation(pairs[0].Id, "解説");
            Assert.Equal("解説", services.Study.GetPairs(fileId)[0].Explanation);
            var missing = services.FindMissingWords(pairs);
            Assert.Contains("walked", missing[Lang.En]);
            Assert.DoesNotContain("I", missing[Lang.En]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] Zip(string cedict)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("cedict_ts.u8");
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(cedict);
        }

        return stream.ToArray();
    }
}
