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

    // ---- 工具调用解析：三种格式 ----

    [Fact]
    public void ExtractToolCalls_StandardFormat()
    {
        var calls = ChatController.ExtractToolCalls("我先查询。<tool>{\"name\":\"get_pokemon\",\"args\":{\"no\":6}}</tool>然后计算。");
        Assert.Single(calls);
        Assert.Equal("get_pokemon", calls[0].Name);
        Assert.Equal(6, calls[0].Args.GetProperty("no").GetInt32());
    }

    [Fact]
    public void ExtractToolCalls_HermesJsonFormat()
    {
        // 云端模型的原生 tool_call 格式（JSON arguments）
        var text = """
            <tool_call>
            {"name": "calc_damage", "arguments": {"attackerNo": 6, "moveNo": 52, "defenderNo": 9}}
            </tool_call>
            """;
        var calls = ChatController.ExtractToolCalls(text);
        Assert.Single(calls);
        Assert.Equal("calc_damage", calls[0].Name);
        Assert.Equal(52, calls[0].Args.GetProperty("moveNo").GetInt32());
    }

    [Fact]
    public void ExtractToolCalls_XmlParameterFormat()
    {
        // 实测用户截图中模型输出的 XML 参数式
        var text = """
            <tool_call>
            <function=get_pokemon>
            <parameter=no>
            6
            </parameter>
            </function>
            </tool_call>
            <tool_call>
            <function=search_move>
            <parameter=q>
            日光术
            </parameter>
            </function>
            </tool_call>
            """;
        var calls = ChatController.ExtractToolCalls(text);
        Assert.Equal(2, calls.Count);
        Assert.Equal("get_pokemon", calls[0].Name);
        Assert.Equal("6", calls[0].Args.GetProperty("no").GetString()); // XML 参数式产出字符串值
        Assert.Equal("search_move", calls[1].Name);
        Assert.Equal("日光术", calls[1].Args.GetProperty("q").GetString());
    }

    [Fact]
    public void ExtractToolCalls_FlatArgsAndMalformed()
    {
        // 扁平参数 + 缺右括号，均应容错
        var calls = ChatController.ExtractToolCalls("<tool>{\"name\":\"get_pokemon\",\"no\":25}</tool>");
        Assert.Single(calls);
        Assert.Equal(25, calls[0].Args.GetProperty("no").GetInt32());

        var calls2 = ChatController.ExtractToolCalls("<tool_call>{\"name\":\"get_move\",\"args\":{\"no\":85}</tool_call>");
        Assert.Single(calls2);
        Assert.Equal("get_move", calls2[0].Name);
        Assert.Equal(85, calls2[0].Args.GetProperty("no").GetInt32());
    }

    [Fact]
    public void ExtractToolCalls_MixedWithText_AndNoFalsePositive()
    {
        var text = "分析：<tool>{\"name\":\"type_effect\",\"args\":{\"atkType\":\"电\",\"defTypes\":[\"水\"]}}</tool>结论。";
        var calls = ChatController.ExtractToolCalls(text);
        Assert.Single(calls);
        Assert.Equal("type_effect", calls[0].Name);

        // 无工具调用的普通文本
        Assert.Empty(ChatController.ExtractToolCalls("普通回答，没有调用。"));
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
