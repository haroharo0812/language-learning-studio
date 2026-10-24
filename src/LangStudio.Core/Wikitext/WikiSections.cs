using System.Text.RegularExpressions;

namespace LangStudio.Core.Wikitext;

/// <summary>ウィキテキストを見出し（== … ==）で区切る。</summary>
public static partial class WikiSections
{
    public sealed record Section(int Level, string Heading, string Body);

    /// <summary>レベル 2 の見出しで区切ったうち、見出しが判定に合うものの本文（次のレベル 2 まで）を返す。</summary>
    public static string? FindLevel2(string wikitext, Func<string, bool> headingMatches)
    {
        var lines = wikitext.Replace("\r\n", "\n").Split('\n');
        var inside = false;
        var body = new List<string>();
        foreach (var line in lines)
        {
            var match = HeadingRegex().Match(line);
            if (match.Success && match.Groups["open"].Length == 2 && match.Groups["close"].Length == 2)
            {
                if (inside)
                {
                    break;
                }

                inside = headingMatches(match.Groups["title"].Value.Trim());
                continue;
            }

            if (inside)
            {
                body.Add(line);
            }
        }

        return inside || body.Count > 0 ? string.Join('\n', body) : null;
    }

    /// <summary>本文をレベル 3 以上の見出しで区切る。最初の見出しより前は Heading="" の節になる。</summary>
    public static List<Section> Split(string body)
    {
        var sections = new List<Section>();
        var heading = "";
        var level = 0;
        var lines = new List<string>();
        foreach (var line in body.Replace("\r\n", "\n").Split('\n'))
        {
            var match = HeadingRegex().Match(line);
            if (match.Success)
            {
                sections.Add(new Section(level, heading, string.Join('\n', lines)));
                heading = match.Groups["title"].Value.Trim();
                level = Math.Min(match.Groups["open"].Length, match.Groups["close"].Length);
                lines.Clear();
                continue;
            }

            lines.Add(line);
        }

        sections.Add(new Section(level, heading, string.Join('\n', lines)));
        return sections;
    }

    [GeneratedRegex(@"^(?<open>={2,6})\s*(?<title>.*?)\s*(?<close>={2,6})\s*$")]
    private static partial Regex HeadingRegex();
}
