namespace PokemonDex.Core.Models;

/// <summary>非流式聊天回复。</summary>
public class AssistantReply
{
    public string Content { get; set; } = "";
    public string? Model { get; set; }
    public bool Success { get; set; } = true;
    public string? Error { get; set; }
}
