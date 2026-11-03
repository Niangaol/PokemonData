using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using Xunit;

namespace PokemonDex.Core.Tests;

public class FormResolverTests
{
    private static StatBlock Stats(string form, int hp, int atk, int def, int spa, int spd, int spe)
        => new() { Form = form, Hp = hp, Atk = atk, Def = def, Spa = spa, Spd = spd, Spe = spe };

    [Fact]
    public void Resolve_MegaXAndY_KeepDistinctStats()
    {
        var detail = new PokemonDetail
        {
            Summary = new PokedexEntry { NationalNo = 6, NameZh = "喷火龙", Types = new[] { "火", "飞行" } },
            Forms =
            {
                new PokemonForm { Name = "喷火龙", Types = new[] { "火", "飞行" } },
                new PokemonForm { Name = "超级喷火龙X", Types = new[] { "火", "龙" } },
                new PokemonForm { Name = "超级喷火龙Y", Types = new[] { "火", "飞行" } },
                new PokemonForm { Name = "超极巨化喷火龙", Types = new[] { "火", "飞行" } },
            },
            Stats =
            {
                Stats("喷火龙", 78, 84, 78, 109, 85, 100),
                Stats("超级喷火龙X", 78, 130, 111, 130, 85, 100),
                Stats("超级喷火龙Y", 78, 104, 78, 159, 115, 100),
            }
        };

        FormResolver.Resolve(detail);

        Assert.Equal(130, detail.Forms[1].Attack);
        Assert.Equal(159, detail.Forms[2].SpAttack);
        Assert.True(detail.Forms[1].IsMega);
        Assert.Equal("龙", detail.Forms[1].Types[1]);
        Assert.True(detail.Forms[3].IsGmax);
        Assert.False(detail.Forms[3].BattleEligible);
        Assert.Equal(78, detail.Forms[3].Hp);
    }

    [Fact]
    public void Resolve_CosmeticPikachu_UsesBaseStatsAndIsNotBattleEligible()
    {
        var detail = new PokemonDetail
        {
            Summary = new PokedexEntry { NationalNo = 25, NameZh = "皮卡丘", Types = new[] { "电" } },
            Forms =
            {
                new PokemonForm { Name = "皮卡丘", Types = new[] { "电" } },
                new PokemonForm { Name = "换装皮卡丘", Types = new[] { "电" } },
                new PokemonForm { Name = "搭档皮卡丘", Types = new[] { "电" } },
            },
            Stats = { Stats("一般", 35, 55, 40, 50, 50, 90) }
        };

        FormResolver.Resolve(detail);

        Assert.Equal(320, detail.Forms[0].StatTotal);
        Assert.Equal(320, detail.Forms[1].StatTotal);
        Assert.True(detail.Forms[1].IsCosmetic);
        Assert.False(detail.Forms[1].BattleEligible);
        Assert.Equal("base", detail.Forms[1].StatsSource);
    }

    [Fact]
    public void Resolve_RegionalForm_UsesRegionalStats()
    {
        var detail = new PokemonDetail
        {
            Summary = new PokedexEntry { NationalNo = 157, NameZh = "火暴兽", Types = new[] { "火" } },
            Forms =
            {
                new PokemonForm { Name = "火暴兽", Types = new[] { "火" } },
                new PokemonForm { Name = "火暴兽-洗翠的样子", Types = new[] { "火", "幽灵" } },
            },
            Stats =
            {
                Stats("火暴兽", 78, 84, 78, 109, 85, 100),
                Stats("火暴兽-洗翠的样子", 73, 84, 78, 119, 85, 95),
            }
        };

        FormResolver.Resolve(detail);

        Assert.True(detail.Forms[1].IsRegional);
        Assert.True(detail.Forms[1].BattleEligible);
        Assert.Equal(119, detail.Forms[1].SpAttack);
        Assert.Equal(95, detail.Forms[1].Speed);
        Assert.Equal("exact", detail.Forms[1].StatsSource);
    }

    [Fact]
    public void Resolve_UnknownForm_FallsBackToBaseStats()
    {
        var detail = new PokemonDetail
        {
            Summary = new PokedexEntry { NationalNo = 999, NameZh = "测试兽", Types = new[] { "一般" } },
            Forms =
            {
                new PokemonForm { Name = "测试兽", Types = new[] { "一般" } },
                new PokemonForm { Name = "测试兽-未知形态", Types = new[] { "一般" } },
            },
            Stats = { Stats("测试兽", 100, 100, 100, 100, 100, 100) }
        };

        FormResolver.Resolve(detail);

        Assert.Equal(600, detail.Forms[1].StatTotal);
    }

    [Fact]
    public void ResolveForm_PrefersStableKey()
    {
        var detail = new PokemonDetail
        {
            Summary = new PokedexEntry { NameZh = "妙蛙花" },
            Forms =
            {
                new PokemonForm { Name = "妙蛙花", Key = "妙蛙花" },
                new PokemonForm { Name = "超级妙蛙花", Key = "超级妙蛙花" },
            },
            Stats = { Stats("一般", 80, 82, 83, 100, 100, 80) }
        };
        FormResolver.Resolve(detail);

        var resolved = FormResolver.ResolveForm(detail, 0, "超级妙蛙花");

        Assert.NotNull(resolved);
        Assert.Equal("超级妙蛙花", resolved!.Key);
    }
}
