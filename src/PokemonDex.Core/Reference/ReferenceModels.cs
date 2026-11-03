namespace PokemonDex.Core.Reference;

public sealed class MoveReference
{
    public int No { get; set; }
    public string NameZh { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string NameJa { get; set; } = "";
    public string Type { get; set; } = "";
    public string Category { get; set; } = "";
    public int Power { get; set; }
    public int Accuracy { get; set; }
    public int Pp { get; set; }
    public int? PpMax { get; set; }
    public string PowerText { get; set; } = "—";
    public string AccuracyText { get; set; } = "—";
    public string PpText { get; set; } = "—";
    public int? Generation { get; set; }
    public bool IsZ { get; set; }
    public bool IsDamaging { get; set; }
    public bool HasDetail { get; set; }
    public string? ShortEffect { get; set; }
    public string? Range { get; set; }
    public string? Intro { get; set; }
    public string? AdditionalEffect { get; set; }
    public string? Details { get; set; }
    public string? MoveChanges { get; set; }
    public List<string> EffectFlags { get; set; } = new();
    public List<string> Aliases { get; set; } = new();
    public List<string> SearchText { get; set; } = new();
    public MoveHolders Holders { get; set; } = new();
}

public sealed class MoveHolder
{
    public int No { get; set; }
    public string Name { get; set; } = "";
    public List<string> Types { get; set; } = new();
}

public sealed class MoveHolders
{
    public List<MoveHolder> LevelUp { get; set; } = new();
    public List<MoveHolder> Tm { get; set; } = new();
    public List<MoveHolder> Breeding { get; set; } = new();
    public List<MoveHolder> Tutor { get; set; } = new();
    public int Total => LevelUp.Count + Tm.Count + Breeding.Count + Tutor.Count;
}

public sealed class AbilityReference
{
    public string Id { get; set; } = "";
    public string NameZh { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string NameJa { get; set; } = "";
    public string? Description { get; set; }
    public int CommonCount { get; set; }
    public int HiddenCount { get; set; }
    public int? Generation { get; set; }
    public string? Caption { get; set; }
    public bool HasDetail { get; set; }
    public List<string> BasicInfo { get; set; } = new();
    public string? Introduction { get; set; }
    public string? Effect { get; set; }
    public List<AbilityHolder> Pokemon { get; set; } = new();
    public List<string> SearchText { get; set; } = new();
}

public sealed class AbilityHolder
{
    public int No { get; set; }
    public string Name { get; set; } = "";
    public string Form { get; set; } = "";
    public List<string> Types { get; set; } = new();
    public string? FirstAbility { get; set; }
    public string? SecondAbility { get; set; }
    public string? HiddenAbility { get; set; }
}

public sealed class ItemReference
{
    public string Key { get; set; } = "";
    public string NameZh { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string NameJa { get; set; } = "";
    public string Category { get; set; } = "";
    public List<string> CategoryPath { get; set; } = new();
    public List<string> Descriptions { get; set; } = new();
    public string Description => Descriptions.FirstOrDefault() ?? "";
    public string? Icon { get; set; }
    public string? IconUrl { get; set; }
    public List<string> SearchText { get; set; } = new();
}

public sealed class FacetValue
{
    public string Value { get; set; } = "";
    public int Count { get; set; }
}

public sealed class ReferenceFacets
{
    public List<FacetValue> Types { get; set; } = new();
    public List<FacetValue> Categories { get; set; } = new();
    public List<FacetValue> Generations { get; set; } = new();
    public List<FacetValue> Flags { get; set; } = new();
}

public sealed class ReferencePage<T>
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public bool Available { get; set; }
    public string? Note { get; set; }
    public ReferenceFacets Facets { get; set; } = new();
    public List<T> Items { get; set; } = new();
}

public sealed class MoveQuery
{
    public string? Q { get; set; }
    public string? Type { get; set; }
    public string? Category { get; set; }
    public int? Generation { get; set; }
    public int? PowerMin { get; set; }
    public int? PowerMax { get; set; }
    public bool HasDetail { get; set; }
    public bool DamagingOnly { get; set; }
    public string? Flag { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 60;
    public string Sort { get; set; } = "no";
}

public sealed class AbilityQuery
{
    public string? Q { get; set; }
    public int? Generation { get; set; }
    public bool HasDetail { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 60;
    public string Sort { get; set; } = "id";
}

public sealed class ItemQuery
{
    public string? Q { get; set; }
    public string? Category { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 60;
    public string Sort { get; set; } = "name";
}
