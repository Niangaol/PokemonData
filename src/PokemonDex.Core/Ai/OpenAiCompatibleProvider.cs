using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using PokemonDex.Core.Models;

namespace PokemonDex.Core.Ai;

/// <summary>
/// OpenAI 兼容云端提供者（用于阶跃星辰 Step Plan 等协议相同的服务）。
/// 默认 baseUrl https://api.stepfun.com/step_plan/v1，模型 step-3.7-flash；
/// POST {base}/chat/completions，流式为 SSE（data: {...} / data: [DONE]）。
/// 未配置 API Key 时 IsAvailableAsync=false，不抛异常。
/// </summary>
public class OpenAiCompatibleProvider : IAssistantProvider
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly string? _apiKey;
    private readonly string? _model;

    public OpenAiCompatibleProvider(string? apiKey, string? model = null, string? baseUrl = null, HttpClient? http = null)
    {
        _apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();
        _model = string.IsNullOrWhiteSpace(model) ? "step-3.7-flash" : model.Trim();
        _baseUrl = (string.IsNullOrWhiteSpace(baseUrl)
            ? "https://api.stepfun.com/step_plan/v1"
            : baseUrl.Trim()).TrimEnd('/');
        _http = http ?? new HttpClient();
        if (_http.DefaultRequestHeaders.Authorization == null && _apiKey != null)
            _http.DefaultRequestHeaders.Add("Authorization", $"Bearer {_apiKey}");
    }

    public string BaseUrl => _baseUrl;
    public string? ApiKey => _apiKey;

    /// <summary>
    /// 角色映射：工具结果以 role:"tool" 直发会被严格校验的云端接口拒绝
    /// （要求 tool_call_id，而本实现走内容内嵌 &lt;tool&gt; 标签方案），降级为 user 消息并加前缀。
    /// </summary>
    internal static object[] ToWireMessages(IReadOnlyList<ChatMessage>? messages)
        => (messages ?? Array.Empty<ChatMessage>())
            .Select(m => m.Role == "tool"
                ? new { role = "user", content = "[工具结果]\n" + m.Content }
                : new { role = m.Role, content = m.Content })
            .ToArray();

    public Task<bool> IsAvailableAsync(CancellationToken ct = default)
        => Task.FromResult(_apiKey != null);

    public async Task<IReadOnlyList<OllamaModel>> GetModelsAsync(CancellationToken ct = default)
    {
        var result = new List<OllamaModel>();
        if (_apiKey == null) return result;
        try
        {
            using var resp = await _http.GetAsync(_baseUrl + "/models", ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            {
                foreach (var m in data.EnumerateArray())
                {
                    var id = m.TryGetProperty("id", out var ip) ? ip.GetString() : null;
                    if (!string.IsNullOrEmpty(id))
                        result.Add(new OllamaModel { Name = id });
                }
            }
        }
        catch
        {
            // 拉取失败（网络/鉴权）→ 回退到配置的模型名，保证前端仍可选择
        }
        if (result.Count == 0)
            result.Add(new OllamaModel { Name = _model });
        return result;
    }

    public async IAsyncEnumerable<ChatChunk> ChatStreamAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (_apiKey == null)
        {
            yield return new ChatChunk { Content = "未配置云端 API Key：请到「设置 → AI 助手」填写后保存。", Done = true };
            yield break;
        }

        // 请求的模型在云端不存在时（如前端残留的本地模型名），自动回退默认模型重试一次
        var useModel = string.IsNullOrWhiteSpace(model) ? _model : model!;
        for (var attempt = 0; ; attempt++)
        {
            var payload = new
            {
                model = useModel,
                messages = ToWireMessages(messages),
                stream = true
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, _baseUrl + "/chat/completions")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync(ct);
                var canRetry = (int)resp.StatusCode == 404 && attempt == 0 && _model != null &&
                               !string.Equals(useModel, _model, StringComparison.OrdinalIgnoreCase);
                if (canRetry)
                {
                    useModel = _model;
                    continue;
                }
                yield return new ChatChunk { Content = $"云端接口错误 {(int)resp.StatusCode}: {(body.Length > 200 ? body[..200] : body)}", Done = true };
                yield break;
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (!reader.EndOfStream)
            {
                ct.ThrowIfCancellationRequested();
                var line = await reader.ReadLineAsync(ct);
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (!line.StartsWith("data:")) continue;
                var data = line["data:".Length..].Trim();
                if (data == "[DONE]") { yield return new ChatChunk { Done = true }; yield break; }

                string? content = null, reasoning = null;
                try
                {
                    using var doc = JsonDocument.Parse(data);
                    if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                    {
                        var delta = choices[0].GetProperty("delta");
                        if (delta.TryGetProperty("content", out var cp) && cp.ValueKind == JsonValueKind.String)
                            content = cp.GetString();
                        // 推理类模型（如 step 系列）把思考过程放在 reasoning_content
                        if (delta.TryGetProperty("reasoning_content", out var rp) && rp.ValueKind == JsonValueKind.String)
                            reasoning = rp.GetString();
                    }
                }
                catch (JsonException) { }

                if (!string.IsNullOrEmpty(reasoning) || !string.IsNullOrEmpty(content))
                    yield return new ChatChunk { Content = content ?? "", Thinking = reasoning };
            }
            yield return new ChatChunk { Done = true };
            yield break;
        }
    }

    public async Task<AssistantReply> ChatAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null, CancellationToken ct = default)
    {
        if (_apiKey == null)
            return new AssistantReply { Success = false, Error = "未配置云端 API Key" };
        try
        {
            var payload = new
            {
                model = string.IsNullOrWhiteSpace(model) ? _model : model,
                messages = ToWireMessages(messages),
                stream = false
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, _baseUrl + "/chat/completions")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            using var resp = await _http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                return new AssistantReply { Success = false, Error = $"HTTP {(int)resp.StatusCode}: {(body.Length > 200 ? body[..200] : body)}" };

            using var doc = JsonDocument.Parse(body);
            var text = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
            return new AssistantReply { Success = true, Content = text, Model = model ?? _model };
        }
        catch (Exception ex)
        {
            return new AssistantReply { Success = false, Error = ex.Message };
        }
    }
}
