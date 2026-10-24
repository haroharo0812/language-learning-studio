using System.Runtime.InteropServices;
using System.Text;
using LangStudio.Core.Data;
using LangStudio.Core.Explanation;
using LangStudio.Core.Models;
using LangStudio.Core.Services;

namespace LangStudio.App;

/// <summary>
/// 入口。引数が無ければ画面を開き、--explain などが付いていればコマンドとして動く。
///   --selftest                                   接続・表の作成・解説の動作を確かめる
///   --fetch 言語 語 [語…] [--force]              語を Web から取り込む（言語 = en / zh / ru）
///   --top 言語 語数                              頻度順の上位から未取得の語を取り込む
///   --cedict                                     CC-CEDICT を取り込む／更新する
///   --grammar-refs                               文法辞書の Web 参照（原文の抜粋）を取得・更新する
///   --check 言語|all                             Web の最新版と照合し、変わった語だけ取り直す
///   --explain ファイル [--out 出力.html] [--fetch-missing] [--ai]   対訳ファイルを解説する
///   --analyze 言語 "文" ["和訳"]                  1 文の解析結果（語の解釈・文法・訳文との対応）を表示する
///   --shots フォルダー                            画面を順に開いて撮影する（説明書用）
/// 終了コード: 0=成功 / 1=失敗 / 2=引数の誤り
/// </summary>
internal static class Program
{
    private const string Title = "外国語学習スタジオ";

    [STAThread]
    private static int Main(string[] args)
    {
        var config = AppConfig.Load();
        using var services = new AppServices(config);
        var shots = Array.FindIndex(args, a => a == "--shots");
        if (args.Length > 0 && shots < 0)
        {
            return RunCommand(services, args);
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => MessageBox.Show(e.Exception.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);

        string ready;
        try
        {
            ready = services.EnsureReady();
        }
        catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException or InvalidOperationException)
        {
            MessageBox.Show(
                "データベースに接続できません。" + Environment.NewLine + Environment.NewLine + ex.Message + Environment.NewLine + Environment.NewLine
                + "接続先: " + services.Database.DescribeTarget() + Environment.NewLine + "設定元: " + config.SourceDescription + Environment.NewLine + Environment.NewLine
                + "SQL Server Express（localhost\\SQLEXPRESS）が動いているか確かめてください。",
                Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        var form = new MainForm(services, ready);
        if (shots >= 0 && shots + 1 < args.Length)
        {
            var tour = new ScreenTour(form, args[shots + 1]);
            form.Shown += async (_, _) => await tour.RunAsync();
        }

        Application.Run(form);
        return 0;
    }

    private static int RunCommand(AppServices services, string[] args)
    {
        AttachConsole(-1);
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine();
        var progress = new Progress<string>(Console.WriteLine);
        try
        {
            Console.WriteLine(services.EnsureReady());
            switch (args[0])
            {
                case "--selftest":
                    return SelfTest(services);
                case "--fetch" when args.Length >= 3 && LangInfo.TryParse(args[1], out var lang):
                {
                    var words = args.Skip(2).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
                    var result = services.Updater.FetchWordsAsync(lang, words, args.Contains("--force"), progress, CancellationToken.None).GetAwaiter().GetResult();
                    Print(result);
                    return 0;
                }

                case "--top" when args.Length >= 3 && LangInfo.TryParse(args[1], out var lang) && int.TryParse(args[2], out var count):
                    Print(services.Updater.FetchTopWordsAsync(lang, count, progress, CancellationToken.None).GetAwaiter().GetResult());
                    return 0;
                case "--cedict":
                    Print(services.Updater.ImportCedictAsync(progress, CancellationToken.None).GetAwaiter().GetResult());
                    return 0;
                case "--grammar-refs":
                    Print(services.Updater.UpdateGrammarReferencesAsync(null, progress, CancellationToken.None).GetAwaiter().GetResult());
                    return 0;
                case "--check" when args.Length >= 2:
                {
                    var langs = LangInfo.TryParse(args[1], out var one) ? [one] : LangInfo.All;
                    foreach (var l in langs)
                    {
                        Print(services.Updater.CheckUpdatesAsync(l, progress, CancellationToken.None).GetAwaiter().GetResult());
                    }

                    return 0;
                }

                case "--explain" when args.Length >= 2:
                    return Explain(services, args, progress);
                case "--analyze" when args.Length >= 3 && LangInfo.TryParse(args[1], out var lang):
                {
                    var explanation = services.CreateExplainer().Build(lang, args[2], args.Length > 3 ? args[3] : "");
                    foreach (var token in explanation.Sentence.Words)
                    {
                        Console.WriteLine($"{token.Surface}	" + string.Join(" | ", token.Analyses.Select(a => $"{a.Lemma}[{string.Join("+", a.Tags)}]（{a.Source}）")) + (token.Lexeme is null ? "" : "	辞書あり"));
                    }

                    Console.WriteLine("文法: " + string.Join("、", explanation.GrammarHits.Select(h => $"{h.Item.Code}「{h.MatchedText}」")));
                    Console.WriteLine("対応: " + string.Join("　", explanation.Alignments.Select(a => $"{explanation.Sentence.Tokens[a.TokenIndex].Surface}＝{a.JapaneseText}（{a.Method}）")));
                    return 0;
                }

                default:
                    Console.WriteLine("引数が正しくありません。使い方は README.md を見てください。");
                    return 2;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or Microsoft.Data.SqlClient.SqlException or InvalidOperationException or IOException or InvalidDataException or System.Text.Json.JsonException or OperationCanceledException)
        {
            Console.WriteLine("失敗: " + ex.Message);
            return 1;
        }
    }

    private static int SelfTest(AppServices services)
    {
        var explanation = services.CreateExplainer().Build(Lang.En, "It is going to rain.", "雨が降りそうだ。");
        var ok = explanation.GrammarHits.Any(h => h.Item.Code == "EN-GOING-TO");
        Console.WriteLine("接続: " + services.Database.DescribeTarget());
        Console.WriteLine($"文法辞書: {services.Grammar.Count()} 項目、語彙: " + string.Join("・", services.Dictionary.CountLexemes().Select(p => $"{p.Key} {p.Value:N0}")));
        Console.WriteLine("解説の試行: " + (ok ? "OK（be going to を検出）" : "NG"));
        return ok ? 0 : 1;
    }

    private static int Explain(AppServices services, string[] args, IProgress<string> progress)
    {
        var path = args[1];
        var (_, pairs, read) = services.ImportStudyFile(path);
        Console.WriteLine($"{Path.GetFileName(path)}: {read.FormatJa}・{read.EncodingName}・{pairs.Count} 組");
        foreach (var warning in read.Warnings)
        {
            Console.WriteLine("注意: " + warning);
        }

        if (args.Contains("--fetch-missing"))
        {
            foreach (var (lang, words) in services.FindMissingWords(pairs))
            {
                if (words.Count > 0)
                {
                    Print(services.Updater.FetchWordsAsync(lang, words, force: false, progress, CancellationToken.None).GetAwaiter().GetResult());
                }
            }

            services.Lexicon.Reset();
        }

        var explainer = services.CreateExplainer();
        var useAi = args.Contains("--ai") && services.Ai.Enabled;
        var items = new List<(int, PairExplanation, string?)>();
        foreach (var pair in pairs)
        {
            var explanation = explainer.Build(pair.Lang, pair.SourceText, pair.JapaneseText);
            string? ai = null;
            if (useAi)
            {
                Console.WriteLine($"AI に問い合わせています（{pair.Seq}/{pairs.Count}）…");
                ai = services.Ai.ExplainAsync(explanation, CancellationToken.None).GetAwaiter().GetResult();
            }

            var text = ExplanationRenderer.ToText(explanation, ai);
            services.Study.SaveExplanation(pair.Id, text);
            items.Add((pair.Seq, explanation, ai));
            Console.WriteLine($"[{pair.Seq}] {pair.SourceText} → 文法 {explanation.GrammarHits.Count} 件・辞書に無い語 {explanation.MissingWords.Count} 語");
        }

        var outIndex = Array.IndexOf(args, "--out");
        if (outIndex >= 0 && outIndex + 1 < args.Length)
        {
            var html = ExplanationRenderer.ToHtml(Path.GetFileName(path) + " の解説", items, services.Dictionary.GetSources());
            File.WriteAllText(args[outIndex + 1], html, new UTF8Encoding(false));
            Console.WriteLine("書き出しました: " + Path.GetFullPath(args[outIndex + 1]));
        }

        return 0;
    }

    private static void Print(UpdateResult result)
    {
        Console.WriteLine("結果: " + result);
        foreach (var message in result.Messages.Take(40))
        {
            Console.WriteLine("  " + message);
        }
    }

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool AttachConsole(int processId);
}
