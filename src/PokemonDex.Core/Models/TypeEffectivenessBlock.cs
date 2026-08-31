namespace PokemonDex.Core.Models;

/// <summary>单条属性相克倍率。</summary>
public class TypeEffectiveness
{
    public string Type { get; set; } = "";
    public double Damage { get; set; }
}

/// <summary>某形态的属性相克表（18 属性倍率）。</summary>
public class TypeEffectivenessBlock
{
    public string Form { get; set; } = "";
    public TypeEffectiveness[] Data { get; set; } = Array.Empty<TypeEffectiveness>();
}
