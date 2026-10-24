using System.Globalization;
using LangStudio.Core.Models;
using LangStudio.Core.Text;

namespace LangStudio.Core.Import;

/// <summary>FrequencyWords（hermitdave）の頻度表。1 行 = 「語 出現回数」。</summary>
public static class FrequencyList
{
    public sealed record Item(string Word, string Key, int Rank, long Occurrences);

    public static Uri UrlFor(Lang lang)
    {
        var code = lang switch
        {
            Lang.En => "en",
            Lang.Ru => "ru",
            Lang.Zh => "zh_cn",
            _ => throw new ArgumentOutOfRangeException(nameof(lang)),
        };
        return new Uri($"https://raw.githubusercontent.com/hermitdave/FrequencyWords/master/content/2018/{code}/{code}_50k.txt");
    }

    /// <summary>
    /// 読み込む。対象言語の文字でない語（字幕由来の英字混じり・記号など）は捨てる。順位は捨てた後で振り直す。
    /// </summary>
    public static List<Item> Parse(Lang lang, string text, int limit)
    {
        var items = new List<Item>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var parts = raw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || !long.TryParse(parts[^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
            {
                continue;
            }

            var word = string.Join(' ', parts[..^1]);
            if (!Fits(lang, word))
            {
                continue;
            }

            var key = TextKeys.Key(lang, word);
            if (!seen.Add(key))
            {
                continue;
            }

            items.Add(new Item(word, key, items.Count + 1, count));
            if (items.Count >= limit)
            {
                break;
            }
        }

        return items;
    }

    private static bool Fits(Lang lang, string word) => lang switch
    {
        Lang.En => word.All(c => TextKeys.IsLatin(c) || c is '\'' or '-') && word.Any(char.IsLetter),
        Lang.Ru => word.All(c => TextKeys.IsCyrillic(c) || c == '-') && word.Any(char.IsLetter),
        Lang.Zh => word.All(TextKeys.IsHan),
        _ => false,
    };
}
