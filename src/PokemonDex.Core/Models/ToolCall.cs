namespace PokemonDex.Core.Models;

/// <summary>模型发起的一次工具调用（OpenAI tools 协议）。</summary>
public class ToolCall
{
    /// <summary>调用 id，回填工具结果时必须原样带回（role=tool 的 tool_call_id）。</summary>
    public string Id { get; set; } = "";

    /// <summary>工具名。</summary>
    public string Name { get; set; } = "";

    /// <summary>参数 JSON 字符串（模型可能分片流式吐出，由调用方拼接）。</summary>
    public string Arguments { get; set; } = "{}";
}
