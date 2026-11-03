namespace PokemonDex.Web.Combat;

public sealed record CombatOption(string Key, string Label, string Description);

public static class ModifierRegistry
{
    public const string EngineVersion = "3";

    public static readonly IReadOnlyList<CombatOption> Abilities = new[]
    {
        new CombatOption("", "无特性", ""),
        new CombatOption("adaptability", "适应力", "本系加成由 ×1.5 提升为 ×2。"),
        new CombatOption("blaze", "猛火", "HP≤1/3 时火属性招式威力 ×1.5。"),
        new CombatOption("overgrow", "茂盛", "HP≤1/3 时草属性招式威力 ×1.5。"),
        new CombatOption("torrent", "激流", "HP≤1/3 时水属性招式威力 ×1.5。"),
        new CombatOption("swarm", "虫之预感", "HP≤1/3 时虫属性招式威力 ×1.5。"),
        new CombatOption("guts", "毅力", "异常状态时物理攻击 ×1.5，并抵消灼伤减攻。"),
        new CombatOption("solar-power", "太阳之力", "晴天时特攻 ×1.5。"),
        new CombatOption("huge-power", "大力士", "物理攻击能力值 ×2。"),
        new CombatOption("pure-power", "瑜伽之力", "物理攻击能力值 ×2。"),
        new CombatOption("tinted-lens", "有色眼镜", "效果不好时伤害 ×2。"),
        new CombatOption("technician", "技术高手", "威力≤60 的招式伤害 ×1.5。"),
        new CombatOption("iron-fist", "铁拳", "拳类招式伤害 ×1.2。"),
        new CombatOption("strong-jaw", "强壮之颚", "咬类招式伤害 ×1.5。"),
        new CombatOption("tough-claws", "硬爪", "接触类招式伤害 ×1.3。"),
        new CombatOption("sharpness", "锋锐", "切割类招式伤害 ×1.5。"),
        new CombatOption("mega-launcher", "超级发射器", "波动类招式伤害 ×1.5。"),
        new CombatOption("punk-rock", "朋克摇滚", "声音类招式伤害 ×1.3。"),
        new CombatOption("steelworker", "钢能力者", "钢属性招式伤害 ×1.5。"),
        new CombatOption("dragon-s-maw", "龙颚", "龙属性招式伤害 ×1.5。"),
        new CombatOption("transistor", "电晶体", "电属性招式伤害 ×1.5。"),
        new CombatOption("water-bubble", "水泡", "水属性招式伤害 ×2，并减半火伤。"),
        new CombatOption("sand-force", "沙之力", "沙暴中岩/地/钢招式伤害 ×1.3。"),
        new CombatOption("levitate", "飘浮", "免疫地面招式。"),
        new CombatOption("flash-fire", "引火", "免疫并吸收火属性招式。"),
        new CombatOption("water-absorb", "储水", "免疫并吸收水属性招式。"),
        new CombatOption("storm-drain", "引水", "免疫并吸收水属性招式。"),
        new CombatOption("volt-absorb", "蓄电", "免疫并吸收电属性招式。"),
        new CombatOption("lightning-rod", "避雷针", "免疫并吸收电属性招式。"),
        new CombatOption("sap-sipper", "食草", "免疫并吸收草属性招式。"),
        new CombatOption("dry-skin", "干燥皮肤", "免疫水属性；受到火属性伤害 ×1.25。"),
        new CombatOption("thick-fat", "厚脂肪", "受到火/冰属性伤害 ×0.5。"),
        new CombatOption("heatproof", "耐热", "受到火属性伤害 ×0.5。"),
        new CombatOption("fluffy", "毛茸茸", "接触伤害 ×0.5，火属性伤害 ×2。"),
        new CombatOption("ice-scales", "冰鳞粉", "受到特殊伤害 ×0.5。"),
        new CombatOption("filter", "过滤", "效果绝佳伤害 ×0.75。"),
        new CombatOption("solid-rock", "坚硬岩石", "效果绝佳伤害 ×0.75。"),
        new CombatOption("multiscale", "多重鳞片", "满 HP 时受到伤害 ×0.5。"),
        new CombatOption("shadow-shield", "幻影防守", "满 HP 时受到伤害 ×0.5。"),
        new CombatOption("wonder-guard", "神奇守护", "仅效果绝佳招式可造成伤害。"),
        new CombatOption("bulletproof", "防弹", "免疫子弹/炸弹类招式。"),
        new CombatOption("soundproof", "隔音", "免疫声音类招式。"),
        new CombatOption("skill-link", "连续攻击", "连续招式固定命中最大次数。")
    };

    public static readonly IReadOnlyList<CombatOption> Items = new[]
    {
        new CombatOption("", "无道具", ""),
        new CombatOption("choice-band", "讲究头带", "物理攻击 ×1.5，只能使用一个招式。"),
        new CombatOption("choice-specs", "讲究眼镜", "特殊攻击 ×1.5，只能使用一个招式。"),
        new CombatOption("choice-scarf", "讲究围巾", "速度 ×1.5，只能使用一个招式。"),
        new CombatOption("life-orb", "生命宝珠", "伤害 ×1.3，每次攻击损失最大 HP 的 10%。"),
        new CombatOption("expert-belt", "达人带", "效果绝佳时伤害 ×1.2。"),
        new CombatOption("muscle-band", "力量头带", "物理伤害 ×1.1。"),
        new CombatOption("wise-glasses", "博学眼镜", "特殊伤害 ×1.1。"),
        new CombatOption("assault-vest", "突击背心", "特防 ×1.5。"),
        new CombatOption("eviolite", "进化奇石", "防御与特防 ×1.5。"),
        new CombatOption("sitrus-berry", "文柚果", "HP 低于一半时回复最大 HP 的 1/4。"),
        new CombatOption("focus-sash", "气势披带", "满 HP 时受到致命伤害可保留 1 HP。"),
        new CombatOption("loaded-dice", "机变骰子", "连续招式至少命中 4 次。")
    };

    public static readonly IReadOnlyList<CombatOption> Natures = StatMath.Natures
        .Where(n => n.Key is not ("hardy" or "docile" or "serious" or "bashful" or "quirky"))
        .Select(n => new CombatOption(n.Key,
            $"{NatureLabel(n.Key)} {StatLabel(n.Up)}↑ {StatLabel(n.Down)}↓",
            $"提升{StatLabel(n.Up)}，降低{StatLabel(n.Down)}。"))
        .ToList();

    public static readonly IReadOnlyList<CombatOption> Weathers = new[]
    {
        new CombatOption("", "无天气", ""),
        new CombatOption("sun", "晴天", "火属性伤害 ×1.5，水属性伤害 ×0.5。"),
        new CombatOption("rain", "雨天", "水属性伤害 ×1.5，火属性伤害 ×0.5。"),
        new CombatOption("sand", "沙暴", "不改变直接伤害；部分特性与防守能力受影响。"),
        new CombatOption("snow", "雪天", "不提升冰属性直接伤害；部分防守能力受影响。")
    };

    public static readonly IReadOnlyList<CombatOption> Terrains = new[]
    {
        new CombatOption("", "无场地", ""),
        new CombatOption("electric", "电气场地", "电属性伤害 ×1.3。"),
        new CombatOption("grassy", "青草场地", "草属性伤害 ×1.3。"),
        new CombatOption("psychic", "精神场地", "超能力伤害 ×1.3。"),
        new CombatOption("misty", "薄雾场地", "龙属性伤害 ×0.5。")
    };

    public static bool KnownAbility(string? key)
        => string.IsNullOrWhiteSpace(key) || Abilities.Any(a => a.Key == key);

    public static bool KnownItem(string? key)
        => string.IsNullOrWhiteSpace(key) || Items.Any(i => i.Key == key);

    private static string StatLabel(string key) => key switch
    {
        "atk" => "攻击", "def" => "防御", "spa" => "特攻", "spd" => "特防", "spe" => "速度", _ => key
    };

    private static string NatureLabel(string key) => key switch
    {
        "adamant" => "固执", "modest" => "内敛", "jolly" => "爽朗", "timid" => "胆小",
        "bold" => "大胆", "impish" => "淘气", "calm" => "温和", "careful" => "慎重",
        "naive" => "天真", "hasty" => "急躁", "lonely" => "怕寂寞", "brave" => "勇敢",
        "naughty" => "顽皮", "relaxed" => "悠闲", "lax" => "乐天", "mild" => "慢吞吞",
        "quiet" => "冷静", "rash" => "马虎", "gentle" => "温柔", "sassy" => "自大",
        _ => key
    };
}
