using System.Text;
using LangStudio.Core.Import;
using LangStudio.Core.Models;
using LangStudio.Core.Text;

namespace LangStudio.Tests;

public class PairFileReaderTests
{
    [Fact]
    public void タブ区切りと見出し行()
    {
        var result = PairFileReader.Read("原文\t和訳\nI walked.\t歩いた。\n我是学生。\t私は学生です。\nЯ студент.\t私は学生だ。\n");
        Assert.Equal("タブ区切り", result.FormatJa);
        Assert.Equal([Lang.En, Lang.Zh, Lang.Ru], result.Pairs.Select(p => p.Lang));
        Assert.Equal("歩いた。", result.Pairs[0].JapaneseText);
        Assert.Equal(2, result.Pairs[0].LineNo);
    }

    [Fact]
    public void 言語の列があれば優先する()
    {
        var result = PairFileReader.Read("en\tHello.\tこんにちは。\nzh\t学习\t学習");
        Assert.Equal(Lang.En, result.Pairs[0].Lang);
        Assert.Equal("学習", result.Pairs[1].JapaneseText);
    }

    [Fact]
    public void CSV_の引用符()
    {
        var result = PairFileReader.Read("\"Hello, world.\",\"こんにちは、世界。\"\n\"He said \"\"no\"\".\",彼は「いいえ」と言った。", isCsv: true);
        Assert.Equal("CSV", result.FormatJa);
        Assert.Equal("Hello, world.", result.Pairs[0].SourceText);
        Assert.Equal("He said \"no\".", result.Pairs[1].SourceText);
    }

    [Fact]
    public void ラベル付きの行()
    {
        var result = PairFileReader.Read("EN: I like it.\nJA: それが好きだ。\n\n中: 你好。\n訳: こんにちは。\nRU: Привет.\n");
        Assert.StartsWith("ラベル", result.FormatJa, StringComparison.Ordinal);
        Assert.Equal(2, result.Pairs.Count);
        Assert.Equal(Lang.Zh, result.Pairs[1].Lang);
        Assert.Contains(result.Warnings, w => w.Contains("和訳の行が無い", StringComparison.Ordinal));
    }

    [Fact]
    public void 同じ行に原文と和訳()
    {
        var result = PairFileReader.Read("Good morning. = おはよう。\nДа. ｜ はい。");
        Assert.Equal(2, result.Pairs.Count);
        Assert.Equal(Lang.Ru, result.Pairs[1].Lang);
    }

    [Fact]
    public void 交互の行と_空行で区切った2行()
    {
        var result = PairFileReader.Read("# コメント\nI walked.\n歩いた。\nShe runs.\n彼女は走る。\n\n学习\n学習\n");
        Assert.Equal(3, result.Pairs.Count);
        // 和訳が漢字だけでも、2 行の塊なら 2 行目を和訳とする
        Assert.Equal("学習", result.Pairs[2].JapaneseText);
        Assert.Equal(Lang.Zh, result.Pairs[2].Lang);
    }

    [Fact]
    public void Shift_JIS_と_BOM_を読める()
    {
        var text = "I walked.\t歩いた。";
        Assert.Equal(("I walked.\t歩いた。", "UTF-8（BOM 付き）"), PairFileReader.Decode([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)]));
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var (decoded, name) = PairFileReader.Decode(Encoding.GetEncoding(932).GetBytes(text));
        Assert.Equal(text, decoded);
        Assert.Equal("Shift_JIS", name);
    }

    [Theory]
    [InlineData("Hello", Lang.En)]
    [InlineData("Привет", Lang.Ru)]
    [InlineData("你好", Lang.Zh)]
    [InlineData("こんにちは", null)]
    [InlineData("漢字とかな", null)]
    public void 文字の種類で言語を決める(string text, Lang? expected)
    {
        Assert.Equal(expected, PairFileReader.DetectLanguage(text));
    }

    [Fact]
    public void 何も無ければ警告()
    {
        Assert.Contains(PairFileReader.Read("こんにちは").Warnings, w => w.Contains("1 つも見つかりません", StringComparison.Ordinal));
    }
}

public class ImportTests
{
    [Theory]
    [InlineData("xue2 xi2", "xué xí")]
    [InlineData("le5", "le")]
    [InlineData("nu:3 er2", "nǚ ér")]
    [InlineData("gou3", "gǒu")]
    [InlineData("liu4", "liù")]
    [InlineData("Bei3 jing1", "Běi jīng")]
    public void ピンインに声調記号を付ける(string numbered, string expected)
    {
        Assert.Equal(expected, Pinyin.ToToneMarks(numbered));
    }

    [Fact]
    public void CC_CEDICT_を読み同じ簡体字をまとめる()
    {
        var text = """
            # CC-CEDICT
            #! date=2026-10-23T09:11:46Z
            #! entries=3
            了 了 [le5] /(completed action marker)/
            了 了 [liao3] /to finish/
            學習 学习 [xue2 xi2] /to learn; to study/
            個 个 [ge4] /(classifier used before a noun that has no specific classifier)/
            """;
        var result = CedictParser.Parse(new StringReader(text));
        Assert.Equal("2026-10-23T09:11:46Z", result.Version);
        Assert.Equal(3, result.DeclaredEntries);
        Assert.Equal(4, result.Lines);
        var le = result.Words.Single(w => w.Simplified == "了");
        Assert.Equal(2, le.Readings.Count);
        Assert.Equal("le / liǎo", le.PinyinText);
        Assert.True(result.Words.Single(w => w.Simplified == "学习").IsVerb);
        Assert.True(result.Words.Single(w => w.Simplified == "个").IsClassifier);
        Assert.Equal("學習", result.Words.Single(w => w.Simplified == "学习").Traditional);
    }

    [Fact]
    public void 頻度表は対象言語の語だけを順位付けし直す()
    {
        var items = FrequencyList.Parse(Lang.Ru, "я 5081568\nok 1000\nне 4334804\nЯ 10\n123 9\nчто 3552532", 10);
        Assert.Equal(["я", "не", "что"], items.Select(i => i.Word));
        Assert.Equal([1, 2, 3], items.Select(i => i.Rank));
        Assert.Equal(new Uri("https://raw.githubusercontent.com/hermitdave/FrequencyWords/master/content/2018/zh_cn/zh_cn_50k.txt"), FrequencyList.UrlFor(Lang.Zh));
    }

    [Fact]
    public void 本物の応答_JSON_から転送をたどってページを読む()
    {
        var client = FixtureWikiClient.Load();
        var went = client.Get("en.wiktionary.org", "went");
        Assert.NotNull(went);
        Assert.True(went!.RevisionId > 0);
        Assert.Contains("==English==", went.Content, StringComparison.Ordinal);

        using var json = System.Text.Json.JsonDocument.Parse("""
            {"query":{"normalized":[{"from":"a_b","to":"a b"}],"redirects":[{"from":"a b","to":"c"}],
              "pages":[{"title":"c","revisions":[{"revid":5,"timestamp":"2026-01-01T00:00:00Z","slots":{"main":{"content":"X"}}}]},{"title":"zz","missing":true}]}}
            """);
        var pages = Core.Web.WikiClient.ReadPages("en.wiktionary.org", ["a_b", "zz"], json.RootElement);
        Assert.Equal("c", pages[0].Title);
        Assert.Equal("X", pages[0].Content);
        Assert.Equal(5, pages[0].RevisionId);
        Assert.True(pages[1].Missing);
    }

    [Fact]
    public void キーの作り方()
    {
        Assert.Equal("книга", TextKeys.Key(Lang.Ru, "Кни́га"));
        Assert.Equal("ёлка", TextKeys.Key(Lang.Ru, "Ёлка"));
        Assert.Equal("don't", TextKeys.Key(Lang.En, "Don’t"));
        Assert.Equal("學習", TextKeys.Key(Lang.Zh, "學習"));
    }
}
