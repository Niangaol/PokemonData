namespace PokemonDex.Core.Models;

/// <summary>招式条目（升级招式 / 机器招式 / 蛋招式）。</summary>
public class MoveEntry
{
    public string Form { get; set; } = "";

    /// <summary>升级招式：习得等级（可为 "进化"、"—" 或 "1,2,3" 等原始文本）。</summary>
    public string? Level { get; set; }

    /// <summary>机器招式：招式学习器编号（如 "招式学习器００１"）。</summary>
    public string? Machine { get; set; }

    public int MoveNo { get; set; }
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public string Category { get; set; } = "";
    public string? Power { get; set; }
    public string? Accuracy { get; set; }
    public string? Pp { get; set; }
    public int PowerValue { get; set; }
    public int AccuracyValue { get; set; }
    public int PpValue { get; set; }
    public int? PpMax { get; set; }
    public bool IsDamaging { get; set; }
    public string? Range { get; set; }
    public string? AdditionalEffect { get; set; }
    public string? Details { get; set; }
    public string? MoveChanges { get; set; }
    public List<string> Flags { get; set; } = new();
    public List<string> Sources { get; set; } = new();
    public List<string> FormKeys { get; set; } = new();
    public bool HasDetail { get; set; }
    public string? RawName { get; set; }

    /// <summary>招式效果描述（特殊效果说明）。</summary>
    public string? Description { get; set; }

    /// <summary>结构化效果标签（来自原始数据的招式判定 flags）。</summary>
    public List<string> EffectTags { get; set; } = new();

    /// <summary>蛋招式：可遗传的亲代宝可梦名。</summary>
    public List<string> Parents { get; set; } = new();
}
