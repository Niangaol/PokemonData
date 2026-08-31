using PokemonDex.Core.Store;
using PokemonDex.Core.Tests.Helpers;
using Xunit;

namespace PokemonDex.Core.Tests;

public class SqliteUserStoreTests : IDisposable
{
    private readonly TestEnvironment _env;
    private readonly SqliteUserStore _store;

    public SqliteUserStoreTests()
    {
        _env = new TestEnvironment();
        _store = new SqliteUserStore(_env.ConnectionString);
    }

    public void Dispose() => _env.Dispose();

    [Fact]
    public void Favorites_ToggleLifecycle()
    {
        Assert.False(_store.IsFavorite(1));
        Assert.Null(_store.GetFavoriteTime(1));

        _store.ToggleFavorite(1);
        Assert.True(_store.IsFavorite(1));
        Assert.NotNull(_store.GetFavoriteTime(1));

        _store.ToggleFavorite(1);
        Assert.False(_store.IsFavorite(1));
        Assert.Null(_store.GetFavoriteTime(1));
    }

    [Fact]
    public void Tags_Crud()
    {
        _store.AddTag("神兽");
        _store.AddTag("可爱");
        Assert.Equal(new[] { "可爱", "神兽" }, _store.GetTags().OrderBy(x => x).ToArray());

        _store.RenameTag("神兽", "传说");
        Assert.DoesNotContain("神兽", _store.GetTags());
        Assert.Contains("传说", _store.GetTags());
    }

    [Fact]
    public void PokemonTags_SetGetAndQuery()
    {
        _store.SetPokemonTags(150, new[] { "神兽", "传说" });
        _store.SetPokemonTags(1, new[] { "神兽" });

        Assert.Equal(new[] { "传说", "神兽" }, _store.GetPokemonTags(150).OrderBy(x => x).ToArray());
        Assert.Equal(new[] { 1, 150 }, _store.GetPokemonIdsByTag("神兽").ToArray());
        Assert.Single(_store.GetPokemonIdsByTag("传说"));

        // 覆盖式设置
        _store.SetPokemonTags(150, new[] { "超能力" });
        Assert.Equal(new[] { "超能力" }, _store.GetPokemonTags(150).ToArray());

        // 删除标签会同时清理关联
        _store.DeleteTag("超能力");
        Assert.Empty(_store.GetPokemonTags(150));
        Assert.Empty(_store.GetPokemonIdsByTag("超能力"));
    }

    [Fact]
    public void Notes_SetAndGet()
    {
        Assert.Null(_store.GetNote(1));

        _store.SetNote(1, "我的初始伙伴");
        Assert.Equal("我的初始伙伴", _store.GetNote(1));

        _store.SetNote(1, "更新后的备注");
        Assert.Equal("更新后的备注", _store.GetNote(1));
    }

    [Fact]
    public void Settings_SetAndGet()
    {
        Assert.Null(_store.GetSetting("source_sha"));

        _store.SetSetting("source_sha", "abc123");
        Assert.Equal("abc123", _store.GetSetting("source_sha"));

        _store.SetSetting("source_sha", "def456");
        Assert.Equal("def456", _store.GetSetting("source_sha"));

        _store.SetSetting("source_sha", null);
        Assert.Null(_store.GetSetting("source_sha"));
    }
}
