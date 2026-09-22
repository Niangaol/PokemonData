using System.Runtime.CompilerServices;
using PokemonDex.Core.Models;

namespace PokemonDex.Core.Ai;

/// <summary>未配置云端 Key 时的兜底提供者：固定文案，不抛异常。</summary>
public class NullAssistantProvider : IAssistantProvider
{
    private const string OfflineMessage = "未配置 AI 服务：请到「设置 → AI 助手」填写 API Key 后保存。";

    public Task<bool> IsAvailableAsync(CancellationToken ct = default)
        => Task.FromResult(false);

    public Task<IReadOnlyList<OllamaModel>> GetModelsAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<OllamaModel>>(Array.Empty<OllamaModel>());

    public async IAsyncEnumerable<ChatChunk> ChatStreamAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await Task.Yield();
        ct.ThrowIfCancellationRequested();
        yield return new ChatChunk { Content = OfflineMessage, Done = true };
    }

    public Task<AssistantReply> ChatAsync(
        IReadOnlyList<ChatMessage> messages, string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null, CancellationToken ct = default)
        => Task.FromResult(new AssistantReply
        {
            Content = OfflineMessage,
            Model = model,
            Success = false,
            Error = "未配置 API Key"
        });
}
