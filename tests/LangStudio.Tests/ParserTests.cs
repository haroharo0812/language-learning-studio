using LangStudio.Core.Models;
using LangStudio.Core.Wikitext;

namespace LangStudio.Tests;

/// <summary>2026-10-24 に実際に取得したウィクショナリーのページ（Fixtures）で読み取りを確かめる。</summary>
public class ParserTests
{
    private static ParsedEntry En(string title, Lang lang) =>
        EnWiktionaryParser.Parse(title, FixtureWikiClient.Content("en.wiktionary.org", title), lang) ?? throw new InvalidOperationException(title);

    private static ParsedEntry Ja(string title, Lang lang) =>
        JaWiktionaryParser.Parse(title, FixtureWikiClient.Content("ja.wiktionary.org", title), lang) ?? throw new InvalidOperationException(title);

    [Fact]
    public void went_は_go_の過去形で補充形と分かる()
    {
        var entry = En("went", Lang.En);
        Assert.Contains(entry.FormOf, f => f.Lemma == "go" && f.Tags.Contains("past"));

        // 非標準の過去分詞・古語の wend の過去形は使わない
        Assert.DoesNotContain(entry.FormOf, f => f.Tags.Contains("pp"));
        Assert.DoesNotContain(entry.FormOf, f => f.Lemma == "wend");
        Assert.All(entry.PosBlocks, b => Assert.Equal(0, b.OwnDefinitions));
        Assert.Contains(entry.OriginKinds, k => k.StartsWith("補充形", StringComparison.Ordinal));
        Assert.Contains("wend", entry.Etymologies[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ロシア語の変化形から見出し語と格を読む()
    {
        var entry = En("книги", Lang.Ru);
        Assert.Equal(3, entry.FormOf.Count);
        Assert.All(entry.FormOf, f => Assert.Equal("кни́га", f.Lemma));
        Assert.Contains(entry.FormOf, f => f.Tags.SequenceEqual(["gen", "s"]));

        var read = En("читал", Lang.Ru);
        Assert.Contains(read.FormOf, f => f.Lemma == "чита́ть" && f.Tags.Contains("past") && f.Tags.Contains("impf") && f.Tags.Contains("m"));
    }

    [Fact]
    public void ロシア語の動詞の体と対になる動詞を読む()
    {
        var entry = En("читать", Lang.Ru);
        Assert.Equal("impf", entry.Aspect);
        Assert.Contains("прочита́ть", entry.AspectPartner, StringComparison.Ordinal);
        Assert.Contains(entry.EtymologyChains, c => c.Contains("スラヴ祖語 *čitati", StringComparison.Ordinal));
        Assert.Contains(entry.PosBlocks, b => b.PosJa == "動詞" && b.Definitions.Contains("to read"));
        Assert.Equal("чита́ть", entry.Reading);
    }

    [Fact]
    public void 了_の語源から文法化を読み取る()
    {
        var entry = En("了", Lang.Zh);
        Assert.Contains(entry.OriginKinds, k => k.StartsWith("文法化", StringComparison.Ordinal));
        Assert.Contains(entry.Etymologies, e => e.Contains("Tang", StringComparison.Ordinal));
        Assert.NotNull(entry.GlyphOrigin);
        Assert.StartsWith("le", entry.Reading, StringComparison.Ordinal);
    }

    [Fact]
    public void 簡体字のページは繁体字への転送を返す()
    {
        var entry = En("学习", Lang.Zh);
        Assert.Equal("學習", entry.SeeTitle);
        Assert.Empty(entry.PosBlocks);
    }

    [Fact]
    public void 把_の字源は形声()
    {
        var entry = En("把", Lang.Zh);
        Assert.StartsWith("形声: 手", entry.GlyphOrigin, StringComparison.Ordinal);
        Assert.Contains(entry.PosBlocks, b => b.Definitions.Any(d => d.Contains("hold", StringComparison.Ordinal)));
    }

    [Fact]
    public void 英語の変化形テンプレートの種類()
    {
        Assert.Contains(En("walked", Lang.En).FormOf, f => f.Lemma == "walk" && f.Tags.Contains("past") && f.Tags.Contains("pp"));
        Assert.Contains(En("has", Lang.En).FormOf, f => f.Lemma == "have" && f.Tags.Contains("3sg"));
        Assert.Contains(En("running", Lang.En).FormOf, f => f.Lemma == "run" && f.Tags.Contains("ing"));
        Assert.Contains(En("better", Lang.En).FormOf, f => f.Lemma == "good" && f.Tags.Contains("cmp"));
        // running には形容詞の本来の語義もある
        Assert.Contains(En("running", Lang.En).PosBlocks, b => b.OwnDefinitions > 0);
    }

    [Fact]
    public void 日本語版から和訳と用例を読む()
    {
        var run = Ja("run", Lang.En);
        var verb = run.PosBlocks.First(b => b.PosJa == "動詞");
        Assert.Equal("走る", verb.Definitions[0]);
        Assert.Contains(verb.Examples, e => e.Translation.Contains("走りなさい", StringComparison.Ordinal));
        Assert.Contains("中英語", run.Etymologies[0], StringComparison.Ordinal);
    }

    [Fact]
    public void 日本語版の見出しの書き方の違いに対応する()
    {
        // book は ==英語== 、go は =={{L|en}}== と書かれている
        Assert.Contains(Ja("book", Lang.En).PosBlocks, b => b.Definitions.Any(d => d.Contains("本", StringComparison.Ordinal)));
        Assert.Contains(Ja("go", Lang.En).PosBlocks, b => b.Definitions.Any(d => d.Contains("行く", StringComparison.Ordinal)));
        Assert.Contains("補充形", Ja("went", Lang.En).Etymologies[0], StringComparison.Ordinal);
    }

    [Fact]
    public void 日本語版の中国語の助詞と例文()
    {
        var entry = Ja("了", Lang.Zh);
        var particle = entry.PosBlocks.First(b => b.PosJa == "助詞");
        Assert.Contains(particle.Definitions, d => d.Contains("完了", StringComparison.Ordinal));
        Assert.Contains(particle.Examples, e => e.Text == "我昨天去了公园。" && e.Translation == "きのう公園に行った。");
    }

    [Fact]
    public void 日本語版のロシア語の体()
    {
        var entry = Ja("читать", Lang.Ru);
        Assert.Equal("impf", entry.Aspect);
        Assert.Equal("読む", entry.PosBlocks[0].Definitions[0]);
    }

    [Fact]
    public void 対象言語の節が無ければ_null()
    {
        Assert.Null(EnWiktionaryParser.Parse("x", "==English==\n===Noun===\n# thing", Lang.Ru));
        Assert.Null(JaWiktionaryParser.Parse("x", "=={{L|en}}==\n==={{noun}}===\n#もの", Lang.Zh));
    }
}
