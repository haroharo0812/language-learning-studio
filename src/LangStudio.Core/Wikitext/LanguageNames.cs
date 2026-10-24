namespace LangStudio.Core.Wikitext;

/// <summary>
/// ウィクショナリーの言語コード（語源テンプレートの inh / der / bor に出てくるもの）を日本語の言語名にする。
/// 載っていないコードはコードのまま表示する（推測で名前を付けない）。
/// </summary>
public static class LanguageNames
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        // 現代語
        ["en"] = "英語", ["ru"] = "ロシア語", ["zh"] = "中国語", ["cmn"] = "標準中国語", ["ja"] = "日本語", ["ko"] = "朝鮮語",
        ["de"] = "ドイツ語", ["nl"] = "オランダ語", ["fy"] = "西フリジア語", ["sco"] = "スコットランド語", ["da"] = "デンマーク語",
        ["sv"] = "スウェーデン語", ["no"] = "ノルウェー語", ["nb"] = "ノルウェー語（ブークモール）", ["is"] = "アイスランド語",
        ["fr"] = "フランス語", ["it"] = "イタリア語", ["es"] = "スペイン語", ["pt"] = "ポルトガル語", ["ro"] = "ルーマニア語",
        ["la"] = "ラテン語", ["el"] = "ギリシャ語", ["grc"] = "古代ギリシャ語", ["uk"] = "ウクライナ語", ["be"] = "ベラルーシ語",
        ["pl"] = "ポーランド語", ["cs"] = "チェコ語", ["sk"] = "スロバキア語", ["bg"] = "ブルガリア語", ["sr"] = "セルビア語",
        ["sh"] = "セルボ・クロアチア語", ["hr"] = "クロアチア語", ["sl"] = "スロベニア語", ["mk"] = "マケドニア語",
        ["lt"] = "リトアニア語", ["lv"] = "ラトビア語", ["sq"] = "アルバニア語", ["fa"] = "ペルシア語", ["sa"] = "サンスクリット",
        ["hi"] = "ヒンディー語", ["ar"] = "アラビア語", ["he"] = "ヘブライ語", ["tr"] = "トルコ語", ["fi"] = "フィンランド語",
        ["hu"] = "ハンガリー語", ["et"] = "エストニア語", ["mn"] = "モンゴル語", ["ga"] = "アイルランド語", ["cy"] = "ウェールズ語",
        ["yue"] = "広東語", ["nan"] = "閩南語", ["wuu"] = "呉語", ["hak"] = "客家語", ["vi"] = "ベトナム語",

        // 歴史上の言語
        ["ang"] = "古英語", ["enm"] = "中英語", ["non"] = "古ノルド語", ["goh"] = "古高ドイツ語", ["gmh"] = "中高ドイツ語",
        ["odt"] = "古オランダ語", ["dum"] = "中オランダ語", ["osx"] = "古ザクセン語", ["ofs"] = "古フリジア語", ["got"] = "ゴート語",
        ["fro"] = "古フランス語", ["frm"] = "中フランス語", ["xno"] = "アングロ・ノルマン語", ["ML."] = "中世ラテン語",
        ["LL."] = "後期ラテン語", ["VL."] = "俗ラテン語", ["NL."] = "近代ラテン語", ["la-lat"] = "後期ラテン語", ["la-med"] = "中世ラテン語",
        ["orv"] = "古東スラヴ語（古ロシア語）", ["cu"] = "古教会スラヴ語", ["zle-ort"] = "古ルテニア語", ["zle-mru"] = "中世ロシア語",
        ["och"] = "上古中国語", ["ltc"] = "中古中国語", ["lzh"] = "漢文（文言）", ["sga"] = "古アイルランド語", ["peo"] = "古ペルシア語",
        ["xtg"] = "ガリア語", ["ota"] = "オスマン・トルコ語", ["trk-oat"] = "古アナトリア・トルコ語", ["otk"] = "古テュルク語",

        // 祖語
        ["ine-pro"] = "印欧祖語", ["gem-pro"] = "ゲルマン祖語", ["gmw-pro"] = "西ゲルマン祖語", ["sla-pro"] = "スラヴ祖語",
        ["ine-bsl-pro"] = "バルト・スラヴ祖語", ["itc-pro"] = "イタリック祖語", ["cel-pro"] = "ケルト祖語", ["iir-pro"] = "インド・イラン祖語",
        ["sit-pro"] = "シナ・チベット祖語", ["trk-pro"] = "テュルク祖語", ["urj-pro"] = "ウラル祖語", ["fiu-fin-pro"] = "フィン祖語",
        ["grk-pro"] = "ギリシャ祖語", ["bat-pro"] = "バルト祖語",

        // 語族
        ["gem"] = "ゲルマン語派", ["sla"] = "スラヴ語派", ["zle"] = "東スラヴ語群", ["trk"] = "テュルク諸語", ["roa"] = "ロマンス諸語",
    };

    public static string NameJa(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return "";
        }

        return Names.TryGetValue(code.Trim(), out var name) ? name : code.Trim();
    }

    public static bool IsKnown(string code) => Names.ContainsKey(code.Trim());

    /// <summary>祖語（文献に残っていない再建された言語）かどうか。語形に * が付く理由の説明に使う。</summary>
    public static bool IsProto(string code) => code.EndsWith("-pro", StringComparison.OrdinalIgnoreCase);
}
