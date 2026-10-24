using System.Text;
using System.Text.RegularExpressions;
using LangStudio.Core.Models;

namespace LangStudio.Core.Text;

/// <summary>対訳ファイルの 1 組（外国語の文と、その和訳）。</summary>
public sealed class StudyPair
{
    public int Id { get; set; }
    public int Seq { get; set; }
    public int LineNo { get; set; }
    public Lang Lang { get; set; }
    public string SourceText { get; set; } = "";
    public string JapaneseText { get; set; } = "";
    public string? Explanation { get; set; }
}

/// <summary>
/// 対訳のテキストファイル（.txt / .tsv / .csv / .md）を読む。書き方は自動で見分ける:
/// 1) タブ区切り（「原文 TAB 和訳」または「言語 TAB 原文 TAB 和訳」）
/// 2) CSV（同上の並び。"…" で囲んだ値も可）
/// 3) ラベル付きの行（EN: / ZH: / RU: / 英: / 中: / 露: の行と、JA: / 和: / 訳: の行）
/// 4) 同じ行に「原文 = 和訳」「原文 ｜ 和訳」
/// 5) 原文の行と和訳の行が交互（空行で区切った 2 行ずつでも可）
/// 言語は文字の種類（キリル文字→ロシア語、仮名を含まない漢字→中国語、ラテン文字→英語）で決める。ラベル・列で指定があればそれを優先する。
/// </summary>
public static partial class PairFileReader
{
    public sealed record Result(List<StudyPair> Pairs, string FormatJa, List<string> Warnings, string EncodingName);

    static PairFileReader()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static Result ReadFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var (text, encoding) = Decode(bytes);
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var result = Read(text, extension == ".csv");
        return result with { EncodingName = encoding };
    }

    /// <summary>BOM → 厳密な UTF-8 → Shift_JIS の順に試す。</summary>
    public static (string Text, string EncodingName) Decode(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return (Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), "UTF-8（BOM 付き）");
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return (Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2), "UTF-16 LE");
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return (Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2), "UTF-16 BE");
        }

        try
        {
            return (new UTF8Encoding(false, true).GetString(bytes), "UTF-8");
        }
        catch (DecoderFallbackException)
        {
            return (Encoding.GetEncoding(932).GetString(bytes), "Shift_JIS");
        }
    }

    public static Result Read(string text, bool isCsv = false)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var warnings = new List<string>();
        var content = lines.Select((l, i) => (Line: l, No: i + 1)).Where(x => !IsComment(x.Line)).ToList();

        List<StudyPair> pairs;
        string format;
        if (content.Count(x => x.Line.Contains('\t', StringComparison.Ordinal)) >= Math.Max(1, content.Count(x => x.Line.Trim().Length > 0) / 2))
        {
            pairs = ReadColumns(content, l => l.Split('\t'), warnings);
            format = "タブ区切り";
        }
        else if (isCsv)
        {
            pairs = ReadColumns(content, ParseCsvLine, warnings);
            format = "CSV";
        }
        else if (content.Count(x => LabelRegex().IsMatch(x.Line)) >= 2)
        {
            pairs = ReadLabeled(content, warnings);
            format = "ラベル付きの行（EN: / JA: など）";
        }
        else if (content.Where(x => x.Line.Trim().Length > 0).All(x => SplitInline(x.Line) is not null))
        {
            pairs = ReadInline(content);
            format = "同じ行に原文と和訳（= / ｜ 区切り）";
        }
        else
        {
            pairs = ReadAlternating(content, warnings);
            format = "原文の行と和訳の行が交互";
        }

        for (var i = 0; i < pairs.Count; i++)
        {
            pairs[i].Seq = i + 1;
        }

        if (pairs.Count == 0)
        {
            warnings.Add("対訳の組が 1 つも見つかりませんでした。「原文 TAB 和訳」の形か、原文の行と和訳の行を交互に書いてください。");
        }

        return new Result(pairs, format, warnings, "");
    }

    /// <summary>文字の種類から言語を決める。和文（仮名を含む）なら null。</summary>
    public static Lang? DetectLanguage(string text)
    {
        int cyrillic = 0, latin = 0, han = 0, kana = 0;
        foreach (var ch in text)
        {
            if (TextKeys.IsCyrillic(ch))
            {
                cyrillic++;
            }
            else if (TextKeys.IsKana(ch))
            {
                kana++;
            }
            else if (TextKeys.IsHan(ch))
            {
                han++;
            }
            else if (TextKeys.IsLatin(ch))
            {
                latin++;
            }
        }

        if (kana > 0)
        {
            return null;
        }

        if (cyrillic > 0 && cyrillic >= latin)
        {
            return Lang.Ru;
        }

        if (han > 0 && han >= latin)
        {
            return Lang.Zh;
        }

        return latin > 0 ? Lang.En : null;
    }

    public static bool LooksJapanese(string text) => text.Any(TextKeys.IsKana);

    private static bool IsComment(string line)
    {
        var trimmed = line.TrimStart();
        return trimmed.StartsWith('#') || trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("<!--", StringComparison.Ordinal)
               || MarkdownRuleRegex().IsMatch(trimmed);
    }

    private static List<StudyPair> ReadColumns(List<(string Line, int No)> content, Func<string, string[]> split, List<string> warnings)
    {
        var pairs = new List<StudyPair>();
        foreach (var (line, no) in content)
        {
            if (line.Trim().Length == 0)
            {
                continue;
            }

            var cells = split(line).Select(c => c.Trim()).Where(c => c.Length > 0).ToArray();
            if (cells.Length < 2)
            {
                warnings.Add($"{no} 行目: 列が 1 つしかないため飛ばしました。");
                continue;
            }

            Lang? explicitLang = null;
            if (cells.Length >= 3 && LangInfo.TryParse(cells[0], out var parsed))
            {
                explicitLang = parsed;
                cells = cells[1..];
            }

            var japaneseIndex = Array.FindIndex(cells, LooksJapanese);
            var sourceIndex = Array.FindIndex(cells, c => !LooksJapanese(c) && DetectLanguage(c) is not null);
            if (japaneseIndex < 0 || sourceIndex < 0)
            {
                if (IsHeader(cells))
                {
                    continue;
                }

                // 和訳に仮名が無い（漢字だけ）ときは、2 列目を和訳とみなす
                if (cells.Length == 2 && DetectLanguage(cells[0]) is not null)
                {
                    sourceIndex = 0;
                    japaneseIndex = 1;
                }
                else
                {
                    warnings.Add($"{no} 行目: 原文と和訳の列を見分けられないため飛ばしました。");
                    continue;
                }
            }

            if (IsHeader(cells))
            {
                continue;
            }

            var lang = explicitLang ?? DetectLanguage(cells[sourceIndex]);
            if (lang is null)
            {
                warnings.Add($"{no} 行目: 原文の言語を判定できないため飛ばしました。");
                continue;
            }

            pairs.Add(new StudyPair { LineNo = no, Lang = lang.Value, SourceText = cells[sourceIndex], JapaneseText = cells[japaneseIndex] });
        }

        return pairs;
    }

    private static bool IsHeader(string[] cells) =>
        cells.Any(c => c is "原文" or "和訳" or "訳" or "訳文" or "日本語" or "言語" or "text" or "source" or "japanese" or "translation" or "lang");

    private static List<StudyPair> ReadLabeled(List<(string Line, int No)> content, List<string> warnings)
    {
        var pairs = new List<StudyPair>();
        StudyPair? pending = null;
        foreach (var (line, no) in content)
        {
            var match = LabelRegex().Match(line);
            if (!match.Success)
            {
                // ラベル無しの続きの行は直前の値に足す
                if (line.Trim().Length > 0 && pending is not null)
                {
                    if (pending.JapaneseText.Length > 0)
                    {
                        pending.JapaneseText += line.Trim();
                    }
                    else
                    {
                        pending.SourceText += " " + line.Trim();
                    }
                }

                continue;
            }

            var label = match.Groups["label"].Value.Trim();
            var value = match.Groups["value"].Value.Trim();
            if (label.ToUpperInvariant() is "JA" or "JP" or "JPN" || label is "和" or "訳" or "日" or "和訳" or "日本語" or "訳文")
            {
                if (pending is null)
                {
                    warnings.Add($"{no} 行目: 対応する原文が無い和訳の行を飛ばしました。");
                    continue;
                }

                pending.JapaneseText = value;
                pairs.Add(pending);
                pending = null;
                continue;
            }

            if (pending is not null)
            {
                warnings.Add($"{pending.LineNo} 行目: 和訳の行が無い原文を飛ばしました。");
            }

            var lang = LangInfo.TryParse(label, out var parsed) ? parsed : DetectLanguage(value);
            if (lang is null)
            {
                warnings.Add($"{no} 行目: 言語を判定できない原文を飛ばしました。");
                pending = null;
                continue;
            }

            pending = new StudyPair { LineNo = no, Lang = lang.Value, SourceText = value };
        }

        if (pending is not null)
        {
            warnings.Add($"{pending.LineNo} 行目: 和訳の行が無い原文を飛ばしました。");
        }

        return pairs.Where(p => p.JapaneseText.Length > 0).ToList();
    }

    private static (string Source, string Japanese)? SplitInline(string line)
    {
        foreach (var separator in new[] { " = ", " ＝ ", "｜", " | ", " → ", "　=　" })
        {
            var index = line.IndexOf(separator, StringComparison.Ordinal);
            if (index > 0)
            {
                var left = line[..index].Trim();
                var right = line[(index + separator.Length)..].Trim();
                if (left.Length > 0 && right.Length > 0 && LooksJapanese(right) && !LooksJapanese(left))
                {
                    return (left, right);
                }
            }
        }

        return null;
    }

    private static List<StudyPair> ReadInline(List<(string Line, int No)> content)
    {
        var pairs = new List<StudyPair>();
        foreach (var (line, no) in content)
        {
            var split = SplitInline(line);
            if (split is null)
            {
                continue;
            }

            var lang = DetectLanguage(split.Value.Source);
            if (lang is not null)
            {
                pairs.Add(new StudyPair { LineNo = no, Lang = lang.Value, SourceText = split.Value.Source, JapaneseText = split.Value.Japanese });
            }
        }

        return pairs;
    }

    private static List<StudyPair> ReadAlternating(List<(string Line, int No)> content, List<string> warnings)
    {
        // 空行で区切った塊ごとに見る。2 行の塊なら 1 行目＝原文・2 行目＝和訳（和訳が漢字だけでも大丈夫）
        var blocks = new List<List<(string Line, int No)>>();
        var current = new List<(string Line, int No)>();
        foreach (var item in content)
        {
            if (item.Line.Trim().Length == 0)
            {
                if (current.Count > 0)
                {
                    blocks.Add(current);
                    current = [];
                }

                continue;
            }

            current.Add((item.Line.Trim(), item.No));
        }

        if (current.Count > 0)
        {
            blocks.Add(current);
        }

        var pairs = new List<StudyPair>();
        foreach (var block in blocks)
        {
            if (block.Count == 2 && !LooksJapanese(block[0].Line))
            {
                var lang = DetectLanguage(block[0].Line);
                if (lang is not null)
                {
                    pairs.Add(new StudyPair { LineNo = block[0].No, Lang = lang.Value, SourceText = block[0].Line, JapaneseText = block[1].Line });
                    continue;
                }
            }

            // 交互: 外国語の行のあとに続く和文の行（複数行なら連結）
            StudyPair? pending = null;
            foreach (var (line, no) in block)
            {
                if (LooksJapanese(line))
                {
                    if (pending is null)
                    {
                        warnings.Add($"{no} 行目: 対応する原文が無い和訳の行を飛ばしました。");
                        continue;
                    }

                    pending.JapaneseText += pending.JapaneseText.Length > 0 ? line : line;
                    continue;
                }

                if (pending is not null)
                {
                    if (pending.JapaneseText.Length > 0)
                    {
                        pairs.Add(pending);
                    }
                    else
                    {
                        warnings.Add($"{pending.LineNo} 行目: 和訳の行が無い原文を飛ばしました。");
                    }
                }

                var lang = DetectLanguage(line);
                pending = lang is null ? null : new StudyPair { LineNo = no, Lang = lang.Value, SourceText = line };
            }

            if (pending is not null)
            {
                if (pending.JapaneseText.Length > 0)
                {
                    pairs.Add(pending);
                }
                else
                {
                    warnings.Add($"{pending.LineNo} 行目: 和訳の行が無い原文を飛ばしました。");
                }
            }
        }

        return pairs;
    }

    /// <summary>CSV の 1 行を分ける（"…" の中の , と "" に対応）。</summary>
    public static string[] ParseCsvLine(string line)
    {
        var cells = new List<string>();
        var builder = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    builder.Append('"');
                    i++;
                }
                else if (ch == '"')
                {
                    quoted = false;
                }
                else
                {
                    builder.Append(ch);
                }
            }
            else if (ch == '"')
            {
                quoted = true;
            }
            else if (ch == ',')
            {
                cells.Add(builder.ToString());
                builder.Clear();
            }
            else
            {
                builder.Append(ch);
            }
        }

        cells.Add(builder.ToString());
        return cells.ToArray();
    }

    [GeneratedRegex(@"^\s*(?<label>EN|ZH|RU|JA|JP|JPN|英|中|露|和|訳|日|和訳|日本語|訳文|英語|中国語|ロシア語)\s*[:：]\s*(?<value>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex LabelRegex();

    [GeneratedRegex(@"^\|?\s*:?-{3,}")]
    private static partial Regex MarkdownRuleRegex();
}
