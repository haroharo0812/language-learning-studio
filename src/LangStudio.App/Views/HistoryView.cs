using LangStudio.Core.Services;

namespace LangStudio.App.Views;

/// <summary>⑤ 履歴: Web 更新・手動編集で変わった項目（前の値と新しい値）と、取得の記録。</summary>
internal sealed class HistoryView : UserControl
{
    private readonly AppServices _services;
    private readonly DataGridView _changes = Ui.Grid();
    private readonly DataGridView _logs = Ui.Grid();
    private readonly TextBox _filter = Ui.TextBox(220);

    public HistoryView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        _filter.PlaceholderText = "語・項目名・理由で絞り込む";
        _filter.TextChanged += (_, _) => Reload();

        _changes.Columns.Add(Ui.Column("日時", 130));
        _changes.Columns.Add(Ui.Column("種類", 90));
        _changes.Columns.Add(Ui.Column("対象", 150));
        _changes.Columns.Add(Ui.Column("項目", 100));
        _changes.Columns.Add(Ui.Column("前の値", 220, fill: true));
        _changes.Columns.Add(Ui.Column("新しい値", 220, fill: true));
        _changes.Columns.Add(Ui.Column("理由", 140));
        _changes.Columns.Add(Ui.Column("取得元", 90));

        _logs.Columns.Add(Ui.Column("開始", 130));
        _logs.Columns.Add(Ui.Column("処理", 150));
        _logs.Columns.Add(Ui.Column("対象", 200, fill: true));
        _logs.Columns.Add(Ui.Column("追加", 50));
        _logs.Columns.Add(Ui.Column("更新", 50));
        _logs.Columns.Add(Ui.Column("変化なし", 70));
        _logs.Columns.Add(Ui.Column("失敗", 50));
        _logs.Columns.Add(Ui.Column("結果", 60));
        _logs.Columns.Add(Ui.Column("内容", 260, fill: true));

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BorderStyle = BorderStyle.None };
        split.Panel1.Controls.Add(_changes);
        split.Panel1.Controls.Add(Ui.Row(Ui.Label("変更の履歴（Web 更新・手動編集）", Ui.BodyBold), _filter, Ui.Button("再表示", (_, _) => Reload())));
        split.Panel2.Controls.Add(_logs);
        split.Panel2.Controls.Add(Ui.Row(Ui.Label("取得の記録", Ui.BodyBold)));
        Controls.Add(split);
        VisibleChanged += (_, _) =>
        {
            if (Visible)
            {
                Reload();
            }
        };
    }

    public void Reload()
    {
        _changes.Rows.Clear();
        foreach (var c in _services.Dictionary.GetChanges(500, _filter.Text.Trim()))
        {
            _changes.Rows.Add(c.ChangedAt.ToString("yyyy-MM-dd HH:mm:ss"), c.EntityJa, c.EntityKey, c.Field, Core.Text.TextKeys.Truncate(c.OldValue, 300), Core.Text.TextKeys.Truncate(c.NewValue, 300), c.ReasonJa, c.SourceCode);
        }

        _logs.Rows.Clear();
        foreach (var l in _services.Log.Recent(200))
        {
            _logs.Rows.Add(l.StartedAt.ToString("yyyy-MM-dd HH:mm:ss"), l.KindJa, l.Target, l.Added, l.Updated, l.Unchanged, l.Failed, l.ResultJa, Core.Text.TextKeys.Truncate(l.Message?.Replace("\n", " ／ ", StringComparison.Ordinal), 300));
        }
    }
}
