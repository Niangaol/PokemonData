using PokemonDex.Core.Models;

namespace PokemonDex.Core.Ai;

/// <summary>AI 助手提供者（云端 OpenAI 兼容协议）。</summary>
public interface IAssistantProvider
{
    /// <summary>是否可用（已配置 Key）。不可用返回 false，不抛异常。</summary>
    Task<bool> IsAvailableAsync(CancellationToken ct = default);

    /// <summary>获取可用模型列表（不可达返回空列表）。</summary>
    Task<IReadOnlyList<OllamaModel>> GetModelsAsync(CancellationToken ct = default);

    /// <summary>流式聊天。tools 非空时走原生 function calling，分片经 ChatChunk 的 ToolCall* 字段回传。</summary>
    IAsyncEnumerable<ChatChunk> ChatStreamAsync(
        IReadOnlyList<ChatMessage> messages,
        string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null,
        CancellationToken ct = default);

    /// <summary>非流式聊天。</summary>
    Task<AssistantReply> ChatAsync(
        IReadOnlyList<ChatMessage> messages,
        string? model = null,
        IReadOnlyList<ToolDefinition>? tools = null,
        CancellationToken ct = default);
}
