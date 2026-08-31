namespace PokemonDex.Core.Models;

/// <summary>某一世代的图鉴描述。</summary>
public class GenerationDexEntry
{
    public string Generation { get; set; } = "";
    public string[] VersionText { get; set; } = Array.Empty<string>();
}
