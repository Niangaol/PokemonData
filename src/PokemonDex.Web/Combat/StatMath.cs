namespace PokemonDex.Web.Combat;

public static class StatMath
{
    public const int SpMax = 32;
    public const int SpBudget = 66;

    public static int Sp(Combatant c, string stat)
        => c.Sp.TryGetValue(stat, out var value) ? Math.Clamp(value, 0, SpMax) : 0;

    public static int TotalSp(IReadOnlyDictionary<string, int>? sp)
        => sp?.Values.Where(v => v > 0).Sum(v => Math.Clamp(v, 0, SpMax)) ?? 0;

    public static int Hp(int baseStat, int level, int sp)
        => (int)Math.Floor((2.0 * baseStat + 31 + Math.Clamp(sp, 0, SpMax) * 2) * level / 100.0) + level + 10;

    public static int Stat(int baseStat, int level, int sp)
        => (int)Math.Floor((2.0 * baseStat + 31 + Math.Clamp(sp, 0, SpMax) * 2) * level / 100.0) + 5;

    public static double Boost(int stage)
        => stage >= 0 ? (2.0 + stage) / 2 : 2.0 / (2 - stage);

    public static double NatureMultiplier(string? nature, string stat)
    {
        if (string.IsNullOrWhiteSpace(nature)) return 1.0;
        var entry = Natures.FirstOrDefault(n => n.Key.Equals(nature, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(entry.Key)) return 1.0;
        if (entry.Up == stat) return 1.1;
        if (entry.Down == stat) return 0.9;
        return 1.0;
    }

    public static readonly (string Key, string Up, string Down)[] Natures =
    {
        ("hardy", "", ""), ("lonely", "atk", "def"), ("brave", "atk", "spe"), ("adamant", "atk", "spa"),
        ("naughty", "atk", "spd"), ("bold", "def", "atk"), ("docile", "", ""), ("relaxed", "def", "spe"),
        ("impish", "def", "spa"), ("lax", "def", "spd"), ("timid", "spe", "atk"), ("hasty", "spe", "def"),
        ("serious", "", ""), ("jolly", "spe", "spa"), ("naive", "spe", "spd"), ("modest", "spa", "atk"),
        ("mild", "spa", "def"), ("quiet", "spa", "spe"), ("bashful", "", ""), ("rash", "spa", "spd"),
        ("calm", "spd", "atk"), ("gentle", "spd", "def"), ("sassy", "spd", "spe"), ("careful", "spd", "spa"),
        ("quirky", "", "")
    };
}
