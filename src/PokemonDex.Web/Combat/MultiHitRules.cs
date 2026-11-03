namespace PokemonDex.Web.Combat;

public static class MultiHitRules
{
    private static readonly Dictionary<string, MultiHitProfile> Profiles = new(StringComparer.Ordinal)
    {
        ["连击"] = new(2, 5, 3.1),
        ["飞弹针"] = new(2, 5, 3.1),
        ["种子机关枪"] = new(2, 5, 3.1),
        ["岩石爆击"] = new(2, 5, 3.1),
        ["冰锥"] = new(2, 5, 3.1),
        ["尾镖"] = new(2, 5, 3.1),
        ["鳞射"] = new(2, 5, 3.1),
        ["水手里剑"] = new(2, 5, 3.1),
        ["骨棒乱打"] = new(2, 5, 3.1),
        ["骨头回力镖"] = new(2, 5, 3.1),
        ["尖刺加农炮"] = new(2, 5, 3.1),
        ["乱抓"] = new(2, 5, 3.1),
        ["连续拳"] = new(2, 5, 3.1),
        ["连环巴掌"] = new(2, 5, 3.1),
        ["乱击"] = new(2, 5, 3.1),
        ["猛推"] = new(2, 5, 3.1),
        ["弹指"] = new(2, 5, 3.1),
        ["龙箭"] = new(2, 2, 2),
        ["二连击"] = new(2, 2, 2),
        ["二连劈"] = new(2, 2, 2),
        ["二连踢"] = new(2, 2, 2),
        ["双翼"] = new(2, 2, 2),
        ["双重劈"] = new(2, 2, 2),
        ["双针"] = new(2, 2, 2),
        ["钢拳双击"] = new(2, 2, 2),
        ["三连踢"] = new(3, 3, 3, new[] { 10, 20, 30 }),
        ["三旋击"] = new(3, 3, 3, new[] { 20, 40, 60 }),
        ["种群爆破"] = new(1, 10, 5.5),
        ["鼠数儿"] = new(1, 10, 5.5)
    };

    public static MultiHitProfile? Get(MoveSpec move)
    {
        if (!Profiles.TryGetValue(move.Name, out var profile)) return null;
        if ((move.EffectFlags.Any(x => x.Contains("声音", StringComparison.Ordinal))) && profile.MaxHits > 3) return profile;
        return profile;
    }

    public static MultiHitProfile? ApplyModifiers(MultiHitProfile? profile, Combatant attacker)
    {
        if (profile == null) return null;
        var min = profile.MinHits;
        var max = profile.MaxHits;
        var expected = profile.ExpectedHits;
        if (string.Equals(attacker.Ability, "skill-link", StringComparison.OrdinalIgnoreCase))
        {
            min = max;
            expected = max;
        }
        else if (string.Equals(attacker.Item, "loaded-dice", StringComparison.OrdinalIgnoreCase) && max >= 4)
        {
            min = Math.Max(min, 4);
            expected = (min + max) / 2.0;
        }
        return profile with { MinHits = min, MaxHits = max, ExpectedHits = expected };
    }
}
