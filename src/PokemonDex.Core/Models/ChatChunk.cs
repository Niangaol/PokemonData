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
}
