using System.Text.Json;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using PokemonDex.Core.Reference;
using PokemonDex.Core.Tests.Helpers;
using Xunit;

namespace PokemonDex.Core.Tests;

public class MovesetNormalizerTests : IDisposable
{
    private readonly TestEnvironment _env;

    public MovesetNormalizerTests()
    {
        _env = new TestEnvironment();
        var moves = new object[]
        {
            new { id = "33", name_zh = "撞击", name_jp = "たいあたり", name_en = "Tackle", type = "一般", category = "物理", power = "40", accuracy = "100", pp = "35", description = "撞击对手。", generation = 1 },
            new { id = "85", name_zh = "十万伏特", name_jp = "10まんボルト", name_en = "Thunderbolt", type = "电", category = "特殊", power = "90", accuracy = "100", pp = "15", description = "强力电击。", generation = 1 },
            new { id = "86", name_zh = "电磁波", name_jp = "でんじは", name_en = "Thunder Wave", type = "电", category = "变化", power = "—", accuracy = "90", pp = "20", description = "使对手麻痹。", generation = 1 },
            new { id = "1", name_zh = "拍击", name_jp = "はたく", name_en = "Pound", type = "一般", category = "物理", power = "40", accuracy = "100", pp = "35", description = "拍打对手。", generation = 1 },
        };
        File.WriteAllText(Path.Combine(_env.DataRoot, "move_list.json"),
            JsonSerializer.Serialize(moves));
    }

    public void Dispose() => _env.Dispose();

    private MoveCatalog Catalog() => new(_env.DataRoot, null);

    private static PokemonDetail Detail() => new()
    {
        Summary = new PokedexEntry { NationalNo = 25, NameZh = "皮卡丘", Types = new[] { "电" } },
        Forms =
        {
            new PokemonForm { Name = "皮卡丘", Key = "皮卡丘", Types = new[] { "电" } },
            new PokemonForm { Name = "换装皮卡丘", Key = "换装皮卡丘", Types = new[] { "电" } }
        },
        LearnableMoves =
        {
            new MoveEntry { Name = "撞击*", Form = "一般", Power = "40", Category = "物理", Accuracy = "100", Pp = "35" },
            new MoveEntry { Name = "电磁波", Form = "一般", Power = "—", Category = "变化", Pp = "20" }
        },
        MachineMoves =
        {
            new MoveEntry { Name = "十万伏特（招式学习器）", Form = "皮卡丘", Power = "90", Category = "特殊", Pp = "15" }
        }
    };

    [Fact]
    public void Normalize_ResolvesMovesAndPreservesStatusMoves()
    {
        var detail = Detail();

        MovesetNormalizer.Normalize(detail, Catalog(), null);

        var tackle = detail.LearnableMoves.First(m => m.Name == "撞击");
        Assert.Equal(33, tackle.MoveNo);
        Assert.Equal("一般", tackle.Type);
        Assert.True(tackle.IsDamaging);
        Assert.Equal(40, tackle.PowerValue);
        Assert.Contains("level-up", tackle.Sources);
        Assert.Contains("皮卡丘", tackle.FormKeys);

        var wave = detail.LearnableMoves.First(m => m.Name == "电磁波");
        Assert.Equal(86, wave.MoveNo);
        Assert.False(wave.IsDamaging);
        Assert.Equal(0, wave.PowerValue);
        Assert.Equal("变化", wave.Category);

        var thunderbolt = Assert.Single(detail.MachineMoves);
        Assert.Equal(85, thunderbolt.MoveNo);
        Assert.Equal("十万伏特", thunderbolt.Name);
        Assert.Contains("machine", thunderbolt.Sources);
        Assert.Contains("电", thunderbolt.Type);
    }

    [Fact]
    public void Normalize_MergesRawEntriesSourcesAndParents()
    {
        var detail = Detail();
        var raw = new RawLearnsetBundle(
            new List<RawLearnsetMove>
            {
                new("一般", "撞击", "1", null, "40", "100", "35", new List<string>()),
                new("一般", "拍击", "1", null, "40", "100", "35", new List<string> { "妙蛙种子" })
            },
            new List<RawLearnsetMove>(),
            new List<RawLearnsetMove>());

        MovesetNormalizer.Normalize(detail, Catalog(), raw);

        Assert.Single(detail.LearnableMoves, m => m.Name == "撞击");
        var pound = detail.LearnableMoves.First(m => m.Name == "拍击");
        Assert.Equal(1, pound.MoveNo);
        Assert.Contains("妙蛙种子", pound.Parents);
        Assert.Contains("level-up", pound.Sources);
    }

    [Fact]
    public void Normalize_DeduplicatesSameMoveWithinList()
    {
        var list = new List<MoveEntry>
        {
            new() { Name = "撞击", Form = "一般", Power = "40", Category = "物理", Sources = new() { "level-up" } },
            new() { Name = "撞击", Form = "一般", Power = "40", Category = "物理", Sources = new() { "machine" } }
        };
        var detail = new PokemonDetail
        {
            Summary = new PokedexEntry { NationalNo = 25, NameZh = "皮卡丘" },
            Forms = { new PokemonForm { Name = "皮卡丘", Key = "皮卡丘" } },
            LearnableMoves = list
        };

        MovesetNormalizer.Normalize(detail, Catalog(), null);

        var only = Assert.Single(detail.LearnableMoves);
        Assert.Contains("level-up", only.Sources);
        Assert.Contains("machine", only.Sources);
    }
}
