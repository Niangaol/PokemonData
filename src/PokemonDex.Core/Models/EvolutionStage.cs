namespace PokemonDex.Core.Models;

/// <summary>进化链中的单个阶段。</summary>
public class EvolutionStage
{
    public string Name { get; set; } = "";
    public string? Stage { get; set; }
    public string? Text { get; set; }
    public string? Image { get; set; }
    public string? From { get; set; }
    public string? FormName { get; set; }
}
