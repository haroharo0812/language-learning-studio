using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using LangStudio.App.Views;

namespace LangStudio.App;

/// <summary>
/// --shots: 画面を順に開いて PNG に撮る（説明書・動作確認用）。対訳のサンプルを実際に読み込んで解説させてから撮る。
/// 撮影は PrintWindow（前面化に失敗しても自分の窓だけを写す）。
/// </summary>
internal sealed class ScreenTour
{
    private readonly MainForm _form;
    private readonly string _directory;
    private readonly StringBuilder _report = new();

    public ScreenTour(MainForm form, string directory)
    {
        _form = form;
        _directory = directory;
    }

    public async Task RunAsync()
    {
        Directory.CreateDirectory(_directory);
        try
        {
            var samples = StudyView.SamplesDirectory();
            await Shot("01_解説_英語", () => ShowStudy(Path.Combine(samples, "英語_対訳サンプル.tsv"), 0));
            await Shot("02_解説_英語_文法", () => ScrollTo("3. 文法の解説"));
            await Shot("03_解説_英語_訳出の過程", () => ScrollTo("4. 訳出の過程"));
            await Shot("04_解説_中国語", () => ShowStudy(Path.Combine(samples, "中国語_対訳サンプル.txt"), 1));
            await Shot("05_解説_中国語_語", () => ScrollTo("2. 語の解説"));
            await Shot("06_解説_ロシア語", () => ShowStudy(Path.Combine(samples, "ロシア語_対訳サンプル.txt"), 1));
            await Shot("07_解説_ロシア語_訳出の過程", () => ScrollTo("4. 訳出の過程"));
            await Shot("08_辞書の取得・更新", () => _form.Tabs.SelectedIndex = 1);
            await Shot("09_語彙辞書", () =>
            {
                _form.Tabs.SelectedIndex = 2;
                _form.Vocabulary.LangBox.SelectedIndex = 1;
                _form.Vocabulary.SearchBox.Text = "go";
                _form.Vocabulary.Search();
            });
            await Shot("10_語彙辞書_ロシア語", () =>
            {
                _form.Vocabulary.LangBox.SelectedIndex = 3;
                _form.Vocabulary.SearchBox.Text = "читать";
                _form.Vocabulary.Search();
            });
            await Shot("11_文法辞書", () =>
            {
                _form.Tabs.SelectedIndex = 3;
                _form.Grammar.SelectCode("ZH-LE1");
            });
            await Shot("12_履歴", () => _form.Tabs.SelectedIndex = 4);
            await Shot("13_設定・出典", () => _form.Tabs.SelectedIndex = 5);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ExternalException)
        {
            _report.AppendLine("失敗: " + ex.Message);
        }

        File.WriteAllText(Path.Combine(_directory, "report.txt"), _report.ToString(), new UTF8Encoding(false));
        _form.Close();
    }

    private void ShowStudy(string path, int row)
    {
        _form.Tabs.SelectedIndex = 0;
        _form.Study.LoadFile(path);
        var grid = _form.Study.PairsGrid;
        if (row < grid.Rows.Count)
        {
            grid.CurrentCell = grid.Rows[row].Cells[0];
            grid.ClearSelection();
            grid.Rows[row].Selected = true;
        }
    }

    private void ScrollTo(string heading)
    {
        var viewer = _form.Study.Viewer;
        var index = viewer.Text.IndexOf(heading, StringComparison.Ordinal);
        if (index >= 0)
        {
            viewer.SelectionStart = viewer.TextLength;
            viewer.ScrollToCaret();
            viewer.SelectionStart = index;
            viewer.SelectionLength = 0;
            viewer.ScrollToCaret();
        }
    }

    private async Task Shot(string name, Action action)
    {
        action();
        Application.DoEvents();
        await Task.Delay(900);
        Application.DoEvents();
        var path = Path.Combine(_directory, name + ".png");
        using var bitmap = new Bitmap(_form.Width, _form.Height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            var hdc = graphics.GetHdc();
            try
            {
                PrintWindow(_form.Handle, hdc, 2);
            }
            finally
            {
                graphics.ReleaseHdc(hdc);
            }
        }

        bitmap.Save(path, ImageFormat.Png);
        _report.AppendLine($"OK {name}.png（{bitmap.Width}x{bitmap.Height}）");
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
}
