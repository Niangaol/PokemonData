using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using PokemonDex.Core.Models;

namespace PokemonDex.Core.Ai;

/// <summary>
/// OpenAI 兼容云端提供者。默认 baseUrl https://api.stepfun.com/step_plan/v1，模型 step-3.7-flash。
/// POST {base}/chat/completions，流式为 SSE（data: {...} / data: [DONE]）。
///
/// 工具调用走**原生 tools 协议**：请求带 tools/tool_choice，响应读 delta.tool_calls；
/// 服务端不支持 tools 时自动去掉再重试一次（此时由上层的文本协议兜底）。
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
        // 不把 Authorization 写到共享 HttpClient 的 DefaultRequestHeaders——换 Key 后旧头会残留
    }

    private HttpRequestMessage AuthReq(HttpMethod method, string url, HttpContent? content = null)
    {
        var req = new HttpRequestMessage(method, url) { Content = content };
        if (_apiKey != null)
            req.Headers.Add("Authorization", "Bearer " + _apiKey);
        return req;
    }

    public string BaseUrl => _baseUrl;
    public string? ApiKey => _apiKey;

    /// <summary>
    /// 组装 wire 消息：
    /// - role=tool 且有 tool_call_id → 标准 tool 消息（原生协议）
    /// - role=tool 无 id → 降级为 user 消息加前缀（文本协议兜底）
    /// - assistant 带 ToolCalls → 回传 tool_calls，模型才能对上 tool_call_id
    /// </summary>
    internal static object[] ToWireMessages(IReadOnlyList<ChatMessage>? messages)
    {
        var list = new List<object>();
        foreach (var m in messages ?? Array.Empty<ChatMessage>())
        {
            if (m.Role == "tool")
            {
                if (!string.IsNullOrEmpty(m.ToolCallId))
                    list.Add(new { role = "tool", tool_call_id = m.ToolCallId, content = m.Content });
                else
                    list.Add(new { role = "user", content = "[工具结果]\n" + m.Content });
                continue;
            }
            if (m.Role == "assistant" && m.ToolCalls is { Count: > 0 })
            {
                list.Add(new
                {
                    role = "assistant",
                    content = string.IsNullOrEmpty(m.Content) ? null : m.Content,
                    tool_calls = m.ToolCalls.Select(c => new
                    {
                        id = c.Id,
                        type = "function",
                        function = new { name = c.Name, arguments = c.Arguments }
                    }).ToArray()
                });
                continue;
            }
            list.Add(new { role = m.Role, content = m.Content });
        }
        return list.ToArray();
    }

    private object BuildPayload(string model, IReadOnlyList<ChatMessage> messages,
        IReadOnlyList<ToolDefinition>? tools, bool stream)
    {
        if (tools is { Count: > 0 })
        {
            return new
            {
                model,
                messages = ToWireMessages(messages),
                stream,
                tools = tools.Select(t => new
                {
                    type = "function",
                    function = new
                    {
                        name = t.Name,
                        description = t.Description,
                        parameters = JsonDocument.Parse(t.ParametersJson).RootElement
                    }
                }).ToArray(),
                tool_choice = "auto"
            };
        }
        return new { model, messages = ToWireMessages(messages), stream };
    }

    public Task<bool> IsAvailableAsync(CancellationToken ct = default)
        => Task.FromResult(_apiKey != null);

    public async Task<IReadOnlyList<OllamaModel>> GetModelsAsync(CancellationToken ct = default)
    {
        var result = new List<OllamaModel>();
        if (_apiKey == null) return result;
        try
        {
            using var req = AuthReq(HttpMethod.Get, _baseUrl + "/models");
            using var resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                foreach (var m in data.EnumerateArray())
                {
                    var id = m.TryGetProperty("id", out var ip) ? ip.GetString() : null;
                    if (!string.IsNullOrEmpty(id))
                        result.Add(new OllamaModel { Name = id });
                }
        }
        catch
        {
            // 拉取失败（网络/鉴权）→ 回退配置的模型名，保证前端仍可选择
        }
        if (result.Count == 0 && _model != null)
            result.Add(new OllamaModel { Name = _model });
        return result;
    }

    public async IAsyncEnumerable<ChatChunk> ChatStreamAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (_apiKey == null)
        {
            yield return new ChatChunk { Content = "未配置云端 API Key：请到「设置 → AI 助手」填写后保存。", Done = true };
            yield break;
        }

        var useModel = string.IsNullOrWhiteSpace(model) ? (_model ?? "step-3.7-flash") : model!;
        var useTools = tools is { Count: > 0 } ? tools : null;
        var modelFellBack = false;

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var payload = BuildPayload(useModel, messages, useTools, stream: true);
            using var req = AuthReq(HttpMethod.Post, _baseUrl + "/chat/completions",
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

            if (!resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync(ct);
                // 1) 服务端不认 tools → 去掉重试（上层文本协议兜底）
                if (useTools != null)
                {
                    useTools = null;
                    continue;
                }
                // 2) 请求的模型在云端不存在（如前端残留的旧模型名）→ 回落默认模型重试一次
                if (!modelFellBack && _model != null && !string.Equals(useModel, _model, StringComparison.OrdinalIgnoreCase))
                {
                    modelFellBack = true;
                    useModel = _model;
                    continue;
                }
                yield return new ChatChunk { Content = "云端接口错误 " + (int)resp.StatusCode + ": " + (body.Length > 200 ? body[..200] : body), Done = true };
                yield break;
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (!reader.EndOfStream)
            {
                ct.ThrowIfCancellationRequested();
                var line = await reader.ReadLineAsync(ct);
                if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:")) continue;
                var data = line["data:".Length..].Trim();
                if (data == "[DONE]") { yield return new ChatChunk { Done = true }; yield break; }

                string? content = null, reasoning = null;
                List<ChatChunk> toolDeltas = new();
                try
                {
                    using var doc = JsonDocument.Parse(data);
                    if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                    {
                        var delta = choices[0].GetProperty("delta");
                        if (delta.TryGetProperty("content", out var cp) && cp.ValueKind == JsonValueKind.String)
                            content = cp.GetString();
                        // 推理类模型把思考过程放在 reasoning_content（部分实现叫 reasoning）
                        if (delta.TryGetProperty("reasoning_content", out var rp) && rp.ValueKind == JsonValueKind.String)
                            reasoning = rp.GetString();
                        else if (delta.TryGetProperty("reasoning", out var rp2) && rp2.ValueKind == JsonValueKind.String)
                            reasoning = rp2.GetString();

                        if (delta.TryGetProperty("tool_calls", out var tcs) && tcs.ValueKind == JsonValueKind.Array)
                            foreach (var tc in tcs.EnumerateArray())
                            {
                                var idx = tc.TryGetProperty("index", out var ix) && ix.TryGetInt32(out var i) ? i : 0;
                                string? id = null, fnName = null, fnArgs = null;
                                if (tc.TryGetProperty("id", out var idv) && idv.ValueKind == JsonValueKind.String) id = idv.GetString();
                                if (tc.TryGetProperty("function", out var fn))
                                {
                                    if (fn.TryGetProperty("name", out var nv) && nv.ValueKind == JsonValueKind.String) fnName = nv.GetString();
                                    if (fn.TryGetProperty("arguments", out var av) && av.ValueKind == JsonValueKind.String) fnArgs = av.GetString();
                                }
                                toolDeltas.Add(new ChatChunk
                                {
                                    ToolCallIndex = idx,
                                    ToolCallId = id,
                                    ToolCallName = fnName,
                                    ToolCallArgumentsDelta = fnArgs
                                });
                            }
                    }
                }
                catch (JsonException) { }

                if (!string.IsNullOrEmpty(reasoning) || !string.IsNullOrEmpty(content))
                    yield return new ChatChunk { Content = content ?? "", Thinking = reasoning ?? "" };
                foreach (var d in toolDeltas) yield return d;
            }
            yield return new ChatChunk { Done = true };
            yield break;
        }
    }

    public async Task<AssistantReply> ChatAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null, CancellationToken ct = default)
    {
        if (_apiKey == null)
            return new AssistantReply { Success = false, Error = "未配置云端 API Key" };
        try
        {
            var payload = BuildPayload(string.IsNullOrWhiteSpace(model) ? (_model ?? "step-3.7-flash") : model!, messages, tools, stream: false);
            using var req = AuthReq(HttpMethod.Post, _baseUrl + "/chat/completions",
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
            using var resp = await _http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                return new AssistantReply { Success = false, Error = "HTTP " + (int)resp.StatusCode + ": " + (body.Length > 200 ? body[..200] : body) };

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
