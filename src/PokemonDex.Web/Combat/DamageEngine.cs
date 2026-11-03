namespace PokemonDex.Web.Combat;

/// <summary>
/// 单一伤害计算入口：伤害计算器、打击面和配队模拟全部复用它。
/// 支持主流双打机制；不模拟命中随机、换人、守住、掩护和复杂状态机。
/// </summary>
public static class DamageEngine
{
    public const string Version = ModifierRegistry.EngineVersion;

    public static DamageResult Calculate(Combatant attacker, Combatant defender, MoveSpec move, BattleContext ctx)
    {
        var result = new DamageResult
        {
            MoveNo = move.No,
            Move = move.Name,
            MoveType = move.Type,
            Category = move.CategoryText,
            Power = move.Power,
            Accuracy = move.Accuracy,
            Attacker = attacker.No,
            AttackerName = attacker.Name,
            AttackerFormKey = attacker.FormKey,
            Defender = defender.No,
            DefenderName = defender.Name,
            DefenderFormKey = defender.FormKey,
            DefenderTypes = string.Join(",", defender.Types),
            Level = attacker.Level,
            DefenderLevel = defender.Level,
            IsStatusMove = move.IsStatus
        };
        result.DefenderMaxHp = StatMath.Hp(defender.BaseHp, defender.Level, StatMath.Sp(defender, "hp"));
        result.Hits = new HitRangeView { Min = 1, Max = 1, Expected = 1 };
        result.Warnings = ValidateOptions(attacker, defender, move);

        if (move.IsStatus)
        {
            result.EffectivenessText = "变化招式";
            result.HitsToKoMin = int.MaxValue;
            result.HitsToKoMax = int.MaxValue;
            result.Warnings.Add("变化招式不产生直接伤害。");
            return result;
        }

        var effectiveness = TypeChart.Effectiveness(move.Type, defender.Types);
        var defensiveImmune = DefensiveImmunity(defender.Ability, move, effectiveness);
        if (defensiveImmune != null)
        {
            result.Effectiveness = 0;
            result.EffectivenessText = "无效";
            result.Warnings.Add(defensiveImmune);
            result.HitsToKoMin = int.MaxValue;
            result.HitsToKoMax = int.MaxValue;
            return result;
        }
        if (effectiveness == 0)
        {
            result.Effectiveness = 0;
            result.EffectivenessText = "无效";
            result.HitsToKoMin = int.MaxValue;
            result.HitsToKoMax = int.MaxValue;
            return result;
        }

        if (IsBlockedByDefender(defender, move) is { } blocked)
        {
            result.Effectiveness = 0;
            result.EffectivenessText = "无效";
            result.Warnings.Add(blocked);
            result.HitsToKoMin = int.MaxValue;
            result.HitsToKoMax = int.MaxValue;
            return result;
        }
        if (string.Equals(defender.Ability, "wonder-guard", StringComparison.OrdinalIgnoreCase) && effectiveness <= 1)
        {
            result.Effectiveness = effectiveness;
            result.EffectivenessText = "被神奇守护挡下";
            result.Warnings.Add("神奇守护：只有效果绝佳的招式能造成伤害。");
            result.HitsToKoMin = int.MaxValue;
            result.HitsToKoMax = int.MaxValue;
            return result;
        }

        var isPhysical = move.Category == MoveCategory.Physical;
        var attack = FinalAttack(attacker, move, ctx, isPhysical);
        var defense = FinalDefense(defender, move, isPhysical, ctx);
        result.AtkUsed = Math.Round(attack, 1);
        result.DefUsed = Math.Round(defense, 1);
        result.Effectiveness = effectiveness;
        result.EffectivenessText = EffectivenessText(effectiveness);

        double stab = 1;
        if (attacker.Types.Contains(move.Type))
            stab = string.Equals(attacker.Ability, "adaptability", StringComparison.OrdinalIgnoreCase) ? 2.0 : 1.5;
        result.Stab = stab;

        var multipliers = new List<ModifierInfo>();
        void Add(string key, string label, double value, string kind = "multiply")
        {
            if (Math.Abs(value - 1) > 1e-9) multipliers.Add(new ModifierInfo { Key = key, Label = label, Value = value, Kind = kind });
        }

        Add("stab", "本系", stab);
        Add("effectiveness", "属性相性", effectiveness);
        Add("weather", WeatherLabel(ctx.Weather), WeatherMultiplier(ctx.Weather, move.Type));
        Add("terrain", TerrainLabel(ctx.Terrain), TerrainMultiplier(ctx.Terrain, move.Type));
        Add("ability-offense", "进攻特性", OffensiveAbilityMultiplier(attacker, move, ctx, effectiveness));
        Add("ability-defense", "防守特性", DefensiveAbilityMultiplier(defender, move, isPhysical, effectiveness));
        Add("item-offense", "进攻道具", OffensiveItemMultiplier(attacker, move, isPhysical, effectiveness));
        Add("item-defense", "防守道具", DefensiveItemMultiplier(defender, isPhysical));
        Add("burn", "灼伤", attacker.Burned && isPhysical && !string.Equals(attacker.Ability, "guts", StringComparison.OrdinalIgnoreCase) ? 0.5 : 1);
        Add("crit", "会心", ctx.Crit ? 1.5 : 1);

        var fixedDamage = FixedDamage(attacker, defender, move);
        if (fixedDamage != null)
        {
            result.MinDamage = fixedDamage.Value;
            result.MaxDamage = fixedDamage.Value;
            result.Damages = Enumerable.Repeat(fixedDamage.Value, 16).ToArray();
            Finish(result, move, multipliers, $"固定伤害 {fixedDamage}");
            return result;
        }

        var profile = MultiHitRules.ApplyModifiers(move.MultiHit ?? MultiHitRules.Get(move), attacker);
        if (profile != null)
            result.Warnings.Add($"连续攻击：{profile.MinHits}–{profile.MaxHits} 次，伤害按每段区间累计；命中率未模拟。");

        var core = new double[16];
        var baseDamage = (int)Math.Floor(2.0 * attacker.Level / 5) + 2;
        for (var i = 0; i < 16; i++)
            core[i] = Math.Floor(Math.Floor(baseDamage * move.Power * attack / defense) / 50.0) + 2;
        var factor = multipliers.Aggregate(1.0, (acc, m) => acc * m.Value);

        if (profile == null)
        {
            var damages = new int[16];
            for (var i = 0; i < 16; i++)
            {
                var rand = 85 + i;
                damages[i] = Math.Max(effectiveness > 0 ? 1 : 0, (int)Math.Floor(core[i] * factor * rand / 100.0));
            }
            result.Damages = damages;
            result.MinDamage = damages.Min();
            result.MaxDamage = damages.Max();
            result.Hits = new HitRangeView
            {
                Min = 1, Max = 1, Expected = 1,
                PerHitMin = result.MinDamage, PerHitMax = result.MaxDamage
            };
        }
        else
        {
            var expectedHits = (int)Math.Round(profile.ExpectedHits, MidpointRounding.AwayFromZero);
            var totals = new int[16];
            for (var i = 0; i < 16; i++)
            {
                var roll = 85 + i;
                var perHit = Math.Max(1, (int)Math.Floor(core[i] * factor * roll / 100.0));
                totals[i] = perHit * Math.Max(1, expectedHits);
            }
            var perMin = Math.Max(1, (int)Math.Floor(core[0] * factor * 0.85));
            var perMax = Math.Max(1, (int)Math.Floor(core[15] * factor));
            int minDamage, maxDamage;
            if (profile.HitPowers is { Length: > 0 })
            {
                var powers = profile.HitPowers.Take(profile.MaxHits).ToArray();
                minDamage = powers.Sum(p => HitDamage(baseDamage, p, attack, defense, factor * 0.85));
                maxDamage = powers.Sum(p => HitDamage(baseDamage, p, attack, defense, factor));
            }
            else
            {
                minDamage = perMin * profile.MinHits;
                maxDamage = perMax * profile.MaxHits;
            }
            result.Damages = totals;
            result.MinDamage = Math.Max(1, minDamage);
            result.MaxDamage = Math.Max(result.MinDamage, maxDamage);
            result.Hits = new HitRangeView
            {
                Min = profile.MinHits,
                Max = profile.MaxHits,
                Expected = profile.ExpectedHits,
                PerHitMin = perMin,
                PerHitMax = perMax
            };
        }

        Finish(result, move, multipliers, null);
        return result;
    }

    private static int HitDamage(int baseDamage, int power, double attack, double defense, double factor)
        => Math.Max(1, (int)Math.Floor((Math.Floor(baseDamage * power * attack / defense) / 50.0 + 2) * factor));

    private static void Finish(DamageResult result, MoveSpec move, List<ModifierInfo> modifiers, string? fixedLabel)
    {
        result.ModifierBreakdown = modifiers;
        result.Mods = modifiers.Where(m => m.Kind != "warning").Select(m => $"{m.Label}x{Format(m.Value)}").ToList();
        if (result.Hits is { Max: > 1 })
            result.Mods.Insert(0, $"连续攻击x{Format(result.Hits.Expected)}");
        if (fixedLabel != null) result.Mods.Add(fixedLabel);
        result.HpPercentMin = result.DefenderMaxHp <= 0 ? 0 : Math.Round(result.MinDamage * 100.0 / result.DefenderMaxHp, 1);
        result.HpPercentMax = result.DefenderMaxHp <= 0 ? 0 : Math.Round(result.MaxDamage * 100.0 / result.DefenderMaxHp, 1);
        result.GuaranteedKo = result.MaxDamage > 0 && result.MinDamage >= result.DefenderMaxHp;
        result.PossibleKo = result.MaxDamage >= result.DefenderMaxHp;
        result.HitsToKoMin = result.MaxDamage <= 0 ? int.MaxValue : (int)Math.Ceiling(result.DefenderMaxHp / (double)result.MaxDamage);
        result.HitsToKoMax = result.MinDamage <= 0 ? int.MaxValue : (int)Math.Ceiling(result.DefenderMaxHp / (double)result.MinDamage);
    }

    private static double FinalAttack(Combatant attacker, MoveSpec move, BattleContext ctx, bool physical)
    {
        var key = physical ? "atk" : "spa";
        var baseValue = physical ? attacker.BaseAtk : attacker.BaseSpa;
        var stat = StatMath.Stat(baseValue, attacker.Level, StatMath.Sp(attacker, key));
        stat = (int)Math.Floor(stat * StatMath.NatureMultiplier(attacker.Nature, key));
        var stage = physical ? attacker.AtkBoost : attacker.SpaBoost;
        if (ctx.Crit && stage < 0) stage = 0;
        var value = stat * StatMath.Boost(stage);
        if (physical && (string.Equals(attacker.Ability, "huge-power", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(attacker.Ability, "pure-power", StringComparison.OrdinalIgnoreCase)))
            value *= 2;
        if (!physical && string.Equals(attacker.Ability, "solar-power", StringComparison.OrdinalIgnoreCase)
                       && ctx.Weather == "sun")
            value *= 1.5;
        if (physical && string.Equals(attacker.Item, "choice-band", StringComparison.OrdinalIgnoreCase)) value *= 1.5;
        if (!physical && string.Equals(attacker.Item, "choice-specs", StringComparison.OrdinalIgnoreCase)) value *= 1.5;
        return value;
    }

    private static double FinalDefense(Combatant defender, MoveSpec move, bool physical, BattleContext ctx)
    {
        var key = physical ? "def" : "spd";
        var baseValue = physical ? defender.BaseDef : defender.BaseSpd;
        var stat = StatMath.Stat(baseValue, defender.Level, StatMath.Sp(defender, key));
        stat = (int)Math.Floor(stat * StatMath.NatureMultiplier(defender.Nature, key));
        var stage = -(physical ? defender.DefBoost : defender.SpdBoost);
        if (ctx.Crit && stage > 0) stage = 0;
        double value = stat * StatMath.Boost(stage);
        // 突击背心在 DefensiveItemMultiplier 中按 2/3 伤害计入，避免在这里再乘一次
        if (string.Equals(defender.Item, "eviolite", StringComparison.OrdinalIgnoreCase)) value *= 1.5;
        return Math.Max(1, value);
    }

    private static double OffensiveAbilityMultiplier(Combatant attacker, MoveSpec move, BattleContext ctx, double effectiveness)
    {
        var ability = attacker.Ability?.ToLowerInvariant() ?? "";
        var hpLow = attacker.HpPercent <= 33;
        var type = move.Type;
        return ability switch
        {
            "blaze" when type == "火" && hpLow => 1.5,
            "overgrow" when type == "草" && hpLow => 1.5,
            "torrent" when type == "水" && hpLow => 1.5,
            "swarm" when type == "虫" && hpLow => 1.5,
            "guts" when attacker.Burned && move.Category == MoveCategory.Physical => 1.5,
            "tinted-lens" when effectiveness > 0 && effectiveness < 1 => 2,
            "technician" when move.Power <= 60 => 1.5,
            "iron-fist" when move.EffectFlags.Any(f => f.Contains("拳", StringComparison.Ordinal)) => 1.2,
            "strong-jaw" when move.EffectFlags.Any(f => f.Contains("咬", StringComparison.Ordinal)) => 1.5,
            "tough-claws" when move.IsContact => 1.3,
            "sharpness" when move.EffectFlags.Any(f => f.Contains("切", StringComparison.Ordinal) || f.Contains("斩", StringComparison.Ordinal)) => 1.5,
            "mega-launcher" when move.EffectFlags.Any(f => f.Contains("波", StringComparison.Ordinal)) => 1.5,
            "punk-rock" when move.IsSound => 1.3,
            "steelworker" when type == "钢" => 1.5,
            "dragon-s-maw" when type == "龙" => 1.5,
            "transistor" when type == "电" => 1.5,
            "water-bubble" when type == "水" => 2,
            "sand-force" when ctx.Weather == "sand" && type is "岩石" or "地面" or "钢" => 1.3,
            _ => 1
        };
    }

    private static double DefensiveAbilityMultiplier(Combatant defender, MoveSpec move, bool physical, double effectiveness)
    {
        var ability = defender.Ability?.ToLowerInvariant() ?? "";
        var value = ability switch
        {
            "thick-fat" when move.Type is "火" or "冰" => 0.5,
            "heatproof" when move.Type == "火" => 0.5,
            "water-bubble" when move.Type == "火" => 0.5,
            "dry-skin" when move.Type == "火" => 1.25,
            "fluffy" when move.IsContact => 0.5,
            "fluffy" when move.Type == "火" => 2.0,
            "ice-scales" when !physical => 0.5,
            "filter" when effectiveness > 1 => 0.75,
            "solid-rock" when effectiveness > 1 => 0.75,
            "multiscale" when defender.HpPercent == 100 => 0.5,
            "shadow-shield" when defender.HpPercent == 100 => 0.5,
            _ => 1
        };
        return value;
    }

    private static double OffensiveItemMultiplier(Combatant attacker, MoveSpec move, bool physical, double effectiveness)
    {
        return attacker.Item?.ToLowerInvariant() switch
        {
            "life-orb" => 1.3,
            "expert-belt" when effectiveness > 1 => 1.2,
            "muscle-band" when physical => 1.1,
            "wise-glasses" when !physical => 1.1,
            _ => 1
        };
    }

    private static double DefensiveItemMultiplier(Combatant defender, bool physical)
        => defender.Item?.ToLowerInvariant() switch
        {
            "assault-vest" when !physical => 2.0 / 3.0,
            _ => 1
        };

    private static string? DefensiveImmunity(string? ability, MoveSpec move, double effectiveness)
    {
        var key = ability?.ToLowerInvariant();
        return key switch
        {
            "levitate" when move.Type == "地面" => "飘浮：免疫地面招式。",
            "flash-fire" when move.Type == "火" => "引火：免疫火属性招式。",
            "water-absorb" or "storm-drain" when move.Type == "水" => "储水/引水：免疫水属性招式。",
            "volt-absorb" or "lightning-rod" when move.Type == "电" => "蓄电/避雷针：免疫电属性招式。",
            "sap-sipper" when move.Type == "草" => "食草：免疫草属性招式。",
            "dry-skin" when move.Type == "水" => "干燥皮肤：免疫水属性招式。",
            _ => null
        };
    }

    private static string? IsBlockedByDefender(Combatant defender, MoveSpec move)
    {
        var ability = defender.Ability?.ToLowerInvariant();
        if (ability == "bulletproof" && move.IsBullet) return "防弹：免疫子弹/炸弹类招式。";
        if (ability == "soundproof" && move.IsSound) return "隔音：免疫声音类招式。";
        return null;
    }

    private static double WeatherMultiplier(string? weather, string type)
        => (weather?.ToLowerInvariant(), type) switch
        {
            ("sun", "火") => 1.5,
            ("sun", "水") => 0.5,
            ("rain", "水") => 1.5,
            ("rain", "火") => 0.5,
            _ => 1
        };

    private static double TerrainMultiplier(string? terrain, string type)
        => (terrain?.ToLowerInvariant(), type) switch
        {
            ("electric", "电") => 1.3,
            ("grassy", "草") => 1.3,
            ("psychic", "超能力") => 1.3,
            ("misty", "龙") => 0.5,
            _ => 1
        };

    private static string WeatherLabel(string? weather) => weather?.ToLowerInvariant() switch
    {
        "sun" => "晴天", "rain" => "雨天", "sand" => "沙暴", "snow" or "hail" => "雪天", _ => "天气"
    };

    private static string TerrainLabel(string? terrain) => terrain?.ToLowerInvariant() switch
    {
        "electric" => "电气场地", "grassy" => "青草场地", "psychic" => "精神场地", "misty" => "薄雾场地", _ => "场地"
    };

    private static int? FixedDamage(Combatant attacker, Combatant defender, MoveSpec move)
    {
        var hp = StatMath.Hp(defender.BaseHp, defender.Level, StatMath.Sp(defender, "hp"));
        return move.Name switch
        {
            "地球上投" or "黑夜魔影" => attacker.Level,
            "龙之怒" => 40,
            "音爆" => 20,
            "愤怒门牙" => Math.Max(1, (int)Math.Floor(hp * defender.HpPercent / 100.0 / 2)),
            _ => null
        };
    }

    private static List<string> ValidateOptions(Combatant attacker, Combatant defender, MoveSpec move)
    {
        var warnings = new List<string>();
        if (!string.IsNullOrWhiteSpace(attacker.Ability) && !ModifierRegistry.KnownAbility(attacker.Ability))
            warnings.Add($"未支持的进攻特性：{attacker.Ability}");
        if (!string.IsNullOrWhiteSpace(defender.Ability) && !ModifierRegistry.KnownAbility(defender.Ability))
            warnings.Add($"未支持的防守特性：{defender.Ability}");
        if (!string.IsNullOrWhiteSpace(attacker.Item) && !ModifierRegistry.KnownItem(attacker.Item))
            warnings.Add($"未支持的进攻道具：{attacker.Item}");
        if (move.Accuracy is > 0 and < 100) warnings.Add("命中率仅展示，伤害区间按命中处理。");
        return warnings;
    }

    private static string EffectivenessText(double effectiveness) => effectiveness switch
    {
        <= 0 => "无效",
        <= 0.25 => "被强烈抵抗",
        < 1 => "被抵抗",
        1 => "正常",
        < 2 => "效果拔群",
        _ => "效果绝佳"
    };

    private static string Format(double value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
