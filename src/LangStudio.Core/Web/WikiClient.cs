using System.Globalization;
using System.Net;
using System.Text.Json;
using LangStudio.Core.Models;

namespace LangStudio.Core.Web;

/// <summary>Web 取得の窓口。テストでは偽物に差し替える。</summary>
public interface IWikiClient
{
    /// <summary>ページ本文（ウィキテキスト）をまとめて取る（50 件ずつ）。転送は追う。</summary>
    Task<IReadOnlyList<WikiPage>> GetPagesAsync(string site, IReadOnlyList<string> titles, CancellationToken cancellationToken);

    /// <summary>ページの最新の版番号だけをまとめて取る（更新の確認用、軽い）。無いページは 0。</summary>
    Task<IReadOnlyDictionary<string, long>> GetLatestRevisionsAsync(string site, IReadOnlyList<string> titles, CancellationToken cancellationToken);

    /// <summary>ウィキペディアの記事を平文（節見出しつき）で取る。</summary>
    Task<WikiPage> GetPlainTextAsync(string site, string title, CancellationToken cancellationToken);

    /// <summary>ファイルを取る（CC-CEDICT の zip・頻度表）。遅い配布元もあるので、進み具合を知らせながら長めに待つ。</summary>
    Task<byte[]> DownloadAsync(Uri url, CancellationToken cancellationToken, IProgress<string>? progress = null);
}

/// <summary>
/// MediaWiki API への丁寧なアクセス。
/// ・User-Agent に連絡先を入れる（Wikimedia の方針）・1 秒以上あけて 1 本ずつ・maxlag=5・429/503 は Retry-After に従う。
/// ・パラメーターは POST の本文で送る（| を URL に生で入れると 400 になるため）。
/// </summary>
public sealed class WikiClient : IWikiClient, IDisposable
{
    public const int BatchSize = 50;

    private readonly HttpClient _http;
    private readonly TimeSpan _minimumInterval;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastRequest = DateTime.MinValue;

    /// <summary>API 1 回の待ち時間の上限。</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(90);

    /// <summary>ファイルの取得の待ち時間の上限（CC-CEDICT の配布元は 20KB/秒ほどのこともある）。</summary>
    public static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(20);

    public WikiClient(string userAgent, TimeSpan? minimumInterval = null, HttpMessageHandler? handler = null)
    {
        // gzip で返る応答を自動で展開する（Accept-Encoding は handler が付ける）
        _http = handler is null
            ? new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
            : new HttpClient(handler);
        _http.Timeout = Timeout.InfiniteTimeSpan;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        _minimumInterval = minimumInterval ?? TimeSpan.FromSeconds(1);
    }

    public async Task<IReadOnlyList<WikiPage>> GetPagesAsync(string site, IReadOnlyList<string> titles, CancellationToken cancellationToken)
    {
        var results = new List<WikiPage>();
        foreach (var chunk in titles.Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            var form = new Dictionary<string, string>
            {
                ["action"] = "query",
                ["prop"] = "revisions",
                ["rvprop"] = "content|ids|timestamp",
                ["rvslots"] = "main",
                ["titles"] = string.Join('|', chunk),
                ["redirects"] = "1",
                ["format"] = "json",
                ["formatversion"] = "2",
                ["maxlag"] = "5",
            };
            using var document = await PostAsync(site, form, cancellationToken).ConfigureAwait(false);
            results.AddRange(ReadPages(site, chunk, document.RootElement));
        }

        return results;
    }

    public async Task<IReadOnlyDictionary<string, long>> GetLatestRevisionsAsync(string site, IReadOnlyList<string> titles, CancellationToken cancellationToken)
    {
        var results = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var chunk in titles.Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            var form = new Dictionary<string, string>
            {
                ["action"] = "query",
                ["prop"] = "info",
                ["titles"] = string.Join('|', chunk),
                ["redirects"] = "1",
                ["format"] = "json",
                ["formatversion"] = "2",
                ["maxlag"] = "5",
            };
            using var document = await PostAsync(site, form, cancellationToken).ConfigureAwait(false);
            var root = document.RootElement;
            var map = TitleMap(root);
            if (!root.TryGetProperty("query", out var query) || !query.TryGetProperty("pages", out var pages))
            {
                continue;
            }

            var byTitle = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var page in pages.EnumerateArray())
            {
                var title = page.GetProperty("title").GetString() ?? "";
                var revision = page.TryGetProperty("lastrevid", out var last) ? last.GetInt64() : 0;
                byTitle[title] = page.TryGetProperty("missing", out _) ? 0 : revision;
            }

            foreach (var requested in chunk)
            {
                var final = Resolve(map, requested);
                results[requested] = byTitle.TryGetValue(final, out var revision) ? revision : 0;
            }
        }

        return results;
    }

    public async Task<WikiPage> GetPlainTextAsync(string site, string title, CancellationToken cancellationToken)
    {
        var form = new Dictionary<string, string>
        {
            ["action"] = "query",
            ["prop"] = "extracts|revisions",
            ["explaintext"] = "1",
            ["exsectionformat"] = "wiki",
            ["rvprop"] = "ids|timestamp",
            ["titles"] = title,
            ["redirects"] = "1",
            ["format"] = "json",
            ["formatversion"] = "2",
            ["maxlag"] = "5",
        };
        using var document = await PostAsync(site, form, cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;
        var page = root.GetProperty("query").GetProperty("pages")[0];
        var missing = page.TryGetProperty("missing", out _);
        long revision = 0;
        DateTime? timestamp = null;
        if (page.TryGetProperty("revisions", out var revisions) && revisions.GetArrayLength() > 0)
        {
            revision = revisions[0].GetProperty("revid").GetInt64();
            timestamp = ReadTimestamp(revisions[0]);
        }

        return new WikiPage
        {
            Site = site,
            RequestedTitle = title,
            Title = page.GetProperty("title").GetString() ?? title,
            RevisionId = revision,
            Timestamp = timestamp,
            Content = page.TryGetProperty("extract", out var extract) ? extract.GetString() ?? "" : "",
            Missing = missing,
        };
    }

    public async Task<byte[]> DownloadAsync(Uri url, CancellationToken cancellationToken, IProgress<string>? progress = null)
    {
        await WaitTurnAsync(cancellationToken).ConfigureAwait(false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(DownloadTimeout);
        try
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            var lastReport = DateTime.UtcNow;
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token).ConfigureAwait(false)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (progress is not null && DateTime.UtcNow - lastReport > TimeSpan.FromSeconds(3))
                {
                    lastReport = DateTime.UtcNow;
                    progress.Report(total is > 0
                        ? $"ダウンロード中 {buffer.Length / 1024:N0} / {total.Value / 1024:N0} KB（{100.0 * buffer.Length / total.Value:F0}%）"
                        : $"ダウンロード中 {buffer.Length / 1024:N0} KB");
                }
            }

            return buffer.ToArray();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException($"{url.Host} からの取得が {DownloadTimeout.TotalMinutes:F0} 分で終わりませんでした（配布元が混んでいる可能性があります。時間をおいて再実行してください）。");
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>応答 JSON からページを読む（テストからも使う）。</summary>
    public static List<WikiPage> ReadPages(string site, IEnumerable<string> requested, JsonElement root)
    {
        var map = TitleMap(root);
        var byTitle = new Dictionary<string, WikiPage>(StringComparer.Ordinal);
        if (root.TryGetProperty("query", out var query) && query.TryGetProperty("pages", out var pages))
        {
            foreach (var page in pages.EnumerateArray())
            {
                var title = page.GetProperty("title").GetString() ?? "";
                if (page.TryGetProperty("missing", out _) || page.TryGetProperty("invalid", out _) || !page.TryGetProperty("revisions", out var revisions))
                {
                    byTitle[title] = new WikiPage { Site = site, RequestedTitle = title, Title = title, Missing = true };
                    continue;
                }

                var revision = revisions[0];
                var content = revision.GetProperty("slots").GetProperty("main").GetProperty("content").GetString() ?? "";
                byTitle[title] = new WikiPage
                {
                    Site = site,
                    RequestedTitle = title,
                    Title = title,
                    RevisionId = revision.GetProperty("revid").GetInt64(),
                    Timestamp = ReadTimestamp(revision),
                    Content = content,
                };
            }
        }

        var results = new List<WikiPage>();
        foreach (var title in requested)
        {
            var final = Resolve(map, title);
            if (byTitle.TryGetValue(final, out var page))
            {
                results.Add(new WikiPage
                {
                    Site = site,
                    RequestedTitle = title,
                    Title = page.Title,
                    RevisionId = page.RevisionId,
                    Timestamp = page.Timestamp,
                    Content = page.Content,
                    Missing = page.Missing,
                });
            }
            else
            {
                results.Add(new WikiPage { Site = site, RequestedTitle = title, Title = title, Missing = true });
            }
        }

        return results;
    }

    private static DateTime? ReadTimestamp(JsonElement revision) =>
        revision.TryGetProperty("timestamp", out var value) && DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;

    // 要求したタイトル → 正規化 → 転送 の対応表
    private static Dictionary<string, string> TitleMap(JsonElement root)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!root.TryGetProperty("query", out var query))
        {
            return map;
        }

        foreach (var name in new[] { "normalized", "redirects" })
        {
            if (query.TryGetProperty(name, out var list))
            {
                foreach (var item in list.EnumerateArray())
                {
                    var from = item.GetProperty("from").GetString();
                    var to = item.GetProperty("to").GetString();
                    if (from is not null && to is not null)
                    {
                        map[from] = to;
                    }
                }
            }
        }

        return map;
    }

    private static string Resolve(Dictionary<string, string> map, string title)
    {
        var current = title;
        for (var i = 0; i < 5 && map.TryGetValue(current, out var next); i++)
        {
            current = next;
        }

        return current;
    }

    private async Task<JsonDocument> PostAsync(string site, Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        var url = new Uri("https://" + site + "/w/api.php");
        for (var attempt = 1; ; attempt++)
        {
            await WaitTurnAsync(cancellationToken).ConfigureAwait(false);
            HttpResponseMessage? response = null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);
            try
            {
                using var content = new FormUrlEncodedContent(form);
                response = await _http.PostAsync(url, content, timeout.Token).ConfigureAwait(false);
                if ((response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable) && attempt < 4)
                {
                    var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5 * attempt);
                    await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                response.EnsureSuccessStatusCode();
                var text = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
                if (!text.TrimStart().StartsWith('{'))
                {
                    throw new HttpRequestException(site + " から JSON 以外の応答が返りました: " + Text.TextKeys.Truncate(text, 200));
                }

                var document = JsonDocument.Parse(text);
                if (document.RootElement.TryGetProperty("error", out var error))
                {
                    var code = error.TryGetProperty("code", out var c) ? c.GetString() : "";
                    document.Dispose();
                    if (code == "maxlag" && attempt < 4)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(5 * attempt), cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    throw new HttpRequestException(site + " の API がエラーを返しました: " + code);
                }

                return document;
            }
            catch (HttpRequestException) when (attempt < 3 && !cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(3 * attempt), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // 1 回の要求のタイムアウト。利用者の中止と区別して、再試行のあとはエラーとして知らせる
                if (attempt >= 3)
                {
                    throw new HttpRequestException($"{site} の応答が {RequestTimeout.TotalSeconds:F0} 秒以内に返りませんでした。");
                }

                await Task.Delay(TimeSpan.FromSeconds(3 * attempt), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                response?.Dispose();
                _gate.Release();
            }
        }
    }

    /// <summary>順番を取る（取れたら呼び出し側が必ず _gate.Release する）。前の要求から最低間隔をあける。</summary>
    private async Task WaitTurnAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var elapsed = DateTime.UtcNow - _lastRequest;
            if (elapsed < _minimumInterval)
            {
                await Task.Delay(_minimumInterval - elapsed, cancellationToken).ConfigureAwait(false);
            }

            _lastRequest = DateTime.UtcNow;
        }
        catch
        {
            _gate.Release();
            throw;
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
    }
}
