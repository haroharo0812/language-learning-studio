using LangStudio.Core.Analysis;
using LangStudio.Core.Grammar;
using LangStudio.Core.Models;
using LangStudio.Core.Services;

namespace LangStudio.App.Views;

/// <summary>
/// ④ 文法辞書: 文法項目（説明・成り立ち・和訳のコツ・検出パターン・Web 参照）を見る・直す・足す。
/// パターンは例文や自分の文に当てて、その場で試せる。
/// </summary>
internal sealed class GrammarView : UserControl
{
    private readonly AppServices _services;
    private readonly ComboBox _lang = Ui.LangCombo(includeAll: true);
    private readonly DataGridView _grid = Ui.Grid();
    private readonly TextBox _code = Ui.TextBox(160);
    private readonly ComboBox _itemLang = Ui.LangCombo(includeAll: false);
    private readonly TextBox _name = Ui.TextBox(300);
    private readonly TextBox _category = Ui.TextBox(130);
    private readonly TextBox _level = Ui.TextBox(60);
    private readonly TextBox _pattern = Ui.TextBox(560, multiline: true, height: 52);
    private readonly TextBox _markers = Ui.TextBox(560);
    private readonly TextBox _summary = Ui.TextBox(560, multiline: true, height: 40);
    private readonly TextBox _explanation = Ui.TextBox(560, multiline: true, height: 70);
    private readonly TextBox _origin = Ui.TextBox(560, multiline: true, height: 90);
    private readonly TextBox _tip = Ui.TextBox(560, multiline: true, height: 56);
    private readonly TextBox _example = Ui.TextBox(560);
    private readonly TextBox _exampleJa = Ui.TextBox(560);
    private readonly TextBox _test = Ui.TextBox(420);
    private readonly TextBox _references = Ui.TextBox(560, multiline: true, height: 120);
    private readonly Label _result = Ui.Label("", null, Ui.Muted);
    private GrammarItem? _selected;

    public GrammarView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        _code.Font = _pattern.Font = Ui.Mono;
        _references.ReadOnly = true;
        _result.MaximumSize = new Size(560, 0);

        _grid.Columns.Add(Ui.Column("コード", 120));
        _grid.Columns.Add(Ui.Column("言語", 60));
        _grid.Columns.Add(Ui.Column("文法項目", 200, fill: true));
        _grid.Columns.Add(Ui.Column("分類", 90));
        _grid.Columns.Add(Ui.Column("段階", 50));
        _grid.Columns.Add(Ui.Column("状態", 80));
        _grid.SelectionChanged += (_, _) => ShowSelected();
        _lang.SelectedIndexChanged += (_, _) => Reload();

        var form = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Top, Padding = new Padding(4) };
        void Add(string label, Control control)
        {
            form.Controls.Add(Ui.Label(label), 0, form.RowCount);
            form.Controls.Add(control, 1, form.RowCount);
            form.RowCount++;
        }

        var head = new FlowLayoutPanel { AutoSize = true };
        head.Controls.AddRange([_code, _itemLang, Ui.Label("分類"), _category, Ui.Label("段階"), _level]);
        Add("コード・言語", head);
        Add("名前", _name);
        Add("検出パターン", _pattern);
        Add("訳文の目印", _markers);
        Add("要点", _summary);
        Add("説明", _explanation);
        Add("成り立ち", _origin);
        Add("和訳のコツ", _tip);
        Add("例文", _example);
        Add("例文の和訳", _exampleJa);
        var testRow = new FlowLayoutPanel { AutoSize = true };
        testRow.Controls.AddRange([_test, Ui.Button("パターンを試す", (_, _) => TryPattern(_test.Text)), Ui.Button("例文で試す", (_, _) => TryPattern(_example.Text))]);
        Add("試す文", testRow);
        Add("", _result);
        var buttons = new FlowLayoutPanel { AutoSize = true };
        buttons.Controls.AddRange([Ui.Button("保存", (_, _) => Save(), primary: true), Ui.Button("新しい項目", (_, _) => New()), Ui.Button("削除（追加した項目のみ）", (_, _) => Delete())]);
        Add("", buttons);
        Add("Web 参照", _references);

        var editor = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(6) };
        editor.Controls.Add(form);
        _test.PlaceholderText = "パターンを当ててみる文";

        var split = new SplitContainer { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
        split.Panel1.Controls.Add(_grid);
        split.Panel2.Controls.Add(editor);
        Controls.Add(split);
        Controls.Add(Ui.Row(Ui.Label("言語:"), _lang, Ui.Label("パターンの書き方: w:語形  l:見出し語  t:タグ（t:verb+past）  b:採用した解釈のタグ  any  same  *（間に 0〜3 語）  ? 省略可  ! 否定  ^ $ 文頭文末  re:正規表現", null, Ui.Muted)));
        Load += (_, _) =>
        {
            split.SplitterDistance = Math.Max(420, Width - 720);
            Reload();
        };
    }

    internal DataGridView ItemGrid => _grid;

    public void Reload()
    {
        var items = _services.Grammar.GetAll(Ui.SelectedLang(_lang));
        _grid.Rows.Clear();
        foreach (var item in items)
        {
            var fetched = item.References.Count(r => r.Status == "ok");
            var state = (item.IsBuiltIn ? "" : "追加 ") + (item.IsUserEdited ? "編集済 " : "") + $"根拠 {fetched}/{item.References.Count}";
            var row = _grid.Rows.Add(item.Code, item.Lang.NameJa(), item.NameJa, item.CategoryJa, item.LevelJa, state);
            _grid.Rows[row].Tag = item;
        }

        if (_grid.Rows.Count > 0)
        {
            _grid.ClearSelection();
            _grid.CurrentCell = _grid.Rows[0].Cells[0];
            _grid.Rows[0].Selected = true;
        }
    }

    private void ShowSelected()
    {
        if (_grid.CurrentRow?.Tag is not GrammarItem item)
        {
            return;
        }

        _selected = item;
        _code.Text = item.Code;
        _code.ReadOnly = true;
        _itemLang.SelectedItem = item.Lang.NameJa();
        _name.Text = item.NameJa;
        _category.Text = item.CategoryJa;
        _level.Text = item.LevelJa;
        _pattern.Text = item.Pattern.Replace("\n", Environment.NewLine, StringComparison.Ordinal);
        _markers.Text = item.JaMarkers;
        _summary.Text = item.SummaryJa;
        _explanation.Text = item.ExplanationJa;
        _origin.Text = item.OriginJa;
        _tip.Text = item.TranslationTipJa;
        _example.Text = item.Example;
        _exampleJa.Text = item.ExampleJa;
        _references.Text = string.Join(Environment.NewLine + Environment.NewLine, item.References.Select(r =>
            $"{r.Title}{(r.Section.Length > 0 ? " #" + r.Section : "")}（{r.Site}・{(r.Status == "ok" ? $"取得 {r.FetchedAt:yyyy-MM-dd} 版 {r.RevisionId}" : r.Status == "pending" ? "未取得" : "見つからない")}）{Environment.NewLine}{r.Url}{Environment.NewLine}{r.Excerpt}"));
        _result.Text = "";
    }

    private void TryPattern(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            _result.Text = "試す文を入れてください。";
            return;
        }

        var pattern = _pattern.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
        var error = PatternMatcher.Validate(pattern);
        if (error is not null)
        {
            _result.Text = "パターンの誤り: " + error;
            _result.ForeColor = Color.Firebrick;
            return;
        }

        var lang = Ui.SelectedLang(_itemLang) ?? Lang.En;
        var sentence = new SentenceAnalyzer(_services.Lexicon).Analyze(lang, text);
        var matches = PatternMatcher.FindAll(pattern, sentence);
        _result.ForeColor = matches.Count > 0 ? Color.FromArgb(10, 102, 64) : Ui.Muted;
        _result.Text = (matches.Count > 0
                           ? "当たった: " + string.Join(" / ", matches.Select(m => Tokenizer.Join(lang, sentence.Tokens.Skip(m.Start).Take(m.End - m.Start))))
                           : "当たらなかった")
                       + Environment.NewLine + "解析: " + string.Join(" ", sentence.Tokens.Where(t => t.IsWord).Select(t => t.ToString()));
    }

    private void Save()
    {
        var code = _code.Text.Trim();
        if (code.Length == 0 || _name.Text.Trim().Length == 0)
        {
            MessageBox.Show(this, "コードと名前は必須です。", "外国語学習スタジオ");
            return;
        }

        var pattern = _pattern.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        var error = PatternMatcher.Validate(pattern);
        if (error is not null)
        {
            MessageBox.Show(this, "パターンの誤り: " + error, "外国語学習スタジオ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var item = new GrammarItem
        {
            Code = code,
            Lang = Ui.SelectedLang(_itemLang) ?? Lang.En,
            NameJa = _name.Text.Trim(),
            CategoryJa = _category.Text.Trim(),
            LevelJa = _level.Text.Trim(),
            Pattern = pattern,
            JaMarkers = _markers.Text.Trim(),
            SummaryJa = _summary.Text.Trim(),
            ExplanationJa = _explanation.Text.Trim(),
            OriginJa = _origin.Text.Trim(),
            TranslationTipJa = _tip.Text.Trim(),
            Example = _example.Text.Trim(),
            ExampleJa = _exampleJa.Text.Trim(),
            IsBuiltIn = _selected?.Code == code && _selected.IsBuiltIn,
        };
        _services.Grammar.SaveEdit(item);
        Reload();
        SelectCode(code);
    }

    private void New()
    {
        _selected = null;
        _grid.ClearSelection();
        _code.ReadOnly = false;
        _code.Text = "USER-" + DateTime.Now.ToString("yyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var box in new[] { _name, _category, _pattern, _markers, _summary, _explanation, _origin, _tip, _example, _exampleJa, _references })
        {
            box.Text = "";
        }

        _level.Text = "中級";
        _name.Focus();
    }

    private void Delete()
    {
        if (_selected is null)
        {
            return;
        }

        if (_selected.IsBuiltIn)
        {
            MessageBox.Show(this, "同梱の項目は削除できません（内容の編集はできます）。", "外国語学習スタジオ");
            return;
        }

        if (MessageBox.Show(this, $"{_selected.NameJa} を削除しますか？", "外国語学習スタジオ", MessageBoxButtons.YesNo) == DialogResult.Yes)
        {
            _services.Grammar.Delete(_selected.Code);
            Reload();
        }
    }

    internal void SelectCode(string code)
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is GrammarItem item && item.Code == code)
            {
                _grid.CurrentCell = row.Cells[0];
                _grid.ClearSelection();
                row.Selected = true;
                _grid.FirstDisplayedScrollingRowIndex = row.Index;
                return;
            }
        }
    }
}
