using LangStudio.Core.Explanation;
using LangStudio.Core.Models;

namespace LangStudio.App.Views;

/// <summary>解説を色分けして見せる読み取り専用の RichTextBox。ラベル（辞書・規則・推測…）ごとに色を変える。</summary>
internal sealed class ExplanationViewer : RichTextBox
{
    public ExplanationViewer()
    {
        Dock = DockStyle.Fill;
        BorderStyle = BorderStyle.None;
        BackColor = Color.White;
        Font = Ui.Body;
        DetectUrls = true;
        WordWrap = true;
        ScrollBars = RichTextBoxScrollBars.Vertical;
        LinkClicked += (_, e) =>
        {
            if (e.LinkText is { } url && url.StartsWith("https://", StringComparison.Ordinal))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            }
        };
    }

    public void ShowMessage(string text)
    {
        // 読み取り専用のままでは SelectedText の差し替えが効かないので、書く間だけ外す
        ReadOnly = false;
        Clear();
        Append(text, Ui.Body, Ui.Muted);
        ReadOnly = true;
    }

    public void ShowExplanation(PairExplanation explanation, string? ai)
    {
        ReadOnly = false;
        SuspendLayout();
        Clear();
        Append(explanation.Source + Environment.NewLine, Ui.Source, Color.Black);
        Append(explanation.Japanese + Environment.NewLine + Environment.NewLine, Ui.Body, Ui.Muted);
        Append("ラベル: ", Ui.Body, Ui.Muted);
        foreach (var certainty in new[] { Certainty.Dictionary, Certainty.Rule, Certainty.Inference, Certainty.Web, Certainty.Ai })
        {
            Append("［" + certainty.Label() + "］", Ui.BodyBold, Ui.CertaintyColor(certainty));
        }

        Append(Environment.NewLine + "　辞書＝Web から取り込んだ辞書・文法辞書の記述　規則＝パターン等で検出　推測＝手掛かりからの推測　Web 原文＝根拠ページの抜粋" + Environment.NewLine, Ui.Body, Ui.Muted);

        foreach (var section in explanation.Sections)
        {
            Append(Environment.NewLine + section.Title + Environment.NewLine, Ui.Heading, Ui.AccentDark);
            if (!string.IsNullOrEmpty(section.Note))
            {
                Append(section.Note + Environment.NewLine, Ui.Body, Ui.Muted);
            }

            foreach (var block in section.Blocks)
            {
                Append("■ " + block.Heading + Environment.NewLine, Ui.BodyBold, Color.Black);
                foreach (var line in block.Lines)
                {
                    Append("　［" + line.Certainty.Label() + "］", Ui.BodyBold, Ui.CertaintyColor(line.Certainty));
                    Append(line.Label + "： ", Ui.BodyBold, Color.FromArgb(31, 35, 40));
                    Append(line.Text + Environment.NewLine, Ui.Body, Color.FromArgb(31, 35, 40));
                    if (line.Url is not null)
                    {
                        Append("　　" + line.Url + Environment.NewLine, Ui.Body, Ui.Accent);
                    }
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(ai))
        {
            Append(Environment.NewLine + "6. AI による推測解説" + Environment.NewLine, Ui.Heading, Ui.CertaintyColor(Certainty.Ai));
            Append("生成 AI の出力です。誤りを含みうるので、上の辞書・規則の情報と照らして読んでください。" + Environment.NewLine, Ui.Body, Ui.Muted);
            Append(ai.Trim() + Environment.NewLine, Ui.Body, Color.FromArgb(31, 35, 40));
        }

        SelectionStart = 0;
        ScrollToCaret();
        ResumeLayout();
        ReadOnly = true;
    }

    public void Append(string text, Font font, Color color)
    {
        if (Ui.HasCombiningMark(text))
        {
            font = font.Size > 12 ? Ui.LatinSource : font.Bold ? Ui.LatinBold : Ui.Latin;
        }

        SelectionStart = TextLength;
        SelectionLength = 0;
        SelectionFont = font;
        SelectionColor = color;
        SelectedText = text;
    }
}
