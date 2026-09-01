using PokemonDex.Core.Models;
using PokemonDex.Core.Store;

namespace PokemonDex.Core.Ai;

/// <summary>
/// 按应用设置在多个提供者之间路由：
/// app_settings.ai_provider = "stepfun"（云端 OpenAI 兼容，读 ai_api_key / ai_base_url / ai_model）
///                        = "ollama"（默认，本地）。
/// 这样切换提供者/换 Key 无需重启服务。
/// </summary>
public class RoutingAssistantProvider : IAssistantProvider
{
    private readonly IAppSettings _settings;
    private readonly string? _ollamaBaseUrl;
    private readonly HttpClient _http;
    private readonly Lazy<OllamaAssistantProvider> _ollama;

    public RoutingAssistantProvider(IAppSettings settings, string? ollamaBaseUrl = null, HttpClient? http = null)
    {
        _settings = settings;
        _ollamaBaseUrl = ollamaBaseUrl;
        _http = http ?? new HttpClient();
        _ollama = new Lazy<OllamaAssistantProvider>(() => new OllamaAssistantProvider(_ollamaBaseUrl, _http));
    }

    public static string[] Providers { get; } = { "ollama", "stepfun" };

    private IAssistantProvider Current
    {
        get
        {
            if (_settings.GetSetting("ai_provider") == "stepfun")
            {
                return new OpenAiCompatibleProvider(
                    apiKey: _settings.GetSetting("ai_api_key") ?? Environment.GetEnvironmentVariable("STEPFUN_API_KEY"),
                    model: _settings.GetSetting("ai_model"),
                    baseUrl: _settings.GetSetting("ai_base_url"),
                    http: _http);
            }
            return _ollama.Value;
        }
    }

    public Task<bool> IsAvailableAsync(CancellationToken ct = default) => Current.IsAvailableAsync(ct);
    public Task<IReadOnlyList<OllamaModel>> GetModelsAsync(CancellationToken ct = default) => Current.GetModelsAsync(ct);
    public IAsyncEnumerable<ChatChunk> ChatStreamAsync(IReadOnlyList<ChatMessage> messages, string? model = null, CancellationToken ct = default)
        => Current.ChatStreamAsync(messages, model, ct);
    public Task<AssistantReply> ChatAsync(IReadOnlyList<ChatMessage> messages, string? model = null, CancellationToken ct = default)
        => Current.ChatAsync(messages, model, ct);
}
