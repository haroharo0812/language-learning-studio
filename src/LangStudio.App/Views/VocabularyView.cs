using LangStudio.Core.Models;
using LangStudio.Core.Services;
using LangStudio.Core.Wikitext;

namespace LangStudio.App.Views;

/// <summary>③ 語彙辞書: 取り込んだ語を探して中身（語義・変化形・語源・出典）を見る。和訳・メモは手で直せる（履歴に残る）。</summary>
internal sealed class VocabularyView : UserControl
{
    private readonly AppServices _services;
    private readonly ComboBox _lang = Ui.LangCombo(includeAll: true);
    private readonly TextBox _search = Ui.TextBox(220);
    private readonly CheckBox _onlyJa = new() { Text = "和訳のある語だけ", AutoSize = true, Font = Ui.Body, Margin = new Padding(0, 6, 8, 6) };
    private readonly DataGridView _grid = Ui.Grid();
    private readonly ExplanationViewer _detail = new();
    private readonly TextBox _glossJa = Ui.TextBox(360, multiline: true, height: 46);
    private readonly TextBox _glossEn = Ui.TextBox(360, multiline: true, height: 46);
    private readonly TextBox _note = Ui.TextBox(360, multiline: true, height: 46);
    private readonly Label _count = Ui.Label("", null, Ui.Muted);
    private readonly List<Control> _locked = [];
    private Lexeme? _selected;

    public VocabularyView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        BackColor = Color.White;

        _grid.Columns.Add(Ui.Column("言語", 64));
        _grid.Columns.Add(Ui.Column("見出し語", 120));
        _grid.Columns.Add(Ui.Column("読み", 110));
        _grid.Columns[2].DefaultCellStyle.Font = Ui.Latin;
        _grid.Columns.Add(Ui.Column("品詞", 90));
        _grid.Columns.Add(Ui.Column("和訳", 200, fill: true));
        _grid.Columns.Add(Ui.Column("頻度順位", 70));
        _grid.SelectionChanged += (_, _) => ShowSelected();

        _search.PlaceholderText = "見出し語・意味で探す";
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                Search();
                e.SuppressKeyPress = true;
            }
        };
        var find = Ui.Button("検索", (_, _) => Search(), primary: true);
        var save = Ui.Button("保存（手動編集）", (_, _) => SaveEdit(), primary: true);
        var refetch = Ui.Button("Web から取り直す", async (_, _) => await RefetchAsync());
        _locked.AddRange([find, save, refetch]);

        var editor = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, Padding = new Padding(4) };
        editor.Controls.Add(Ui.Label("和訳:"), 0, 0);
        editor.Controls.Add(_glossJa, 1, 0);
        editor.Controls.Add(Ui.Label("英語の語義:"), 0, 1);
        editor.Controls.Add(_glossEn, 1, 1);
        editor.Controls.Add(Ui.Label("メモ:"), 0, 2);
        editor.Controls.Add(_note, 1, 2);
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([save, refetch]);
        editor.Controls.Add(buttons, 1, 3);

        var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 6, 4) };
        right.Controls.Add(_detail);
        right.Controls.Add(editor);

        var split = new SplitContainer { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
        split.Panel1.Controls.Add(_grid);
        split.Panel2.Controls.Add(right);
        Controls.Add(split);
        Controls.Add(Ui.Row(Ui.Label("言語:"), _lang, _search, _onlyJa, find, _count));
        Load += (_, _) =>
        {
            split.SplitterDistance = Width / 2;
            Search();
        };
    }

    internal TextBox SearchBox => _search;

    internal ComboBox LangBox => _lang;

    internal DataGridView ResultGrid => _grid;

    public void Search()
    {
        var lexemes = _services.Dictionary.Search(Ui.SelectedLang(_lang), _search.Text, _onlyJa.Checked, 500);
        _grid.Rows.Clear();
        foreach (var l in lexemes)
        {
            var row = _grid.Rows.Add(l.Lang.NameJa(), l.Lemma + (string.IsNullOrEmpty(l.Traditional) ? "" : "（" + l.Traditional + "）"), l.Reading ?? "", l.PosJa,
                string.IsNullOrEmpty(l.GlossJa) ? Core.Text.TextKeys.Truncate(l.GlossEn, 80) : l.GlossJa, l.FrequencyRank?.ToString() ?? "");
            _grid.Rows[row].Tag = l;
        }

        _count.Text = $"{lexemes.Count} 件（最大 500 件まで表示）";
        if (_grid.Rows.Count > 0)
        {
            _grid.ClearSelection();
            _grid.CurrentCell = _grid.Rows[0].Cells[0];
            _grid.Rows[0].Selected = true;
        }
        else
        {
            _detail.ShowMessage("該当する語がありません。「辞書の取得・更新」で Web から取り込めます。");
        }
    }

    private void ShowSelected()
    {
        if (_grid.CurrentRow?.Tag is not Lexeme summary)
        {
            return;
        }

        _selected = _services.Dictionary.FindLexeme(summary.Lang, summary.Lemma) ?? summary;
        var l = _selected;
        _glossJa.Text = l.GlossJa ?? "";
        _glossEn.Text = l.GlossEn ?? "";
        _note.Text = l.UserNote ?? "";

        _detail.ReadOnly = false;
        _detail.Clear();
        _detail.Append(l.Lemma + (string.IsNullOrEmpty(l.Traditional) ? "" : "　" + l.Traditional) + "　" + (l.Reading ?? "") + Environment.NewLine, Ui.Source, Color.Black);
        _detail.Append($"{l.Lang.NameJa()}・{l.PosJa}　出典: {l.Sources}　更新: {l.UpdatedAt:yyyy-MM-dd HH:mm}" + (l.IsUserEdited ? "　（手動編集あり）" : "") + Environment.NewLine, Ui.Body, Ui.Muted);
        Section("和訳（日本語版ウィクショナリー）");
        foreach (var sense in l.Senses.Where(s => s.GlossLang == "ja"))
        {
            Line($"［{sense.PosJa}］{sense.Gloss}" + (sense.Example is null ? "" : $"　例: {sense.Example} → {sense.ExampleTranslation}"));
        }

        Section("英語の語義（英語版ウィクショナリー・CC-CEDICT）");
        foreach (var sense in l.Senses.Where(s => s.GlossLang == "en").Take(25))
        {
            Line($"［{(sense.Reading ?? sense.PosJa)}］{sense.Gloss}" + (sense.Example is null ? "" : $"　例: {sense.Example} → {sense.ExampleTranslation}"));
        }

        if (l.Aspect is not null)
        {
            Section("体（アスペクト）");
            Line((l.Aspect == "pf" ? "完了体" : l.Aspect == "impf" ? "不完了体" : l.Aspect) + (l.AspectPartner is null ? "" : "　対になる動詞: " + l.AspectPartner));
        }

        var forms = _services.Dictionary.GetFormsOfLemma(l.Lang, l.LemmaKey);
        if (forms.Count > 0)
        {
            Section("取り込んだ変化形");
            Line(string.Join("　", forms.Select(f => $"{f.Form}（{GrammarTags.Describe(f.TagSet)}）")));
        }

        Section("語の来歴（語源テンプレートから）");
        Line(l.EtymologyChain ?? "（なし）");
        if (!string.IsNullOrEmpty(l.OriginNotes))
        {
            Section("成り立ちの種類");
            foreach (var note in l.OriginNotes.Split('\n'))
            {
                Line(note);
            }
        }

        Section("語源（日本語版）");
        Line(l.EtymologyJa ?? "（なし）");
        Section("語源（英語版の原文）");
        Line(l.EtymologyEn ?? "（なし）");
        if (!string.IsNullOrEmpty(l.GlyphOrigin))
        {
            Section("字源");
            Line(l.GlyphOrigin);
        }

        _detail.SelectionStart = 0;
        _detail.ScrollToCaret();
        _detail.ReadOnly = true;
    }

    private void Section(string title) => _detail.Append(Environment.NewLine + title + Environment.NewLine, Ui.BodyBold, Ui.AccentDark);

    private void Line(string text) => _detail.Append("　" + text + Environment.NewLine, Ui.Body, Color.FromArgb(31, 35, 40));

    private void SaveEdit()
    {
        if (_selected is null)
        {
            return;
        }

        _services.Dictionary.SaveManualEdit(_selected.Id, _glossJa.Text, _glossEn.Text, _note.Text);
        var index = _grid.CurrentRow?.Index ?? 0;
        Search();
        if (index < _grid.Rows.Count)
        {
            _grid.CurrentCell = _grid.Rows[index].Cells[0];
        }
    }

    private async Task RefetchAsync()
    {
        if (_selected is null)
        {
            return;
        }

        var lexeme = _selected;
        await Ui.Busy(this, _locked, async () =>
        {
            var result = await _services.Updater.FetchWordsAsync(lexeme.Lang, [lexeme.Lemma], force: true, null, CancellationToken.None);
            MessageBox.Show(FindForm(), $"{lexeme.Lemma}: {result}", "外国語学習スタジオ");
            ShowSelected();
        });
    }
}
