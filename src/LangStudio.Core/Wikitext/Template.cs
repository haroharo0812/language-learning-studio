using System.Text;

namespace LangStudio.Core.Wikitext;

/// <summary>
/// ウィキテキストのテンプレート呼び出し {{名前|引数1|引数2|名前付き=値}} を 1 つ表す。
/// 引数の中の {{…}} や [[…|…]] の | では区切らない。
/// </summary>
public sealed class Template
{
    private Template(string name, List<string> positional, Dictionary<string, string> named, string raw)
    {
        Name = name;
        Positional = positional;
        Named = named;
        Raw = raw;
    }

    public string Name { get; }

    /// <summary>位置引数（1 番目が [0]）。</summary>
    public IReadOnlyList<string> Positional { get; }

    public IReadOnlyDictionary<string, string> Named { get; }

    public string Raw { get; }

    public string Arg(int index) => index < Positional.Count ? Positional[index].Trim() : "";

    public string Named_(string key) => Named.TryGetValue(key, out var value) ? value.Trim() : "";

    /// <summary>テンプレートの中身（{{ と }} の間）を分解する。</summary>
    public static Template Parse(string inner)
    {
        var parts = SplitTopLevel(inner, '|');
        var name = parts.Count > 0 ? parts[0].Trim() : "";
        var positional = new List<string>();
        var named = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 1; i < parts.Count; i++)
        {
            var part = parts[i];
            var eq = IndexOfTopLevel(part, '=');
            if (eq > 0)
            {
                var key = part[..eq].Trim();
                if (key.Length > 0 && key.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or ' '))
                {
                    // 数字だけの名前（1=…）は位置引数として扱う
                    if (int.TryParse(key, out var number) && number >= 1)
                    {
                        while (positional.Count < number)
                        {
                            positional.Add("");
                        }

                        positional[number - 1] = part[(eq + 1)..];
                    }
                    else
                    {
                        named[key] = part[(eq + 1)..];
                    }

                    continue;
                }
            }

            positional.Add(part);
        }

        return new Template(name, positional, named, "{{" + inner + "}}");
    }

    /// <summary>文字列の中のトップレベルのテンプレートを、出てくる順に列挙する。</summary>
    public static IEnumerable<(int Start, int Length, Template Template)> FindAll(string text)
    {
        var index = 0;
        while (index < text.Length)
        {
            var start = text.IndexOf("{{", index, StringComparison.Ordinal);
            if (start < 0)
            {
                yield break;
            }

            var end = FindClose(text, start);
            if (end < 0)
            {
                yield break;
            }

            var inner = text.Substring(start + 2, end - start - 2);
            yield return (start, end + 2 - start, Parse(inner));
            index = end + 2;
        }
    }

    /// <summary>start の位置の {{ に対応する }} の位置を返す（無ければ -1）。</summary>
    public static int FindClose(string text, int start)
    {
        var depth = 0;
        for (var i = start; i < text.Length - 1; i++)
        {
            if (text[i] == '{' && text[i + 1] == '{')
            {
                depth++;
                i++;
            }
            else if (text[i] == '}' && text[i + 1] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return i;
                }

                i++;
            }
        }

        return -1;
    }

    internal static List<string> SplitTopLevel(string text, char separator)
    {
        var parts = new List<string>();
        var builder = new StringBuilder();
        var braces = 0;
        var brackets = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (ch == '{' && next == '{')
            {
                braces++;
                builder.Append("{{");
                i++;
                continue;
            }

            if (ch == '}' && next == '}' && braces > 0)
            {
                braces--;
                builder.Append("}}");
                i++;
                continue;
            }

            if (ch == '[' && next == '[')
            {
                brackets++;
                builder.Append("[[");
                i++;
                continue;
            }

            if (ch == ']' && next == ']' && brackets > 0)
            {
                brackets--;
                builder.Append("]]");
                i++;
                continue;
            }

            if (ch == separator && braces == 0 && brackets == 0)
            {
                parts.Add(builder.ToString());
                builder.Clear();
                continue;
            }

            builder.Append(ch);
        }

        parts.Add(builder.ToString());
        return parts;
    }

    private static int IndexOfTopLevel(string text, char target)
    {
        var braces = 0;
        var brackets = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (ch == '{' && next == '{')
            {
                braces++;
                i++;
            }
            else if (ch == '}' && next == '}')
            {
                braces--;
                i++;
            }
            else if (ch == '[' && next == '[')
            {
                brackets++;
                i++;
            }
            else if (ch == ']' && next == ']')
            {
                brackets--;
                i++;
            }
            else if (ch == target && braces == 0 && brackets == 0)
            {
                return i;
            }
        }

        return -1;
    }
}
