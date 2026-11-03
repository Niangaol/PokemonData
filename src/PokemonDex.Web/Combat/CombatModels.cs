namespace PokemonDex.Web.Combat;

public enum MoveCategory
{
    Physical,
    Special,
    Status
}

public sealed class Combatant
{
    public int No { get; set; }
    public string Name { get; set; } = "";
    public string FormKey { get; set; } = "";
    public string[] Types { get; set; } = Array.Empty<string>();
    public int Level { get; set; } = 50;
    public int BaseHp { get; set; }
    public int BaseAtk { get; set; }
    public int BaseDef { get; set; }
    public int BaseSpa { get; set; }
    public int BaseSpd { get; set; }
    public int BaseSpe { get; set; }
    public Dictionary<string, int> Sp { get; set; } = new();
    public string? Nature { get; set; }
    public string? Ability { get; set; }
    public string? Item { get; set; }
    public int HpPercent { get; set; } = 100;
    public bool Burned { get; set; }
    public int AtkBoost { get; set; }
    public int SpaBoost { get; set; }
    public int DefBoost { get; set; }
    public int SpdBoost { get; set; }
    public int SpeBoost { get; set; }
}

public sealed class MoveSpec
{
    public int No { get; set; }
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public string CategoryText { get; set; } = "";
    public MoveCategory Category { get; set; }
    public int Power { get; set; }
    public int Accuracy { get; set; } = 100;
    public List<string> EffectFlags { get; set; } = new();
    public MultiHitProfile? MultiHit { get; set; }
    public bool IsStatus => Category == MoveCategory.Status;
    public bool IsContact => EffectFlags.Any(f => f.Contains("接触类", StringComparison.Ordinal)
        && !f.StartsWith("不是", StringComparison.Ordinal));
    public bool IsSound => EffectFlags.Any(f => f.Contains("声音", StringComparison.Ordinal));
    public bool IsBullet => EffectFlags.Any(f => f.Contains("子弹", StringComparison.Ordinal) || f.Contains("炸弹", StringComparison.Ordinal));
}

public sealed record MultiHitProfile(int MinHits, int MaxHits, double ExpectedHits, int[]? HitPowers = null);

public sealed class BattleContext
{
    public string? Weather { get; set; }
    public string? Terrain { get; set; }
    public bool Crit { get; set; }
}

public sealed class ModifierInfo
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public double Value { get; set; }
    public string Kind { get; set; } = "multiply";
}

public sealed class HitRangeView
{
    public int Min { get; set; }
    public int Max { get; set; }
    public double Expected { get; set; }
    public int PerHitMin { get; set; }
    public int PerHitMax { get; set; }
}

public sealed class DamageResult
{
    public int MoveNo { get; set; }
    public string Move { get; set; } = "";
    public string MoveType { get; set; } = "";
    public string Category { get; set; } = "";
    public int Power { get; set; }
    public int Accuracy { get; set; }
    public int Attacker { get; set; }
    public string AttackerName { get; set; } = "";
    public string AttackerFormKey { get; set; } = "";
    public int Defender { get; set; }
    public string DefenderName { get; set; } = "";
    public string DefenderFormKey { get; set; } = "";
    public string DefenderTypes { get; set; } = "";
    public int Level { get; set; }
    public int DefenderLevel { get; set; }
    public double Stab { get; set; } = 1;
    public double Effectiveness { get; set; } = 1;
    public string EffectivenessText { get; set; } = "";
    public List<string> Mods { get; set; } = new();
    public List<ModifierInfo> ModifierBreakdown { get; set; } = new();
    public int DefenderMaxHp { get; set; }
    public double AtkUsed { get; set; }
    public double DefUsed { get; set; }
    public int MinDamage { get; set; }
    public int MaxDamage { get; set; }
    public int[] Damages { get; set; } = Array.Empty<int>();
    public double HpPercentMin { get; set; }
    public double HpPercentMax { get; set; }
    public bool GuaranteedKo { get; set; }
    public bool PossibleKo { get; set; }
    public bool IsStatusMove { get; set; }
    public HitRangeView? Hits { get; set; }
    public int HitsToKoMin { get; set; }
    public int HitsToKoMax { get; set; }
    public List<string> Warnings { get; set; } = new();
}
