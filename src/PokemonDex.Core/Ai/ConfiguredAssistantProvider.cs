using System.Runtime.CompilerServices;
using PokemonDex.Core.Models;
using PokemonDex.Core.Store;

namespace PokemonDex.Core.Ai;

/// <summary>
/// 按 app_settings 读取云端配置（ai_api_key / ai_model / ai_base_url）并转发给 OpenAI 兼容提供者。
/// 配置变化时重建实例，因此换 Key / 换模型无需重启服务；未配置 Key 时回落到 NullAssistantProvider。
/// </summary>
public class ConfiguredAssistantProvider : IAssistantProvider
{
    private static readonly NullAssistantProvider Fallback = new();

    private readonly IAppSettings _settings;
    private readonly HttpClient _http;
    private readonly object _lock = new();
    private OpenAiCompatibleProvider? _cloud;
    private (string? Key, string? Model, string? BaseUrl)? _sig;

    public ConfiguredAssistantProvider(IAppSettings settings, HttpClient? http = null)
    {
        _settings = settings;
        _http = http ?? new HttpClient();
    }

    private IAssistantProvider Current
    {
        get
        {
            var key = _settings.GetSetting("ai_api_key") ?? Environment.GetEnvironmentVariable("STEPFUN_API_KEY");
            if (string.IsNullOrWhiteSpace(key)) return Fallback;
            var model = _settings.GetSetting("ai_model");
            var baseUrl = _settings.GetSetting("ai_base_url");
            lock (_lock)
            {
                var sig = (key, model, baseUrl);
                if (_cloud == null || _sig != sig)
                {
                    _cloud = new OpenAiCompatibleProvider(key, model, baseUrl, _http);
                    _sig = sig;
                }
                return _cloud;
            }
        }
    }

    public Task<bool> IsAvailableAsync(CancellationToken ct = default) => Current.IsAvailableAsync(ct);

    public Task<IReadOnlyList<OllamaModel>> GetModelsAsync(CancellationToken ct = default) => Current.GetModelsAsync(ct);

    public IAsyncEnumerable<ChatChunk> ChatStreamAsync(IReadOnlyList<ChatMessage> messages, string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null, CancellationToken ct = default)
        => Current.ChatStreamAsync(messages, model, tools, ct);

    public Task<AssistantReply> ChatAsync(IReadOnlyList<ChatMessage> messages, string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null, CancellationToken ct = default)
        => Current.ChatAsync(messages, model, tools, ct);
}
