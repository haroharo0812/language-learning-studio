namespace LangStudio.Core.Models;

/// <summary>学習の対象にする言語。DB には 2 文字のコード（en / zh / ru）で持つ。</summary>
public enum Lang
{
    En,
    Zh,
    Ru,
}

public static class LangInfo
{
    public static IReadOnlyList<Lang> All { get; } = [Lang.En, Lang.Zh, Lang.Ru];

    public static string Code(this Lang lang) => lang switch
    {
        Lang.En => "en",
        Lang.Zh => "zh",
        Lang.Ru => "ru",
        _ => throw new ArgumentOutOfRangeException(nameof(lang)),
    };

    public static string NameJa(this Lang lang) => lang switch
    {
        Lang.En => "英語",
        Lang.Zh => "中国語",
        Lang.Ru => "ロシア語",
        _ => throw new ArgumentOutOfRangeException(nameof(lang)),
    };

    /// <summary>英語版ウィクショナリーの言語の節の名前（==English== など）。</summary>
    public static string WiktionaryHeading(this Lang lang) => lang switch
    {
        Lang.En => "English",
        Lang.Zh => "Chinese",
        Lang.Ru => "Russian",
        _ => throw new ArgumentOutOfRangeException(nameof(lang)),
    };

    public static Lang Parse(string code) => TryParse(code, out var lang)
        ? lang
        : throw new ArgumentException("対応していない言語コードです: " + code, nameof(code));

    public static bool TryParse(string? code, out Lang lang)
    {
        switch (code?.Trim().ToLowerInvariant())
        {
            case "en" or "eng" or "english" or "英" or "英語":
                lang = Lang.En;
                return true;
            case "zh" or "zh-cn" or "zh_cn" or "cn" or "chinese" or "中" or "中国語" or "中文":
                lang = Lang.Zh;
                return true;
            case "ru" or "rus" or "russian" or "露" or "ロシア語":
                lang = Lang.Ru;
                return true;
            default:
                lang = Lang.En;
                return false;
        }
    }
}

/// <summary>解説の一文がどこから来たか。画面と出力に必ず表示し、推測を事実と混ぜない。</summary>
public enum Certainty
{
    /// <summary>辞書（Web から取り込んだ語義・語源）に書かれていること。</summary>
    Dictionary,

    /// <summary>文法辞書の規則で検出したこと。</summary>
    Rule,

    /// <summary>このソフトが手掛かりから組み立てた推測。</summary>
    Inference,

    /// <summary>Web の原文（ウィキペディア・ウィクショナリー）の抜粋。</summary>
    Web,

    /// <summary>生成 AI が書いた推測（任意機能）。</summary>
    Ai,
}

public static class CertaintyInfo
{
    public static string Label(this Certainty certainty) => certainty switch
    {
        Certainty.Dictionary => "辞書",
        Certainty.Rule => "規則",
        Certainty.Inference => "推測",
        Certainty.Web => "Web 原文",
        Certainty.Ai => "AI 推測",
        _ => "?",
    };
}
