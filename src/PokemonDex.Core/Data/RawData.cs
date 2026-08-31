using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PokemonDex.Core.Data;

// =====================================================================
// 原始 JSON 数据 DTO（与数据集字段一一对应，内部使用）
// =====================================================================

internal sealed class RawPokemon
{
    [JsonPropertyName("name_zh")] public string NameZh { get; set; } = "";
    [JsonPropertyName("name_ja")] public string NameJa { get; set; } = "";
    [JsonPropertyName("name_en")] public string NameEn { get; set; } = "";
    [JsonPropertyName("pokedex_id")] public string PokedexId { get; set; } = "";
    public string? Description { get; set; }
    public string? Profile { get; set; }
    public string? Prototype { get; set; }
    public string? Detail { get; set; }
    public List<RawForm> Forms { get; set; } = new();
    public List<RawStatsGroup> Stats { get; set; } = new();
    [JsonPropertyName("type_effectiveness")] public List<RawTypeEffectivenessGroup> TypeEffectiveness { get; set; } = new();
    [JsonPropertyName("pokedex_entries")] public List<RawPokedexEntryGroup> PokedexEntries { get; set; } = new();
    [JsonPropertyName("evolution_chains")] public List<List<RawEvolutionStage>> EvolutionChains { get; set; } = new();
    [JsonPropertyName("mega_evolution")] public List<RawFormEvolution> MegaEvolution { get; set; } = new();
    [JsonPropertyName("gigantamax_evolution")] public List<RawFormEvolution> GigantamaxEvolution { get; set; } = new();
    [JsonPropertyName("learnable_moves")] public List<RawMoveGroup> LearnableMoves { get; set; } = new();
    [JsonPropertyName("machine_moves")] public List<RawMoveGroup> MachineMoves { get; set; } = new();
    [JsonPropertyName("egg_moves")] public List<RawEggMoveGroup> EggMoves { get; set; } = new();
    [JsonPropertyName("home_images")] public List<RawHomeImage> HomeImages { get; set; } = new();
}

internal sealed class RawForm
{
    public string Name { get; set; } = "";
    public List<string> Types { get; set; } = new();
    public string? Category { get; set; }
    public List<RawAbility> Abilities { get; set; } = new();
    public string? Height { get; set; }
    public string? Weight { get; set; }
    public string? Color { get; set; }
    [JsonPropertyName("catch_rate")] public string? CatchRate { get; set; }
    [JsonPropertyName("egg_groups")] public List<string> EggGroups { get; set; } = new();
    [JsonPropertyName("gender_ratio")] public RawGenderRatio? GenderRatio { get; set; }
    public string? Shape { get; set; }
    public string? Footprint { get; set; }
    public string? Image { get; set; }
}

internal sealed class RawAbility
{
    public string Name { get; set; } = "";
    [JsonPropertyName("is_hidden")] public bool IsHidden { get; set; }
}

internal sealed class RawGenderRatio
{
    // 真实数据集为小数（如 87.5 / 12.5）
    public double? Male { get; set; }
    public double? Female { get; set; }
}

internal sealed class RawStatsGroup
{
    public string Form { get; set; } = "";
    public RawStatData Data { get; set; } = new();
}

internal sealed class RawStatData
{
    public string? Hp { get; set; }
    public string? Attack { get; set; }
    public string? Defense { get; set; }
    [JsonPropertyName("sp_attack")] public string? SpAttack { get; set; }
    [JsonPropertyName("sp_defense")] public string? SpDefense { get; set; }
    public string? Speed { get; set; }
}

internal sealed class RawTypeEffectivenessGroup
{
    public string Form { get; set; } = "";
    public List<string> Types { get; set; } = new();
    public List<RawTypeEffect> Data { get; set; } = new();
}

internal sealed class RawTypeEffect
{
    public string Type { get; set; } = "";
    public string? Damage { get; set; }
}

internal sealed class RawPokedexEntryGroup
{
    public string Name { get; set; } = "";
    public List<RawVersion> Versions { get; set; } = new();
}

internal sealed class RawVersion
{
    public string Name { get; set; } = "";
    public string? Group { get; set; }
    public string? Text { get; set; }
}

internal sealed class RawEvolutionStage
{
    public string Name { get; set; } = "";
    public string? Stage { get; set; }
    public string? Text { get; set; }
    public string? Image { get; set; }
    [JsonPropertyName("back_text")] public string? BackText { get; set; }
    public string? From { get; set; }
    [JsonPropertyName("form_name")] public string? FormName { get; set; }
}

internal sealed class RawFormEvolution
{
    public string Name { get; set; } = "";
    [JsonPropertyName("form_name")] public string? FormName { get; set; }
    public string? Image { get; set; }
}

internal sealed class RawMoveGroup
{
    public string Form { get; set; } = "";
    public List<RawMove> Data { get; set; } = new();
}

internal sealed class RawMove
{
    public string? Level { get; set; }
    public string? Machine { get; set; }
    public string Name { get; set; } = "";
    public string? Type { get; set; }
    public string? Category { get; set; }
    public string? Power { get; set; }
    public string? Accuracy { get; set; }
    public string? Pp { get; set; }
}

internal sealed class RawEggMoveGroup
{
    public string Form { get; set; } = "";
    public List<RawEggMove> Data { get; set; } = new();
}

internal sealed class RawEggMove
{
    public List<RawParent> Parents { get; set; } = new();
    public string Name { get; set; } = "";
    public string? Type { get; set; }
    public string? Category { get; set; }
    public string? Power { get; set; }
    public string? Accuracy { get; set; }
    public string? Pp { get; set; }
}

internal sealed class RawParent
{
    public string? Id { get; set; }
    public string? Name { get; set; }
}

internal sealed class RawHomeImage
{
    public string Name { get; set; } = "";
    public string? Image { get; set; }
    public string? Shiny { get; set; }
}

internal sealed class RawNationalEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Types { get; set; } = new();
    public int Gen { get; set; }
}

internal sealed class RawSimpleEntry
{
    public string Index { get; set; } = "";
    [JsonPropertyName("name_zh")] public string NameZh { get; set; } = "";
    [JsonPropertyName("name_jp")] public string NameJp { get; set; } = "";
    [JsonPropertyName("name_en")] public string NameEn { get; set; } = "";
}

internal sealed class RawAbilityEntry
{
    public string Id { get; set; } = "";
    [JsonPropertyName("name_zh")] public string NameZh { get; set; } = "";
    [JsonPropertyName("name_ja")] public string NameJa { get; set; } = "";
    [JsonPropertyName("name_en")] public string NameEn { get; set; } = "";
    public string? Description { get; set; }
    [JsonPropertyName("common_count")] public int CommonCount { get; set; }
    [JsonPropertyName("hidden_count")] public int HiddenCount { get; set; }
    public int? Generation { get; set; }
    public string? Caption { get; set; }
}

internal sealed class RawMoveEntry
{
    public string Id { get; set; } = "";
    [JsonPropertyName("name_zh")] public string NameZh { get; set; } = "";
    [JsonPropertyName("name_jp")] public string NameJp { get; set; } = "";
    [JsonPropertyName("name_en")] public string NameEn { get; set; } = "";
    public string? Type { get; set; }
    public string? Category { get; set; }
    public string? Power { get; set; }
    public string? Accuracy { get; set; }
    public string? Pp { get; set; }
    public string? Description { get; set; }
    public int? Generation { get; set; }
    [JsonPropertyName("is_z")] public string? IsZ { get; set; }
}

internal sealed class RawItemNode
{
    public string? Type { get; set; }
    public string? Name { get; set; }
    [JsonPropertyName("name_zh")] public string? NameZh { get; set; }
    [JsonPropertyName("name_ja")] public string? NameJa { get; set; }
    [JsonPropertyName("name_en")] public string? NameEn { get; set; }
    public JsonNode? Description { get; set; }
    public JsonNode? Icon { get; set; }
    public List<RawItemNode> Children { get; set; } = new();
}
