using System.Text.Json;

namespace LangStudio.Core.Data;

/// <summary>
/// 設定の読み込み。探索順は 環境変数 LANGSTUDIO_CONNECTION → 実行フォルダーの appsettings.json → 既定値。
/// 接続は Windows 認証なのでパスワードは持たない。AI の API キーは設定ファイルに書かず、環境変数から読む。
/// </summary>
public sealed class AppConfig
{
    public const string EnvironmentVariableName = "LANGSTUDIO_CONNECTION";

    public const string DefaultConnectionString =
        @"Server=localhost\SQLEXPRESS;Database=LangStudioDb;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;Application Name=LangStudio;";

    public const string DefaultUserAgent = "LanguageLearningStudio/1.0 (personal study tool; https://github.com/haroharo0812)";

    public string ConnectionString { get; init; } = DefaultConnectionString;

    /// <summary>Wikimedia へ名乗る User-Agent（連絡先を含める決まり）。</summary>
    public string UserAgent { get; init; } = DefaultUserAgent;

    /// <summary>AI による推測解説（任意）。Provider は none / openai-compatible / anthropic。</summary>
    public string AiProvider { get; init; } = "none";

    public string AiEndpoint { get; init; } = "http://localhost:1234/v1";

    public string AiModel { get; init; } = "google/gemma-4-e4b";

    /// <summary>API キーを読む環境変数の名前（キーそのものは設定ファイルに書かない）。</summary>
    public string AiApiKeyVariable { get; init; } = "ANTHROPIC_API_KEY";

    public int AiMaxTokens { get; init; } = 900;

    public string SourceDescription { get; init; } = "既定値";

    public static AppConfig Load(string? baseDirectory = null)
    {
        var directory = baseDirectory ?? AppContext.BaseDirectory;
        var path = Path.Combine(directory, "appsettings.json");
        var config = File.Exists(path) ? ReadFile(path) : new AppConfig();

        var fromEnvironment = Environment.GetEnvironmentVariable(EnvironmentVariableName);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return Copy(config, fromEnvironment, $"環境変数 {EnvironmentVariableName}");
        }

        return config;
    }

    private static AppConfig ReadFile(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            var root = document.RootElement;
            string Read(string section, string key, string fallback)
            {
                if (root.TryGetProperty(section, out var s) && s.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String)
                {
                    var text = v.GetString();
                    return string.IsNullOrWhiteSpace(text) ? fallback : text!;
                }

                return fallback;
            }

            var defaults = new AppConfig();
            var maxTokens = defaults.AiMaxTokens;
            if (root.TryGetProperty("Ai", out var ai) && ai.TryGetProperty("MaxTokens", out var mt) && mt.TryGetInt32(out var parsed) && parsed > 0)
            {
                maxTokens = parsed;
            }

            return new AppConfig
            {
                ConnectionString = Read("ConnectionStrings", "LangStudio", DefaultConnectionString),
                UserAgent = Read("Web", "UserAgent", DefaultUserAgent),
                AiProvider = Read("Ai", "Provider", defaults.AiProvider),
                AiEndpoint = Read("Ai", "Endpoint", defaults.AiEndpoint),
                AiModel = Read("Ai", "Model", defaults.AiModel),
                AiApiKeyVariable = Read("Ai", "ApiKeyVariable", defaults.AiApiKeyVariable),
                AiMaxTokens = maxTokens,
                SourceDescription = path,
            };
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new AppConfig { SourceDescription = $"既定値（{Path.GetFileName(path)} の読み込みに失敗: {ex.Message}）" };
        }
    }

    private static AppConfig Copy(AppConfig source, string connectionString, string description) => new()
    {
        ConnectionString = connectionString,
        UserAgent = source.UserAgent,
        AiProvider = source.AiProvider,
        AiEndpoint = source.AiEndpoint,
        AiModel = source.AiModel,
        AiApiKeyVariable = source.AiApiKeyVariable,
        AiMaxTokens = source.AiMaxTokens,
        SourceDescription = description,
    };
}
