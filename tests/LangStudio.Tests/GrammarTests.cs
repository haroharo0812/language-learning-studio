using System.Text.RegularExpressions;
using LangStudio.Core.Analysis;
using LangStudio.Core.Grammar;
using LangStudio.Core.Models;

namespace LangStudio.Tests;

public class PatternMatcherTests
{
    private static AnalyzedSentence En(string text) => new SentenceAnalyzer(new MemoryLexiconSource()).Analyze(Lang.En, text);

    [Theory]
    [InlineData("w:", "値が空")]
    [InlineData("x:abc", "読めません")]
    [InlineData("*{3,1} w:a", "範囲")]
    [InlineData("*", "語の条件")]
    [InlineData("re:(", "正規表現")]
    public void 書き間違いを理由つきで返す(string pattern, string message)
    {
        Assert.Contains(message, PatternMatcher.Validate(pattern), StringComparison.Ordinal);
    }

    [Fact]
    public void 間の語数と省略可能な語()
    {
        var sentence = En("I have already finished it.");
        Assert.Single(PatternMatcher.FindAll("w:have *{0,2} t:pp", sentence));
        Assert.Empty(PatternMatcher.FindAll("w:have t:pp", sentence));
        Assert.Single(PatternMatcher.FindAll("w:have w:already? t:pp", sentence));
    }

    [Fact]
    public void 否定の条件と文頭文末()
    {
        Assert.Single(PatternMatcher.FindAll("^ t:verb+base+-aux", En("Open the window.")));
        Assert.Empty(PatternMatcher.FindAll("^ t:verb+base+-aux", En("Do it.")));
        Assert.Single(PatternMatcher.FindAll("!l:have|be t:verb+past", En("I walked.")));
        Assert.Empty(PatternMatcher.FindAll("!l:have|be t:verb+past", En("I have walked.")));
        Assert.Single(PatternMatcher.FindAll("w:it $", En("I like it.")));
    }

    [Fact]
    public void 同じ語の繰り返し()
    {
        var sentence = new SentenceAnalyzer(new MemoryLexiconSource()).Analyze(Lang.Zh, "你看看这本书。");
        Assert.Single(PatternMatcher.FindAll("t:verb same", sentence));
    }

    [Fact]
    public void 正規表現の当たりを語に戻す()
    {
        var match = Assert.Single(PatternMatcher.FindAll(@"re:\bgoing to\b", En("It is going to rain.")));
        Assert.Equal(2, match.Start);
        Assert.Equal(4, match.End);
    }
}

/// <summary>同梱の文法辞書の自己点検。各項目の例文が、その項目自身のパターンで検出されること。</summary>
public class GrammarCatalogTests
{
    public static IEnumerable<object[]> Items() => BuiltInGrammar.All.Select(i => new object[] { i.Code });

    private static GrammarItem Item(string code) => BuiltInGrammar.All.Single(i => i.Code == code);

    [Fact]
    public void 項目の数と言語()
    {
        Assert.True(BuiltInGrammar.All.Count(i => i.Lang == Lang.En) >= 20);
        Assert.True(BuiltInGrammar.All.Count(i => i.Lang == Lang.Zh) >= 20);
        Assert.True(BuiltInGrammar.All.Count(i => i.Lang == Lang.Ru) >= 20);
        Assert.Equal(BuiltInGrammar.All.Count, BuiltInGrammar.All.Select(i => i.Code).Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(Items))]
    public void パターンが正しく書けている(string code)
    {
        Assert.Null(PatternMatcher.Validate(Item(code).Pattern));
    }

    [Theory]
    [MemberData(nameof(Items))]
    public void 例文が自分のパターンで検出される(string code)
    {
        var item = Item(code);
        var sentence = new SentenceAnalyzer(new MemoryLexiconSource()).Analyze(item.Lang, item.Example);
        var matches = PatternMatcher.FindAll(item.Pattern, sentence);
        Assert.True(matches.Count > 0, $"{code}: 「{item.Example}」で検出されない。解析: {string.Join(" ", sentence.Tokens)}");
    }

    [Theory]
    [MemberData(nameof(Items))]
    public void 例文の和訳に訳文の目印がある(string code)
    {
        var item = Item(code);
        if (item.JaMarkers.Length == 0)
        {
            return;
        }

        Assert.Matches(new Regex(item.JaMarkers), item.ExampleJa);
    }

    [Theory]
    [MemberData(nameof(Items))]
    public void 説明と根拠がそろっている(string code)
    {
        var item = Item(code);
        Assert.False(string.IsNullOrWhiteSpace(item.SummaryJa));
        Assert.True(item.ExplanationJa.Length >= 40, code + " の説明が短い");
        Assert.True(item.OriginJa.Length >= 40, code + " の成り立ちが短い");
        Assert.False(string.IsNullOrWhiteSpace(item.TranslationTipJa));
        Assert.NotEmpty(item.References);
        Assert.All(item.References, r =>
        {
            Assert.Contains(r.Site, new[] { "en.wikipedia.org", "en.wiktionary.org", "ja.wikipedia.org", "ja.wiktionary.org" });
            Assert.StartsWith("https://" + r.Site + "/wiki/", r.Url, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void 関係のない文では検出しない()
    {
        var analyzer = new SentenceAnalyzer(new MemoryLexiconSource());
        var detector = new GrammarDetector(BuiltInGrammar.All);
        var hits = detector.Detect(analyzer.Analyze(Lang.En, "I like coffee."), "コーヒーが好きだ。").Select(h => h.Item.Code).ToList();
        Assert.DoesNotContain("EN-PASSIVE", hits);
        Assert.DoesNotContain("EN-PRES-PERF", hits);
        Assert.DoesNotContain("EN-GOING-TO", hits);
    }

    [Fact]
    public void 訳文の目印の有無を判定する()
    {
        var analyzer = new SentenceAnalyzer(new MemoryLexiconSource());
        var detector = new GrammarDetector(BuiltInGrammar.All);
        var passive = detector.Detect(analyzer.Analyze(Lang.En, "This bridge was built in 1900."), "この橋は 1900 年にできた。").Single(h => h.Item.Code == "EN-PASSIVE");
        Assert.False(passive.MarkerFound);
        var passive2 = detector.Detect(analyzer.Analyze(Lang.En, "This bridge was built in 1900."), "この橋は 1900 年に建てられた。").Single(h => h.Item.Code == "EN-PASSIVE");
        Assert.True(passive2.MarkerFound);
        Assert.Equal("られた", passive2.MarkerText);
    }

    [Fact]
    public void 利用者の誤ったパターンは解説全体を止めない()
    {
        var items = new List<GrammarItem>(BuiltInGrammar.All.Where(i => i.Lang == Lang.En))
        {
            new() { Code = "USER-BAD", Lang = Lang.En, Pattern = "re:(", NameJa = "誤り" },
        };
        var hits = new GrammarDetector(items).Detect(new SentenceAnalyzer(new MemoryLexiconSource()).Analyze(Lang.En, "I walked."), "歩いた。");
        Assert.Contains(hits, h => h.Item.Code == "EN-PAST");
    }
}
