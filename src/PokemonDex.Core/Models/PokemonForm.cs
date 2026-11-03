namespace PokemonDex.Core.Models;

/// <summary>某只宝可梦的单个形态（基础形态/超级进化/地区形态/超极巨化等）。</summary>
public class PokemonForm
{
    public string Name { get; set; } = "";
    public string Key { get; set; } = "";
    public string[] Types { get; set; } = Array.Empty<string>();
    public List<Ability> Abilities { get; set; } = new();
    public int Hp { get; set; }
    public int Attack { get; set; }
    public int Defense { get; set; }
    public int SpAttack { get; set; }
    public int SpDefense { get; set; }
    public int Speed { get; set; }
    public int StatTotal => Hp + Attack + Defense + SpAttack + SpDefense + Speed;
    public string StatsSource { get; set; } = "base";
    public bool IsMega { get; set; }
    public bool IsGmax { get; set; }
    public bool IsRegional { get; set; }
    public bool IsCosmetic { get; set; }
    public bool BattleEligible { get; set; } = true;
    /// <summary>原始身高文本（如 "0.4m"）。</summary>
    public string? Height { get; set; }
    /// <summary>原始体重文本（如 "6.0kg"）。</summary>
    public string? Weight { get; set; }
    public string? Category { get; set; }
    public string? Color { get; set; }
    public string? CatchRate { get; set; }
    public List<string> EggGroups { get; set; } = new();
    /// <summary>性别比展示文本（如 "87.5%♂ / 12.5%♀"）。</summary>
    public string? GenderRatio { get; set; }
    public string? Shape { get; set; }
    public string? Footprint { get; set; }
    public string? Image { get; set; }
}

/// <summary>特性（含隐藏特性标记）。</summary>
public class Ability
{
    public string Name { get; set; } = "";
    public bool IsHidden { get; set; }
}
