using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Anthropic;
using Anthropic.Core;
using Anthropic.Exceptions;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;
using LangStudio.Core.Data;
using LangStudio.Core.Explanation;
using LangStudio.Core.Models;

namespace LangStudio.Core.Ai;

/// <summary>
/// 任意機能: 生成 AI に「この和訳になった過程と表現の背景」を推測で書かせる。
/// 規則と辞書による解説（PairExplanation）を根拠として渡し、推測は推測と明記させる。
///   none              … 使わない（既定）
///   openai-compatible … LM Studio などのローカル（http://localhost:1234/v1、外部に文を送らない）
///   anthropic         … Claude（公式 C# SDK。鍵は環境変数 ANTHROPIC_API_KEY から SDK が読む。アプリには保存しない）
/// </summary>
public sealed class AiExplainer
{
    public const string DefaultAnthropicModel = "claude-opus-5-5";

    private readonly AppConfig _config;
    private readonly HttpClient _http;

    public AiExplainer(AppConfig config, HttpMessageHandler? handler = null)
    {
        _config = config;

        // ローカル LLM は 1 回に数分かかることがある
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromMinutes(30);
    }

    public bool Enabled => _config.AiProvider is "openai-compatible" or "anthropic";

    public string Describe() => _config.AiProvider switch
    {
        "openai-compatible" => $"ローカル LLM（{_config.AiEndpoint}、モデル {_config.AiModel}）",
        "anthropic" => $"Claude（{AnthropicModel}、資格情報は環境変数 {_config.AiApiKeyVariable}）",
        _ => "使わない（appsettings.json の Ai:Provider で設定）",
    };

    private string AnthropicModel => _config.AiModel.StartsWith("claude-", StringComparison.Ordinal) ? _config.AiModel : DefaultAnthropicModel;

    public async Task<string> ExplainAsync(PairExplanation explanation, CancellationToken cancellationToken)
    {
        var (system, user) = BuildPrompt(explanation);
        return _config.AiProvider switch
        {
            "openai-compatible" => await CallOpenAiCompatibleAsync(system, user, cancellationToken).ConfigureAwait(false),
            "anthropic" => await CallAnthropicAsync(system, user, cancellationToken).ConfigureAwait(false),
            _ => throw new InvalidOperationException("AI による推測解説は無効です（appsettings.json の Ai:Provider を設定してください）。"),
        };
    }

    /// <summary>プロンプト（テストで中身を確かめられるように公開）。</summary>
    public static (string System, string User) BuildPrompt(PairExplanation e)
    {
        var system = """
            あなたは外国語教育と歴史言語学に詳しい日本語の解説者です。
            与えられた「原文」「和訳」と、辞書・規則による解析結果（根拠）をもとに、学習者向けに次の 2 点を日本語で解説してください。
            1. 訳出の過程: 原文のどの部分が、どういう考え方で和訳のどの表現になったか（語順の入れ替え・省略・言い換え・文法の訳し方）。
            2. 表現の背景: その表現（語・文法）がどういう歴史的な過程でできたか、文化的な背景は何か。
            守ること:
            - 根拠に書かれていることと、あなたの推測をはっきり分け、推測には「〜と考えられる」「〜の可能性がある」と書く。
            - 根拠に無い年代・人名・出典を作らない。分からないことは分からないと書く。
            - 見出し付きで、全体で 600 字程度にまとめる。
            """;

        var builder = new StringBuilder();
        builder.Append("言語: ").AppendLine(e.Lang.NameJa());
        builder.Append("原文: ").AppendLine(e.Source);
        builder.Append("和訳: ").AppendLine(e.Japanese);
        builder.AppendLine();
        builder.AppendLine("■ 根拠（辞書・規則による解析）");
        foreach (var section in e.Sections)
        {
            builder.Append("【").Append(section.Title).AppendLine("】");
            foreach (var block in section.Blocks)
            {
                builder.Append("- ").AppendLine(block.Heading);
                foreach (var line in block.Lines.Where(l => l.Certainty != Certainty.Web))
                {
                    builder.Append("  ・[").Append(line.Certainty.Label()).Append("] ").Append(line.Label).Append(": ")
                        .AppendLine(Text.TextKeys.Truncate(line.Text, 300));
                }
            }
        }

        return (system, builder.ToString());
    }

    private async Task<string> CallOpenAiCompatibleAsync(string system, string user, CancellationToken cancellationToken)
    {
        var url = _config.AiEndpoint.TrimEnd('/') + "/chat/completions";
        var body = new JsonObject
        {
            ["model"] = _config.AiModel,
            ["max_tokens"] = _config.AiMaxTokens,
            ["temperature"] = 0.3,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = system },
                new JsonObject { ["role"] = "user", ["content"] = user },
            },
        };
        using var response = await _http.PostAsJsonAsync(new Uri(url), body, cancellationToken).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"ローカル LLM がエラーを返しました（{(int)response.StatusCode}）: {Text.TextKeys.Truncate(text, 300)}");
        }

        var node = JsonNode.Parse(text);
        var message = node?["choices"]?[0]?["message"];
        var content = message?["content"]?.GetValue<string>() ?? "";
        var finish = node?["choices"]?[0]?["finish_reason"]?.GetValue<string>();

        // 推論型のモデル（gemma 4 など）は考える部分（reasoning_content）にも出力の枠を使うので、枠が足りないと本文が空になる
        if (content.Trim().Length == 0 && message?["reasoning_content"] is not null)
        {
            return "（モデルが考えている途中で出力上限に達し、本文が出ませんでした。appsettings.json の Ai:MaxTokens を増やしてください。）";
        }

        return finish == "length" ? content + "\n（出力上限で打ち切られました）" : content;
    }

    private async Task<string> CallAnthropicAsync(string system, string user, CancellationToken cancellationToken)
    {
        // 拒否されたときはサーバー側で別モデルに切り替える（server-side fallback、"default" は拒否の種類で自動選択）
        var parameters = new MessageCreateParams
        {
            Model = AnthropicModel,
            MaxTokens = Math.Max(_config.AiMaxTokens, 4000),
            System = system,
            Messages = [new BetaMessageParam { Role = Role.User, Content = user }],
            OutputConfig = new BetaOutputConfig { Effort = Effort.Medium },
            Betas = new List<ApiEnum<string, AnthropicBeta>> { AnthropicBeta.ServerSideFallback2026_07_01 },
            Fallbacks = new Default(),
        };

        var client = new AnthropicClient();
        var text = new StringBuilder();
        string? stopReason = null;
        string? fallback = null;
        try
        {
            await foreach (var ev in client.Beta.Messages.CreateStreaming(parameters, cancellationToken).ConfigureAwait(false))
            {
                if (ev.TryPickContentBlockStart(out var start) && start.ContentBlock.TryPickBetaFallback(out var fb))
                {
                    fallback = $"{fb.From.Model} が回答を控えたため {fb.To.Model} が続けた";
                }
                else if (ev.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickText(out var t))
                {
                    text.Append(t.Text);
                }
                else if (ev.TryPickDelta(out var messageDelta) && messageDelta.Delta.StopReason is { } reason)
                {
                    stopReason = reason.Raw();
                }
            }
        }
        catch (AnthropicApiException ex)
        {
            throw new HttpRequestException("Claude の呼び出しに失敗しました: " + ex.Message, ex);
        }

        var result = text.ToString();
        if (stopReason == "refusal")
        {
            result += "\n（モデルが回答を控えました）";
        }
        else if (stopReason == "max_tokens")
        {
            result += "\n（出力上限で打ち切られました）";
        }

        return fallback is null ? result : result + "\n（" + fallback + "）";
    }
}
