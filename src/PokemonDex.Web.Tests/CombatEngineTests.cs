using PokemonDex.Web.Combat;
using Xunit;

namespace PokemonDex.Web.Tests;

public class CombatEngineTests
{
    private static Combatant Mon(
        string[] types, int baseAtk = 100, int baseSpa = 100, int baseDef = 100, int baseSpd = 100,
        string? ability = null, string? item = null, bool burned = false, int hpPercent = 100)
        => new()
        {
            No = 1,
            Name = "测试",
            Types = types,
            Level = 50,
            BaseHp = 100,
            BaseAtk = baseAtk,
            BaseDef = baseDef,
            BaseSpa = baseSpa,
            BaseSpd = baseSpd,
            BaseSpe = 100,
            Ability = ability,
            Item = item,
            Burned = burned,
            HpPercent = hpPercent
        };

    private static MoveSpec Move(string type, int power, MoveCategory category = MoveCategory.Physical, string name = "测试招式")
        => new() { Name = name, Type = type, CategoryText = category == MoveCategory.Physical ? "物理" : "特殊", Category = category, Power = power, Accuracy = 100 };

    private static DamageResult Calc(Combatant attacker, Combatant defender, MoveSpec move, string? weather = null)
        => DamageEngine.Calculate(attacker, defender, move, new BattleContext { Weather = weather });

    [Fact]
    public void Guts_BurnedPhysical_RemovesBurnPenaltyAndBoosts()
    {
        var move = Move("一般", 80);
        var defender = Mon(new[] { "水" });
        var burned = Calc(Mon(new[] { "一般" }, burned: true), defender, move);
        var guts = Calc(Mon(new[] { "一般" }, ability: "guts", burned: true), defender, move);

        Assert.Contains(burned.ModifierBreakdown, m => m.Key == "burn" && m.Value == 0.5);
        Assert.DoesNotContain(guts.ModifierBreakdown, m => m.Key == "burn");
        Assert.Contains(guts.ModifierBreakdown, m => m.Key == "ability-offense" && m.Value == 1.5);
        Assert.True(guts.MaxDamage > burned.MaxDamage);
    }

    [Fact]
    public void Blaze_OnlyActivatesAtThirdHp()
    {
        var move = Move("火", 80, MoveCategory.Special);
        var defender = Mon(new[] { "一般" });
        var low = Calc(Mon(new[] { "火" }, ability: "blaze", hpPercent: 33), defender, move);
        var high = Calc(Mon(new[] { "火" }, ability: "blaze", hpPercent: 34), defender, move);

        Assert.Contains(low.ModifierBreakdown, m => m.Key == "ability-offense" && m.Value == 1.5);
        Assert.DoesNotContain(high.ModifierBreakdown, m => m.Key == "ability-offense");
        Assert.True(low.MaxDamage > high.MaxDamage);
    }

    [Fact]
    public void TintedLens_OnlyDoublesResistedHits()
    {
        var move = Move("一般", 60);
        var rock = Mon(new[] { "岩石" });
        var water = Mon(new[] { "水" });
        var plainResisted = Calc(Mon(new[] { "一般" }), rock, move);
        var lensResisted = Calc(Mon(new[] { "一般" }, ability: "tinted-lens"), rock, move);
        var plainNeutral = Calc(Mon(new[] { "一般" }), water, move);
        var lensNeutral = Calc(Mon(new[] { "一般" }, ability: "tinted-lens"), water, move);

        Assert.Contains(lensResisted.ModifierBreakdown, m => m.Key == "ability-offense" && m.Value == 2);
        Assert.True(lensResisted.MaxDamage > plainResisted.MaxDamage);
        Assert.Equal(plainNeutral.MaxDamage, lensNeutral.MaxDamage);
    }

    [Fact]
    public void ExpertBelt_OnlyBoostsSuperEffectiveHits()
    {
        var move = Move("格斗", 60);
        var rock = Mon(new[] { "岩石" });
        var water = Mon(new[] { "水" });
        var plainSuper = Calc(Mon(new[] { "格斗" }), rock, move);
        var beltSuper = Calc(Mon(new[] { "格斗" }, item: "expert-belt"), rock, move);
        var plainNeutral = Calc(Mon(new[] { "格斗" }), water, move);
        var beltNeutral = Calc(Mon(new[] { "格斗" }, item: "expert-belt"), water, move);

        Assert.Contains(beltSuper.ModifierBreakdown, m => m.Key == "item-offense" && m.Value == 1.2);
        Assert.True(beltSuper.MaxDamage > plainSuper.MaxDamage);
        Assert.Equal(plainNeutral.MaxDamage, beltNeutral.MaxDamage);
    }

    [Fact]
    public void MultiHit_UsesPerHitRangeAndExpectedCount()
    {
        var move = new MoveSpec
        {
            Name = "连击",
            Type = "一般",
            CategoryText = "物理",
            Category = MoveCategory.Physical,
            Power = 25,
            Accuracy = 100
        };
        var defender = Mon(new[] { "水" });
        var normal = Calc(Mon(new[] { "一般" }), defender, move);
        var skill = Calc(Mon(new[] { "一般" }, ability: "skill-link"), defender, move);

        Assert.Equal(2, normal.Hits!.Min);
        Assert.Equal(5, normal.Hits.Max);
        Assert.Equal(3.1, normal.Hits.Expected);
        Assert.Equal(normal.Hits.PerHitMin * 2, normal.MinDamage);
        Assert.Equal(normal.Hits.PerHitMax * 5, normal.MaxDamage);

        Assert.Equal(5, skill.Hits!.Min);
        Assert.Equal(5, skill.Hits.Max);
        Assert.Equal(5, skill.Hits.Expected);
        Assert.True(skill.MinDamage > normal.MinDamage);
    }

    [Fact]
    public void AssaultVest_ReducesSpecialDamageOnly()
    {
        var special = Move("水", 80, MoveCategory.Special);
        var physical = Move("水", 80);
        var defender = Mon(new[] { "水" });
        var vest = Mon(new[] { "水" }, item: "assault-vest");

        Assert.True(Calc(defender, vest, special).MaxDamage < Calc(defender, defender, special).MaxDamage);
        Assert.Equal(Calc(defender, defender, physical).MaxDamage, Calc(defender, vest, physical).MaxDamage);
    }

    [Fact]
    public void Sandstorm_DoesNotBoostRockMoves()
    {
        var move = Move("岩石", 80);
        var attacker = Mon(new[] { "岩石" });
        var defender = Mon(new[] { "一般" });
        var clear = Calc(attacker, defender, move);
        var sand = Calc(attacker, defender, move, "sand");

        Assert.Equal(clear.MinDamage, sand.MinDamage);
        Assert.Equal(clear.MaxDamage, sand.MaxDamage);
    }

    [Fact]
    public void UnsupportedAbility_EmitsWarningInsteadOfSilentBonus()
    {
        var result = Calc(Mon(new[] { "一般" }, ability: "made-up"), Mon(new[] { "水" }), Move("一般", 60));

        Assert.Contains(result.Warnings, w => w.Contains("未支持的进攻特性"));
    }
}
