using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using LangStudio.Core.Models;

namespace LangStudio.Core.Text;

/// <summary>辞書を引くときのキーの作り方と、小さな文字列の道具。</summary>
public static class TextKeys
{
    private const char CombiningAcute = '́';
    private const char CombiningGrave = '̀';

    /// <summary>
    /// 見出し語・変化形を引くキー。英語・ロシア語は小文字化し、ロシア語の強勢記号（кни́га の ́）を外す。
    /// ё と е は区別したまま（ウィクショナリーも区別している）。中国語はそのまま。
    /// </summary>
    public static string Key(Lang lang, string word)
    {
        var text = StripStress(word.Trim()).Normalize(NormalizationForm.FormC);
        text = text.Replace('’', '\'');
        return lang == Lang.Zh ? text : text.ToLowerInvariant();
    }

    /// <summary>強勢記号（結合アクセント）を外す。ё の点は残す。</summary>
    public static string StripStress(string text)
    {
        if (text.IndexOf(CombiningAcute) < 0 && text.IndexOf(CombiningGrave) < 0 && !HasPrecomposedStress(text))
        {
            return text;
        }

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (ch is CombiningAcute or CombiningGrave)
            {
                continue;
            }

            builder.Append(ch);
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    // а́ などは合成済み文字にならないが、ラテン文字の á（ロシア語の転写など）を念のため扱う
    private static bool HasPrecomposedStress(string text)
    {
        foreach (var ch in text)
        {
            if (ch is 'á' or 'é' or 'í' or 'ó' or 'ú' or 'ý')
            {
                return true;
            }
        }

        return false;
    }

    public static string Sha256(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string Truncate(string? text, int max)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        return text.Length <= max ? text : text[..(max - 1)] + "…";
    }

    /// <summary>行頭・行末の空白を詰め、連続する空行を 1 つにする。</summary>
    public static string TidyLines(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd());
        var builder = new StringBuilder();
        var blank = 0;
        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                blank++;
                if (blank > 1)
                {
                    continue;
                }
            }
            else
            {
                blank = 0;
            }

            builder.Append(line).Append('\n');
        }

        return builder.ToString().Trim();
    }

    public static bool IsHan(char ch) =>
        (ch >= '一' && ch <= '鿿') || (ch >= '㐀' && ch <= '䶿') || (ch >= '豈' && ch <= '﫿');

    public static bool IsKana(char ch) => (ch >= '぀' && ch <= 'ヿ') || (ch >= 'ㇰ' && ch <= 'ㇿ') || ch == 'ー';

    public static bool IsCyrillic(char ch) => ch >= 'Ѐ' && ch <= 'ӿ';

    public static bool IsLatin(char ch) => (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= 'À' && ch <= 'ɏ');

    public static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);
}
