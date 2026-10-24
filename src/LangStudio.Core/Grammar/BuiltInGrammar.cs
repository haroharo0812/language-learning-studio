using LangStudio.Core.Models;

namespace LangStudio.Core.Grammar;

/// <summary>
/// 同梱の文法辞書（初回起動時に SQL Server へ入れる。以後は DB が正で、画面から編集・追加できる）。
/// 成り立ち（origin）は、根拠にした Web ページ（References）を「文法の Web 参照を更新」で取り込み、原文と並べて表示する。
/// 版（Version）を上げると、利用者が編集していない項目だけ同梱の内容で更新される。
/// </summary>
public static partial class BuiltInGrammar
{
    [System.Text.RegularExpressions.GeneratedRegex(@"(?<!\[)て(?=[いしあおくきみ])")]
    private static partial System.Text.RegularExpressions.Regex TeDeRegex();

    public const int Version = 1;

    public static IReadOnlyList<GrammarItem> All { get; } = [.. English(), .. Chinese(), .. Russian()];

    private static GrammarItem G(
        Lang lang, string code, string name, string category, string level, string pattern, string jaMarkers,
        string summary, string explanation, string origin, string tip, string example, string exampleJa, params string[] references)
    {
        var item = new GrammarItem
        {
            Code = code,
            Lang = lang,
            NameJa = name,
            CategoryJa = category,
            LevelJa = level,
            Pattern = pattern,
            // 「〜ている」は「読んでいる」のように濁ることがあるので、目印は「[てで]いる」に広げる
            JaMarkers = TeDeRegex().Replace(jaMarkers, "[てで]"),
            SummaryJa = summary,
            ExplanationJa = explanation,
            OriginJa = origin,
            TranslationTipJa = tip,
            Example = example,
            ExampleJa = exampleJa,
            IsBuiltIn = true,
            CatalogVersion = Version,
        };
        foreach (var reference in references)
        {
            var parts = reference.Split('|');
            var site = parts[0];
            var title = parts[1];
            var section = parts.Length > 2 ? parts[2] : "";
            item.References.Add(new GrammarReference
            {
                GrammarCode = code,
                Site = site,
                Title = title,
                Section = section,
                Url = UrlOf(site, title, section),
            });
        }

        return item;
    }

    public static string UrlOf(string site, string title, string section)
    {
        var url = "https://" + site + "/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_'));
        return section.Length == 0 ? url : url + "#" + Uri.EscapeDataString(section.Replace(' ', '_'));
    }

    private const string Wp = "en.wikipedia.org";
    private const string Wt = "en.wiktionary.org";
}
