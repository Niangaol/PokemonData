namespace PokemonDex.Core.Models;

/// <summary>完整详情（PokedexRepository.GetDetail 返回）。</summary>
public class PokemonDetail
{
    public PokedexEntry Summary { get; set; } = new();
    public List<PokemonForm> Forms { get; set; } = new();
    public List<StatBlock> Stats { get; set; } = new();
    public List<TypeEffectivenessBlock> TypeEffectiveness { get; set; } = new();
    public List<EvolutionStage[]> EvolutionChains { get; set; } = new();
    public List<GenerationDexEntry> PokedexEntries { get; set; } = new();
    public List<MoveEntry> LearnableMoves { get; set; } = new();
    public List<MoveEntry> MachineMoves { get; set; } = new();
    public List<MoveEntry> EggMoves { get; set; } = new();
    public List<HomeImage> HomeImages { get; set; } = new();
    public string Description { get; set; } = "";
    public string Profile { get; set; } = "";
}
