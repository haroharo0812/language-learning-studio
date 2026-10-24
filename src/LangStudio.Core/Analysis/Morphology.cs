using LangStudio.Core.Models;

namespace LangStudio.Core.Analysis;

/// <summary>
/// 辞書に変化形が無いときに、語尾の規則から見出し語とタグを推定する（結果は「規則（推定）」と表示する）。
/// lemmaTags（見出し語が実在すればその品詞タグ、無ければ null）で、実在し品詞も合う候補を優先する。
/// </summary>
public static class Morphology
{
    public static List<TokenAnalysis> Guess(Lang lang, string key, Func<string, IReadOnlySet<string>?> lemmaTags) => lang switch
    {
        Lang.En => GuessEnglish(key, lemmaTags),
        Lang.Ru => GuessRussian(key, lemmaTags),
        _ => [],
    };

    /// <summary>候補の見出し語が実在し、品詞も合うか（品詞が分からない見出し語は合うものとする）。</summary>
    private static bool Fits(Func<string, IReadOnlySet<string>?> lemmaTags, string lemma, string[] tags)
    {
        var known = lemmaTags(lemma);
        if (known is null)
        {
            return false;
        }

        var pos = known.Where(t => t is "verb" or "noun" or "adj" or "adv").ToList();
        if (pos.Count == 0)
        {
            return true;
        }

        if (tags.Contains("verb") || tags.Contains("3sg"))
        {
            return pos.Contains("verb") || (tags.Contains("3sg") && pos.Contains("noun"));
        }

        if (tags.Contains("noun"))
        {
            return pos.Contains("noun");
        }

        if (tags.Contains("adj") || tags.Contains("adv"))
        {
            return pos.Contains("adj") || pos.Contains("adv");
        }

        return true;
    }

    // ===== 英語 =====

    private static List<TokenAnalysis> GuessEnglish(string key, Func<string, IReadOnlySet<string>?> lemmaTags)
    {
        var candidates = new List<(string Lemma, string[] Tags)>();
        if (key.Length > 4 && key.EndsWith("ing", StringComparison.Ordinal))
        {
            var stem = key[..^3];
            AddStems(candidates, stem, ["verb", "ing"]);
        }

        if (key.Length > 3 && key.EndsWith("ed", StringComparison.Ordinal))
        {
            var stem = key[..^2];
            if (key.EndsWith("ied", StringComparison.Ordinal))
            {
                candidates.Add((key[..^3] + "y", ["verb", "past", "pp"]));
            }

            candidates.Add((key[..^1], ["verb", "past", "pp"]));
            AddStems(candidates, stem, ["verb", "past", "pp"]);
        }

        if (key.Length > 3 && key.EndsWith('s') && !key.EndsWith("ss", StringComparison.Ordinal))
        {
            if (key.EndsWith("ies", StringComparison.Ordinal))
            {
                candidates.Add((key[..^3] + "y", ["3sg"]));
            }

            if (key.EndsWith("es", StringComparison.Ordinal))
            {
                candidates.Add((key[..^2], ["3sg"]));
            }

            candidates.Add((key[..^1], ["3sg"]));
        }

        if (key.Length > 4 && key.EndsWith("est", StringComparison.Ordinal))
        {
            AddComparativeStems(candidates, key[..^3], ["adj", "sup"]);
        }
        else if (key.Length > 3 && key.EndsWith("er", StringComparison.Ordinal))
        {
            AddComparativeStems(candidates, key[..^2], ["adj", "cmp"]);
        }

        if (key.Length > 4 && key.EndsWith("ly", StringComparison.Ordinal))
        {
            candidates.Add((key[..^2], ["adv"]));
        }

        var results = new List<TokenAnalysis>();
        foreach (var (lemma, tags) in candidates.Where(c => c.Lemma.Length >= 2 && Fits(lemmaTags, c.Lemma, c.Tags)))
        {
            // -s は「動詞の 3 人称単数」と「名詞の複数」のうち、見出し語の品詞に合う解釈を出す
            if (tags.Length == 1 && tags[0] == "3sg")
            {
                var pos = lemmaTags(lemma) ?? new HashSet<string>();
                var anyPos = !pos.Contains("verb") && !pos.Contains("noun");
                if (pos.Contains("verb") || anyPos)
                {
                    Add(results, lemma, ["verb", "3sg"]);
                }

                if (pos.Contains("noun") || anyPos)
                {
                    Add(results, lemma, ["noun", "pl"]);
                }
            }
            else
            {
                Add(results, lemma, tags);
            }
        }

        // 実在が確かめられない場合は、もっとも素直な候補を 1 つだけ出す。
        // ただし見出し語は実在するが品詞が合わなかった候補（teacher → teach の比較級など）や、比較級・-ly の推定は出さない
        var fallback = candidates.Where(c => lemmaTags(c.Lemma) is null && !c.Tags.Contains("cmp") && !c.Tags.Contains("sup") && !c.Tags.Contains("adv")).ToList();
        if (results.Count == 0 && fallback.Count > 0)
        {
            var (lemma, tags) = fallback[0];
            if (tags.Length == 1 && tags[0] == "3sg")
            {
                Add(results, lemma, ["noun", "pl"]);
                Add(results, lemma, ["verb", "3sg"]);
            }
            else
            {
                Add(results, lemma, tags);
            }
        }

        return results;
    }

    private static void AddStems(List<(string, string[])> candidates, string stem, string[] tags)
    {
        candidates.Add((stem, tags));
        candidates.Add((stem + "e", tags));
        if (stem.Length > 2 && stem[^1] == stem[^2])
        {
            candidates.Add((stem[..^1], tags));
        }
    }

    private static void AddComparativeStems(List<(string, string[])> candidates, string stem, string[] tags)
    {
        if (stem.EndsWith('i'))
        {
            candidates.Add((stem[..^1] + "y", tags));
        }

        candidates.Add((stem, tags));
        candidates.Add((stem + "e", tags));
        if (stem.Length > 2 && stem[^1] == stem[^2])
        {
            candidates.Add((stem[..^1], tags));
        }
    }

    private static void Add(List<TokenAnalysis> list, string lemma, string[] tags)
    {
        if (!list.Any(a => a.LemmaKey == lemma && a.Tags.SetEquals(tags)))
        {
            list.Add(new TokenAnalysis(lemma, lemma, tags, AnalysisSource.Rule));
        }
    }

    // ===== ロシア語 =====

    /// <summary>前置詞が要求する格（よく使うもの）。</summary>
    public static IReadOnlyDictionary<string, string[]> RussianGovernment { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["в"] = ["acc", "pre", "loc"], ["во"] = ["acc", "pre", "loc"], ["на"] = ["acc", "pre", "loc"],
        ["у"] = ["gen"], ["из"] = ["gen"], ["от"] = ["gen"], ["без"] = ["gen"], ["для"] = ["gen"], ["до"] = ["gen"],
        ["около"] = ["gen"], ["после"] = ["gen"], ["кроме"] = ["gen"], ["среди"] = ["gen"], ["вокруг"] = ["gen"], ["мимо"] = ["gen"],
        ["к"] = ["dat"], ["ко"] = ["dat"], ["по"] = ["dat"],
        ["с"] = ["ins", "gen"], ["со"] = ["ins", "gen"],
        ["о"] = ["pre"], ["об"] = ["pre"], ["обо"] = ["pre"], ["при"] = ["pre"],
        ["за"] = ["ins", "acc"], ["под"] = ["ins", "acc"],
        ["над"] = ["ins"], ["перед"] = ["ins"], ["между"] = ["ins"],
        ["через"] = ["acc"], ["про"] = ["acc"], ["сквозь"] = ["acc"],
    };

    /// <summary>移動動詞（一方向・多方向のペア）。</summary>
    public static IReadOnlySet<string> RussianMotionVerbs { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "идти", "ходить", "ехать", "ездить", "лететь", "летать", "бежать", "бегать", "плыть", "плавать",
        "нести", "носить", "вести", "водить", "везти", "возить",
    };

    // 語尾 → (見出し語の語尾の候補, タグ)。長い語尾から順に試す
    private static readonly (string Ending, string[] LemmaEndings, string[] Tags)[] RussianEndings =
    [
        // 動詞
        ("лся", ["ться"], ["verb", "past", "m", "s", "refl"]),
        ("лась", ["ться"], ["verb", "past", "f", "s", "refl"]),
        ("лось", ["ться"], ["verb", "past", "n", "s", "refl"]),
        ("лись", ["ться"], ["verb", "past", "p", "refl"]),
        ("ться", ["ться"], ["verb", "inf", "refl"]),
        ("ла", ["ть"], ["verb", "past", "f", "s"]),
        ("ло", ["ть"], ["verb", "past", "n", "s"]),
        ("ли", ["ть"], ["verb", "past", "p"]),
        ("л", ["ть"], ["verb", "past", "m", "s"]),
        ("ть", ["ть"], ["verb", "inf"]),
        ("ти", ["ти"], ["verb", "inf"]),
        ("юсь", ["ться"], ["verb", "pres", "1", "s", "refl"]),
        ("усь", ["иться", "ться"], ["verb", "pres", "1", "s", "refl"]),
        ("ется", ["ться"], ["verb", "pres", "3", "s", "refl"]),
        ("ится", ["иться"], ["verb", "pres", "3", "s", "refl"]),
        ("ают", ["ать"], ["verb", "pres", "3", "p"]),
        ("яют", ["ять"], ["verb", "pres", "3", "p"]),
        ("ают", ["ать"], ["verb", "pres", "3", "p"]),
        ("ает", ["ать"], ["verb", "pres", "3", "s"]),
        ("яет", ["ять"], ["verb", "pres", "3", "s"]),
        ("аю", ["ать"], ["verb", "pres", "1", "s"]),
        ("яю", ["ять"], ["verb", "pres", "1", "s"]),
        ("аешь", ["ать"], ["verb", "pres", "2", "s"]),
        ("ит", ["ить", "еть"], ["verb", "pres", "3", "s"]),
        ("ишь", ["ить", "еть"], ["verb", "pres", "2", "s"]),
        ("ят", ["ить", "еть"], ["verb", "pres", "3", "p"]),
        ("ите", ["ить"], ["verb", "imp", "p"]),
        ("айте", ["ать"], ["verb", "imp", "p"]),
        ("ай", ["ать"], ["verb", "imp", "s"]),
        // 形容詞
        ("ее", ["ый", "ий", "ой"], ["adj", "cmp"]),
        ("ого", ["ый", "ой", "ий"], ["adj", "m", "s", "gen"]),
        ("его", ["ий"], ["adj", "m", "s", "gen"]),
        ("ому", ["ый", "ой"], ["adj", "m", "s", "dat"]),
        ("ему", ["ий"], ["adj", "m", "s", "dat"]),
        ("ую", ["ый", "ой"], ["adj", "f", "s", "acc"]),
        ("юю", ["ий"], ["adj", "f", "s", "acc"]),
        ("ая", ["ый", "ой"], ["adj", "f", "s", "nom"]),
        ("яя", ["ий"], ["adj", "f", "s", "nom"]),
        ("ое", ["ый", "ой"], ["adj", "n", "s", "nom"]),
        ("ые", ["ый", "ой"], ["adj", "p", "nom"]),
        ("ие", ["ий"], ["adj", "p", "nom"]),
        ("ых", ["ый", "ой"], ["adj", "p", "gen"]),
        ("их", ["ий"], ["adj", "p", "gen"]),
        ("ым", ["ый", "ой"], ["adj", "m", "s", "ins"]),
        ("ой", ["ый", "ой"], ["adj", "f", "s", "gen"]),
        // 名詞
        ("ами", ["а", "", "о"], ["noun", "p", "ins"]),
        ("ями", ["я", "ь", "е"], ["noun", "p", "ins"]),
        ("ах", ["а", "", "о"], ["noun", "p", "pre"]),
        ("ях", ["я", "ь", "е"], ["noun", "p", "pre"]),
        ("ам", ["а", "", "о"], ["noun", "p", "dat"]),
        ("ям", ["я", "ь", "е"], ["noun", "p", "dat"]),
        ("ов", [""], ["noun", "p", "gen"]),
        ("ев", ["й"], ["noun", "p", "gen"]),
        ("ой", ["а"], ["noun", "f", "s", "ins"]),
        ("ей", ["я", "ь"], ["noun", "f", "s", "ins"]),
        ("ом", ["", "о"], ["noun", "m", "s", "ins"]),
        ("ем", ["й", "ь", "е"], ["noun", "m", "s", "ins"]),
        ("у", ["а"], ["noun", "f", "s", "acc"]),
        ("ю", ["я"], ["noun", "f", "s", "acc"]),
        ("е", ["а", "", "о"], ["noun", "s", "pre"]),
        ("и", ["а", "я", "ь"], ["noun", "s", "gen"]),
        ("ы", ["а"], ["noun", "f", "s", "gen"]),
        ("а", ["", "о"], ["noun", "m", "s", "gen"]),
    ];

    private static List<TokenAnalysis> GuessRussian(string key, Func<string, IReadOnlySet<string>?> lemmaTags)
    {
        var validated = new List<TokenAnalysis>();
        var unvalidated = new List<TokenAnalysis>();
        foreach (var (ending, lemmaEndings, tags) in RussianEndings)
        {
            if (!key.EndsWith(ending, StringComparison.Ordinal) || key.Length <= ending.Length + 1)
            {
                continue;
            }

            var stem = key[..^ending.Length];
            foreach (var lemmaEnding in lemmaEndings)
            {
                var lemma = stem + lemmaEnding;
                var extra = tags.ToList();

                // у / е / а … は男性名詞の与格・前置格などにもなるので、よくある別解釈を足す
                var analysis = new TokenAnalysis(lemma, lemma, extra, AnalysisSource.Rule);
                if (Fits(lemmaTags, lemma, tags))
                {
                    if (!validated.Any(a => a.LemmaKey == lemma && a.Tags.SetEquals(extra)))
                    {
                        validated.Add(analysis);
                        foreach (var alternative in Alternatives(ending, lemmaEnding))
                        {
                            validated.Add(new TokenAnalysis(lemma, lemma, alternative, AnalysisSource.Rule));
                        }
                    }
                }
                else if (unvalidated.Count == 0)
                {
                    unvalidated.Add(analysis);
                }
            }
        }

        return validated.Count > 0 ? validated : unvalidated;
    }

    private static IEnumerable<string[]> Alternatives(string ending, string lemmaEnding)
    {
        switch (ending)
        {
            case "у" when lemmaEnding == "":
                yield return ["noun", "m", "s", "dat"];
                break;
            case "е" when lemmaEnding == "а":
                yield return ["noun", "f", "s", "dat"];
                break;
            case "и" when lemmaEnding is "а" or "я":
                yield return ["noun", "p", "nom"];
                yield return ["noun", "f", "s", "dat"];
                yield return ["noun", "f", "s", "pre"];
                break;
            case "ы" when lemmaEnding == "а":
                yield return ["noun", "p", "nom"];
                break;
            case "а" when lemmaEnding == "":
                yield return ["noun", "m", "s", "acc", "an"];
                break;
            case "ой":
                yield return ["noun", "f", "s", "gen"];
                yield return ["noun", "f", "s", "dat"];
                yield return ["noun", "f", "s", "pre"];
                break;
        }
    }

    /// <summary>辞書の品詞名（日本語）を文法パターンのタグにする。</summary>
    public static IEnumerable<string> PosTags(string posJa)
    {
        foreach (var pos in posJa.Split('・', StringSplitOptions.RemoveEmptyEntries))
        {
            var tag = pos switch
            {
                "名詞" or "固有名詞" => "noun",
                "動詞" => "verb",
                "形容詞" => "adj",
                "副詞" => "adv",
                "代名詞" => "pron",
                "前置詞" => "prep",
                "接続詞" => "conj",
                "助詞" => "particle",
                "数詞" => "num",
                "量詞" => "cl",
                "限定詞" or "冠詞" => "det",
                "助動詞" => "aux",
                "間投詞" => "intj",
                _ => null,
            };
            if (tag is not null)
            {
                yield return tag;
            }
        }
    }
}
