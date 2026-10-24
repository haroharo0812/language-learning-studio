using LangStudio.App.Views;
using LangStudio.Core.Services;

namespace LangStudio.App;

/// <summary>メイン画面。上の帯にタイトルと接続先、下にタブ（解説・取得・語彙・文法・履歴・設定）。</summary>
internal sealed class MainForm : Form
{
    public MainForm(AppServices services, string readyMessage)
    {
        Services = services;
        Text = "外国語学習スタジオ（英語・中国語・ロシア語）";
        Font = Ui.Body;
        Size = new Size(1440, 900);
        MinimumSize = new Size(1100, 700);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch (ArgumentException)
        {
            // アイコンが取れなくても動く
        }

        Study = new StudyView(services);
        Fetch = new FetchView(services);
        Vocabulary = new VocabularyView(services);
        Grammar = new GrammarView(services);
        History = new HistoryView(services);
        Settings = new SettingsView(services);

        Tabs = new TabControl { Dock = DockStyle.Fill, Font = Ui.BodyBold, Padding = new Point(16, 6) };
        AddTab("① 対訳ファイルの解説", Study);
        AddTab("② 辞書の取得・更新", Fetch);
        AddTab("③ 語彙辞書", Vocabulary);
        AddTab("④ 文法辞書", Grammar);
        AddTab("⑤ 履歴", History);
        AddTab("⑥ 設定・出典", Settings);
        Tabs.SelectedIndexChanged += (_, _) =>
        {
            if (Tabs.SelectedTab?.Controls[0] is FetchView fetch)
            {
                fetch.RefreshCounts();
            }
            else if (Tabs.SelectedTab?.Controls[0] is GrammarView grammar)
            {
                grammar.Reload();
            }
        };

        var band = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = Ui.Band, Padding = new Padding(16, 8, 16, 8) };
        var title = new Label { Text = "外国語学習スタジオ", Font = Ui.Title, ForeColor = Ui.AccentDark, AutoSize = true, Location = new Point(16, 12) };
        var sub = new Label
        {
            Text = "英語・中国語・ロシア語 ｜ Web から辞書を作り、対訳から文法と訳出の過程を解説　｜　" + services.Database.DescribeTarget() + "　｜　" + readyMessage,
            Font = Ui.Body,
            ForeColor = Ui.Muted,
            AutoSize = true,
            Location = new Point(240, 21),
        };
        band.Controls.Add(title);
        band.Controls.Add(sub);

        // Fill を先に並べ、帯を上に置く（SetChildIndex の順で重なりが決まる）
        Controls.Add(Tabs);
        Controls.Add(band);
        Controls.SetChildIndex(band, 1);
        Controls.SetChildIndex(Tabs, 0);
    }

    public AppServices Services { get; }

    public TabControl Tabs { get; }

    internal StudyView Study { get; }

    internal FetchView Fetch { get; }

    internal VocabularyView Vocabulary { get; }

    internal GrammarView Grammar { get; }

    internal HistoryView History { get; }

    internal SettingsView Settings { get; }

    private void AddTab(string text, Control view)
    {
        var page = new TabPage(text) { BackColor = Color.White, Font = Ui.Body };
        page.Controls.Add(view);
        Tabs.TabPages.Add(page);
    }
}
