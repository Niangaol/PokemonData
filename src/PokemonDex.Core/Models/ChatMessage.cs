namespace PokemonDex.Core.Models;

/// <summary>对话消息。Role: "user" | "assistant" | "system" | "tool"。</summary>
public class ChatMessage
{
    public string Role { get; set; } = "user";
    public string Content { get; set; } = "";

    /// <summary>思考过程（推理模型返回，assistant 消息可带）。</summary>
    public string? Thinking { get; set; }

    /// <summary>assistant 消息发起的一批工具调用（原生 tools 协议）。</summary>
    public List<ToolCall>? ToolCalls { get; set; }

    /// <summary>role=tool 时对应的调用 id；为空则退化为文本协议的 user 消息。</summary>
    public string? ToolCallId { get; set; }

    /// <summary>role=tool 时的工具名（便于日志与兜底文本）。</summary>
    public string? Name { get; set; }

    public ChatMessage() { }

    public ChatMessage(string role, string content)
    {
        Role = role;
        Content = content;
    }

    public static ChatMessage User(string content) => new("user", content);
    public static ChatMessage Assistant(string content) => new("assistant", content);
    public static ChatMessage System(string content) => new("system", content);

    public static ChatMessage AssistantToolCalls(List<ToolCall> calls) =>
        new("assistant", "") { ToolCalls = calls };

    public static ChatMessage ToolResult(ToolCall call, string content) =>
        new("tool", content) { ToolCallId = call.Id, Name = call.Name };

    /// <summary>文本协议兜底：把工具结果当作用户消息回灌。</summary>
    public static ChatMessage ToolResultAsUser(string name, string content) =>
        new("user", "[工具结果 " + name + "]\n" + content);
}
