namespace PokemonDex.Core.Models;

/// <summary>
/// 图鉴列表行（PokedexRepository 查询结果），字段名与 t1 契约一致，UI 按此消费。
/// </summary>
public class PokedexEntry
{
    public int NationalNo { get; set; }
    public string NameZh { get; set; } = "";
    public string NameJa { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string[] Types { get; set; } = Array.Empty<string>();
    public int Gen { get; set; }
    public int Hp { get; set; }
    public int Attack { get; set; }
    public int Defense { get; set; }
    public int SpAttack { get; set; }
    public int SpDefense { get; set; }
    public int Speed { get; set; }
    public int StatTotal { get; set; }
    public double HeightCm { get; set; }
    public double WeightKg { get; set; }
    public string? Color { get; set; }
    public string? Category { get; set; }
    public string? CatchRate { get; set; }
    public string Image { get; set; } = "";
    public bool IsFavorite { get; set; }
}
