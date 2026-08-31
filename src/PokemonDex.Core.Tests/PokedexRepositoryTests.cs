using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using PokemonDex.Core.Store;
using PokemonDex.Core.Tests.Helpers;
using Xunit;

namespace PokemonDex.Core.Tests;

public class PokedexRepositoryTests : IDisposable
{
    private readonly TestEnvironment _env;
    private readonly PokedexRepository _repo;

    public PokedexRepositoryTests()
    {
        _env = new TestEnvironment();
        new DataImporter(_env.DataRoot, _env.ConnectionString).ImportAsync().GetAwaiter().GetResult();
        _repo = new PokedexRepository(_env.ConnectionString);
    }

    public void Dispose() => _env.Dispose();

    private PagedResult<PokedexEntry> Query(PokedexQuery q) => _repo.Query(q);

    [Fact]
    public void Query_NoFilter_ReturnsAll()
    {
        var result = Query(new PokedexQuery { PageSize = 100 });
        Assert.Equal(7, result.Total);
        Assert.Equal(7, result.Items.Count);
        Assert.Equal(1, result.Items[0].NationalNo);
        Assert.Equal(152, result.Items[^1].NationalNo);
    }

    [Theory]
    [InlineData("妙蛙", new[] { 1, 2, 3 })]
    [InlineData("charm", new[] { 4 })]           // 英文名
    [InlineData("ピカ", new[] { 25 })]           // 日文名
    [InlineData("0002", new[] { 2 })]            // 编号字符串
    [InlineData("25", new[] { 25 })]             // 编号数值
    public void Query_TextSearch_FindsMatches(string text, int[] expectedNos)
    {
        var result = Query(new PokedexQuery { Text = text, PageSize = 100 });
        Assert.Equal(expectedNos.OrderBy(x => x).ToArray(),
            result.Items.Select(i => i.NationalNo).OrderBy(x => x).ToArray());
    }

    [Fact]
    public void Query_TextSearch_NoMatch_ReturnsEmpty()
    {
        var result = Query(new PokedexQuery { Text = "不存在的名字xyz", PageSize = 100 });
        Assert.Equal(0, result.Total);
        Assert.Empty(result.Items);
    }

    [Fact]
    public void Query_TypeFilter_AnyOf()
    {
        var result = Query(new PokedexQuery { Types = new[] { "草" }, PageSize = 100 });
        Assert.Equal(new[] { 1, 2, 3, 152 }, result.Items.Select(i => i.NationalNo).OrderBy(x => x).ToArray());

        var multi = Query(new PokedexQuery { Types = new[] { "火", "电" }, PageSize = 100 });
        Assert.Equal(new[] { 4, 25 }, multi.Items.Select(i => i.NationalNo).OrderBy(x => x).ToArray());
    }

    [Fact]
    public void Query_GenFilter()
    {
        var result = Query(new PokedexQuery { Gens = new[] { 2 }, PageSize = 100 });
        Assert.Equal(new[] { 152 }, result.Items.Select(i => i.NationalNo).ToArray());

        var multi = Query(new PokedexQuery { Gens = new[] { 1, 2 }, PageSize = 100 });
        Assert.Equal(7, multi.Total);
    }

    [Fact]
    public void Query_FavoritesOnly()
    {
        var store = new SqliteUserStore(_env.ConnectionString);
        store.ToggleFavorite(1);

        var result = Query(new PokedexQuery { FavoritesOnly = true, PageSize = 100 });
        Assert.Equal(new[] { 1 }, result.Items.Select(i => i.NationalNo).ToArray());
        Assert.True(result.Items[0].IsFavorite);

        // 计数也要正确（此前 COUNT 查询缺 JOIN 的 bug）
        Assert.Equal(1, _repo.Count(new PokedexQuery { FavoritesOnly = true }));
    }

    [Fact]
    public void Query_TagFilter()
    {
        var store = new SqliteUserStore(_env.ConnectionString);
        store.SetPokemonTags(150, new[] { "神兽" });

        var result = Query(new PokedexQuery { Tag = "神兽", PageSize = 100 });
        Assert.Equal(new[] { 150 }, result.Items.Select(i => i.NationalNo).ToArray());
        Assert.Equal(1, _repo.Count(new PokedexQuery { Tag = "神兽" }));
    }

    [Fact]
    public void Query_Sort_ByStatTotalDesc()
    {
        var result = Query(new PokedexQuery { SortBy = "stat_total", Descending = true, PageSize = 100 });
        Assert.Equal(150, result.Items[0].NationalNo); // 680
        Assert.Equal(3, result.Items[1].NationalNo);   // 525
    }

    [Fact]
    public void Query_Sort_ByHeightAsc()
    {
        var result = Query(new PokedexQuery { SortBy = "height", PageSize = 100 });
        Assert.Equal(25, result.Items[0].NationalNo); // 0.4m
    }

    [Fact]
    public void Query_Sort_ByWeightAsc()
    {
        var result = Query(new PokedexQuery { SortBy = "weight", PageSize = 100 });
        Assert.Equal(25, result.Items[0].NationalNo); // 6.0kg
    }

    [Fact]
    public void Query_Sort_ByCatchRateAsc()
    {
        var result = Query(new PokedexQuery { SortBy = "catch_rate", PageSize = 100 });
        Assert.Equal(150, result.Items[0].NationalNo); // 3（0.4%）
    }

    [Fact]
    public void Query_Sort_ByNameEnAsc()
    {
        var result = Query(new PokedexQuery { SortBy = "name_en", PageSize = 100 });
        Assert.Equal("Bulbasaur", result.Items[0].NameEn);
        Assert.Equal(1, result.Items[0].NationalNo);
    }

    [Fact]
    public void Query_Sort_ByFavoriteTime_PutsFavoritesFirst()
    {
        var store = new SqliteUserStore(_env.ConnectionString);
        store.ToggleFavorite(25);
        store.ToggleFavorite(1);

        var result = Query(new PokedexQuery { SortBy = "favorite_time", Descending = true, PageSize = 100 });
        // 最近收藏的 1 应排最前
        Assert.Equal(1, result.Items[0].NationalNo);
        Assert.Equal(25, result.Items[1].NationalNo);
        // 未收藏排最后
        Assert.False(result.Items[^1].IsFavorite);
    }

    [Fact]
    public void Query_Pagination()
    {
        var result = Query(new PokedexQuery { Page = 2, PageSize = 3, SortBy = "no" });
        Assert.Equal(7, result.Total);
        Assert.Equal(3, result.Items.Count);
        Assert.Equal(new[] { 4, 25, 150 }, result.Items.Select(i => i.NationalNo).ToArray());
    }

    [Fact]
    public void Query_InvalidSortKey_FallsBackToNo()
    {
        var result = Query(new PokedexQuery { SortBy = "bogus", PageSize = 100 });
        Assert.Equal(1, result.Items[0].NationalNo);
    }

    [Fact]
    public void Count_MatchesFiltered()
    {
        Assert.Equal(7, _repo.Count());
        Assert.Equal(3, _repo.Count(new PokedexQuery { Text = "妙蛙" }));
        Assert.Equal(4, _repo.Count(new PokedexQuery { Types = new[] { "草" } }));
    }

    [Fact]
    public void GetDetail_ReturnsFullDetail()
    {
        var detail = _repo.GetDetail(1);
        Assert.NotNull(detail);
        Assert.Equal("妙蛙种子", detail!.Summary.NameZh);
        Assert.Equal(1, detail.Summary.NationalNo);

        Assert.NotEmpty(detail.Forms);
        Assert.Equal("妙蛙种子", detail.Forms[0].Name);
        Assert.Equal(new[] { "草", "毒" }, detail.Forms[0].Types);
        Assert.Equal(2, detail.Forms[0].Abilities.Count);

        Assert.NotEmpty(detail.Stats);
        Assert.Equal(45, detail.Stats[0].Hp);
        Assert.Equal(318, detail.Stats[0].Total);

        Assert.Equal(18, detail.TypeEffectiveness[0].Data.Length);
        Assert.Contains(detail.TypeEffectiveness[0].Data, e => e.Type == "火" && e.Damage == 2.0);
        Assert.Contains(detail.TypeEffectiveness[0].Data, e => e.Type == "草" && e.Damage == 0.5);

        Assert.Single(detail.EvolutionChains);
        Assert.Equal(3, detail.EvolutionChains[0].Length);
        Assert.Equal("妙蛙草", detail.EvolutionChains[0][1].Name);
        Assert.Equal("妙蛙种子", detail.EvolutionChains[0][1].From);

        Assert.NotEmpty(detail.PokedexEntries);
        Assert.NotEmpty(detail.LearnableMoves);
        Assert.NotEmpty(detail.MachineMoves);
        Assert.NotEmpty(detail.EggMoves);
        Assert.Equal("杰尼龟", detail.EggMoves[0].Parents[0]);

        Assert.NotEmpty(detail.HomeImages);
        Assert.False(string.IsNullOrEmpty(detail.Description));
        Assert.False(string.IsNullOrEmpty(detail.Profile));
    }

    [Fact]
    public void GetDetail_ReflectsFavoriteState()
    {
        var store = new SqliteUserStore(_env.ConnectionString);
        store.ToggleFavorite(3);

        var detail = _repo.GetDetail(3);
        Assert.NotNull(detail);
        Assert.True(detail!.Summary.IsFavorite);

        store.ToggleFavorite(3);
        Assert.False(_repo.GetDetail(3)!.Summary.IsFavorite);
    }

    [Fact]
    public void GetDetail_NotExists_ReturnsNull()
    {
        Assert.Null(_repo.GetDetail(9999));
    }
}
