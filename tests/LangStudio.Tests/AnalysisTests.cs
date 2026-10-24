using LangStudio.Core.Analysis;
using LangStudio.Core.Models;

namespace LangStudio.Tests;

public class AnalysisTests
{
    private static AnalyzedSentence Analyze(Lang lang, string text, MemoryLexiconSource? lexicon = null) =>
        new SentenceAnalyzer(lexicon ?? new MemoryLexiconSource()).Analyze(lang, text);

    private static Token Word(AnalyzedSentence sentence, string surface) => sentence.Tokens.First(t => t.Surface == surface);

    [Fact]
    public void 英語の短縮形を分ける()
    {
        var tokens = Tokenizer.Tokenize(Lang.En, "I don't know. It's John's book, isn't it?");
        Assert.Equal(["I", "do", "n't", "know", ".", "It", "'s", "John", "'s", "book", ",", "is", "n't", "it", "?"], tokens.Select(t => t.Surface));
        Assert.Equal("can", Tokenizer.Tokenize(Lang.En, "can't")[0].Key);
        Assert.Equal("will", Tokenizer.Tokenize(Lang.En, "won't")[0].Key);
    }

    [Fact]
    public void ロシア語の強勢記号を外してキーにする()
    {
        var tokens = Tokenizer.Tokenize(Lang.Ru, "Я чита́ю кни́гу.");
        Assert.Equal("читаю", tokens[1].Key);
        Assert.Equal("книгу", tokens[2].Key);
    }

    [Fact]
    public void 中国語は辞書の語で分かち書きする()
    {
        var tokens = Tokenizer.Tokenize(Lang.Zh, "我是学生。他把书放在桌子上。", new MemoryLexiconSource().IsChineseWord);
        Assert.Equal(["我", "是", "学生", "。", "他", "把", "书", "放", "在", "桌子", "上", "。"], tokens.Select(t => t.Surface));
    }

    [Fact]
    public void 前後の最長一致で語数の少ない方を採る()
    {
        // 「研究生命」: 前から最長一致だと 研究生/命、後ろからだと 研究/生命（語数は同じ。1 字の語が少ない方 = 後ろ）
        var words = new HashSet<string> { "研究", "研究生", "生命" };
        var result = Tokenizer.SegmentRun("研究生命", words.Contains, 4).Select(w => w.Word);
        Assert.Equal(["研究", "生命"], result);
    }

    [Fact]
    public void 頻度で分かち書きし_俗語の我去より我と去を選ぶ()
    {
        var words = new HashSet<string> { "我", "去", "过", "去过", "我去", "北京" };
        var counts = new Dictionary<string, long> { ["我"] = 3669472, ["去"] = 370927, ["过"] = 126905, ["去过"] = 4608, ["北京"] = 1088, [Tokenizer.FrequencyTotalKey] = 60_000_000 };
        long Frequency(string w) => counts.TryGetValue(w, out var c) ? c : 0;
        Assert.Equal(["我", "去过", "北京"], Tokenizer.SegmentByFrequency("我去过北京", words.Contains, 4, Frequency).Select(w => w.Word));

        // 頻度表にだけある句（辞書に無い「本书」）は 1 語にしない
        counts["本书"] = 9000;
        Assert.Equal(["这", "本", "书"], Tokenizer.SegmentByFrequency("这本书", w => w is "这" or "本" or "书", 4, Frequency).Select(w => w.Word));
        counts.Remove("本书");

        // 去过 は文法の上では 去＋过 に分ける。不过 は分けない
        var split = Tokenizer.SplitGrammaticalSuffixes([("去过", 1), ("不过", 3), ("看看", 5)], words.Contains).Select(w => w.Word);
        Assert.Equal(["去", "过", "不过", "看", "看"], split);

        var lexicon = new MemoryLexiconSource();
        foreach (var (word, count) in counts)
        {
            lexicon.Frequencies[word] = count;
        }

        lexicon.Add(new Lexeme { Lang = Lang.Zh, Lemma = "我去", GlossEn = "(slang) wow" });
        var sentence = new SentenceAnalyzer(lexicon).Analyze(Lang.Zh, "我去过北京。");
        Assert.Equal(["我", "去", "过", "北京", "。"], sentence.Tokens.Select(t => t.Surface));
    }

    [Fact]
    public void 英語の変化形を規則と基本語で解釈する()
    {
        var s = Analyze(Lang.En, "She walked to the station and saw two cats. My brother is taller.");
        Assert.True(Word(s, "walked").HasAllTags(["verb", "past"]));
        Assert.Equal("walk", Word(s, "walked").Best!.Lemma);
        Assert.Equal("see", Word(s, "saw").Best!.Lemma);
        Assert.True(Word(s, "cats").HasAllTags(["noun", "pl"]));
        Assert.Equal("tall", Word(s, "taller").Best!.Lemma);
        Assert.True(Word(s, "taller").HasTag("cmp"));
    }

    [Fact]
    public void 品詞の合わない比較級の推定はしない()
    {
        // teacher は teach（動詞）の比較級ではない
        var s = Analyze(Lang.En, "The teacher reads.");
        Assert.False(Word(s, "teacher").HasTag("cmp"));
        Assert.True(Word(s, "reads").HasAllTags(["verb", "3sg"]));
    }

    [Fact]
    public void ロシア語は前置詞の支配で格を絞る()
    {
        var s = Analyze(Lang.Ru, "Я живу в Москве.");
        var moscow = Word(s, "Москве");
        Assert.Equal("Москва", moscow.Best!.Lemma, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("pre", moscow.Best.Tags);
        Assert.DoesNotContain(moscow.Analyses, a => a.Tags.Contains("dat"));
        Assert.Contains("前置詞 в", moscow.DisambiguationNote, StringComparison.Ordinal);
    }

    [Fact]
    public void 前置詞が無ければ前置格の解釈を外す()
    {
        var s = Analyze(Lang.Ru, "Я звоню маме.");
        var mother = Word(s, "маме");
        Assert.Contains("dat", mother.Best!.Tags);
        Assert.DoesNotContain(mother.Analyses, a => a.Tags.Contains("pre"));
    }

    [Fact]
    public void ロシア語の動詞に体のタグを補う()
    {
        var s = Analyze(Lang.Ru, "Я прочитала эту книгу.");
        var verb = Word(s, "прочитала");
        Assert.True(verb.HasAllTags(["verb", "past", "f", "pf"]));
        Assert.True(Word(s, "книгу").HasAllTags(["noun", "acc"]));
    }

    [Fact]
    public void 辞書の変化形は規則より優先される()
    {
        var lexicon = new MemoryLexiconSource();
        lexicon.Forms.Add(new FormEntry(Lang.Ru, "книги", "кни́га", "名詞", "gen+s", "enwiktionary"));
        lexicon.Add(new Lexeme { Lang = Lang.Ru, Lemma = "книга", PosJa = "名詞", GlossJa = "本" });
        var s = Analyze(Lang.Ru, "Нет книги.", lexicon);
        var book = Word(s, "книги");
        Assert.Equal(AnalysisSource.Dictionary, book.Best!.Source);
        Assert.Equal("книга", book.Best.Lemma);
        Assert.NotNull(book.Lexeme);
    }

    [Fact]
    public void 和訳の中の対応を探す()
    {
        var s = Analyze(Lang.En, "I walked to the station yesterday.");
        var alignments = TranslationAligner.Align(s, "昨日、駅まで歩いた。");
        string? Of(string surface) => alignments.FirstOrDefault(a => a.TokenIndex == Word(s, surface).Index)?.JapaneseText;
        Assert.Equal("歩", Of("walked"));
        Assert.Equal("駅", Of("station"));
        Assert.Equal("昨日", Of("yesterday"));
    }

    [Fact]
    public void 中国語は漢字の対応で訳語を見つける()
    {
        var lexicon = new MemoryLexiconSource();
        lexicon.Add(new Lexeme { Lang = Lang.Zh, Lemma = "历史", PosJa = "名詞", GlossEn = "history" });
        var s = Analyze(Lang.Zh, "我喜欢历史。", lexicon);
        var alignments = TranslationAligner.Align(s, "私は歴史が好きだ。");
        var history = alignments.Single(a => s.Tokens[a.TokenIndex].Surface == "历史");
        Assert.Equal("歴史", history.JapaneseText);
        Assert.Equal("漢字の対応", history.Method);
    }

    [Theory]
    [InlineData('习', '習')]
    [InlineData('书', '書')]
    [InlineData('说', '説')]
    [InlineData('车', '車')]
    [InlineData('龙', '竜')]
    [InlineData('人', '人')]
    public void 簡体字を日本の字にする(char simplified, char japanese)
    {
        Assert.Equal(japanese, KanjiMap.ToJapanese(simplified));
    }

    [Fact]
    public void 語義の分け方と探す形()
    {
        Assert.Equal(["走る", "駆ける", "流れる"], TranslationAligner.SplitGloss("走る、駆ける；（液体が）流れる"));
        Assert.Equal(["学習する", "学習"], TranslationAligner.Variants("学習する").Distinct());
        Assert.Contains("走", TranslationAligner.Variants("走る"));
        Assert.DoesNotContain("に", TranslationAligner.SplitGloss("〜に"));
    }
}
