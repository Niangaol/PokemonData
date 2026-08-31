using System.Runtime.CompilerServices;
using PokemonDex.Core.Models;

namespace PokemonDex.Core.Ai;

/// <summary>占位提供者：Ollama 未配置/未连接时的兜底，返回固定文案。</summary>
public class NullAssistantProvider : IAssistantProvider
{
    private const string OfflineMessage = "Ollama 未连接，请先启动 ollama serve 并拉取模型。";

    public Task<bool> IsAvailableAsync(CancellationToken ct = default)
        => Task.FromResult(false);

    public Task<IReadOnlyList<OllamaModel>> GetModelsAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<OllamaModel>>(Array.Empty<OllamaModel>());

    public async IAsyncEnumerable<ChatChunk> ChatStreamAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await Task.Yield();
        ct.ThrowIfCancellationRequested();
        yield return new ChatChunk { Content = OfflineMessage, Done = true };
    }

    public Task<AssistantReply> ChatAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null, CancellationToken ct = default)
        => Task.FromResult(new AssistantReply
        {
            Content = OfflineMessage,
            Model = model,
            Success = false,
            Error = "Ollama 未连接"
        });
}
