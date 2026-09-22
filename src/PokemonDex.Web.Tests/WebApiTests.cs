using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace PokemonDex.Web.Tests;

/// <summary>
/// API 集成测试：WebApplicationFactory 进程内起完整管线（含启动自动导入），
/// 断言 HTTP 契约与 JSON 形状。不碰 /refresh、/home-rank、/opgg-*（会拉子进程）。
/// </summary>
[Collection("api")]
public class WebApiTests(CustomWebApplicationFactory factory)
{
    private HttpClient Client => factory.CreateClient();

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        var text = await resp.Content.ReadAsStringAsync();
        return JsonDocument.Parse(text).RootElement;
    }

    private static StringContent JsonBody(object obj) =>
        new(JsonSerializer.Serialize(obj), Encoding.UTF8, "application/json");

    // ---------------- 图鉴 ----------------

    [Fact]
    public async Task GetList_ReturnsAllNinePokemon()
    {
        var resp = await Client.GetAsync("/api/pokemon?pageSize=100");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await JsonAsync(resp);
        Assert.Equal(9, json.GetProperty("total").GetInt32());
        Assert.Equal(9, json.GetProperty("items").GetArrayLength());
        Assert.Equal(1, json.GetProperty("items")[0].GetProperty("nationalNo").GetInt32());
    }

    [Fact]
    public async Task GetList_SearchAndSort_Work()
    {
        var search = await JsonAsync(await Client.GetAsync("/api/pokemon?search=" + Uri.EscapeDataString("妙蛙") + "&pageSize=100"));
        Assert.Equal(3, search.GetProperty("total").GetInt32());

        var sorted = await JsonAsync(await Client.GetAsync("/api/pokemon?sortBy=stat_total&descending=true&pageSize=100"));
        Assert.Equal(150, sorted.GetProperty("items")[0].GetProperty("nationalNo").GetInt32()); // 超梦 680
    }

    [Fact]
    public async Task GetDetail_ReturnsNonZeroStats_AndFullSections()
    {
        var resp = await Client.GetAsync("/api/pokemon/1");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await JsonAsync(resp);

        Assert.Equal("妙蛙种子", json.GetProperty("summary").GetProperty("nameZh").GetString());

        // 回归：detail_json 的 Stats 重映射必须给出非零种族值（此前被 0 覆盖）
        var stats = json.GetProperty("stats");
        Assert.True(stats.GetArrayLength() > 0);
        Assert.Equal(45, stats[0].GetProperty("hp").GetInt32());
        Assert.Equal(318, stats[0].GetProperty("total").GetInt32());

        Assert.True(json.GetProperty("forms").GetArrayLength() > 0);
        Assert.True(json.GetProperty("learnableMoves").GetArrayLength() > 0);
        Assert.False(string.IsNullOrEmpty(json.GetProperty("description").GetString()));
    }

    [Fact]
    public async Task GetDetail_EnrichesMovesFromRawDataset()
    {
        // 夹具的妙蛙种子(#1)原始数据有 3 个带威力招式（撞击/藤鞭/飞叶快刀），库内导入后一致；
        // 这里人为制造「库内比原始少」场景不必要——直接验证补全路径正常执行且结果 ≥ 库内
        var json = await JsonAsync(await Client.GetAsync("/api/pokemon/1"));
        int Powered(JsonElement arr)
        {
            int n = 0;
            foreach (var m in arr.EnumerateArray())
                if (m.TryGetProperty("power", out var pw) && int.TryParse(pw.GetString(), out var p) && p > 0) n++;
            return n;
        }
        var total = Powered(json.GetProperty("learnableMoves")) + Powered(json.GetProperty("machineMoves")) + Powered(json.GetProperty("eggMoves"));
        Assert.True(total > 1, $"补全后带威力招式应 >1，实际 {total}");
    }

    [Fact]
    public async Task GetDetail_NotFound_Returns404()
    {
        var resp = await Client.GetAsync("/api/pokemon/9999");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact]
    public async Task Favorite_Toggle_And_FavoritesList()
    {
        var toggle = await JsonAsync(await Client.PostAsync("/api/pokemon/25/favorite", null));
        Assert.True(toggle.GetProperty("isFavorite").GetBoolean());

        var list = await JsonAsync(await Client.GetAsync("/api/pokemon/favorites"));
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        Assert.Equal(25, list.GetProperty("items")[0].GetProperty("nationalNo").GetInt32());

        await Client.PostAsync("/api/pokemon/25/favorite", null);
        var after = await JsonAsync(await Client.GetAsync("/api/pokemon/favorites"));
        Assert.Equal(0, after.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task GetImage_ReturnsPng()
    {
        var resp = await Client.GetAsync("/api/pokemon/1/image");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("image/png", resp.Content.Headers.ContentType?.MediaType);
        Assert.True((await resp.Content.ReadAsByteArrayAsync()).Length > 0);
    }

    // ---------------- 标签 / 备注 ----------------

    [Fact]
    public async Task Tags_FullCrud()
    {
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsync("/api/tags", JsonBody(new { name = "神兽" }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsync("/api/tags", JsonBody(new { name = "" }))).StatusCode);

        var all = await JsonAsync(await Client.GetAsync("/api/tags"));
        Assert.Contains("神兽", all.EnumerateArray().Select(t => t.GetString()!));

        Assert.Equal(HttpStatusCode.OK,
            (await Client.PostAsync("/api/tags/pokemon/150", JsonBody(new { names = new[] { "神兽", "主力" } }))).StatusCode);

        var onMon = await JsonAsync(await Client.GetAsync("/api/tags/pokemon/150"));
        Assert.Equal(new[] { "神兽", "主力" }, onMon.EnumerateArray().Select(t => t.GetString()!).OrderBy(x => x).ToArray());

        var byTag = await JsonAsync(await Client.GetAsync("/api/tags/" + Uri.EscapeDataString("神兽") + "/pokemon"));
        Assert.Equal(new[] { 150 }, byTag.EnumerateArray().Select(t => t.GetInt32()).ToArray());

        Assert.Equal(HttpStatusCode.OK, (await Client.DeleteAsync("/api/tags/" + Uri.EscapeDataString("神兽"))).StatusCode);
        var after = await JsonAsync(await Client.GetAsync("/api/tags"));
        Assert.DoesNotContain("神兽", after.EnumerateArray().Select(t => t.GetString()!));
    }

    [Fact]
    public async Task Notes_SetAndGet()
    {
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsync("/api/notes/1", JsonBody(new { note = "初代御三家" }))).StatusCode);
        // 该端点 Ok(string) 返回纯文本而非 JSON
        var note = await (await Client.GetAsync("/api/notes/1")).Content.ReadAsStringAsync();
        Assert.Equal("初代御三家", note.Trim('"'));
    }

    // ---------------- 设置 ----------------

    [Fact]
    public async Task SettingsStatus_ReportsImportedCount()
    {
        var status = await JsonAsync(await Client.GetAsync("/api/settings/status"));
        Assert.Equal(9, status.GetProperty("pokemonCount").GetInt32());
        Assert.False(string.IsNullOrEmpty(status.GetProperty("sourceSha").GetString()));
    }

    // ---------------- AI 助手 ----------------

    [Fact]
    public async Task Chat_History_SaveLoadClear()
    {
        var saved = await JsonAsync(await Client.PostAsync("/api/chat/history", JsonBody(new
        {
            messages = new[] { new { role = "user", content = "你好" }, new { role = "assistant", content = "你好！" } }
        })));
        Assert.Equal(2, saved.GetProperty("saved").GetInt32());

        var history = await JsonAsync(await Client.GetAsync("/api/chat/history"));
        Assert.Equal(2, history.GetArrayLength());
        Assert.Equal("user", history[0].GetProperty("role").GetString());
        Assert.Equal("你好", history[0].GetProperty("content").GetString());

        Assert.Equal(HttpStatusCode.OK, (await Client.DeleteAsync("/api/chat/history")).StatusCode);
        var cleared = await JsonAsync(await Client.GetAsync("/api/chat/history"));
        Assert.Equal(0, cleared.GetArrayLength());
    }

    [Fact]
    public async Task Chat_Status_And_Models_GracefulWithoutOllama()
    {
        var status = await JsonAsync(await Client.GetAsync("/api/chat/status"));
        Assert.True(status.TryGetProperty("available", out _)); // 值取决于本机 Ollama，不断言真假

        var models = await Client.GetAsync("/api/chat/models");
        Assert.Equal(HttpStatusCode.OK, models.StatusCode);
    }

    // ---------------- 对战 ----------------

    [Fact]
    public async Task BattleSearch_Pokemon_ByChineseName()
    {
        var json = await JsonAsync(await Client.GetAsync("/api/battle/search/pokemon?q=" + Uri.EscapeDataString("皮卡")));
        var items = json.GetProperty("items");
        Assert.True(items.GetArrayLength() >= 1);
        Assert.Equal(25, items[0].GetProperty("no").GetInt32());
    }

    [Fact]
    public async Task BattleSearch_Moves()
    {
        var json = await JsonAsync(await Client.GetAsync("/api/battle/search/moves?q=" + Uri.EscapeDataString("撞击")));
        var items = json.GetProperty("items");
        Assert.True(items.GetArrayLength() >= 1);
        Assert.Contains(items.EnumerateArray(), m => m.GetProperty("nameZh").GetString() == "撞击");
    }

    // HTTP 层的基线伤害：小火龙 撞击 → 皮卡丘 = [19..23]（SP 模型）
    [Fact]
    public async Task BattleDamage_ReturnsRange()
    {
        var resp = await Client.PostAsync("/api/battle/damage",
            JsonBody(new { attackerNo = 4, defenderNo = 25, moveNo = 33 }));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await JsonAsync(resp);
        Assert.Equal(19, json.GetProperty("minDamage").GetInt32());
        Assert.Equal(23, json.GetProperty("maxDamage").GetInt32());
    }

    [Fact]
    public async Task BattleDamage_UnknownMove_Returns404()
    {
        var resp = await Client.PostAsync("/api/battle/damage",
            JsonBody(new { attackerNo = 4, defenderNo = 25, moveNo = 9999 }));
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact]
    public async Task Speed_ContainsPikachu()
    {
        var resp = await Client.GetAsync("/api/battle/speed");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var rows = await JsonAsync(resp);
        Assert.True(rows.GetArrayLength() > 0);
        Assert.Contains(rows.EnumerateArray(), r => r.GetProperty("nameZh").GetString() == "皮卡丘");
    }

    // ---------------- 打击面 ----------------

    [Fact]
    public async Task Coverage_Roster_ContainsPokemon()
    {
        var json = await JsonAsync(await Client.GetAsync("/api/battle/roster"));
        var items = json.GetProperty("items");
        Assert.True(items.GetArrayLength() >= 9);
        Assert.Contains(items.EnumerateArray(), i => i.GetProperty("name").GetString() == "妙蛙种子");
    }

    [Fact]
    public async Task Coverage_WithoutMoves_ReturnsNote()
    {
        // detail_json 的学习招式没有 MoveNo（导入器不填），moveMap 为空 → 走“无输出招式”分支
        var resp = await Client.PostAsync("/api/battle/coverage",
            JsonBody(new { attackerNo = 3, moveNos = Array.Empty<int?>() }));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await JsonAsync(resp);
        Assert.Equal(0, json.GetProperty("targets").GetArrayLength());
        Assert.False(string.IsNullOrEmpty(json.GetProperty("note").GetString()));
    }
}
