namespace PokemonDex.Core.Models;

/// <summary>流式聊天的一个片段。</summary>
public class ChatChunk
{
    /// <summary>最终回复内容。</summary>
    public string Content { get; set; } = "";

    /// <summary>思考过程（推理模型的 reasoning_content / thinking 字段）。</summary>
    public string Thinking { get; set; } = "";

    /// <summary>是否已结束。</summary>
    public bool Done { get; set; }

    // ---- 原生工具调用流式分片（OpenAI tools 协议）----

    /// <summary>本次分片属于第几个工具调用（-1 表示不含工具调用分片）。</summary>
    public int ToolCallIndex { get; set; } = -1;

    /// <summary>工具调用 id（通常只在首个分片里出现）。</summary>
    public string? ToolCallId { get; set; }

    /// <summary>工具名（通常只在首个分片里出现）。</summary>
    public string? ToolCallName { get; set; }

    /// <summary>参数 JSON 的增量片段。</summary>
    public string? ToolCallArgumentsDelta { get; set; }

    public bool HasToolCall => ToolCallIndex >= 0;
}
