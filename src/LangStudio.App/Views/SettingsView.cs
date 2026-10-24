using LangStudio.Core.Services;

namespace LangStudio.App.Views;

/// <summary>⑥ 設定・出典: 接続先（appsettings.json）と、辞書の取得元・ライセンス。</summary>
internal sealed class SettingsView : UserControl
{
    private readonly AppServices _services;
    private readonly DataGridView _sources = Ui.Grid();
    private readonly TextBox _info = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = Ui.Body, BorderStyle = BorderStyle.None, BackColor = Color.White };

    public SettingsView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        BackColor = Color.White;

        _sources.Columns.Add(Ui.Column("取得元", 200));
        _sources.Columns.Add(Ui.Column("使い道", 300, fill: true));
        _sources.Columns.Add(Ui.Column("ライセンス", 140));
        _sources.Columns.Add(Ui.Column("URL", 260));
        _sources.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _sources.Rows[e.RowIndex].Cells[3].Value is string url && url.StartsWith("https://", StringComparison.Ordinal))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            }
        };

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BorderStyle = BorderStyle.None };
        split.Panel1.Padding = new Padding(12);
        split.Panel1.Controls.Add(_info);
        split.Panel1.Controls.Add(Ui.Row(Ui.Label("設定", Ui.BodyBold), Ui.Button("接続を確かめる", (_, _) => ShowInfo())));
        split.Panel2.Controls.Add(_sources);
        split.Panel2.Controls.Add(Ui.Row(Ui.Label("辞書の取得元とライセンス（ダブルクリックで開く）。取り込んだ内容は各取得元のライセンス（CC BY-SA 4.0 など）に従って扱ってください。", null, Ui.Muted)));
        Controls.Add(split);
        Load += (_, _) =>
        {
            split.SplitterDistance = Height / 2;
            ShowInfo();
        };
    }

    private void ShowInfo()
    {
        var connected = _services.Database.TryConnect(out var message);
        var config = _services.Config;
        _info.Text = string.Join(Environment.NewLine,
            "■ データベース（SQL Server）",
            "　接続先: " + _services.Database.DescribeTarget(),
            "　状態: " + (connected ? "接続できます" : "接続できません — " + message),
            "　設定元: " + config.SourceDescription + "（環境変数 LANGSTUDIO_CONNECTION があればそちらを優先）",
            "",
            "■ Web 取得",
            "　User-Agent: " + config.UserAgent,
            "　ウィキメディアの API には 1 秒以上あけて 1 本ずつ、50 語ずつまとめて要求します（maxlag=5、429/503 は待って再試行）。",
            "",
            "■ 文法辞書・基本語",
            $"　文法項目 {_services.Grammar.Count()} 件（同梱カタログ版 {Core.Grammar.BuiltInGrammar.Version}）。根拠ページ {_services.Grammar.CountFetchedReferences()}/{_services.Grammar.CountReferences()} 取得済み。");

        _info.SelectionStart = 0;
        _info.SelectionLength = 0;

        _sources.Rows.Clear();
        foreach (var source in _services.Dictionary.GetSources())
        {
            _sources.Rows.Add(source.NameJa, source.UsageJa, source.License, source.BaseUrl);
        }
    }

}
