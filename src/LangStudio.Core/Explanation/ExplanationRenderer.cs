using System.Net;
using System.Text;
using LangStudio.Core.Models;

namespace LangStudio.Core.Explanation;

/// <summary>解説を文字（画面・DB 保存用）と HTML（書き出し用）にする。</summary>
public static class ExplanationRenderer
{
    public static string ToText(PairExplanation explanation, string? aiText = null)
    {
        var builder = new StringBuilder();
        foreach (var section in explanation.Sections)
        {
            builder.Append("━━ ").Append(section.Title).AppendLine(" ━━");
            if (!string.IsNullOrEmpty(section.Note))
            {
                builder.Append("  ※").AppendLine(section.Note);
            }

            foreach (var block in section.Blocks)
            {
                builder.Append("■ ").AppendLine(block.Heading);
                foreach (var line in block.Lines)
                {
                    builder.Append("  ［").Append(line.Certainty.Label()).Append("］").Append(line.Label).Append(": ").AppendLine(line.Text);
                    if (line.Url is not null)
                    {
                        builder.Append("      ").AppendLine(line.Url);
                    }
                }
            }

            builder.AppendLine();
        }

        if (!string.IsNullOrWhiteSpace(aiText))
        {
            builder.AppendLine("━━ 6. AI による推測解説（生成 AI の出力。誤りを含みうるので上の辞書・規則の情報と照らして読んでください） ━━");
            builder.AppendLine(aiText.Trim());
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>ファイル全体（複数の組）の解説を 1 枚の HTML にする。</summary>
    public static string ToHtml(string title, IEnumerable<(int Seq, PairExplanation Explanation, string? Ai)> items, IEnumerable<SourceInfo> sources)
    {
        var builder = new StringBuilder();
        builder.Append("""
            <!DOCTYPE html>
            <html lang="ja"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            """);
        builder.Append("<title>").Append(H(title)).Append("</title>");
        builder.Append("""
            <style>
            :root{--fg:#1f2328;--muted:#59636e;--bg:#fff;--line:#d1d9e0;--dict:#0a6640;--rule:#1f4fbf;--inf:#9a4d00;--web:#6e40c9;--ai:#b3261e;--card:#f6f8fa}
            @media (prefers-color-scheme: dark){:root{--fg:#e6edf3;--muted:#9198a1;--bg:#0d1117;--line:#3d444d;--dict:#3fb950;--rule:#58a6ff;--inf:#f0883e;--web:#bc8cff;--ai:#ff7b72;--card:#151b23}}
            body{font-family:"Yu Gothic UI","Meiryo",sans-serif;color:var(--fg);background:var(--bg);margin:0 auto;max-width:980px;padding:16px;line-height:1.7}
            h1{font-size:1.5rem}h2{font-size:1.2rem;border-bottom:2px solid var(--line);padding-bottom:4px;margin-top:2rem}
            h3{font-size:1rem;margin:1.2rem 0 .4rem}.pair{background:var(--card);border:1px solid var(--line);border-radius:8px;padding:12px 16px;margin:1.5rem 0}
            .src{font-size:1.25rem}.ja{color:var(--muted)}.note{color:var(--muted);font-size:.9rem}
            .blk{margin:.6rem 0 .8rem;padding-left:.6rem;border-left:3px solid var(--line)}.blk b{display:block}
            .ln{margin:.15rem 0}.tag{display:inline-block;font-size:.75rem;border:1px solid;border-radius:4px;padding:0 4px;margin-right:6px}
            .c-辞書{color:var(--dict)}.c-規則{color:var(--rule)}.c-推測{color:var(--inf)}.c-Web{color:var(--web)}.c-AI{color:var(--ai)}
            a{color:var(--rule);word-break:break-all}footer{margin-top:3rem;font-size:.85rem;color:var(--muted)}
            </style></head><body>
            """);
        builder.Append("<h1>").Append(H(title)).Append("</h1>");
        builder.Append("<p class=\"note\">ラベルの意味: <span class=\"tag c-辞書\">辞書</span>Web から取り込んだ辞書・文法辞書の記述　<span class=\"tag c-規則\">規則</span>文法パターン等で検出したこと　<span class=\"tag c-推測\">推測</span>このソフトが手掛かりから組み立てた推測　<span class=\"tag c-Web\">Web 原文</span>根拠ページの抜粋　<span class=\"tag c-AI\">AI 推測</span>生成 AI の出力</p>");
        foreach (var (seq, explanation, ai) in items)
        {
            builder.Append("<section class=\"pair\"><div class=\"src\">").Append(seq).Append(". ").Append(H(explanation.Source)).Append("</div>");
            builder.Append("<div class=\"ja\">").Append(H(explanation.Japanese)).Append("</div>");
            foreach (var section in explanation.Sections)
            {
                builder.Append("<h2>").Append(H(section.Title)).Append("</h2>");
                if (!string.IsNullOrEmpty(section.Note))
                {
                    builder.Append("<p class=\"note\">").Append(H(section.Note)).Append("</p>");
                }

                foreach (var block in section.Blocks)
                {
                    builder.Append("<div class=\"blk\"><b>").Append(H(block.Heading)).Append("</b>");
                    foreach (var line in block.Lines)
                    {
                        var label = line.Certainty.Label();
                        var css = label.Split(' ')[0];
                        builder.Append("<div class=\"ln\"><span class=\"tag c-").Append(css).Append("\">").Append(H(label)).Append("</span>")
                            .Append(H(line.Label)).Append("：").Append(H(line.Text));
                        if (line.Url is not null)
                        {
                            builder.Append(" <a href=\"").Append(H(line.Url)).Append("\" target=\"_blank\" rel=\"noopener\">").Append(H(line.Url)).Append("</a>");
                        }

                        builder.Append("</div>");
                    }

                    builder.Append("</div>");
                }
            }

            if (!string.IsNullOrWhiteSpace(ai))
            {
                builder.Append("<h2>6. AI による推測解説</h2><p class=\"note\">生成 AI の出力です。誤りを含みうるので、上の辞書・規則の情報と照らして読んでください。</p><div class=\"blk\"><div class=\"ln\"><span class=\"tag c-AI\">AI 推測</span>")
                    .Append(H(ai).Replace("\n", "<br>", StringComparison.Ordinal)).Append("</div></div>");
            }

            builder.Append("</section>");
        }

        builder.Append("<footer><p>辞書の出典（ライセンス）:</p><ul>");
        foreach (var source in sources)
        {
            builder.Append("<li>").Append(H(source.NameJa)).Append(" — <a href=\"").Append(H(source.BaseUrl)).Append("\" target=\"_blank\" rel=\"noopener\">").Append(H(source.BaseUrl))
                .Append("</a>（<a href=\"").Append(H(source.LicenseUrl)).Append("\" target=\"_blank\" rel=\"noopener\">").Append(H(source.License)).Append("</a>）</li>");
        }

        builder.Append("</ul><p>外国語学習スタジオで作成</p></footer></body></html>");
        return builder.ToString();
    }

    private static string H(string text) => WebUtility.HtmlEncode(text);
}
