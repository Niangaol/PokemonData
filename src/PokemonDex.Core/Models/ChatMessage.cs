namespace PokemonDex.Core.Models;

/// <summary>对话消息。Role: "user" | "assistant" | "system"。</summary>
public class ChatMessage
{
    public string Role { get; set; } = "user";
    public string Content { get; set; } = "";

    /// <summary>思考过程（推理模型返回，assistant 消息可带）。</summary>
    public string? Thinking { get; set; }

    public ChatMessage() { }

    public ChatMessage(string role, string content)
    {
        Role = role;
        Content = content;
    }

    public static ChatMessage User(string content) => new("user", content);
    public static ChatMessage Assistant(string content) => new("assistant", content);
    public static ChatMessage System(string content) => new("system", content);
}
