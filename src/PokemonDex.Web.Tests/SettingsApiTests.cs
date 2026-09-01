using System.Text;
using System.Text.Json;
using PokemonDex.Core.Store;
using Xunit;

namespace PokemonDex.Web.Tests;

/// <summary>
/// 设置与一键更新接口：AI 配置读写、update-all（跳过下载的确定性路径）、派生重算。
/// </summary>
[Collection("api")]
public class SettingsApiTests(CustomWebApplicationFactory factory)
{
    private HttpClient Client => factory.CreateClient();

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        var text = await resp.Content.ReadAsStringAsync();
        return JsonDocument.Parse(text).RootElement;
    }

    private static StringContent JsonBody(object obj) =>
        new(JsonSerializer.Serialize(obj), Encoding.UTF8, "application/json");

    [Fact]
    public async Task Status_ReportsAiProviderAndCacheCount()
    {
        var s = await JsonAsync(await Client.GetAsync("/api/settings/status"));
        Assert.Equal("ollama", s.GetProperty("aiProvider").GetString());
        Assert.True(s.TryGetProperty("coverageCacheCount", out _));
    }

    [Fact]
    public async Task AiConfig_SaveLoadClear()
    {
        // 配置 stepfun + key
        var resp = await Client.PostAsync("/api/settings/ai-config", JsonBody(new
        {
            provider = "stepfun",
            apiKey = "sk-test-123",
            model = "step-3.7-flash",
        }));
        Assert.True(resp.IsSuccessStatusCode);

        var cfg = await JsonAsync(await Client.GetAsync("/api/settings/ai-config"));
        Assert.Equal("stepfun", cfg.GetProperty("provider").GetString());
        Assert.True(cfg.GetProperty("hasKey").GetBoolean());
        Assert.Equal("step-3.7-flash", cfg.GetProperty("model").GetString());
        // Key 本体绝不回传
        Assert.False(cfg.TryGetProperty("apiKey", out _));

        // 状态里只回 hasKey
        var status = await JsonAsync(await Client.GetAsync("/api/settings/status"));
        Assert.True(status.GetProperty("aiKeyConfigured").GetBoolean());

        // 空串 = 清除
        await Client.PostAsync("/api/settings/ai-config", JsonBody(new { apiKey = "" }));
        var cleared = await JsonAsync(await Client.GetAsync("/api/settings/ai-config"));
        Assert.False(cleared.GetProperty("hasKey").GetBoolean());

        // 非法 provider 拒绝
        var bad = await Client.PostAsync("/api/settings/ai-config", JsonBody(new { provider = "openai" }));
        Assert.False(bad.IsSuccessStatusCode);

        // 还原默认
        await Client.PostAsync("/api/settings/ai-config", JsonBody(new { provider = "ollama" }));
    }

    [Fact]
    public async Task UpdateAll_SkipDownload_RunsImportAndDerive()
    {
        var resp = await Client.PostAsync("/api/settings/update-all", JsonBody(new { skipDownload = true }));
        Assert.True(resp.IsSuccessStatusCode);
        var json = await JsonAsync(resp);
        Assert.True(json.GetProperty("ok").GetBoolean());

        var stages = json.GetProperty("stages").EnumerateArray().ToList();
        Assert.Contains(stages, s => s.GetProperty("stage").GetString() == "import" && s.GetProperty("ok").GetBoolean());
        var derive = stages.Single(s => s.GetProperty("stage").GetString() == "derive");
        Assert.Contains("相克矩阵", derive.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Coverage_PersistsAcrossRequests()
    {
        // 同参数调用两次打击面接口：第一次写入缓存，第二次直接命中（结果一致）
        var body = JsonBody(new { attackerNo = 25, moveNos = new int?[] { 85 } });
        var r1 = await (await Client.PostAsync("/api/battle/coverage", body)).Content.ReadAsStringAsync();
        var r2 = await (await Client.PostAsync("/api/battle/coverage", body)).Content.ReadAsStringAsync();
        Assert.Equal(r1, r2);
        using var doc = JsonDocument.Parse(r2);
        Assert.True(doc.RootElement.GetProperty("total").GetInt32() > 0);
        Assert.Contains(doc.RootElement.GetProperty("targets").EnumerateArray(),
            t => t.GetProperty("NameZh").GetString() == "杰尼龟");
    }
}
