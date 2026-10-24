using LangStudio.Core.Models;
using LangStudio.Core.Services;

namespace LangStudio.App.Views;

/// <summary>
/// ② 辞書の取得・更新: Web（ウィクショナリー・CC-CEDICT・頻度表・ウィキペディア）から辞書を取り込み、SQL Server に保存・更新する。
/// </summary>
internal sealed class FetchView : UserControl
{
    private readonly AppServices _services;
    private readonly TextBox _log = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = Ui.Mono, BackColor = Color.FromArgb(246, 248, 250), BorderStyle = BorderStyle.None };
    private readonly DataGridView _counts = Ui.Grid();
    private readonly List<Control> _locked = [];
    private CancellationTokenSource? _cancel;

    private readonly ComboBox _wordLang = Ui.LangCombo(includeAll: false);
    private readonly TextBox _words = Ui.TextBox(420, multiline: true, height: 70);
    private readonly ComboBox _topLang = Ui.LangCombo(includeAll: false);
    private readonly NumericUpDown _topCount = new() { Minimum = 10, Maximum = 5000, Increment = 50, Value = 200, Width = 80, Font = Ui.Body, Margin = new Padding(0, 2, 8, 6) };
    private readonly ComboBox _checkLang = Ui.LangCombo(includeAll: true);

    public FetchView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        BackColor = Color.White;

        _words.PlaceholderText = "取り込む語（空白・改行区切り）。例: went running книги 了";

        var fetchWords = Ui.Button("取得", async (_, _) => await FetchWordsAsync(force: false), primary: true);
        var refetchWords = Ui.Button("取り直す（取得済みでも）", async (_, _) => await FetchWordsAsync(force: true));
        var frequency = Ui.Button("頻度表を取得", async (_, _) => await RunAsync(token => _services.Updater.ImportFrequencyAsync(Lang(_topLang), 20000, Progress, token)));
        var top = Ui.Button("上位の未取得語を取得", async (_, _) => await RunAsync(token => _services.Updater.FetchTopWordsAsync(Lang(_topLang), (int)_topCount.Value, Progress, token)), primary: true);
        var cedict = Ui.Button("CC-CEDICT を取り込む／更新", async (_, _) => await RunAsync(async token =>
        {
            var result = await _services.Updater.ImportCedictAsync(Progress, token);
            _services.Lexicon.Reset();
            return result;
        }), primary: true);
        var grammar = Ui.Button("文法の根拠ページを取得・更新", async (_, _) => await RunAsync(token => _services.Updater.UpdateGrammarReferencesAsync(null, Progress, token)), primary: true);
        var check = Ui.Button("Web の最新版と照合して更新", async (_, _) => await CheckAsync(), primary: true);
        var stop = Ui.Button("中止", (_, _) => _cancel?.Cancel());
        _locked.AddRange([fetchWords, refetchWords, frequency, top, cedict, grammar, check]);

        var left = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(10) };
        left.Controls.Add(Group("語を指定して取得（英語版・日本語版ウィクショナリー）",
            "変化形（went・книги など）を入れると、見出し語（go・книга）までたどって保存します。日本語版から和訳、英語版から語源・変化形・体を取ります。",
            Ui.Row(Ui.Label("言語:"), _wordLang), Ui.Row(_words), Ui.Row(fetchWords, refetchWords)));
        left.Controls.Add(Group("よく使う語をまとめて取得（FrequencyWords の頻度順）",
            "頻度表で順位を付け、上位からまだ取っていない語を取り込みます（50 語ずつまとめて要求し、1 秒以上間をあけます）。",
            Ui.Row(Ui.Label("言語:"), _topLang, Ui.Label("語数:"), _topCount), Ui.Row(frequency, top)));
        left.Controls.Add(Group("中国語の語彙一式（CC-CEDICT 約 12.5 万語）",
            "簡体字・繁体字・ピンイン・英語の語義を一括で入れます。中国語の分かち書きにも使います。2 回目以降は変わった語だけ更新し、履歴に残します。",
            Ui.Row(cedict)));
        left.Controls.Add(Group("文法辞書の Web 参照（ウィキペディア・ウィクショナリー）",
            "文法辞書の各項目の根拠ページの節を取り、原文の抜粋を保存します。抜粋が変わっていれば履歴に残します。",
            Ui.Row(grammar)));
        left.Controls.Add(Group("更新の確認",
            "保存済みのページの版番号を Web の最新版と比べ（軽い問い合わせ）、変わったページだけ取り直して差分を履歴に残します。",
            Ui.Row(Ui.Label("言語:"), _checkLang, check)));
        left.Controls.Add(Ui.Row(stop));

        _counts.Columns.Add(Ui.Column("言語", 80));
        _counts.Columns.Add(Ui.Column("見出し語", 80));
        _counts.Columns.Add(Ui.Column("和訳あり", 80));
        _counts.Columns.Add(Ui.Column("変化形", 80));
        _counts.Columns.Add(Ui.Column("取得ページ", 90, fill: true));

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(6, 10, 10, 10) };
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 140));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.Controls.Add(Ui.Label("辞書の件数", Ui.BodyBold), 0, 0);
        right.Controls.Add(_counts, 0, 1);
        right.Controls.Add(Ui.Label("進み具合", Ui.BodyBold), 0, 2);
        right.Controls.Add(_log, 0, 3);

        var split = new SplitContainer { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(right);
        Controls.Add(split);
        Load += (_, _) =>
        {
            split.SplitterDistance = Math.Min(620, Width / 2 + 40);
            RefreshCounts();
        };
    }

    private IProgress<string> Progress => new Progress<string>(Write);

    private static Lang Lang(ComboBox combo) => Ui.SelectedLang(combo) ?? Core.Models.Lang.En;

    private static GroupBox Group(string title, string note, params Control[] rows)
    {
        var box = new GroupBox { Text = title, Font = Ui.BodyBold, Width = 580, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6, 4, 6, 4), Margin = new Padding(0, 0, 0, 10) };
        var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Font = Ui.Body };
        stack.Controls.Add(new Label { Text = note, Font = Ui.Body, ForeColor = Ui.Muted, MaximumSize = new Size(550, 0), AutoSize = true, Margin = new Padding(8, 4, 0, 0) });
        foreach (var row in rows)
        {
            row.Dock = DockStyle.None;
            stack.Controls.Add(row);
        }

        box.Controls.Add(stack);
        return box;
    }

    public void RefreshCounts()
    {
        _counts.Rows.Clear();
        var lexemes = _services.Dictionary.CountLexemes();
        var japanese = _services.Dictionary.CountWithJapanese();
        var forms = _services.Dictionary.CountForms();
        var pages = _services.Dictionary.CountPages();
        foreach (var lang in LangInfo.All)
        {
            var code = lang.Code();
            var pageCount = pages.Where(p => p.Key.EndsWith("/ " + code, StringComparison.Ordinal)).Sum(p => p.Value);
            _counts.Rows.Add(lang.NameJa(), lexemes.GetValueOrDefault(code).ToString("N0"), japanese.GetValueOrDefault(code).ToString("N0"), forms.GetValueOrDefault(code).ToString("N0"), pageCount.ToString("N0"));
        }

        _counts.Rows.Add("文法", _services.Grammar.Count().ToString("N0"), "", "", $"根拠 {_services.Grammar.CountFetchedReferences()}/{_services.Grammar.CountReferences()} 取得済み");
    }

    private void Write(string text)
    {
        _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + text + Environment.NewLine);
    }

    private async Task FetchWordsAsync(bool force)
    {
        var words = _words.Text.Split([' ', '\n', '\r', '\t', '　', ',', '、'], StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count == 0)
        {
            Write("取り込む語を入れてください。");
            return;
        }

        await RunAsync(token => _services.Updater.FetchWordsAsync(Lang(_wordLang), words, force, Progress, token));
    }

    private async Task CheckAsync()
    {
        var langs = Ui.SelectedLang(_checkLang) is { } one ? [one] : LangInfo.All;
        await RunAsync(async token =>
        {
            var total = new UpdateResult();
            foreach (var lang in langs)
            {
                var result = await _services.Updater.CheckUpdatesAsync(lang, Progress, token);
                total.Added += result.Added;
                total.Updated += result.Updated;
                total.Unchanged += result.Unchanged;
                total.Failed += result.Failed;
                total.Messages.AddRange(result.Messages);
            }

            return total;
        });
    }

    private async Task RunAsync(Func<CancellationToken, Task<UpdateResult>> action)
    {
        _cancel = new CancellationTokenSource();
        await Ui.Busy(this, _locked, async () =>
        {
            try
            {
                var result = await action(_cancel.Token);
                Write("完了: " + result);
                foreach (var message in result.Messages.Take(30))
                {
                    Write("  " + message);
                }
            }
            catch (OperationCanceledException)
            {
                Write("中止しました（それまでに取り込んだ分は保存されています）。");
            }
            finally
            {
                RefreshCounts();
            }
        });
    }
}
