using System.Text.Json;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Ai;
using PokemonDex.Core.Store;
using PokemonDex.Web.Controllers;
using Xunit;

namespace PokemonDex.Web.Tests;

/// <summary>Agent 思考流与工具结果缓存测试。</summary>
[Collection("api")]
public class AgentStreamTests
{
    private readonly CustomWebApplicationFactory _factory;

    public AgentStreamTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        factory.CreateClient(); // 触发宿主启动 + 自动导入夹具数据
    }

    private ChatController NewController()
    {
        var connStr = new SqliteConnectionStringBuilder { DataSource = _factory.DbPath }.ConnectionString;
        return new ChatController(new NullAssistantProvider(), new DerivedStore(connStr));
    }

    // <think> 标签被流式切块打断时，仍要正确路由思考与正文
    [Fact]
    public void ThinkFilter_SplitsTagsAcrossChunks()
    {
        var f = new ChatController.ThinkStreamFilter();
        var outs = new List<(bool Think, string Text)>();
        foreach (var chunk in new[] { "<thi", "nk>思考过程</th", "ink>最终答案" })
            outs.AddRange(f.Feed(chunk));
        outs.AddRange(f.Flush());

        Assert.Equal("思考过程", string.Concat(outs.Where(o => o.Think).Select(o => o.Text)));
        Assert.Equal("最终答案", string.Concat(outs.Where(o => !o.Think).Select(o => o.Text)));
    }

    // 无标签的正文（含孤立 '<' 字符）必须原样通过
    [Fact]
    public void ThinkFilter_NoTags_Passthrough()
    {
        var f = new ChatController.ThinkStreamFilter();
        var outs = new List<(bool Think, string Text)>();
        foreach (var chunk in new[] { "你好", "世<", "界>" })
            outs.AddRange(f.Feed(chunk));
        outs.AddRange(f.Flush());

        Assert.Equal("你好世<界>", string.Concat(outs.Select(o => o.Text)));
        Assert.All(outs, o => Assert.False(o.Think));
    }

    [Fact]
    public void ThinkFilter_UnclosedThink_AllGoesToThinking()
    {
        var f = new ChatController.ThinkStreamFilter();
        var outs = new List<(bool Think, string Text)>();
        foreach (var chunk in new[] { "<think>", "一直在思考" })
            outs.AddRange(f.Feed(chunk));
        outs.AddRange(f.Flush());

        Assert.Equal("一直在思考", string.Concat(outs.Where(o => o.Think).Select(o => o.Text)));
        Assert.DoesNotContain(outs, o => !o.Think && o.Text.Length > 0);
    }

    // AI 工具 calc_coverage 的结果应写入打击面缓存（数据更新清空后重算）
    [Fact]
    public void CalcCoverage_Result_PersistedToCache()
    {
        var ctrl = NewController();
        var result = ctrl.ExecuteTool("calc_coverage",
            JsonSerializer.SerializeToElement(new { attackerNo = 25, moveNos = new[] { 85 } }));

        Assert.Contains("打击面", result);
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _factory.DbPath }.ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM coverage_cache";
        var cnt = Convert.ToInt32(cmd.ExecuteScalar());
        Assert.True(cnt > 0, $"count=0, result={result}");
    }
}
