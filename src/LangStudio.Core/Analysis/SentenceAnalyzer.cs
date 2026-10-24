using LangStudio.Core.Models;
using LangStudio.Core.Repositories;
using LangStudio.Core.Text;

namespace LangStudio.Core.Analysis;

/// <summary>解析で辞書を引く窓口（本番は SQL Server、テストはメモリ）。</summary>
public interface ILexiconSource
{
    IReadOnlyDictionary<string, Lexeme> FindLexemes(Lang lang, IReadOnlyCollection<string> keys);

    IReadOnlyList<FormEntry> FindForms(Lang lang, IReadOnlyCollection<string> keys);

    bool IsChineseWord(string text);

    /// <summary>中国語の語の出現回数（頻度表）。Tokenizer.FrequencyTotalKey で総数。頻度表が無ければ null（最長一致で分かち書きする）。</summary>
    Func<string, long>? ChineseFrequency { get; }
}

/// <summary>SQL Server の辞書を引く。中国語の語の一覧は初回にまとめて読み込む。</summary>
public sealed class DbLexiconSource : ILexiconSource
{
    private readonly DictionaryRepository _repository;
    private HashSet<string>? _chineseWords;
    private Dictionary<string, long>? _frequency;

    public DbLexiconSource(DictionaryRepository repository) => _repository = repository;

    public IReadOnlyDictionary<string, Lexeme> FindLexemes(Lang lang, IReadOnlyCollection<string> keys) => _repository.FindLexemes(lang, keys);

    public IReadOnlyList<FormEntry> FindForms(Lang lang, IReadOnlyCollection<string> keys) => _repository.FindForms(lang, keys);

    public bool IsChineseWord(string text)
    {
        _chineseWords ??= _repository.GetChineseWordKeys().Concat(CoreLexicon.ChineseWords()).ToHashSet(StringComparer.Ordinal);
        return _chineseWords.Contains(text);
    }

    public Func<string, long>? ChineseFrequency
    {
        get
        {
            _frequency ??= LoadFrequency();
            var map = _frequency;
            return map.Count == 0 ? null : word => map.TryGetValue(word, out var count) ? count : 0;
        }
    }

    private Dictionary<string, long> LoadFrequency()
    {
        var map = _repository.GetFrequencyCounts(Lang.Zh);
        if (map.Count > 0)
        {
            map[Tokenizer.FrequencyTotalKey] = map.Values.Sum();
        }

        return map;
    }

    /// <summary>CC-CEDICT・頻度表を取り込み直したときなどに呼ぶ。</summary>
    public void Reset()
    {
        _chineseWords = null;
        _frequency = null;
    }
}

/// <summary>メモリ上の辞書（テスト・辞書の無い環境用）。</summary>
public sealed class MemoryLexiconSource : ILexiconSource
{
    public Dictionary<(Lang, string), Lexeme> Lexemes { get; } = [];
    public List<FormEntry> Forms { get; } = [];

    public IReadOnlyDictionary<string, Lexeme> FindLexemes(Lang lang, IReadOnlyCollection<string> keys) =>
        Lexemes.Where(p => p.Key.Item1 == lang && (keys.Contains(p.Key.Item2) || (p.Value.Traditional is not null && keys.Contains(p.Value.Traditional))))
            .ToDictionary(p => p.Key.Item2, p => p.Value);

    public IReadOnlyList<FormEntry> FindForms(Lang lang, IReadOnlyCollection<string> keys) =>
        Forms.Where(f => f.Lang == lang && keys.Contains(TextKeys.Key(lang, f.Form))).ToList();

    public bool IsChineseWord(string text) => CoreLexicon.Contains(Lang.Zh, text) || Lexemes.ContainsKey((Lang.Zh, text));

    public Dictionary<string, long> Frequencies { get; } = new(StringComparer.Ordinal);

    public Func<string, long>? ChineseFrequency => Frequencies.Count == 0 ? null : word => Frequencies.TryGetValue(word, out var count) ? count : 0;

    public void Add(Lexeme lexeme)
    {
        lexeme.LemmaKey = TextKeys.Key(lexeme.Lang, lexeme.Lemma);
        Lexemes[(lexeme.Lang, lexeme.LemmaKey)] = lexeme;
    }
}

/// <summary>解析した 1 文。</summary>
public sealed class AnalyzedSentence
{
    public required Lang Lang { get; init; }
    public required string Text { get; init; }
    public required List<Token> Tokens { get; init; }

    public IEnumerable<Token> Words => Tokens.Where(t => t.IsWord);

    /// <summary>辞書にも同梱の基本語にも無く、規則でも推定できなかった語。</summary>
    public List<Token> UnknownWords => Words.Where(t => t.Analyses.Count == 0 && !IsNumber(t.Surface)).ToList();

    /// <summary>
    /// 辞書（Web から取り込んだもの）に見出しが無い語。中国語は CC-CEDICT にしか無い語（和訳・語源が未取得）も含める。
    /// </summary>
    public List<Token> NotInDictionary => Words.Where(t => !IsNumber(t.Surface)
        && (t.Lexeme is null || (Lang == Models.Lang.Zh && !t.Lexeme.Sources.Contains("wiktionary", StringComparison.Ordinal)))).ToList();

    private static bool IsNumber(string text) => text.All(char.IsDigit);
}

/// <summary>文を語に区切り、辞書・基本語・規則で解釈を付ける。</summary>
public sealed class SentenceAnalyzer
{
    private readonly ILexiconSource _lexicon;

    public SentenceAnalyzer(ILexiconSource lexicon) => _lexicon = lexicon;

    public AnalyzedSentence Analyze(Lang lang, string text)
    {
        var tokens = Tokenizer.Tokenize(lang, text, _lexicon.IsChineseWord, 8, lang == Lang.Zh ? _lexicon.ChineseFrequency : null);
        var keys = tokens.Where(t => t.IsWord).Select(t => t.Key).Distinct(StringComparer.Ordinal).ToList();

        var forms = _lexicon.FindForms(lang, keys);
        var formsByKey = forms.GroupBy(f => TextKeys.Key(lang, f.Form)).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var lemmaKeys = keys
            .Concat(forms.Select(f => TextKeys.Key(lang, f.Lemma)))
            .Concat(keys.SelectMany(k => CoreLexicon.Lookup(lang, k)).Select(a => a.LemmaKey))
            .ToList();

        // 規則の推定で出てくる見出し語の候補も、まとめて引いておく
        var everything = new HashSet<string>(StringComparer.Ordinal);
        var guessKeys = keys.SelectMany(k => Morphology.Guess(lang, k, _ => everything)).Select(a => a.LemmaKey);
        var lexemes = _lexicon.FindLexemes(lang, lemmaKeys.Concat(guessKeys).Distinct(StringComparer.Ordinal).ToList());

        IReadOnlySet<string>? LemmaTags(string lemmaKey)
        {
            HashSet<string>? tags = null;
            if (lexemes.TryGetValue(lemmaKey, out var found))
            {
                tags = Morphology.PosTags(found.PosJa).ToHashSet(StringComparer.Ordinal);
            }

            if (CoreLexicon.IsLemma(lang, lemmaKey))
            {
                tags ??= new HashSet<string>(StringComparer.Ordinal);
                foreach (var analysis in CoreLexicon.Lookup(lang, lemmaKey).Where(a => a.LemmaKey == lemmaKey))
                {
                    tags.UnionWith(analysis.Tags.Where(t => t is "verb" or "noun" or "adj" or "adv"));
                }
            }

            return tags;
        }

        foreach (var token in tokens)
        {
            if (!token.IsWord)
            {
                token.Analyses.Add(new TokenAnalysis(token.Surface, token.Key, ["punct"], AnalysisSource.Core));
                continue;
            }

            // 1) 辞書の変化形
            if (formsByKey.TryGetValue(token.Key, out var entries))
            {
                foreach (var entry in entries)
                {
                    var lemmaKey = TextKeys.Key(lang, entry.Lemma);
                    var tags = entry.TagSet.Concat(Morphology.PosTags(entry.PosJa));
                    AddAnalysis(token, new TokenAnalysis(TextKeys.StripStress(entry.Lemma), lemmaKey, tags, AnalysisSource.Dictionary));
                }
            }

            // 2) 辞書の見出し語そのもの（reading のように変化形でもある語は、動詞の原形とはしない）。
            //    同梱の基本語に同じ見出しがあれば、そちらの細かいタグを使う（CC-CEDICT の品詞は語義の書き方からの推定で粗い）
            var coreHasLemma = CoreLexicon.Lookup(lang, token.Key).Any(a => a.LemmaKey == token.Key);
            if (lexemes.TryGetValue(token.Key, out var lexeme) && !coreHasLemma)
            {
                var tags = Morphology.PosTags(lexeme.PosJa).ToList();
                if (formsByKey.ContainsKey(token.Key))
                {
                    tags.Remove("verb");
                }

                if (lang == Lang.En && tags.Contains("verb"))
                {
                    tags.Add("base");
                }

                if (lang == Lang.Ru && tags.Contains("verb") && (token.Key.EndsWith("ть", StringComparison.Ordinal) || token.Key.EndsWith("ти", StringComparison.Ordinal) || token.Key.EndsWith("ться", StringComparison.Ordinal) || token.Key.EndsWith("чь", StringComparison.Ordinal)))
                {
                    tags.Add("inf");
                }

                AddAnalysis(token, new TokenAnalysis(lexeme.Lemma, lexeme.LemmaKey, tags, AnalysisSource.Dictionary));
            }

            // 3) 同梱の基本語
            foreach (var core in CoreLexicon.Lookup(lang, token.Key))
            {
                AddAnalysis(token, core);
            }

            // 4) 規則で推定（ここまでで何も無いとき）
            if (token.Analyses.Count == 0)
            {
                foreach (var guess in Morphology.Guess(lang, token.Key, LemmaTags))
                {
                    AddAnalysis(token, guess);
                }
            }
        }

        var sentence = new AnalyzedSentence { Lang = lang, Text = text, Tokens = tokens };
        Refine(sentence, lexemes);
        foreach (var token in tokens.Where(t => t.IsWord && t.Best is not null))
        {
            token.Lexeme = lexemes.TryGetValue(token.Best!.LemmaKey, out var found) ? found : null;
        }

        return sentence;
    }

    private static void AddAnalysis(Token token, TokenAnalysis analysis)
    {
        var same = token.Analyses.FirstOrDefault(a => a.LemmaKey == analysis.LemmaKey && a.Tags.SetEquals(analysis.Tags));
        if (same is null)
        {
            // 辞書の見出し語の解釈（品詞だけ）が、基本語の詳しい解釈と重なるときは、詳しい方のタグを足す
            token.Analyses.Add(analysis);
        }
    }

    /// <summary>前後の語を見て解釈を絞る・タグを補う（理由は DisambiguationNote に残す）。</summary>
    private static void Refine(AnalyzedSentence sentence, IReadOnlyDictionary<string, Lexeme> lexemes)
    {
        var tokens = sentence.Tokens;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (!token.IsWord || token.Analyses.Count == 0)
            {
                continue;
            }

            // 見出し語の辞書情報からタグを補う（ロシア語の体・再帰・移動動詞）
            foreach (var analysis in token.Analyses)
            {
                if (analysis.Tags.Contains("verb") && !analysis.Tags.Contains("impf") && !analysis.Tags.Contains("pf"))
                {
                    var aspect = lexemes.TryGetValue(analysis.LemmaKey, out var lexeme) && lexeme.Aspect is "impf" or "pf"
                        ? lexeme!.Aspect
                        : CoreLexicon.Lookup(sentence.Lang, analysis.LemmaKey).Select(a => a.Tags.Contains("pf") ? "pf" : a.Tags.Contains("impf") ? "impf" : null).FirstOrDefault(a => a is not null);
                    if (aspect is not null)
                    {
                        analysis.Tags.Add(aspect);
                    }
                }

                if (sentence.Lang == Lang.Ru && analysis.Tags.Contains("verb"))
                {
                    if (token.Key.EndsWith("ся", StringComparison.Ordinal) || token.Key.EndsWith("сь", StringComparison.Ordinal))
                    {
                        analysis.Tags.Add("refl");
                    }

                    if (Morphology.RussianMotionVerbs.Contains(analysis.LemmaKey))
                    {
                        analysis.Tags.Add("motion");
                    }
                }
            }

            var previous = PreviousWord(tokens, i);
            if (sentence.Lang == Lang.Ru)
            {
                RefineRussianCase(tokens, i);
                DropPrepositionalWithoutPreposition(tokens, i);
            }
            else if (sentence.Lang == Lang.En && previous is not null)
            {
                // a / the / my の後は名詞の解釈を優先、代名詞・名詞の後は動詞の 3 単現を優先
                if (previous.HasTag("det") || previous.HasTag("adj"))
                {
                    Prefer(token, a => a.Tags.Contains("noun") || a.Tags.Contains("adj"));
                }
                else if (previous.HasTag("pron") || previous.HasTag("noun"))
                {
                    Prefer(token, a => a.Tags.Contains("verb"));
                }

                // to・法助動詞・do の後の原形
                if (previous.Key is "to" || previous.HasTag("modal") || (previous.HasLemma("do") && previous.HasTag("aux")))
                {
                    foreach (var analysis in token.Analyses.Where(a => a.Tags.Contains("verb") && a.Tags.Contains("base")))
                    {
                        analysis.Tags.Add("inf");
                    }

                    Prefer(token, a => a.Tags.Contains("verb") && a.Tags.Contains("base"));
                }
            }
        }
    }

    /// <summary>ロシア語: 前置格は前置詞の後ろでしか使わないので、前（3 語以内）に前置詞が無ければ前置格の解釈を外す。</summary>
    private static void DropPrepositionalWithoutPreposition(List<Token> tokens, int index)
    {
        var token = tokens[index];
        if (!token.Analyses.Any(a => a.Tags.Contains("pre") || a.Tags.Contains("loc")) || token.HasTag("prep"))
        {
            return;
        }

        for (var j = index - 1; j >= 0 && j >= index - 3; j--)
        {
            if (tokens[j].HasTag("prep"))
            {
                return;
            }
        }

        if (token.Analyses.Any(a => !a.Tags.Contains("pre") && !a.Tags.Contains("loc")))
        {
            token.Analyses.RemoveAll(a => a.Tags.Contains("pre") || a.Tags.Contains("loc"));
            token.DisambiguationNote ??= "前置詞が無いので、前置格の解釈は外した";
        }
    }

    private static Token? PreviousWord(List<Token> tokens, int index)
    {
        for (var j = index - 1; j >= 0; j--)
        {
            if (tokens[j].IsWord)
            {
                return tokens[j];
            }

            if (tokens[j].Surface is "." or "!" or "?" or "。")
            {
                return null;
            }
        }

        return null;
    }

    private static void Prefer(Token token, Func<TokenAnalysis, bool> predicate)
    {
        var preferred = token.Analyses.Where(predicate).ToList();
        if (preferred.Count == 0 || preferred.Count == token.Analyses.Count)
        {
            return;
        }

        var rest = token.Analyses.Where(a => !predicate(a)).ToList();
        token.Analyses.Clear();
        token.Analyses.AddRange(preferred);
        token.Analyses.AddRange(rest);
    }

    /// <summary>ロシア語: 前置詞の直後の名詞句（形容詞・所有代名詞を含め最大 3 語）を、その前置詞が要求する格に絞る。</summary>
    private static void RefineRussianCase(List<Token> tokens, int index)
    {
        var token = tokens[index];
        if (!Morphology.RussianGovernment.TryGetValue(token.Key, out var cases) || !token.HasTag("prep"))
        {
            return;
        }

        var seen = 0;
        for (var j = index + 1; j < tokens.Count && seen < 3; j++)
        {
            var next = tokens[j];
            if (!next.IsWord)
            {
                break;
            }

            seen++;
            var hasCase = next.Analyses.Where(a => a.Tags.Overlaps(["nom", "gen", "dat", "acc", "ins", "pre", "loc", "par"])).ToList();
            if (hasCase.Count == 0)
            {
                continue;
            }

            var matching = hasCase.Where(a => a.Tags.Overlaps(cases)).ToList();
            if (matching.Count > 0 && matching.Count < next.Analyses.Count)
            {
                next.Analyses.RemoveAll(a => a.Tags.Overlaps(["nom", "gen", "dat", "acc", "ins", "pre", "loc", "par"]) && !a.Tags.Overlaps(cases));
                next.DisambiguationNote = $"前置詞 {token.Surface} は{string.Join("・", cases.Select(Wikitext.GrammarTags.JapaneseName))}を要求するので、その解釈に絞った";
            }

            // 名詞に当たったら名詞句はそこまで
            if (next.Analyses.Any(a => a.Tags.Contains("noun") || a.Tags.Contains("pron")) && !next.HasTag("poss") && !next.HasTag("det"))
            {
                break;
            }
        }
    }
}
