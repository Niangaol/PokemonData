using System.Text.Json;
using PokemonDex.Core.Reference;
using PokemonDex.Core.Tests.Helpers;
using Xunit;

namespace PokemonDex.Core.Tests;

public class ReferenceCatalogTests : IDisposable
{
    private readonly TestEnvironment _env;

    public ReferenceCatalogTests()
    {
        _env = new TestEnvironment();
        Directory.CreateDirectory(Path.Combine(_env.DataRoot, "moves"));
        Directory.CreateDirectory(Path.Combine(_env.DataRoot, "abilities"));

        File.WriteAllText(Path.Combine(_env.DataRoot, "moves", "089.json"),
            JsonSerializer.Serialize(new
            {
                name_zh = "猛撞",
                range = "除自身以外场上一只可以攻击到的宝可梦",
                effect = new[] { "是接触类招式", "受守住影响" },
                additional_effect = "攻击目标造成伤害，自身承受伤害的 1/4。",
                details = "猛撞是第二代引入的招式。",
                move_changes = "第六世代：威力 90 → 90。",
                description = "以惊人的气势撞向对手。",
                pp = "20（最大 32）",
                learn_by_level_up = new[]
                {
                    new { id = "0003", name = "妙蛙花", types = new[] { "草", "毒" } }
                }
            }));

        File.WriteAllText(Path.Combine(_env.DataRoot, "abilities", "001.json"),
            JsonSerializer.Serialize(new
            {
                name_zh = "茂盛",
                basic_info = new[] { "可以被交换", "受无特性状态影响" },
                introduction = "HP 减少时草属性招式威力提高。",
                effect = "HP≤1/3 时，草属性招式威力 ×1.5。",
                pokemon_list = new[]
                {
                    new { id = "0003", name = "妙蛙花", form = "", types = new[] { "草", "毒" } }
                }
            }));
    }

    public void Dispose() => _env.Dispose();

    [Fact]
    public void MoveCatalog_LoadsRichDetailAndHolders()
    {
        var catalog = new MoveCatalog(_env.DataRoot, null);
        var move = catalog.Get(89);

        Assert.NotNull(move);
        Assert.True(move!.HasDetail);
        Assert.Equal("除自身以外场上一只可以攻击到的宝可梦", move.Range);
        Assert.Equal(20, move.Pp);
        Assert.Equal(32, move.PpMax);
        Assert.Contains("是接触类招式", move.EffectFlags);
        Assert.Contains("自身承受伤害", move.AdditionalEffect);
        Assert.Single(move.Holders.LevelUp);
        Assert.Equal(3, move.Holders.LevelUp[0].No);
    }

    [Fact]
    public void MoveCatalog_ResolveHandlesSuffixAndSearchFilters()
    {
        var catalog = new MoveCatalog(_env.DataRoot, null);

        Assert.Equal(89, catalog.Resolve("猛撞*")?.No);
        Assert.Equal(89, catalog.Resolve("Take Down")?.No);

        var filtered = catalog.Search(new MoveQuery { Type = "一般", PowerMin = 80 });
        Assert.Equal(89, Assert.Single(filtered.Items).No);

        var byFlag = catalog.Search(new MoveQuery { Flag = "受守住影响" });
        Assert.Equal(89, Assert.Single(byFlag.Items).No);
    }

    [Fact]
    public void AbilityCatalog_LoadsMechanicsAndHolders()
    {
        var catalog = new AbilityCatalog(_env.DataRoot, null);
        var ability = catalog.Get("茂盛");

        Assert.NotNull(ability);
        Assert.True(ability!.HasDetail);
        Assert.Contains("HP≤1/3", ability.Effect);
        Assert.Contains("可以被交换", ability.BasicInfo);
        Assert.Single(ability.Pokemon);
        Assert.Equal("妙蛙花", ability.Pokemon[0].Name);
        Assert.Equal(1, catalog.Search(new AbilityQuery { HasDetail = true }).Total);
    }

    [Fact]
    public void ItemCatalog_ResolvesNamesAndCategories()
    {
        var catalog = new ItemCatalog(_env.DataRoot, null);
        var potion = catalog.Resolve("Potion");

        Assert.NotNull(potion);
        Assert.Equal("伤药", potion!.NameZh);
        Assert.Contains("回复道具", potion.CategoryPath);
        Assert.Contains("回复20HP", potion.Description);
        Assert.Equal("伤药", catalog.Resolve("伤药")?.NameZh);
        Assert.Equal(2, catalog.Search(new ItemQuery { Category = "回复道具" }).Total);
    }
}
