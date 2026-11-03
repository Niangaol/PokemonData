using PokemonDex.Core.Models;
using PokemonDex.Core.Reference;

namespace PokemonDex.Core.Data;

/// <summary>
/// 将形态与种族值配对。真实数据集的 forms 与 stats 数组并非始终同序或等长，
/// 因此按名称、地区标记和 Mega 后缀解析，不能用数组下标直接对应。
/// </summary>
public static class FormResolver
{
    private static readonly string[] RegionalTokens = { "阿罗拉", "伽勒尔", "洗翠", "帕底亚" };

    public static void Resolve(PokemonDetail detail)
    {
        if (detail.Forms.Count == 0) return;
        var baseStats = ResolveBaseStats(detail);
        foreach (var (form, index) in detail.Forms.Select((f, i) => (f, i)))
        {
            form.Key = string.IsNullOrWhiteSpace(form.Key) ? form.Name : form.Key;
            form.IsGmax = ContainsAny(form.Name, "超极巨化", "Gigantamax");
            form.IsMega = ContainsAny(form.Name, "超级", "Mega", "原始回归");
            form.IsRegional = ContainsAny(form.Name, RegionalTokens);
            var cosmeticByName = index > 0 && ContainsAny(form.Name, "换装", "帽子", "服装", "装扮");
            StatBlock stats;
            string source;
            if (index == 0)
            {
                stats = baseStats;
                source = "base";
            }
            else if (cosmeticByName)
            {
                // 换装/帽子皮卡丘只有外观差异；数据集里的“招式学习器之前”等条目不是战斗形态。
                stats = baseStats;
                source = "base";
            }
            else
            {
                stats = ResolveStats(detail, form, baseStats, out source);
            }
            Apply(form, stats, source);
            form.IsCosmetic = index > 0 && (cosmeticByName || (!form.IsGmax && !form.IsMega && !form.IsRegional
                && SameTypes(form.Types, detail.Forms[0].Types)
                && form.StatTotal == detail.Forms[0].StatTotal));
            form.BattleEligible = !form.IsGmax && !form.IsCosmetic;
        }
    }

    public static PokemonForm? ResolveForm(PokemonDetail detail, int formIdx, string? formKey)
    {
        if (detail.Forms.Count == 0) return null;
        if (!string.IsNullOrWhiteSpace(formKey))
        {
            var direct = detail.Forms.FirstOrDefault(f => f.Key == formKey || f.Name == formKey);
            if (direct != null) return direct;
        }
        return detail.Forms[Math.Clamp(formIdx, 0, detail.Forms.Count - 1)];
    }

    private static StatBlock ResolveBaseStats(PokemonDetail detail)
    {
        var baseName = detail.Forms.FirstOrDefault()?.Name ?? detail.Summary.NameZh;
        var baseKey = Key(baseName);
        return detail.Stats.FirstOrDefault(s => Key(s.Form) == baseKey)
            ?? detail.Stats.FirstOrDefault()
            ?? new StatBlock
            {
                Form = baseName,
                Hp = detail.Summary.Hp,
                Atk = detail.Summary.Attack,
                Def = detail.Summary.Defense,
                Spa = detail.Summary.SpAttack,
                Spd = detail.Summary.SpDefense,
                Spe = detail.Summary.Speed
            };
    }

    private static StatBlock ResolveStats(PokemonDetail detail, PokemonForm form, StatBlock baseStats, out string source)
    {
        source = "base";
        if (form.IsGmax) return baseStats;
        var nameKey = Key(form.Name);

        var exact = detail.Stats.FirstOrDefault(s => Key(s.Form) == nameKey);
        if (exact != null) { source = "exact"; return exact; }

        if (form.IsMega)
        {
            var mega = detail.Stats.Where(s => ContainsAny(s.Form, "超级进化", "超级", "原始")).ToList();
            var suffix = MegaSuffix(form.Name);
            if (!string.IsNullOrEmpty(suffix))
            {
                var bySuffix = mega.FirstOrDefault(s => Key(s.Form).EndsWith(Key(suffix), StringComparison.Ordinal));
                if (bySuffix != null) { source = "mega"; return bySuffix; }
            }
            if (mega.Count == 1) { source = "mega"; return mega[0]; }
        }

        if (form.IsRegional)
        {
            foreach (var token in RegionalTokens)
            {
                if (!form.Name.Contains(token)) continue;
                var regional = detail.Stats.FirstOrDefault(s => s.Form.Contains(token));
                if (regional != null) { source = "regional"; return regional; }
            }
        }

        var substring = detail.Stats
            .Where(s => !string.IsNullOrWhiteSpace(s.Form))
            .OrderByDescending(s => s.Form.Length)
            .FirstOrDefault(s => nameKey.Contains(Key(s.Form), StringComparison.Ordinal)
                              || Key(s.Form).Contains(nameKey, StringComparison.Ordinal));
        if (substring != null) { source = "alias"; return substring; }
        return baseStats;
    }

    private static void Apply(PokemonForm form, StatBlock stats, string source)
    {
        form.Hp = stats.Hp;
        form.Attack = stats.Atk;
        form.Defense = stats.Def;
        form.SpAttack = stats.Spa;
        form.SpDefense = stats.Spd;
        form.Speed = stats.Spe;
        form.StatsSource = source;
    }

    private static string MegaSuffix(string name)
    {
        var value = TextNormalizer.NormalizeMoveName(name);
        return value.EndsWith("Ｘ", StringComparison.OrdinalIgnoreCase) || value.EndsWith("X", StringComparison.OrdinalIgnoreCase) ? "X"
            : value.EndsWith("Ｙ", StringComparison.OrdinalIgnoreCase) || value.EndsWith("Y", StringComparison.OrdinalIgnoreCase) ? "Y"
            : value.EndsWith("Ｚ", StringComparison.OrdinalIgnoreCase) || value.EndsWith("Z", StringComparison.OrdinalIgnoreCase) ? "Z"
            : "";
    }

    private static string Key(string? value)
        => TextNormalizer.NormalizeMoveName(value)
            .Replace("一般", "").Replace("普通", "").Replace("通常", "").Replace("的样子", "")
            .Replace("形态", "").Trim();

    private static bool ContainsAny(string value, params string[] tokens)
        => tokens.Any(t => value.Contains(t, StringComparison.OrdinalIgnoreCase));

    private static bool SameTypes(string[] a, string[] b)
        => a.Length == b.Length && a.OrderBy(x => x).SequenceEqual(b.OrderBy(x => x));
}
