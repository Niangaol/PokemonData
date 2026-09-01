using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using PokemonDex.Core.Models;

namespace PokemonDex.Core.Ai;

/// <summary>
/// Ollama 助手提供者。默认 baseUrl http://127.0.0.1:11434；
/// GET /api/tags 列模型，POST /api/chat(stream:true) 流式解析 NDJSON（{"message":{"content":"..."}}）。
/// 不可达时不抛（IsAvailableAsync=false / GetModelsAsync 空列表 / ChatAsync 返回失败回复）。
/// </summary>
public class OllamaAssistantProvider : IAssistantProvider
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly Func<string?>? _modelProvider;

    public OllamaAssistantProvider(string? baseUrl = null, HttpClient? http = null, Func<string?>? modelProvider = null)
    {
        _baseUrl = (baseUrl ?? "http://127.0.0.1:11434").TrimEnd('/');
        _http = http ?? new HttpClient();
        _modelProvider = modelProvider;
    }

    public string BaseUrl => _baseUrl;

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync(_baseUrl + "/api/tags", ct);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<OllamaModel>> GetModelsAsync(CancellationToken ct = default)
    {
        var result = new List<OllamaModel>();
        try
        {
            using var resp = await _http.GetAsync(_baseUrl + "/api/tags", ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("models", out var models))
            {
                foreach (var m in models.EnumerateArray())
                {
                    var name = m.TryGetProperty("name", out var np) ? np.GetString() : null;
                    if (string.IsNullOrEmpty(name)) continue;

                    long size = 0;
                    if (m.TryGetProperty("size", out var sp) && sp.ValueKind == JsonValueKind.Number)
                        size = sp.GetInt64();
                    if (size <= 0) continue; // skip malformed entries

                    DateTime? modified = null;
                    if (m.TryGetProperty("modified_at", out var map) &&
                        map.ValueKind == JsonValueKind.String &&
                        DateTime.TryParse(map.GetString(), out var dt))
                    {
                        modified = dt;
                    }

                    result.Add(new OllamaModel { Name = name, Size = size, ModifiedAt = modified });
                }
            }
        }
        catch
        {
            // 离线/不可达 → 空列表
        }

        return result;
    }

    public async IAsyncEnumerable<ChatChunk> ChatStreamAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var resolvedModel = await ResolveModelAsync(model, ct);
        var payload = new
        {
            model = resolvedModel,
            messages = (messages ?? Array.Empty<ChatMessage>())
                .Select(m => new { role = m.Role, content = m.Content })
                .ToArray(),
            stream = true,
            // 工具结果较长，默认 4096 上下文容易在多轮工具对话中溢出（Ollama 会直接 400）
            options = new { num_ctx = 8192 }
        };

        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var req = new HttpRequestMessage(HttpMethod.Post, _baseUrl + "/api/chat") { Content = content };

        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode)
        {
            var body = await resp.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"Ollama 返回 {(int)resp.StatusCode}: {(body.Length > 300 ? body[..300] : body)}");
        }

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (!reader.EndOfStream)
        {
            ct.ThrowIfCancellationRequested();
            var line = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(line)) continue;

            ChatChunk chunk;
            try
            {
                using var doc = JsonDocument.Parse(line);
                chunk = new ChatChunk();
                if (doc.RootElement.TryGetProperty("message", out var msg))
                {
                    if (msg.TryGetProperty("content", out var cp))
                        chunk.Content = cp.GetString() ?? "";

                    // 推理模型的思考过程：reasoning_content（deepseek-r1 等）或 thinking（qwen3 等）
                    if (msg.TryGetProperty("reasoning_content", out var rp) && rp.ValueKind == JsonValueKind.String)
                        chunk.Thinking = rp.GetString() ?? "";
                    else if (msg.TryGetProperty("thinking", out var tp) && tp.ValueKind == JsonValueKind.String)
                        chunk.Thinking = tp.GetString() ?? "";
                }

                if (doc.RootElement.TryGetProperty("done", out var dp))
                    chunk.Done = dp.GetBoolean();
            }
            catch (JsonException)
            {
                continue;
            }

            yield return chunk;
        }
    }

    /// <summary>
    /// 解析实际使用的模型：未指定/为空/不在本地模型列表时（如从云端提供者切换回来），
    /// 自动回退到第一个可用模型，避免 Ollama 因模型名无效报 400。
    /// </summary>
    private async Task<string> ResolveModelAsync(string? model, CancellationToken ct)
    {
        var candidate = model ?? _modelProvider?.Invoke();
        if (string.IsNullOrWhiteSpace(candidate)) candidate = null;
        var models = await GetModelsAsync(ct);
        if (models.Count == 0) return candidate ?? "";
        if (models.Any(m => m.Name == candidate)) return candidate!;
        return models[0].Name;
    }

    public async Task<AssistantReply> ChatAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null, CancellationToken ct = default)
    {
        var sb = new StringBuilder();
        try
        {
            await foreach (var chunk in ChatStreamAsync(messages, model, ct))
                sb.Append(chunk.Content);
            return new AssistantReply
            {
                Content = sb.ToString(),
                Model = model ?? _modelProvider?.Invoke(),
                Success = true
            };
        }
        catch (Exception ex)
        {
            return new AssistantReply
            {
                Content = "",
                Model = model ?? _modelProvider?.Invoke(),
                Success = false,
                Error = ex.Message
            };
        }
    }
}
