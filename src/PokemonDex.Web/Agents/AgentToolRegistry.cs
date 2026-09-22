using System.Text;
using System.Text.Json;
using PokemonDex.Core.Models;

namespace PokemonDex.Web.Agents;

/// <summary>
/// Agent 工具注册表：一处声明「工具定义（给模型的 Schema + 中文说明）」与「实现映射」，
/// 系统提示里的文本兜底目录与请求里的原生 tools 数组都由它生成，避免两处手写漂移。
/// </summary>
public class AgentToolRegistry
{
    private readonly Dictionary<string, Func<JsonElement, string>> _impl;

    public AgentToolRegistry(PokemonToolset tools)
    {
        _impl = new Dictionary<string, Func<JsonElement, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["search_pokemon"] = tools.ToolSearchPokemon,
            ["get_pokemon"] = tools.ToolGetPokemon,
            ["search_move"] = tools.ToolSearchMove,
            ["get_move"] = tools.ToolGetMove,
            ["search_ability"] = tools.ToolSearchAbility,
            ["calc_damage"] = tools.ToolCalcDamage,
            ["calc_coverage"] = tools.ToolCalcCoverage,
            ["speed_tiers"] = tools.ToolSpeedTiers,
            ["type_effect"] = tools.ToolTypeEffect,
            ["get_usage"] = tools.ToolGetUsage,
            ["get_ranking"] = tools.ToolGetRanking,
        };
    }

    /// <summary>执行工具。未知工具与异常都转成可读文本回灌给模型，不抛到上层。</summary>
    public string Execute(string? name, JsonElement args)
    {
        if (string.IsNullOrWhiteSpace(name)) return "缺少工具名";
        if (!_impl.TryGetValue(name.Trim(), out var fn)) return "未知工具 " + name;
        try
        {
            return fn(args);
        }
        catch (Exception ex)
        {
            return "工具错误: " + ex.Message;
        }
    }

    public bool Exists(string? name) => !string.IsNullOrWhiteSpace(name) && _impl.ContainsKey(name.Trim());

    /// <summary>供文本协议兜底使用的紧凑目录（原生 tools 不可用时模型仍能按 &lt;tool&gt; 标签调用）。</summary>
    public string BuildFallbackCatalog()
    {
        var sb = new StringBuilder();
        foreach (var d in Definitions)
        {
            sb.Append("- ").Append(d.Name).Append(' ').Append(d.ParamsHint ?? "{}")
              .Append(" — ").Append(FirstSentence(d.Description)).Append('\n');
        }
        return sb.ToString().TrimEnd();
    }

    private static string FirstSentence(string s)
    {
        var i = s.IndexOf('。');
        return i > 0 ? s[..i] : s;
    }

    public static readonly IReadOnlyList<ToolDefinition> Definitions = new List<ToolDefinition>
    {
        new()
        {
            Name = "search_pokemon",
            Description = "按名字/编号/属性/世代筛选宝可梦，并可按任意种族值排序。用于「谁速度最快」「有哪些水系」「第2世代有哪些」这类筛选与排名问题。",
            ParamsHint = "{\"q\":\"名字或编号(可省)\",\"type\":\"水,飞行(可省,逗号多选)\",\"gen\":1,\"sort\":\"stat_total|hp|attack|defense|sp_attack|sp_defense|speed|name_zh|name_en|national_no\",\"desc\":true,\"limit\":8}",
            ParametersJson = """
            {"type":"object","properties":{
              "q":{"type":"string","description":"名字片段或编号，可省略"},
              "type":{"type":"string","description":"属性筛选，多个用英文逗号分隔，如 水,飞行"},
              "gen":{"type":"integer","description":"世代，1-9，可省略"},
              "sort":{"type":"string","enum":["stat_total","hp","attack","defense","sp_attack","sp_defense","speed","name_zh","name_en","national_no"],"description":"排序字段，数值字段默认降序"},
              "desc":{"type":"boolean","description":"是否降序"},
              "limit":{"type":"integer","description":"返回条数，1-20，默认 8"}
            }}
            """
        },
        new()
        {
            Name = "get_pokemon",
            Description = "取一只宝可梦的全部资料：种族值、特性、受击相克、形态、招式表、进化链、图鉴描述。回答任何关于某只宝可梦具体数值的问题前必须先调用它，不要凭记忆作答。",
            ParamsHint = "{\"no\":25} 或 {\"name\":\"皮卡丘\"}",
            ParametersJson = """
            {"type":"object","properties":{
              "no":{"type":"integer","description":"全国图鉴编号"},
              "name":{"type":"string","description":"中文名/英文名/日文名，或常用俗称"}
            }}
            """
        },
        new()
        {
            Name = "search_move",
            Description = "按名字查招式，返回编号、属性、分类、威力、命中、PP 与效果。用户给俗称、缩写或中英混写时也用它查证。",
            ParamsHint = "{\"q\":\"十万伏特\"}",
            ParametersJson = """
            {"type":"object","properties":{
              "q":{"type":"string","description":"招式名，纯中文或纯英文，一次一个"}
            },"required":["q"]}
            """
        },
        new()
        {
            Name = "get_move",
            Description = "取单个招式的完整资料（含效果标签）。需要精确机制说明而 search_move 的摘要不够时使用。",
            ParamsHint = "{\"no\":85} 或 {\"name\":\"十万伏特\"}",
            ParametersJson = """
            {"type":"object","properties":{
              "no":{"type":"integer","description":"招式编号"},
              "name":{"type":"string","description":"招式名"}
            }}
            """
        },
        new()
        {
            Name = "search_ability",
            Description = "查特性说明，支持中文/日文/英文名与描述关键词。",
            ParamsHint = "{\"q\":\"威吓\"}",
            ParametersJson = """
            {"type":"object","properties":{
              "q":{"type":"string","description":"特性名或描述关键词"}
            },"required":["q"]}
            """
        },
        new()
        {
            Name = "calc_damage",
            Description = "计算一次攻击的伤害区间（16 档随机）与击杀结论，支持天气、场地、道具、特性、性格、能力等级、会心与灼伤。任何伤害数值都必须来自它。",
            ParamsHint = "{\"attackerNo\":6,\"moveNo\":52,\"defenderNo\":9,\"level\":50} 也可用 attackerName/moveName/defenderName",
            ParametersJson = """
            {"type":"object","properties":{
              "attackerNo":{"type":"integer","description":"攻击方编号"},
              "attackerName":{"type":"string","description":"攻击方名字（与 attackerNo 二选一）"},
              "moveNo":{"type":"integer","description":"招式编号"},
              "moveName":{"type":"string","description":"招式名（与 moveNo 二选一）"},
              "defenderNo":{"type":"integer","description":"防守方编号"},
              "defenderName":{"type":"string","description":"防守方名字（与 defenderNo 二选一）"},
              "level":{"type":"integer","description":"等级，默认 50"},
              "defenderLevel":{"type":"integer","description":"防守方等级，默认与 level 相同"},
              "weather":{"type":"string","enum":["sun","rain","sand","hail"],"description":"天气"},
              "terrain":{"type":"string","enum":["electric","grassy","psychic","misty"],"description":"场地"},
              "item":{"type":"string","description":"攻击方道具英文标识，如 choice-band/choice-specs/life-orb/expert-belt"},
              "ability":{"type":"string","description":"攻击方特性英文标识，如 blaze/adaptability/guts/huge-power"},
              "nature":{"type":"string","description":"性格英文标识，如 adamant/modest/jolly/timid"},
              "atkBoost":{"type":"integer","description":"物攻能力等级 -6..6"},
              "spaBoost":{"type":"integer","description":"特攻能力等级 -6..6"},
              "defBoost":{"type":"integer","description":"防守方物防能力等级 -6..6"},
              "spdBoost":{"type":"integer","description":"防守方特防能力等级 -6..6"},
              "crit":{"type":"boolean","description":"是否会心一击"},
              "burned":{"type":"boolean","description":"攻击方是否灼伤"},
              "atkSp":{"type":"object","properties":{"hp":{"type":"integer"},"attack":{"type":"integer"},"defense":{"type":"integer"},"spAttack":{"type":"integer"},"spDefense":{"type":"integer"},"speed":{"type":"integer"}},"description":"攻击方 Stat Points（0..32，总预算66）。Champions 不用努力值"},
              "defSp":{"type":"object","properties":{"hp":{"type":"integer"},"attack":{"type":"integer"},"defense":{"type":"integer"},"spAttack":{"type":"integer"},"spDefense":{"type":"integer"},"speed":{"type":"integer"}},"description":"防守方 Stat Points（0..32）"}
            }}
            """
        },
        new()
        {
            Name = "calc_coverage",
            Description = "对全图鉴逐只计算打击面，给出效果拔群/一击/两击统计、最优目标与完全无效目标。问「这套招式能打谁」「打击面如何」时用它。最多 4 个招式。",
            ParamsHint = "{\"attackerNo\":6,\"moveNos\":[52,76,157,86]} 或 {\"attackerName\":\"喷火龙\",\"moveNames\":[\"喷射火焰\",\"空气斩\"]}",
            ParametersJson = """
            {"type":"object","properties":{
              "attackerNo":{"type":"integer","description":"攻击方编号"},
              "attackerName":{"type":"string","description":"攻击方名字（与 attackerNo 二选一）"},
              "moveNos":{"type":"array","items":{"type":"integer"},"description":"招式编号数组，最多 4 个"},
              "moveNames":{"type":"array","items":{"type":"string"},"description":"招式名数组（与 moveNos 二选一）"},
              "level":{"type":"integer","description":"等级，默认 50"}
            }}
            """
        },
        new()
        {
            Name = "speed_tiers",
            Description = "取某只宝可梦的冠军双打速度线（50级 IV31：+性格满SP / 满SP / 无SP / -性格无SP，以及讲究围巾数值）。问「谁更快」「能不能先手」时必须用它，不要心算。",
            ParamsHint = "{\"no\":25} 或 {\"name\":\"皮卡丘\"}",
            ParametersJson = """
            {"type":"object","properties":{
              "no":{"type":"integer","description":"全国图鉴编号"},
              "name":{"type":"string","description":"宝可梦名"}
            }}
            """
        },
        new()
        {
            Name = "type_effect",
            Description = "查属性相性倍数，例如「电」打「水+飞行」是几倍。",
            ParamsHint = "{\"atkType\":\"电\",\"defTypes\":[\"水\",\"飞行\"]}",
            ParametersJson = """
            {"type":"object","properties":{
              "atkType":{"type":"string","description":"攻击方属性，中文"},
              "defTypes":{"type":"array","items":{"type":"string"},"description":"防守方属性列表，中文"}
            },"required":["atkType","defTypes"]}
            """
        },
        new()
        {
            Name = "get_usage",
            Description = "取某只宝可梦在冠军双打环境里的实际使用数据：招式使用率、携带道具、性格、特性，以及常见队友。凡是问「它一般怎么配」「带什么招/道具」「和谁搭配」都必须用它，不要凭印象回答。",
            ParamsHint = "{\"no\":445} 或 {\"name\":\"烈咬陆鲨\"}",
            ParametersJson = """
            {"type":"object","properties":{
              "no":{"type":"integer","description":"全国图鉴编号"},
              "name":{"type":"string","description":"宝可梦名"},
              "form":{"type":"integer","description":"形态序号，默认 0（原始形态）"}
            }}
            """
        },
        new()
        {
            Name = "get_ranking",
            Description = "取冠军双打使用率排行榜前若干名（含使用率与胜率）。问「现在环境里谁最强/最热门」「T0 有哪些」时用它。",
            ParamsHint = "{\"top\":15}",
            ParametersJson = """
            {"type":"object","properties":{
              "top":{"type":"integer","description":"返回前几名，1-50，默认 15"}
            }}
            """
        },
    };
}
