using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace LangStudio.Core.Import;

/// <summary>CC-CEDICT の 1 語（同じ簡体字の行はまとめる）。</summary>
public sealed class CedictWord
{
    public required string Simplified { get; init; }
    public string Traditional { get; set; } = "";
    public List<CedictReading> Readings { get; } = [];

    public string PinyinText => string.Join(" / ", Readings.Select(r => r.Pinyin).Distinct());

    public string GlossText => string.Join(" | ", Readings.Select(r => (Readings.Count > 1 ? "[" + r.Pinyin + "] " : "") + string.Join("; ", r.Glosses)));

    public bool IsClassifier => Readings.Any(r => r.Glosses.Any(g => g.StartsWith("classifier", StringComparison.OrdinalIgnoreCase) || g.Contains("(classifier", StringComparison.OrdinalIgnoreCase)));

    public bool IsVerb => Readings.Any(r => r.Glosses.Any(g => g.StartsWith("to ", StringComparison.Ordinal)));
}

public sealed record CedictReading(string Traditional, string Pinyin, string PinyinNumbered, IReadOnlyList<string> Glosses);

/// <summary>CC-CEDICT の配布ファイル（zip の中の cedict_ts.u8）を読む。</summary>
public static partial class CedictParser
{
    public static readonly Uri DownloadUrl = new("https://www.mdbg.net/chinese/export/cedict/cedict_1_0_ts_utf-8_mdbg.zip");

    public sealed record Result(IReadOnlyList<CedictWord> Words, string Version, int DeclaredEntries, int Lines);

    public static Result ParseZip(byte[] zipBytes)
    {
        using var stream = new MemoryStream(zipBytes);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var entry = archive.Entries.FirstOrDefault(e => e.Name.EndsWith(".u8", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException("zip の中に CC-CEDICT の本体（.u8）が見つかりません。");
        if (entry.Length > 100_000_000)
        {
            throw new InvalidDataException("CC-CEDICT の本体が大きすぎます（100MB 超）。");
        }

        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return Parse(reader);
    }

    public static Result Parse(TextReader reader)
    {
        var words = new Dictionary<string, CedictWord>(StringComparer.Ordinal);
        var order = new List<CedictWord>();
        var version = "";
        var declared = 0;
        var lines = 0;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.StartsWith('#'))
            {
                if (line.StartsWith("#! date=", StringComparison.Ordinal))
                {
                    version = line["#! date=".Length..].Trim();
                }
                else if (line.StartsWith("#! entries=", StringComparison.Ordinal))
                {
                    _ = int.TryParse(line["#! entries=".Length..].Trim(), out declared);
                }

                continue;
            }

            var match = LineRegex().Match(line);
            if (!match.Success)
            {
                continue;
            }

            lines++;
            var traditional = match.Groups["t"].Value;
            var simplified = match.Groups["s"].Value;
            var numbered = match.Groups["p"].Value.Trim();
            var glosses = match.Groups["g"].Value.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(g => g.Trim()).Where(g => g.Length > 0).ToList();
            if (!words.TryGetValue(simplified, out var word))
            {
                word = new CedictWord { Simplified = simplified, Traditional = traditional };
                words[simplified] = word;
                order.Add(word);
            }

            word.Readings.Add(new CedictReading(traditional, Pinyin.ToToneMarks(numbered), numbered, glosses));
        }

        return new Result(order, version, declared, lines);
    }

    [GeneratedRegex(@"^(?<t>\S+)\s+(?<s>\S+)\s+\[(?<p>[^\]]*)\]\s+/(?<g>.*)/\s*$")]
    private static partial Regex LineRegex();
}
