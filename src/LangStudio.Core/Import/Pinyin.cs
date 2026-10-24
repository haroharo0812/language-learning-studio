using System.Text;

namespace LangStudio.Core.Import;

/// <summary>CC-CEDICT の数字つきピンイン（xue2 xi2）を声調記号つき（xué xí）にする。</summary>
public static class Pinyin
{
    private static readonly Dictionary<char, string> Marks = new()
    {
        ['a'] = "āáǎàa", ['e'] = "ēéěèe", ['i'] = "īíǐìi", ['o'] = "ōóǒòo", ['u'] = "ūúǔùu", ['ü'] = "ǖǘǚǜü",
        ['A'] = "ĀÁǍÀA", ['E'] = "ĒÉĚÈE", ['O'] = "ŌÓǑÒO",
    };

    public static string ToToneMarks(string numbered)
    {
        if (string.IsNullOrWhiteSpace(numbered))
        {
            return "";
        }

        return string.Join(' ', numbered.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ConvertSyllable));
    }

    public static string ConvertSyllable(string syllable)
    {
        var text = syllable.Replace("u:", "ü", StringComparison.Ordinal).Replace("v", "ü", StringComparison.Ordinal);
        if (text.Length < 2 || !char.IsDigit(text[^1]))
        {
            return text;
        }

        var tone = text[^1] - '0';
        var body = text[..^1];
        if (tone is < 1 or > 5)
        {
            return body;
        }

        if (tone == 5)
        {
            return body;
        }

        // 声調記号の位置: a / e があればそこ、ou なら o、それ以外は最後の母音
        var index = body.IndexOfAny(['a', 'e', 'A', 'E']);
        if (index < 0)
        {
            index = body.IndexOf("ou", StringComparison.OrdinalIgnoreCase);
        }

        if (index < 0)
        {
            for (var i = body.Length - 1; i >= 0; i--)
            {
                if (Marks.ContainsKey(body[i]))
                {
                    index = i;
                    break;
                }
            }
        }

        if (index < 0)
        {
            return body;
        }

        var builder = new StringBuilder(body);
        builder[index] = Marks[body[index]][tone - 1];
        return builder.ToString();
    }
}
