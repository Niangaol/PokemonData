namespace PokemonDex.Core.Models;

/// <summary>某一形态的六项种族值。</summary>
public class StatBlock
{
    public string Form { get; set; } = "";
    public int Hp { get; set; }
    public int Atk { get; set; }
    public int Def { get; set; }
    public int Spa { get; set; }
    public int Spd { get; set; }
    public int Spe { get; set; }

    public int Total => Hp + Atk + Def + Spa + Spd + Spe;
}
