using LangStudio.Core.Analysis;
using LangStudio.Core.Explanation;
using LangStudio.Core.Grammar;
using LangStudio.Core.Models;

namespace LangStudio.Tests;

public class ExplanationTests
{
    private static PairExplanation Build(Lang lang, string source, string japanese, MemoryLexiconSource? lexicon = null) =>
        new ExplanationBuilder(lexicon ?? new MemoryLexiconSource(), BuiltInGrammar.All).Build(lang, source, japanese);

    private static IEnumerable<ExplanationLine> Lines(PairExplanation e, string sectionStart) =>
        e.Sections.First(s => s.Title.StartsWith(sectionStart, StringComparison.Ordinal)).Blocks.SelectMany(b => b.Lines);

    [Fact]
    public void 英語_語順の入れ替えと主語の省略と冠詞を推測する()
    {
        var e = Build(Lang.En, "I read the book yesterday.", "昨日その本を読んだ。");
        var process = Lines(e, "4.").ToList();
        Assert.All(process, l => Assert.True(l.Certainty is Certainty.Inference or Certainty.Rule));
        Assert.Contains(process, l => l.Label == "主語の省略");
        Assert.Contains(process, l => l.Label == "冠詞");
        Assert.Contains(process, l => l.Label == "語順" && l.Text.Contains("述語を文末", StringComparison.Ordinal));
        Assert.Contains(process, l => l.Label == "時制" && l.Text.Contains("だ", StringComparison.Ordinal));
    }

    [Fact]
    public void 文法の解説に成り立ちと訳文での表れと根拠が入る()
    {
        var e = Build(Lang.En, "This bridge was built in 1900.", "この橋は 1900 年に建てられた。");
        var grammar = e.Sections.First(s => s.Title.StartsWith("3.", StringComparison.Ordinal));
        var passive = grammar.Blocks.First(b => b.Heading.StartsWith("受動態", StringComparison.Ordinal));
        Assert.Contains(passive.Lines, l => l.Label == "成り立ち" && l.Text.Contains("weorþan", StringComparison.Ordinal));
        Assert.Contains(passive.Lines, l => l.Label == "訳文での表れ" && l.Text.Contains("られた", StringComparison.Ordinal));
        Assert.Contains(passive.Lines, l => l.Certainty == Certainty.Web && l.Url!.StartsWith("https://en.wikipedia.org/wiki/English_passive_voice", StringComparison.Ordinal));
    }

    [Fact]
    public void ロシア語_格語尾から助詞への置き換えを推測する()
    {
        var e = Build(Lang.Ru, "Я читаю книгу.", "私は本を読んでいる。");
        var process = Lines(e, "4.").ToList();
        Assert.Contains(process, l => l.Label == "助詞" && l.Text.Contains("対格", StringComparison.Ordinal) && l.Text.Contains("本を", StringComparison.Ordinal));
        var words = e.Sections.First(s => s.Title.StartsWith("2.", StringComparison.Ordinal));
        Assert.Contains(words.Blocks, b => b.Heading.StartsWith("книгу → книга", StringComparison.Ordinal));
    }

    [Fact]
    public void 中国語_漢字の対応と構成の推測()
    {
        var lexicon = new MemoryLexiconSource();
        lexicon.Add(new Lexeme { Lang = Lang.Zh, Lemma = "学习", Reading = "xué xí", GlossEn = "to learn; to study", PosJa = "動詞" });
        lexicon.Add(new Lexeme { Lang = Lang.Zh, Lemma = "习", GlossEn = "to practice" });
        var e = Build(Lang.Zh, "我学习汉语。", "私は中国語を学習している。", lexicon);
        var word = e.Sections.First(s => s.Title.StartsWith("2.", StringComparison.Ordinal)).Blocks.First(b => b.Heading.StartsWith("学习", StringComparison.Ordinal));
        Assert.Contains(word.Lines, l => l.Label == "訳文との対応" && l.Text.Contains("学習", StringComparison.Ordinal) && l.Text.Contains("习＝習", StringComparison.Ordinal));
        Assert.Contains(word.Lines, l => l.Label == "構成（推測）" && l.Text.Contains("习（to practice）", StringComparison.Ordinal));
        Assert.Contains(word.Lines, l => l.Label == "読み" && l.Text == "xué xí");
    }

    [Fact]
    public void 補充形の推測()
    {
        var lexicon = new MemoryLexiconSource();
        lexicon.Forms.Add(new FormEntry(Lang.En, "went", "go", "動詞", "past", "enwiktionary"));
        lexicon.Add(new Lexeme { Lang = Lang.En, Lemma = "go", PosJa = "動詞", GlossJa = "行く", EtymologyChain = "go ← 中英語 gon〔継承〕" });
        var e = Build(Lang.En, "He went home.", "彼は家に帰った。", lexicon);
        var went = e.Sections.First(s => s.Title.StartsWith("2.", StringComparison.Ordinal)).Blocks.First(b => b.Heading.StartsWith("went", StringComparison.Ordinal));
        Assert.Contains(went.Lines, l => l.Text.Contains("補充形", StringComparison.Ordinal) && l.Certainty == Certainty.Inference);
        Assert.Contains(went.Lines, l => l.Label == "語の来歴");
    }

    [Fact]
    public void 辞書に無い語を挙げる()
    {
        var e = Build(Lang.En, "The quokka smiled.", "クオッカが笑った。");
        Assert.Contains("quokka", e.MissingWords);
        Assert.Contains(e.Sections, s => s.Title.StartsWith("5.", StringComparison.Ordinal));
    }

    [Fact]
    public void 文字と_HTML_に出す()
    {
        var e = Build(Lang.En, "It is going to rain.", "雨が降りそうだ。");
        var text = ExplanationRenderer.ToText(e);
        Assert.Contains("━━ 3. 文法の解説 ━━", text, StringComparison.Ordinal);
        Assert.Contains("［規則］検出", text, StringComparison.Ordinal);
        Assert.DoesNotContain("AI", text, StringComparison.Ordinal);
        var html = ExplanationRenderer.ToHtml("テスト <1>", [(1, e)], Core.Services.DictionaryUpdater.Sources);
        Assert.Contains("target=\"_blank\" rel=\"noopener\"", html, StringComparison.Ordinal);
        Assert.Contains("テスト &lt;1&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("AI", html, StringComparison.Ordinal);
        Assert.Contains("CC BY-SA 4.0", html, StringComparison.Ordinal);
        Assert.Contains("prefers-color-scheme: dark", html, StringComparison.Ordinal);
    }
}
