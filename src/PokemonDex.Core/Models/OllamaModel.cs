namespace PokemonDex.Core.Models;

/// <summary>Ollama 模型信息。</summary>
public class OllamaModel
{
    public string Name { get; set; } = "";
    public long Size { get; set; }
    public DateTime? ModifiedAt { get; set; }
}
