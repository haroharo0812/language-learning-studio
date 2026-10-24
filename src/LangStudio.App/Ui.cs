using LangStudio.Core.Models;

namespace LangStudio.App;

/// <summary>画面の色・部品の作り方をまとめる（各画面で同じ見た目にする）。</summary>
internal static class Ui
{
    public static readonly Color Accent = Color.FromArgb(31, 79, 191);
    public static readonly Color AccentDark = Color.FromArgb(22, 56, 140);
    public static readonly Color Band = Color.FromArgb(236, 241, 250);
    public static readonly Color Muted = Color.FromArgb(89, 99, 110);
    public static readonly Color Border = Color.FromArgb(209, 217, 224);

    public static readonly Font Body = new("Yu Gothic UI", 9.5f);
    public static readonly Font BodyBold = new("Yu Gothic UI", 9.5f, FontStyle.Bold);
    public static readonly Font Heading = new("Yu Gothic UI", 12f, FontStyle.Bold);
    public static readonly Font Title = new("Yu Gothic UI", 15f, FontStyle.Bold);
    public static readonly Font Mono = new("BIZ UDGothic", 9.5f);
    public static readonly Font Source = new("Yu Gothic UI", 13f);

    // ロシア語の強勢記号（結合アクセント）は Yu Gothic だと離れて見えるので、その文字を含む部分は Segoe UI で描く
    public static readonly Font Latin = new("Segoe UI", 9.75f);
    public static readonly Font LatinBold = new("Segoe UI", 9.75f, FontStyle.Bold);
    public static readonly Font LatinSource = new("Segoe UI", 13f);

    public static bool HasCombiningMark(string text) => text.Contains('́') || text.Contains('̀');

    public static Color CertaintyColor(Certainty certainty) => certainty switch
    {
        Certainty.Dictionary => Color.FromArgb(10, 102, 64),
        Certainty.Rule => Color.FromArgb(31, 79, 191),
        Certainty.Inference => Color.FromArgb(154, 77, 0),
        Certainty.Web => Color.FromArgb(110, 64, 201),
        Certainty.Ai => Color.FromArgb(179, 38, 30),
        _ => Color.Black,
    };

    public static Button Button(string text, EventHandler onClick, bool primary = false, int width = 0)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = width == 0,
            Width = width == 0 ? 80 : width,
            Height = 30,
            Padding = new Padding(8, 0, 8, 0),
            Margin = new Padding(0, 0, 8, 6),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Accent : Color.White,
            ForeColor = primary ? Color.White : Color.FromArgb(31, 35, 40),
            Font = primary ? BodyBold : Body,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderColor = primary ? AccentDark : Border;
        button.Click += onClick;
        return button;
    }

    public static Label Label(string text, Font? font = null, Color? color = null) => new()
    {
        Text = text,
        AutoSize = true,
        Font = font ?? Body,
        ForeColor = color ?? Color.FromArgb(31, 35, 40),
        Margin = new Padding(0, 6, 8, 6),
    };

    public static ComboBox LangCombo(bool includeAll)
    {
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, Font = Body, Margin = new Padding(0, 2, 8, 6) };
        if (includeAll)
        {
            combo.Items.Add("すべて");
        }

        foreach (var lang in LangInfo.All)
        {
            combo.Items.Add(lang.NameJa());
        }

        combo.SelectedIndex = 0;
        return combo;
    }

    /// <summary>LangCombo の選択を言語にする（「すべて」なら null）。</summary>
    public static Lang? SelectedLang(ComboBox combo)
    {
        var text = combo.SelectedItem as string;
        return LangInfo.All.Cast<Lang?>().FirstOrDefault(l => l!.Value.NameJa() == text);
    }

    public static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(10, 8, 10, 2),
        };
        row.Controls.AddRange(controls);
        return row;
    }

    public static DataGridView Grid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            RowHeadersVisible = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
            Font = Body,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            EnableHeadersVisualStyles = false,
        };
        grid.ColumnHeadersDefaultCellStyle.BackColor = Band;
        grid.ColumnHeadersDefaultCellStyle.Font = BodyBold;
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(214, 228, 255);
        grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        grid.RowTemplate.Height = 26;
        return grid;
    }

    public static DataGridViewTextBoxColumn Column(string header, int width, bool fill = false) => new()
    {
        HeaderText = header,
        Width = width,
        AutoSizeMode = fill ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None,
        SortMode = DataGridViewColumnSortMode.NotSortable,
    };

    public static TextBox TextBox(int width, bool multiline = false, int height = 0)
    {
        var box = new TextBox { Width = width, Font = Body, Margin = new Padding(0, 2, 8, 6), Multiline = multiline };
        if (multiline)
        {
            box.Height = height == 0 ? 80 : height;
            box.ScrollBars = ScrollBars.Vertical;
            box.AcceptsReturn = true;
        }

        return box;
    }

    /// <summary>重い処理の間、指定のボタンを押せなくして砂時計にする（「中止」は押せるまま）。</summary>
    public static async Task Busy(Control owner, IReadOnlyList<Control> locked, Func<Task> action)
    {
        var form = owner.FindForm();
        var previous = form?.Cursor ?? Cursors.Default;
        foreach (var control in locked)
        {
            control.Enabled = false;
        }

        if (form is not null)
        {
            form.Cursor = Cursors.AppStarting;
        }

        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // 利用者が中止した
        }
        catch (Exception ex) when (ex is HttpRequestException or Microsoft.Data.SqlClient.SqlException or InvalidOperationException or IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            MessageBox.Show(form, ex.Message, "外国語学習スタジオ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            foreach (var control in locked)
            {
                control.Enabled = true;
            }

            if (form is not null)
            {
                form.Cursor = previous;
            }
        }
    }
}
