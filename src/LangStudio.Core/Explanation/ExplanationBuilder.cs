using System.Text.RegularExpressions;
using LangStudio.Core.Analysis;
using LangStudio.Core.Grammar;
using LangStudio.Core.Models;
using LangStudio.Core.Text;
using LangStudio.Core.Wikitext;

namespace LangStudio.Core.Explanation;

/// <summary>
/// 対訳 1 組（原文と和訳）から解説を組み立てる。
///   1. 文の概要  2. 語の解説（意味・変化形・語源・成り立ち）  3. 文法の解説（文法辞書・成り立ち・Web 原文）
///   4. 訳出の過程（どういう過程でこの和訳になったかの推測）  5. 辞書に無かった語
/// 事実（辞書・規則・Web 原文）と推測をラベルで分け、推測には根拠を書く。
/// </summary>
public sealed partial class ExplanationBuilder
{
    private static readonly string[] JapanesePronouns =
        ["私", "僕", "俺", "わたし", "あたし", "我々", "われわれ", "あなた", "君", "きみ", "お前", "彼", "彼女", "自分"];

    private readonly ILexiconSource _lexicon;
    private readonly SentenceAnalyzer _analyzer;
    private readonly GrammarDetector _detector;

    public ExplanationBuilder(ILexiconSource lexicon, IEnumerable<GrammarItem> grammar)
    {
        _lexicon = lexicon;
        _analyzer = new SentenceAnalyzer(lexicon);
        _detector = new GrammarDetector(grammar);
    }

    public PairExplanation Build(Lang lang, string source, string japanese)
    {
        var sentence = _analyzer.Analyze(lang, source);
        var hits = _detector.Detect(sentence, japanese);
        var alignments = TranslationAligner.Align(sentence, japanese);
        var explanation = new PairExplanation
        {
            Lang = lang,
            Source = source,
            Japanese = japanese,
            Sentence = sentence,
            GrammarHits = hits,
            Alignments = alignments,
        };

        explanation.MissingWords.AddRange(sentence.NotInDictionary
            .Where(t => !t.HasTag("punct") && !(t.Best?.Source == AnalysisSource.Core && t.Best.Tags.Overlaps(["prep", "conj", "det", "particle", "pron", "aux", "modal", "neg", "num", "cl"])))
            // 規則で推定した見出し語は誤りうるので、元の語形で取りに行く（ウィクショナリーが変化形から見出し語へ案内する）
            .Select(t => t.Best is null || t.Best.Source == AnalysisSource.Rule ? t.Surface : t.Best.Lemma)
            .Distinct(StringComparer.Ordinal));

        explanation.Sections.Add(BuildOverview(explanation));
        explanation.Sections.Add(BuildWords(explanation));
        explanation.Sections.Add(BuildGrammar(explanation));
        explanation.Sections.Add(BuildProcess(explanation));
        if (explanation.MissingWords.Count > 0)
        {
            var missing = new ExplanationSection
            {
                Title = "5. 辞書に無い（和訳・語源が未取得の）語",
                Note = "「足りない語を Web から取得」（または「辞書の取得・更新」）でウィクショナリーから取り込むと、和訳・語源の解説が詳しくなります。",
            };
            var block = new ExplanationBlock { Heading = "取り込むと詳しくなる語" };
            block.Add("語", string.Join("、", explanation.MissingWords), Certainty.Rule);
            missing.Blocks.Add(block);
            explanation.Sections.Add(missing);
        }

        return explanation;
    }

    // ===== 1. 概要 =====

    private static ExplanationSection BuildOverview(PairExplanation e)
    {
        var section = new ExplanationSection { Title = "1. 文の概要" };
        var block = new ExplanationBlock { Heading = e.Lang.NameJa() + "の文" };
        block.Add("原文", e.Source, Certainty.Dictionary);
        block.Add("和訳", e.Japanese, Certainty.Dictionary);

        var words = e.Sentence.Words.ToList();
        var inDictionary = words.Count(w => w.Lexeme is not null);
        block.Add("語数", $"{words.Count} 語（Web から取り込んだ辞書にある語 {inDictionary} 語）", Certainty.Rule);

        var kinds = new List<string>();
        if (e.GrammarHits.Any(h => h.Item.Code is "EN-QUESTION" or "ZH-MA" or "RU-LI") || e.Source.TrimEnd().EndsWith('?') || e.Source.TrimEnd().EndsWith('？'))
        {
            kinds.Add("疑問文");
        }

        if (e.Sentence.Words.Any(t => t.HasTag("neg")))
        {
            kinds.Add("否定を含む");
        }

        if (e.GrammarHits.Any(h => h.Item.Code.EndsWith("IMPERATIVE", StringComparison.Ordinal)))
        {
            kinds.Add("命令・依頼");
        }

        block.Add("文の種類", kinds.Count == 0 ? "平叙文" : string.Join("・", kinds), Certainty.Rule);
        if (e.GrammarHits.Count > 0)
        {
            block.Add("見つかった文法", string.Join("、", e.GrammarHits.Select(h => h.Item.NameJa)), Certainty.Rule);
        }

        section.Blocks.Add(block);
        return section;
    }

    // ===== 2. 語 =====

    private ExplanationSection BuildWords(PairExplanation e)
    {
        var section = new ExplanationSection
        {
            Title = "2. 語の解説",
            Note = "［辞書］は Web から取り込んだ辞書（ウィクショナリー・CC-CEDICT）または同梱の基本語、［推測］はこのソフトが手掛かりから組み立てたものです。",
        };

        // 中国語の 2 字以上の語は、1 字ずつの意味も引いて構成を説明する
        Dictionary<string, Lexeme> chars = [];
        if (e.Lang == Lang.Zh)
        {
            var keys = e.Sentence.Words.Where(t => t.Surface.Length >= 2 && t.Surface.All(TextKeys.IsHan)).SelectMany(t => t.Surface.Select(c => c.ToString())).Distinct().ToList();
            chars = _lexicon.FindLexemes(Lang.Zh, keys).ToDictionary(p => p.Key, p => p.Value);
        }

        foreach (var token in e.Sentence.Words)
        {
            section.Blocks.Add(BuildWord(e, token, chars));
        }

        return section;
    }

    private static ExplanationBlock BuildWord(PairExplanation e, Token token, IReadOnlyDictionary<string, Lexeme> chars)
    {
        var best = token.Best;
        var lexeme = token.Lexeme;
        var pos = best is null ? "" : PosName(best.Tags);
        var heading = best is null || best.LemmaKey == token.Key
            ? token.Surface + (pos.Length > 0 ? "（" + pos + "）" : "")
            : token.Surface + " → " + best.Lemma + (pos.Length > 0 ? "（" + pos + "）" : "");
        var block = new ExplanationBlock { Heading = heading };

        if (best is null)
        {
            block.Add("辞書", "辞書にも同梱の基本語にも無く、語尾の規則でも見出し語を推定できなかった。", Certainty.Rule);
            return block;
        }

        // 形（変化形）
        var form = GrammarTags.Describe(best.Tags.Where(t => t is not ("noun" or "verb" or "adj" or "adv" or "pron" or "prep" or "conj" or "particle" or "det" or "art" or "aux" or "modal" or "num" or "cl" or "punct" or "pred" or "wh" or "rel" or "exist" or "copula" or "struct" or "aspect" or "dir" or "result" or "expl" or "to" or "clitic" or "q" or "cond" or "neg" or "poss" or "motion" or "prog" or "pass" or "an" or "inan")));
        if (best.LemmaKey != token.Key || form.Length > 0)
        {
            var text = best.LemmaKey != token.Key
                ? $"{best.Lemma} の{(form.Length > 0 ? form : "変化形")}"
                : form;
            var label = best.Source == AnalysisSource.Rule ? "推測" : "辞書";
            var certainty = best.Source == AnalysisSource.Rule ? Certainty.Inference : Certainty.Dictionary;
            if (best.Source == AnalysisSource.Rule)
            {
                text += "（辞書に変化形が無いため、語尾の規則から推定）";
            }
            else if (best.Source == AnalysisSource.Core)
            {
                text += "（同梱の基本語）";
            }

            block.Add(label == "推測" ? "形（推定）" : "形", text, certainty);
            if (token.Analyses.Count > 1)
            {
                var others = token.Analyses.Skip(1).Take(3).Select(a => a.Lemma + " の" + (GrammarTags.Describe(a.Tags).Length > 0 ? GrammarTags.Describe(a.Tags) : PosName(a.Tags))).Distinct();
                block.Add("ほかの解釈", string.Join("／", others), Certainty.Rule);
            }
        }

        block.Add("絞り込み", token.DisambiguationNote, Certainty.Rule);

        if (lexeme is not null)
        {
            block.Add("読み", lexeme.Reading, Certainty.Dictionary);
            var ja = lexeme.Senses.Where(s => s.GlossLang == "ja").Select(s => s.Gloss).Distinct().Take(4).ToList();
            if (ja.Count > 0)
            {
                block.Add("意味", string.Join("；", ja), Certainty.Dictionary);
            }
            else if (!string.IsNullOrEmpty(lexeme.GlossJa))
            {
                block.Add("意味", lexeme.GlossJa, Certainty.Dictionary);
            }
            else if (!string.IsNullOrEmpty(lexeme.GlossEn))
            {
                block.Add("意味（英語）", TextKeys.Truncate(lexeme.GlossEn, 220) + "　※日本語の語義は未取得", Certainty.Dictionary);
            }

            if (lexeme.Aspect is "impf" or "pf")
            {
                var aspect = lexeme.Aspect == "pf" ? "完了体" : "不完了体";
                block.Add("体", aspect + (string.IsNullOrEmpty(lexeme.AspectPartner) ? "" : "（対になる動詞: " + lexeme.AspectPartner + "）"), Certainty.Dictionary);
            }

            block.Add("語の来歴", lexeme.EtymologyChain, Certainty.Dictionary);
            block.Add("語源（日本語版）", TextKeys.Truncate(lexeme.EtymologyJa, 400), Certainty.Dictionary);
            if (string.IsNullOrEmpty(lexeme.EtymologyJa))
            {
                block.Add("語源（英語版の原文）", TextKeys.Truncate(lexeme.EtymologyEn, 400), Certainty.Web);
            }

            if (!string.IsNullOrEmpty(lexeme.OriginNotes))
            {
                foreach (var note in lexeme.OriginNotes!.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    block.Add("成り立ちの種類", note, Certainty.Dictionary);
                }
            }

            block.Add("字源", TextKeys.Truncate(lexeme.GlyphOrigin, 300), Certainty.Dictionary);
            block.Add("メモ", lexeme.UserNote, Certainty.Dictionary);
        }
        else if (best.GlossJa is not null || CoreLexicon.GlossOfLemma(e.Lang, best.LemmaKey) is not null)
        {
            block.Add("意味", best.GlossJa ?? CoreLexicon.GlossOfLemma(e.Lang, best.LemmaKey), Certainty.Dictionary);
        }

        // 補充形の推測（go と went、хороший と лучше のように形が大きく違う）
        if (e.Lang != Lang.Zh && best.LemmaKey != token.Key && token.Key.Length >= 2 && best.LemmaKey.Length >= 2
            && !token.Key.StartsWith(best.LemmaKey[..Math.Min(2, best.LemmaKey.Length)], StringComparison.Ordinal)
            && !best.Tags.Contains("pron"))
        {
            block.Add("推測", $"{token.Surface} と見出し語 {best.Lemma} は語頭から形が違う。別の語の形を変化形として取り込んだ「補充形」の可能性がある（語の来歴・語源で確かめられる）。", Certainty.Inference);
        }

        // 中国語の構成と漢字の対応
        if (e.Lang == Lang.Zh && token.Surface.Length >= 2 && token.Surface.All(TextKeys.IsHan))
        {
            var parts = token.Surface.Select(c => c.ToString()).Select(c =>
            {
                var meaning = chars.TryGetValue(c, out var l) ? FirstMeaning(l) : CoreLexicon.GlossOfLemma(Lang.Zh, c);
                return meaning is null ? c : $"{c}（{TextKeys.Truncate(meaning, 24)}）";
            });
            block.Add("構成（推測）", string.Join(" ＋ ", parts) + "。1 字ずつの意味の組み合わせから語の意味ができている可能性がある。", Certainty.Inference);
        }

        var alignment = e.Alignments.FirstOrDefault(a => a.TokenIndex == token.Index);
        if (alignment is not null)
        {
            var text = $"訳文の「{alignment.JapaneseText}」に対応していると考えられる（{alignment.Method}から）。";
            if (alignment.Method == "漢字の対応")
            {
                var differing = token.Surface.Where(KanjiMap.Differs).Select(c => $"{c}＝{KanjiMap.ToJapanese(c)}").ToList();
                text = $"訳文の「{alignment.JapaneseText}」と同じ漢字の語（{(differing.Count > 0 ? "簡体字の " + string.Join("、", differing) : "字形も同じ")}）。日本語と中国語が共有する漢語で、そのまま訳語に使われたと考えられる。";
            }

            block.Add("訳文との対応", text, Certainty.Inference);
        }

        return block;
    }

    private static string? FirstMeaning(Lexeme lexeme)
    {
        if (!string.IsNullOrEmpty(lexeme.GlossJa))
        {
            return lexeme.GlossJa!.Split('；', '、')[0];
        }

        var ja = lexeme.Senses.FirstOrDefault(s => s.GlossLang == "ja");
        if (ja is not null)
        {
            return ja.Gloss;
        }

        // CC-CEDICT の「[zhuō] table」の読みの部分は外す
        var first = lexeme.GlossEn?.Split(';', '|')[0].Trim();
        return first is null ? null : ReadingPrefixRegex().Replace(first, "").Trim();
    }

    private static string PosName(IEnumerable<string> tags)
    {
        foreach (var tag in tags)
        {
            var name = tag switch
            {
                "verb" => "動詞",
                "noun" => "名詞",
                "adj" => "形容詞",
                "adv" => "副詞",
                "pron" => "代名詞",
                "prep" => "前置詞",
                "conj" => "接続詞",
                "particle" => "助詞・小辞",
                "det" or "art" => "限定詞",
                "aux" => "助動詞",
                "modal" => "助動詞",
                "num" => "数詞",
                "cl" => "量詞",
                "pred" => "述語副詞",
                _ => null,
            };
            if (name is not null)
            {
                return name;
            }
        }

        return "";
    }

    // ===== 3. 文法 =====

    private static ExplanationSection BuildGrammar(PairExplanation e)
    {
        var section = new ExplanationSection
        {
            Title = "3. 文法の解説",
            Note = e.GrammarHits.Count == 0
                ? "文法辞書のパターンに当たる項目はありませんでした（文法辞書の画面でパターンを追加できます）。"
                : "［規則］は文法辞書のパターンで検出したこと、［辞書］は文法辞書の解説、［Web 原文］は根拠にしたページの抜粋、［推測］は訳文と照らした推測です。",
        };

        foreach (var hit in e.GrammarHits)
        {
            var item = hit.Item;
            var block = new ExplanationBlock { Heading = $"{item.NameJa}（{item.CategoryJa}・{item.LevelJa}）　該当: {hit.MatchedText}" };
            block.Add("検出", $"文法辞書のパターン（{item.Code}）が「{hit.MatchedText}」に一致した。", Certainty.Rule);
            block.Add("要点", item.SummaryJa, Certainty.Dictionary);
            block.Add("説明", item.ExplanationJa, Certainty.Dictionary);
            block.Add("成り立ち", item.OriginJa, Certainty.Dictionary);
            if (hit.MarkerFound == true)
            {
                block.Add("訳文での表れ", $"訳文の「{hit.MarkerText}」に、この文法の意味が表れていると考えられる。", Certainty.Inference);
            }
            else if (hit.MarkerFound == false)
            {
                block.Add("訳文での表れ", "訳文には、この文法を訳すときの典型的な言い方が見当たらない。文脈に合わせて意訳・言い換え・省略をしたと考えられる。", Certainty.Inference);
            }

            block.Add("和訳のコツ", item.TranslationTipJa, Certainty.Dictionary);
            foreach (var reference in item.References)
            {
                var title = reference.Title + (reference.Section.Length > 0 ? "（" + reference.Section + "）" : "");
                var text = string.IsNullOrWhiteSpace(reference.Excerpt)
                    ? title + "　※原文は未取得（辞書の取得・更新で「文法の Web 参照を更新」を実行すると抜粋が入ります）"
                    : title + "：" + TextKeys.Truncate(reference.Excerpt, 360);
                block.Add("Web 原文", text, Certainty.Web, reference.Url);
            }

            section.Blocks.Add(block);
        }

        return section;
    }

    // ===== 4. 訳出の過程 =====

    private static ExplanationSection BuildProcess(PairExplanation e)
    {
        var section = new ExplanationSection
        {
            Title = "4. 訳出の過程（推測）",
            Note = "原文と和訳を照らし合わせ、どういう手順でこの訳になったかを推測したものです。根拠（対応した語・文法・語順）を添えています。",
        };
        var block = new ExplanationBlock { Heading = "原文 → 和訳" };
        var tokens = e.Sentence.Tokens;
        var aligned = e.Alignments.ToDictionary(a => a.TokenIndex);

        // 対応の一覧
        if (e.Alignments.Count > 0)
        {
            block.Add("語の対応", string.Join("　", e.Alignments.Select(a => $"{tokens[a.TokenIndex].Surface}＝「{a.JapaneseText}」")), Certainty.Inference);
        }

        // 語順（動詞と、その後ろの語）
        var verb = e.Sentence.Words.FirstOrDefault(t => t.Best is not null && t.Best.Tags.Contains("verb") && !t.Best.Tags.Contains("aux") && aligned.ContainsKey(t.Index));
        if (verb is not null)
        {
            var verbPosition = aligned[verb.Index].JapaneseStart;
            var moved = e.Sentence.Words.Where(t => t.Index > verb.Index && aligned.TryGetValue(t.Index, out var a) && a.JapaneseStart < verbPosition).ToList();
            if (moved.Count > 0)
            {
                block.Add("語順", $"原文では動詞「{verb.Surface}」が「{string.Join("」「", moved.Select(m => m.Surface))}」より前にあるが、訳文では「{string.Join("」「", moved.Select(m => aligned[m.Index].JapaneseText))}」→「{aligned[verb.Index].JapaneseText}」の順になっている。日本語は述語を文末に置く（主語・目的語・動詞の順）ため、動詞を後ろへ回して訳したと考えられる。", Certainty.Inference);
            }
            else if (e.Lang != Lang.Zh || e.Sentence.Words.Any(t => t.Index > verb.Index))
            {
                block.Add("語順", $"動詞「{verb.Surface}」（訳文「{aligned[verb.Index].JapaneseText}」）の後ろの語は、訳文でも動詞の後ろにあるか対応が取れなかった。", Certainty.Inference);
            }
        }

        // 名詞の後ろの助詞（格・前置詞 → 後置の助詞）
        foreach (var token in e.Sentence.Words.Where(t => aligned.ContainsKey(t.Index) && (t.HasTag("noun") || t.HasTag("pron"))))
        {
            var a = aligned[token.Index];
            var after = ParticleAfter(e.Japanese, a.JapaneseStart + a.JapaneseText.Length);
            if (after is null)
            {
                continue;
            }

            var reason = ParticleReason(e, token);
            if (reason is not null)
            {
                block.Add("助詞", $"「{token.Surface}」は訳文で「{a.JapaneseText}{after}」となっている。{reason}", Certainty.Inference);
            }
        }

        // 主語の代名詞の省略
        var subject = e.Sentence.Words.FirstOrDefault(t => t.Best is not null && t.Best.Tags.Contains("pron") && (t.Best.Tags.Contains("1") || t.Best.Tags.Contains("2")) && (t.Best.Tags.Contains("nom") || e.Lang == Lang.Zh));
        if (subject is not null && !aligned.ContainsKey(subject.Index) && !JapanesePronouns.Any(p => e.Japanese.Contains(p, StringComparison.Ordinal)))
        {
            block.Add("主語の省略", $"原文の主語「{subject.Surface}」に当たる語が訳文に無い。日本語では文脈から分かる主語（特に「私」「あなた」）を言わないのが自然なため、省いて訳したと考えられる。", Certainty.Inference);
        }

        // 冠詞
        var articles = e.Sentence.Words.Where(t => t.HasTag("art")).Select(t => t.Surface).Distinct().ToList();
        if (e.Lang == Lang.En && articles.Count > 0)
        {
            block.Add("冠詞", $"冠詞 {string.Join(" / ", articles)} は訳されていない。日本語には名詞の特定・不特定を示す冠詞が無いので、訳さないのがふつう（必要なときは「その」「ある」で補う）。", Certainty.Rule);
        }

        // 複数
        foreach (var token in e.Sentence.Words.Where(t => (t.Best?.Tags.Contains("pl") ?? false) || ((t.Best?.Tags.Contains("p") ?? false) && t.HasTag("noun"))))
        {
            if (aligned.TryGetValue(token.Index, out var a) && !PluralMarkRegex().IsMatch(e.Japanese))
            {
                block.Add("複数", $"「{token.Surface}」は複数形だが、訳文の「{a.JapaneseText}」には複数の印が付いていない。日本語は数を必要なとき以外は明示しないため。", Certainty.Inference);
            }
        }

        // 時制
        var japaneseEnding = JapaneseEnding(e.Japanese);
        var pastLike = e.Sentence.Words.Any(t => t.Best is not null && (t.Best.Tags.Contains("past") || t.Best.Tags.Contains("pp")) && t.HasTag("verb"))
                       || e.GrammarHits.Any(h => h.Item.Code is "ZH-LE1" or "ZH-GUO" or "EN-PRES-PERF" or "EN-PAST-PERF" or "EN-PAST" or "RU-PAST");
        if (pastLike && japaneseEnding.IsPast)
        {
            block.Add("時制", $"原文の過去・完了の形は、訳文の文末「{japaneseEnding.Ending}」に表れている。", Certainty.Inference);
        }
        else if (pastLike && !japaneseEnding.IsPast)
        {
            block.Add("時制", $"原文には過去・完了の形があるが、訳文の文末は「{japaneseEnding.Ending}」で「た」の形ではない。継続の「〜ている」や、日本語として自然な言い方に置き換えたと考えられる。", Certainty.Inference);
        }
        else if (!pastLike && japaneseEnding.IsPast)
        {
            block.Add("時制", $"原文に過去の形は見当たらないが、訳文の文末は「{japaneseEnding.Ending}」で、「た」の形（過去・完了）になっている。{(e.Lang == Lang.Zh ? "中国語は時制を語形で示さないので、文脈から過去と判断して補ったと考えられる。" : "文脈上の過去を補って訳した可能性がある。")}", Certainty.Inference);
        }

        // 対応が取れなかった内容語
        var unmatched = e.Sentence.Words.Where(t => !aligned.ContainsKey(t.Index) && t.Best is not null
                                                    && t.Best.Tags.Overlaps(["noun", "verb", "adj", "adv"]) && !t.HasTag("aux") && !t.HasTag("art") && !t.HasTag("neg")).Select(t => t.Surface).ToList();
        if (unmatched.Count > 0)
        {
            block.Add("対応の取れない語", $"{string.Join("、", unmatched)} は、訳文の中に辞書の訳語がそのままの形では見当たらない。意訳・言い換え（別の訳語）・省略のどれかと考えられる（辞書に日本語の語義が無い語は対応を判定できない）。", Certainty.Inference);
        }

        if (block.Lines.Count == 0)
        {
            block.Add("推測", "対応を推測する手掛かり（辞書の日本語の語義）が不足しています。辞書の取得・更新で語を取り込むと推測が増えます。", Certainty.Inference);
        }

        section.Blocks.Add(block);
        return section;
    }

    private static string? ParticleAfter(string japanese, int index)
    {
        if (index >= japanese.Length)
        {
            return null;
        }

        foreach (var particle in new[] { "から", "まで", "より", "について", "によって", "として", "は", "が", "を", "に", "で", "の", "へ", "と", "も" })
        {
            if (string.CompareOrdinal(japanese, index, particle, 0, particle.Length) == 0)
            {
                return particle;
            }
        }

        return null;
    }

    private static string? ParticleReason(PairExplanation e, Token token)
    {
        var best = token.Best;
        if (best is null)
        {
            return null;
        }

        if (e.Lang == Lang.Ru)
        {
            var @case = new[] { "nom", "gen", "dat", "acc", "ins", "pre", "loc" }.FirstOrDefault(best.Tags.Contains);
            if (@case is null)
            {
                return null;
            }

            var meaning = @case switch
            {
                "nom" => "主格（〜が・〜は）",
                "gen" => "生格（〜の・〜から）",
                "dat" => "与格（〜に）",
                "acc" => "対格（〜を・〜へ）",
                "ins" => "造格（〜で・〜として）",
                _ => "前置格（〜で・〜について）",
            };
            return $"ロシア語では語尾の{meaning}で表していた役割を、日本語では名詞の後ろの助詞で表している（語尾 → 助詞）。";
        }

        var previous = e.Sentence.Tokens.Take(token.Index).LastOrDefault(t => t.IsWord);
        if (previous is not null && previous.HasTag("prep"))
        {
            return e.Lang == Lang.Zh
                ? $"介詞「{previous.Surface}」（名詞の前に置く）の働きを、日本語では名詞の後ろの助詞で表している（前置き → 後置き）。"
                : $"前置詞「{previous.Surface}」（名詞の前に置く）の働きを、日本語では名詞の後ろの助詞で表している（前置詞 → 後置の助詞）。";
        }

        if (e.Lang == Lang.Zh && previous is not null && previous.Key == "把")
        {
            return "把構文の目的語（把＋目的語）が、日本語の「〜を」になっている。";
        }

        if (e.Lang == Lang.En && best.Tags.Contains("pron") && (best.Tags.Contains("nom") || best.Tags.Contains("acc")))
        {
            return best.Tags.Contains("acc")
                ? "英語では代名詞の形（目的格）と語順で示していた目的語の役割を、日本語では助詞で示している。"
                : "英語では語順（動詞の前）で示していた主語の役割を、日本語では助詞で示している。";
        }

        return null;
    }

    private static (string Ending, bool IsPast) JapaneseEnding(string japanese)
    {
        var text = japanese.TrimEnd('。', '．', '.', '！', '!', '？', '?', '」', ' ', '　', 'ね', 'よ');
        foreach (var ending in new[] { "でした", "ました", "かった", "だった", "った", "んだ", "いた", "えた", "た", "だ" })
        {
            if (text.EndsWith(ending, StringComparison.Ordinal))
            {
                return (ending, ending is not "だ" || text.EndsWith("んだ", StringComparison.Ordinal));
            }
        }

        return (text.Length >= 2 ? text[^2..] : text, false);
    }

    [GeneratedRegex(@"^\[[^\]]*\]\s*")]
    private static partial Regex ReadingPrefixRegex();

    [GeneratedRegex("たち|達|ら[はがをにの]|々|ども|何[冊人匹本枚台]|[0-9０-９一二三四五六七八九十]+[冊人匹本枚台個つ]|いくつも|多くの|数[冊人匹本枚台]")]
    private static partial Regex PluralMarkRegex();
}
