using System.Text.Json;
using LangStudio.Core.Data;
using LangStudio.Core.Models;
using LangStudio.Core.Web;

namespace LangStudio.Tests;

/// <summary>保存してある本物の API 応答（Fixtures）を返す偽の Web 取得。通信はしない。</summary>
public sealed class FixtureWikiClient : IWikiClient
{
    private readonly Dictionary<(string Site, string Title), WikiPage> _pages = [];
    private readonly Dictionary<(string Site, string Title), WikiPage> _plain = [];
    private readonly Dictionary<string, byte[]> _downloads = [];

    public List<string> Requests { get; } = [];

    public static FixtureWikiClient Load()
    {
        var client = new FixtureWikiClient();
        client.AddFixture("en.wiktionary.org", "en_wiktionary_batch.json");
        client.AddFixture("ja.wiktionary.org", "ja_wiktionary_batch.json");
        return client;
    }

    public void AddFixture(string site, string fileName)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Fixture(fileName)));
        var titles = document.RootElement.GetProperty("query").GetProperty("pages").EnumerateArray().Select(p => p.GetProperty("title").GetString()!).ToList();
        foreach (var page in WikiClient.ReadPages(site, titles, document.RootElement))
        {
            _pages[(site, page.Title)] = page;
        }
    }

    public void SetPage(string site, string title, string content, long revision) =>
        _pages[(site, title)] = new WikiPage { Site = site, RequestedTitle = title, Title = title, Content = content, RevisionId = revision };

    public void SetPlain(string site, string title, string content, long revision) =>
        _plain[(site, title)] = new WikiPage { Site = site, RequestedTitle = title, Title = title, Content = content, RevisionId = revision };

    public void SetDownload(Uri url, byte[] bytes) => _downloads[url.ToString()] = bytes;

    public WikiPage? Get(string site, string title) => _pages.GetValueOrDefault((site, title));

    public Task<IReadOnlyList<WikiPage>> GetPagesAsync(string site, IReadOnlyList<string> titles, CancellationToken cancellationToken)
    {
        Requests.Add(site + ": " + string.Join("|", titles));
        IReadOnlyList<WikiPage> result = titles.Select(t => _pages.TryGetValue((site, t), out var p)
            ? new WikiPage { Site = site, RequestedTitle = t, Title = p.Title, Content = p.Content, RevisionId = p.RevisionId, Timestamp = p.Timestamp }
            : new WikiPage { Site = site, RequestedTitle = t, Title = t, Missing = true }).ToList();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyDictionary<string, long>> GetLatestRevisionsAsync(string site, IReadOnlyList<string> titles, CancellationToken cancellationToken)
    {
        Requests.Add("info " + site + ": " + string.Join("|", titles));
        IReadOnlyDictionary<string, long> result = titles.ToDictionary(t => t, t => _pages.TryGetValue((site, t), out var p) ? p.RevisionId : 0L);
        return Task.FromResult(result);
    }

    public Task<WikiPage> GetPlainTextAsync(string site, string title, CancellationToken cancellationToken)
    {
        Requests.Add("plain " + site + ": " + title);
        return Task.FromResult(_plain.TryGetValue((site, title), out var p) ? p : new WikiPage { Site = site, RequestedTitle = title, Title = title, Missing = true });
    }

    public Task<byte[]> DownloadAsync(Uri url, CancellationToken cancellationToken, IProgress<string>? progress = null)
    {
        Requests.Add("download " + url);
        return _downloads.TryGetValue(url.ToString(), out var bytes) ? Task.FromResult(bytes) : throw new HttpRequestException("テストに無い URL: " + url);
    }

    public static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public static string Content(string site, string title)
    {
        var client = Load();
        return client.Get(site, title)?.Content ?? throw new InvalidOperationException("Fixture に無いページ: " + title);
    }
}

/// <summary>本物の SQL Server（テスト用データベース LangStudioDb_Test）を使うテストの共通部品。</summary>
public sealed class DatabaseFixture
{
    public DatabaseFixture()
    {
        var connection = Environment.GetEnvironmentVariable("LANGSTUDIO_TEST_CONNECTION")
                         ?? @"Server=localhost\SQLEXPRESS;Database=LangStudioDb_Test;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;Application Name=LangStudioTests;";
        Config = new AppConfig { ConnectionString = connection };
        Database = new SqlDatabase(connection);
        Database.EnsureSchema();
    }

    public AppConfig Config { get; }
    public SqlDatabase Database { get; }

    /// <summary>全部の表を空にする（テストの最初に呼ぶ）。</summary>
    public void Clear() => Database.Execute(
        """
        DELETE FROM dbo.t_study_pair; DELETE FROM dbo.t_study_file; DELETE FROM dbo.t_sense; DELETE FROM dbo.t_lexeme; DELETE FROM dbo.t_form;
        DELETE FROM dbo.t_page; DELETE FROM dbo.t_frequency; DELETE FROM dbo.t_grammar_ref; DELETE FROM dbo.t_grammar; DELETE FROM dbo.t_fetch_log;
        DELETE FROM dbo.t_change; DELETE FROM dbo.t_setting; DELETE FROM dbo.t_source;
        """);
}

[CollectionDefinition("db")]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>;

public static class Langs
{
    public static Lang Parse(string code) => LangInfo.Parse(code);
}
