using LangStudio.Core.Ai;
using LangStudio.Core.Analysis;
using LangStudio.Core.Data;
using LangStudio.Core.Explanation;
using LangStudio.Core.Grammar;
using LangStudio.Core.Models;
using LangStudio.Core.Repositories;
using LangStudio.Core.Text;
using LangStudio.Core.Web;

namespace LangStudio.Core.Services;

/// <summary>アプリ全体の部品をまとめる（画面とコマンドの両方から使う）。</summary>
public sealed class AppServices : IDisposable
{
    private readonly WikiClient? _ownedClient;

    public AppServices(AppConfig config, IWikiClient? client = null)
    {
        Config = config;
        Database = new SqlDatabase(config.ConnectionString);
        Dictionary = new DictionaryRepository(Database);
        Grammar = new GrammarRepository(Database);
        Log = new LogRepository(Database);
        Study = new StudyRepository(Database);
        if (client is null)
        {
            _ownedClient = new WikiClient(config.UserAgent);
            client = _ownedClient;
        }

        Client = client;
        Updater = new DictionaryUpdater(client, Dictionary, Grammar, Log);
        Lexicon = new DbLexiconSource(Dictionary);
        Ai = new AiExplainer(config);
    }

    public AppConfig Config { get; }
    public SqlDatabase Database { get; }
    public DictionaryRepository Dictionary { get; }
    public GrammarRepository Grammar { get; }
    public LogRepository Log { get; }
    public StudyRepository Study { get; }
    public IWikiClient Client { get; }
    public DictionaryUpdater Updater { get; }
    public DbLexiconSource Lexicon { get; }
    public AiExplainer Ai { get; }

    /// <summary>データベース・表を作り（無ければ）、取得元と同梱の文法辞書を入れる。</summary>
    public string EnsureReady()
    {
        Database.EnsureSchema();
        Dictionary.UpsertSources(DictionaryUpdater.Sources);
        var (added, updated) = Grammar.SeedCatalog(BuiltInGrammar.All);
        return $"文法辞書: 追加 {added}・更新 {updated}（全 {Grammar.Count()} 項目）";
    }

    /// <summary>今の文法辞書（DB）で解説を作る部品。</summary>
    public ExplanationBuilder CreateExplainer() => new(Lexicon, Grammar.GetAll());

    /// <summary>対訳ファイルを読み込んで登録する。</summary>
    public (int FileId, List<StudyPair> Pairs, PairFileReader.Result Read) ImportStudyFile(string path)
    {
        var read = PairFileReader.ReadFile(path);
        var hash = TextKeys.Sha256(File.ReadAllText(path));
        var fileId = Study.SaveFile(Path.GetFullPath(path), hash, read.FormatJa, read.Pairs);
        return (fileId, Study.GetPairs(fileId), read);
    }

    /// <summary>対訳の中で、辞書に無い語（取り込むと解説が詳しくなる語）を言語ごとに集める。</summary>
    public Dictionary<Lang, List<string>> FindMissingWords(IEnumerable<StudyPair> pairs)
    {
        var explainer = CreateExplainer();
        var result = new Dictionary<Lang, List<string>>();
        foreach (var pair in pairs)
        {
            var words = explainer.Build(pair.Lang, pair.SourceText, pair.JapaneseText).MissingWords.Where(w => w.Any(char.IsLetter));
            if (!result.TryGetValue(pair.Lang, out var list))
            {
                list = [];
                result[pair.Lang] = list;
            }

            foreach (var word in words)
            {
                if (!list.Contains(word, StringComparer.Ordinal))
                {
                    list.Add(word);
                }
            }
        }

        return result;
    }

    public void Dispose() => _ownedClient?.Dispose();
}
