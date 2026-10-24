using LangStudio.Core.Models;
using LangStudio.Core.Wikitext;

namespace LangStudio.Tests;

public class WikitextTests
{
    [Fact]
    public void テンプレートの引数は入れ子と内部リンクの縦棒で区切らない()
    {
        var t = Template.Parse("m|en|{{l|en|a|b}}|[[x|y]]|t=gloss");
        Assert.Equal("m", t.Name);
        Assert.Equal("en", t.Arg(0));
        Assert.Equal("{{l|en|a|b}}", t.Arg(1));
        Assert.Equal("[[x|y]]", t.Arg(2));
        Assert.Equal("gloss", t.Named_("t"));
    }

    [Fact]
    public void 数字の名前付き引数は位置引数になる()
    {
        var t = Template.Parse("inflection of|ru|кни́га||gen|s|2=книга2");
        Assert.Equal("книга2", t.Arg(1));
    }

    [Theory]
    [InlineData("[[run|Running]] fast", "Running fast")]
    [InlineData("[[File:x.jpg|thumb|A runner]] text", "text")]
    [InlineData("'''bold''' and ''it''", "bold and it")]
    [InlineData("{{lb|en|nonstandard}} word", "（nonstandard） word")]
    [InlineData("{{m|enm|rennen|t=to run}}", "rennen（“to run”）")]
    [InlineData("{{inh|en|ang|rinnan}}", "古英語 rinnan")]
    [InlineData("{{bor|ja|zh|學習}}", "中国語 學習")]
    [InlineData("{{おくりがな2|走|はし|る|はしる}}。", "走る。")]
    [InlineData("{{etyl|enm}} {{m|enm|runnen}}", "中英語 runnen")]
    [InlineData("{{plural of|en|child}}", "child の複数形")]
    [InlineData("{{inflection of|ru|кни́га||gen|s}}", "кни́га の生格・単数")]
    [InlineData("{{infl of|en|go||spast}}", "go の過去")]
    [InlineData("text<ref>source</ref> more<!-- note -->", "text more")]
    [InlineData("{{unknowntemplate|x}}keep", "keep")]
    [InlineData("{{w|Shuowen Jiezi}}", "Shuowen Jiezi")]
    [InlineData("Etymology not clear{{zh-ref|Wu}}. Perhaps {{unknown}}.", "Etymology not clear. Perhaps.")]
    [InlineData("形声。 {{zh-ref|x}}.", "形声。")]
    public void ウィキテキストを平文にする(string input, string expected)
    {
        Assert.Equal(expected, WikitextRenderer.Render(input));
    }

    [Fact]
    public void 変化形テンプレートの解釈を組ごとに展開する()
    {
        var t = Template.Parse("inflection of|ru|кни́га||gen|s|;|nom//acc|p");
        var read = FormOf.Read(t)!.Value;
        Assert.Equal("кни́га", read.Lemma);
        Assert.Equal(3, read.TagSets.Count);
        Assert.Contains(read.TagSets, s => s.SequenceEqual(["gen", "s"]));
        Assert.Contains(read.TagSets, s => s.SequenceEqual(["nom", "p"]));
        Assert.Contains(read.TagSets, s => s.SequenceEqual(["acc", "p"]));
    }

    [Fact]
    public void リンクで書かれた見出し語とed_formを読む()
    {
        var read = FormOf.Read(Template.Parse("infl of|en|[[#Etymology 1|read]]||spast"))!.Value;
        Assert.Equal("read", read.Lemma);
        Assert.Equal(["past", "pp"], FormOf.Read(Template.Parse("infl of|en|walk||ed-form"))!.Value.TagSets[0]);
        Assert.True(EnWiktionaryParser.IsMarginal("{{lb|en|dialectal}} {{past of|en|bake}}"));
        Assert.False(EnWiktionaryParser.IsMarginal("{{lb|en|transitive}} to read"));
    }

    [Fact]
    public void 英語の過去分詞と体の名前付き引数を読む()
    {
        Assert.Equal(["pp"], FormOf.Read(Template.Parse("inflection of|en|write||past|part"))!.Value.TagSets[0]);
        var learn = FormOf.Read(Template.Parse("inflection of|ru|учи́ться||1|s|pres|ind|g=impf"))!.Value;
        Assert.Contains("impf", learn.TagSets[0]);
        Assert.Contains("pres", learn.TagSets[0]);
        Assert.DoesNotContain("ind", learn.TagSets[0]);
    }

    [Fact]
    public void 語源の連鎖を日本語の言語名で並べる()
    {
        var chain = EtymologyChain.Build("run", "From {{inh|en|enm|runnen}}, from {{inh|en|ang|rinnan}}, from {{inh|en|gem-pro|*rinnaną|t=to run}}.\n\nCognate with {{cog|de|rinnen}}.");
        Assert.Equal("run ← 中英語 runnen〔継承〕 ← 古英語 rinnan〔継承〕 ← ゲルマン祖語 *rinnaną “to run”〔継承〕", chain);
        Assert.DoesNotContain("ドイツ語", chain);
    }

    [Fact]
    public void 漢字の構成を説明する()
    {
        var text = EtymologyChain.DescribeHanCompound(Template.Parse("Han compound|手|alt1=扌|巴|ls=psc|c1=s|c2=p|t1=hand"));
        Assert.Equal("形声: 手（意符、“hand”） + 巴（音符）。", text);
    }

    [Fact]
    public void 見出しで言語の節を切り出す()
    {
        var body = WikiSections.FindLevel2("==English==\nA\n===Verb===\nB\n==Russian==\nC", h => h == "English");
        Assert.Equal("A\n===Verb===\nB", body);
        Assert.Null(WikiSections.FindLevel2("==English==\nA", h => h == "Chinese"));
    }
}
