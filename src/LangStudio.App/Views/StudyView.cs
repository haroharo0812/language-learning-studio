using System.ComponentModel;
using System.Text;
using LangStudio.Core.Explanation;
using LangStudio.Core.Models;
using LangStudio.Core.Services;
using LangStudio.Core.Text;

namespace LangStudio.App.Views;

/// <summary>
/// ① 対訳ファイルの解説: 外国語と和訳のテキストファイルを読み込み、1 組ずつ文法と「この訳になった過程」を解説する。
/// 辞書に無い語は Web から取り込んでから解説し直せる。全体を HTML に書き出せる。
/// </summary>
internal sealed class StudyView : UserControl
{
    private readonly AppServices _services;
    private readonly DataGridView _pairs = Ui.Grid();
    private readonly ExplanationViewer _viewer = new();
    private readonly Label _fileInfo = Ui.Label("ファイルを開くか、ここにドラッグしてください。", null, Ui.Muted);
    private readonly Label _status = Ui.Label("", null, Ui.Muted);
    private readonly ComboBox _recent = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280, Font = Ui.Body, Margin = new Padding(0, 2, 8, 6) };
    private readonly Button _aiButton;
    private readonly Dictionary<int, PairExplanation> _explanations = [];
    private readonly Dictionary<int, string> _ai = [];
    private List<StudyPair> _current = [];
    private string _currentFile = "";
    private CancellationTokenSource? _cancel;
    private readonly List<Control> _locked = [];

    public StudyView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        AllowDrop = true;

        _pairs.Columns.Add(Ui.Column("No", 44));
        _pairs.Columns.Add(Ui.Column("言語", 70));
        _pairs.Columns.Add(Ui.Column("原文", 220, fill: true));
        _pairs.Columns.Add(Ui.Column("和訳", 180, fill: true));
        _pairs.Columns.Add(Ui.Column("文法", 60));
        _pairs.SelectionChanged += (_, _) => ShowSelected();

        _aiButton = Ui.Button("AI で推測解説", async (_, _) => await ExplainWithAiAsync());
        var open = Ui.Button("ファイルを開く…", (_, _) => OpenDialog(), primary: true);
        var fetch = Ui.Button("足りない語を Web から取得", async (_, _) => await FetchMissingAsync());
        var all = Ui.Button("すべて解説し直す", (_, _) => ExplainAll());
        var export = Ui.Button("HTML に書き出す…", (_, _) => ExportHtml());
        var stop = Ui.Button("中止", (_, _) => _cancel?.Cancel());
        _recent.SelectedIndexChanged += (_, _) =>
        {
            if (_recent.SelectedItem is RecentItem item && item.Path != _currentFile)
            {
                LoadFile(item.Path);
            }
        };

        _locked.AddRange([open, fetch, all, _aiButton, export, _recent, _pairs]);
        var toolbar = Ui.Row(open, Ui.Label("最近のファイル:"), _recent, fetch, all, _aiButton, export, stop);
        var info = Ui.Row(_fileInfo, _status);

        var split = new SplitContainer { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
        split.Panel1.Controls.Add(_pairs);
        split.Panel2.Controls.Add(_viewer);
        split.Panel2.Padding = new Padding(12, 6, 6, 6);

        Controls.Add(split);
        Controls.Add(info);
        Controls.Add(toolbar);

        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
            {
                LoadFile(files[0]);
            }
        };
        _viewer.ShowMessage("""
            対訳ファイル（外国語と和訳）を開くと、1 組ずつ次の解説を作ります。
              1. 文の概要　2. 語の解説（意味・変化形・語源・成り立ち）　3. 文法の解説（文法辞書・成り立ち・Web 原文）
              4. 訳出の過程（どういう過程でこの和訳になったかの推測）　5. 辞書に無かった語

            ファイルの書き方（自動で見分けます。UTF-8 / Shift_JIS）
              ・タブ区切り:   I walked to the station.<TAB>駅まで歩いた。
              ・ラベル付き:   EN: … ／ JA: …（ZH: / RU: / 英: / 中: / 露: / 訳: も可）
              ・交互の行:     原文の行の次に和訳の行
              ・同じ行:       原文 = 和訳
            samples フォルダーに英語・中国語・ロシア語のサンプルがあります。
            """);
        Load += (_, _) =>
        {
            split.SplitterDistance = (int)(Width * 0.42);
            RefreshRecent();
        };
    }

    /// <summary>画面撮影（--shots）用。</summary>
    internal DataGridView PairsGrid => _pairs;

    internal ExplanationViewer Viewer => _viewer;

    public void RefreshRecent()
    {
        _recent.Items.Clear();
        foreach (var file in _services.Study.GetFiles().DistinctBy(f => f.Path).Take(20))
        {
            _recent.Items.Add(new RecentItem(file.Path, $"{file.FileName}（{file.PairCount} 組）"));
        }

        // 今開いているファイルを選んでおく（選び直しで読み込み直さないよう、パスが同じなら何もしない作り）
        _recent.SelectedItem = _recent.Items.Cast<RecentItem>().FirstOrDefault(i => string.Equals(i.Path, _currentFile, StringComparison.OrdinalIgnoreCase));
    }

    private void OpenDialog()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "対訳ファイルを開く",
            Filter = "対訳ファイル (*.txt;*.tsv;*.csv;*.md)|*.txt;*.tsv;*.csv;*.md|すべてのファイル (*.*)|*.*",
            InitialDirectory = SamplesDirectory(),
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            LoadFile(dialog.FileName);
        }
    }

    public static string SamplesDirectory()
    {
        foreach (var candidate in new[] { Path.Combine(AppContext.BaseDirectory, "samples"), Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples")) })
        {
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }

    public void LoadFile(string path)
    {
        try
        {
            var (_, pairs, read) = _services.ImportStudyFile(path);
            _current = pairs;
            _currentFile = Path.GetFullPath(path);
            _explanations.Clear();
            _ai.Clear();
            var counts = string.Join("・", pairs.GroupBy(p => p.Lang).Select(g => $"{g.Key.NameJa()} {g.Count()}"));
            _fileInfo.Text = $"{Path.GetFileName(path)}　{read.FormatJa}・{read.EncodingName}　{pairs.Count} 組（{counts}）";
            _status.Text = read.Warnings.Count == 0 ? "" : $"注意 {read.Warnings.Count} 件: " + string.Join(" ／ ", read.Warnings.Take(3));
            ExplainAll();
            RefreshRecent();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.SqlClient.SqlException)
        {
            MessageBox.Show(this, "ファイルを読み込めませんでした: " + ex.Message, "外国語学習スタジオ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>今の辞書と文法辞書で全部の組を解説する（Web へは行かない）。</summary>
    public void ExplainAll()
    {
        var explainer = _services.CreateExplainer();
        _explanations.Clear();
        _pairs.Rows.Clear();
        foreach (var pair in _current)
        {
            var explanation = explainer.Build(pair.Lang, pair.SourceText, pair.JapaneseText);
            _explanations[pair.Id] = explanation;
            _services.Study.SaveExplanation(pair.Id, ExplanationRenderer.ToText(explanation, _ai.GetValueOrDefault(pair.Id)));
            var row = _pairs.Rows.Add(pair.Seq, pair.Lang.NameJa(), pair.SourceText, pair.JapaneseText, explanation.GrammarHits.Count);
            _pairs.Rows[row].Tag = pair;
        }

        var missing = _explanations.Values.Sum(e => e.MissingWords.Count);
        _status.Text = (missing > 0 ? $"辞書に無い語が {missing} 語あります（「足りない語を Web から取得」で取り込めます）。" : "辞書に無い語はありません。")
                       + (_status.Text.StartsWith("注意", StringComparison.Ordinal) ? "　" + _status.Text : "");
        if (_pairs.Rows.Count > 0)
        {
            _pairs.ClearSelection();
            _pairs.CurrentCell = _pairs.Rows[0].Cells[0];
            _pairs.Rows[0].Selected = true;
        }

        ShowSelected();
    }

    private StudyPair? SelectedPair => _pairs.CurrentRow?.Tag as StudyPair;

    private void ShowSelected()
    {
        var pair = SelectedPair;
        if (pair is null || !_explanations.TryGetValue(pair.Id, out var explanation))
        {
            return;
        }

        _viewer.ShowExplanation(explanation, _ai.GetValueOrDefault(pair.Id));
        _aiButton.Enabled = _services.Ai.Enabled;
    }

    private async Task FetchMissingAsync()
    {
        if (_current.Count == 0)
        {
            return;
        }

        var missing = _services.FindMissingWords(_current);
        var total = missing.Sum(m => m.Value.Count);
        if (total == 0)
        {
            _status.Text = "辞書に無い語はありません。";
            return;
        }

        _cancel = new CancellationTokenSource();
        var progress = new Progress<string>(text => _status.Text = text);
        await Ui.Busy(this, _locked, async () =>
        {
            var summary = new StringBuilder();
            foreach (var (lang, words) in missing)
            {
                var result = await _services.Updater.FetchWordsAsync(lang, words, force: false, progress, _cancel.Token);
                summary.Append(lang.NameJa()).Append(": ").Append(result).Append("　");
            }

            _services.Lexicon.Reset();
            ExplainAll();
            _status.Text = "取得しました。" + summary;
        });
    }

    private async Task ExplainWithAiAsync()
    {
        var pair = SelectedPair;
        if (pair is null || !_explanations.TryGetValue(pair.Id, out var explanation))
        {
            return;
        }

        if (!_services.Ai.Enabled)
        {
            MessageBox.Show(this, "AI による推測解説は無効です。appsettings.json の Ai:Provider を openai-compatible（LM Studio など）か anthropic にしてください。", "外国語学習スタジオ");
            return;
        }

        _cancel = new CancellationTokenSource();
        _status.Text = _services.Ai.Describe() + " に問い合わせています（ローカル LLM は 1〜数分かかることがあります）…";
        await Ui.Busy(this, _locked, async () =>
        {
            var text = await _services.Ai.ExplainAsync(explanation, _cancel.Token);
            _ai[pair.Id] = text;
            _services.Study.SaveExplanation(pair.Id, ExplanationRenderer.ToText(explanation, text));
            _status.Text = "AI の推測解説を追加しました。";
            ShowSelected();
        });
    }

    private void ExportHtml()
    {
        if (_current.Count == 0)
        {
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = "解説を HTML に書き出す",
            Filter = "HTML (*.html)|*.html",
            FileName = Path.GetFileNameWithoutExtension(_currentFile) + "_解説.html",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var html = ExplanationRenderer.ToHtml(
            Path.GetFileName(_currentFile) + " の解説",
            _current.Where(p => _explanations.ContainsKey(p.Id)).Select(p => (p.Seq, _explanations[p.Id], _ai.GetValueOrDefault(p.Id))),
            _services.Dictionary.GetSources());
        File.WriteAllText(dialog.FileName, html, new UTF8Encoding(false));
        _status.Text = "書き出しました: " + dialog.FileName;
    }

    private sealed record RecentItem(string Path, string Text)
    {
        public override string ToString() => Text;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string CurrentFile => _currentFile;
}
