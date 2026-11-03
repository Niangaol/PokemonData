using System.Text.Json;
using Xunit;

namespace PokemonDex.Web.Tests;

[Collection("api")]
public class ReferenceApiTests(CustomWebApplicationFactory factory)
{
    private HttpClient Client => factory.CreateClient();

    private async Task<JsonElement> GetJson(string url)
    {
        var resp = await Client.GetAsync(url);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    [Fact]
    public async Task Moves_ListReturnsBasicDataAndNoteWhenDetailsMissing()
    {
        var root = await GetJson("/api/reference/moves?pageSize=200");

        Assert.Equal(11, root.GetProperty("total").GetInt32());
        Assert.Contains("基础", root.GetProperty("note").GetString());
        var thunderbolt = root.GetProperty("items").EnumerateArray()
            .First(x => x.GetProperty("no").GetInt32() == 85);
        Assert.Equal("十万伏特", thunderbolt.GetProperty("nameZh").GetString());
        Assert.Equal("电", thunderbolt.GetProperty("type").GetString());
        Assert.Equal(90, thunderbolt.GetProperty("power").GetInt32());
        Assert.False(thunderbolt.GetProperty("hasDetail").GetBoolean());
    }

    [Fact]
    public async Task Move_DetailHasFallbackNoteAndNoHolders()
    {
        var root = await GetJson("/api/reference/moves/85");

        Assert.Equal("十万伏特", root.GetProperty("nameZh").GetString());
        Assert.Equal(90, root.GetProperty("power").GetInt32());
        Assert.False(root.GetProperty("hasDetail").GetBoolean());
        Assert.Contains("基础数据", root.GetProperty("note").GetString());
        Assert.Equal(0, root.GetProperty("holderCount").GetInt32());
    }

    [Fact]
    public async Task Abilities_ListAndDetailReturnDescriptions()
    {
        var list = await GetJson("/api/reference/abilities?pageSize=100");
        Assert.Equal(2, list.GetProperty("total").GetInt32());
        var first = list.GetProperty("items")[0];
        var id = first.GetProperty("id").GetString();
        Assert.False(string.IsNullOrWhiteSpace(first.GetProperty("description").GetString()));

        var detail = await GetJson("/api/reference/abilities/" + id);
        Assert.False(string.IsNullOrWhiteSpace(detail.GetProperty("description").GetString()));
        Assert.Contains("短描述", detail.GetProperty("note").GetString());
    }

    [Fact]
    public async Task Items_ListReturnsCategoryAndDescriptions()
    {
        var root = await GetJson("/api/reference/items?pageSize=100");

        Assert.Equal(2, root.GetProperty("total").GetInt32());
        var potion = root.GetProperty("items").EnumerateArray()
            .First(x => x.GetProperty("nameZh").GetString() == "伤药");
        Assert.Contains("回复道具", potion.GetProperty("categoryPath").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("回复20HP", potion.GetProperty("description").GetString());
    }

    [Fact]
    public async Task CombatOptions_ExposeSharedModifierCatalog()
    {
        var root = await GetJson("/api/reference/combat-options");

        Assert.Equal("3", root.GetProperty("engineVersion").GetString());
        Assert.True(root.GetProperty("abilities").GetArrayLength() >= 40);
        Assert.True(root.GetProperty("items").GetArrayLength() >= 10);
        Assert.True(root.GetProperty("natures").GetArrayLength() >= 20);
        Assert.True(root.GetProperty("weathers").GetArrayLength() >= 4);
        Assert.True(root.GetProperty("terrains").GetArrayLength() >= 4);
    }
}
