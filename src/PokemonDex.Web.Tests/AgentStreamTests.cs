using System.Text.Json;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Ai;
using PokemonDex.Core.Models;
using PokemonDex.Core.Store;
using PokemonDex.Web.Agents;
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
        var f = new AgentProtocol.ThinkStreamFilter();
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
        var f = new AgentProtocol.ThinkStreamFilter();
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
        var f = new AgentProtocol.ThinkStreamFilter();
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
        var calls = AgentProtocol.ExtractToolCalls("我先查询。<tool>{\"name\":\"get_pokemon\",\"args\":{\"no\":6}}</tool>然后计算。");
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
        var calls = AgentProtocol.ExtractToolCalls(text);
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
        var calls = AgentProtocol.ExtractToolCalls(text);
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
        var calls = AgentProtocol.ExtractToolCalls("<tool>{\"name\":\"get_pokemon\",\"no\":25}</tool>");
        Assert.Single(calls);
        Assert.Equal(25, calls[0].Args.GetProperty("no").GetInt32());

        var calls2 = AgentProtocol.ExtractToolCalls("<tool_call>{\"name\":\"get_move\",\"args\":{\"no\":85}</tool_call>");
        Assert.Single(calls2);
        Assert.Equal("get_move", calls2[0].Name);
        Assert.Equal(85, calls2[0].Args.GetProperty("no").GetInt32());
    }

    [Fact]
    public void ExtractToolCalls_MixedWithText_AndNoFalsePositive()
    {
        var text = "分析：<tool>{\"name\":\"type_effect\",\"args\":{\"atkType\":\"电\",\"defTypes\":[\"水\"]}}</tool>结论。";
        var calls = AgentProtocol.ExtractToolCalls(text);
        Assert.Single(calls);
        Assert.Equal("type_effect", calls[0].Name);

        // 无工具调用的普通文本
        Assert.Empty(AgentProtocol.ExtractToolCalls("普通回答，没有调用。"));
    }

    // ---- 截断兜底：max_tokens 用完时标签未闭合也能解析 ----

    [Fact]
    public void ExtractToolCalls_UnclosedTag_StillParses()
    {
        // 输出被截断，<tool> 没有闭合标签，但仍应解析出完整调用
        var calls = AgentProtocol.ExtractToolCalls(
            "<tool>{\"name\":\"type_effect\",\"args\":{\"atkType\":\"电\",\"defTypes\":[\"水\"]}");
        Assert.Single(calls);
        Assert.Equal("type_effect", calls[0].Name);
        Assert.Equal("电", calls[0].Args.GetProperty("atkType").GetString());
        Assert.Equal("水", calls[0].Args.GetProperty("defTypes")[0].GetString());
    }

    [Fact]
    public void ExtractToolCalls_UnclosedTag_TruncatedString()
    {
        // 截断点落在字符串中间（引号数为奇数），应先补右引号再解析出 atkType=="电"
        var calls = AgentProtocol.ExtractToolCalls(
            "<tool>{\"name\":\"type_effect\",\"args\":{\"atkType\":\"电");
        Assert.Single(calls);
        Assert.Equal("type_effect", calls[0].Name);
        Assert.Equal("电", calls[0].Args.GetProperty("atkType").GetString());
    }

    [Fact]
    public void ExtractToolCalls_ClosedAndUnclosed()
    {
        // 一个闭合调用 + 一个截断调用：两个都要解析出来，且闭合的不被重复解析
        var text = "先查一下。<tool>{\"name\":\"get_pokemon\",\"args\":{\"no\":25}}</tool>再相性 <tool>{\"name\":\"type_effect\",\"args\":{\"atkType\":\"电";
        var calls = AgentProtocol.ExtractToolCalls(text);
        Assert.Equal(2, calls.Count);
        Assert.Equal("get_pokemon", calls[0].Name); // 闭合的先解析，顺序在前
        Assert.Equal(25, calls[0].Args.GetProperty("no").GetInt32());
        Assert.Equal("type_effect", calls[1].Name);
        Assert.Equal("电", calls[1].Args.GetProperty("atkType").GetString());
    }

    // ---- 历史裁剪：最新 user 提问不可被预算挤掉 ----

    [Fact]
    public void TrimHistory_KeepsLatestUserMessage()
    {
        var longAssistant = new string('旧', 7000); // 单条就超出 6000 字预算
        var history = new List<ChatMessage>
        {
            new("assistant", longAssistant),
            new("assistant", ""),                       // 空 content 应被跳过
            new("user", "皮卡丘速度多少？"),              // 最新提问无论如何保留
        };

        var trimmed = AgentProtocol.TrimHistory(history);

        Assert.Single(trimmed); // 旧 assistant 超预算被裁，只剩最新提问
        Assert.Equal("user", trimmed[0].Role);
        Assert.Equal("皮卡丘速度多少？", trimmed[0].Content);
    }

    [Fact]
    public void TrimHistory_RespectsBudget()
    {
        // 5 条 assistant 短消息，每条 2000 字：预算 6000 只装得下最新 3 条
        var history = Enumerable.Range(1, 5)
            .Select(i => new ChatMessage("assistant", new string((char)('0' + i), 2000)))
            .ToList();

        var trimmed = AgentProtocol.TrimHistory(history);

        Assert.Equal(3, trimmed.Count);
        // 结果按时间正序：最早保留的是第 3 条，最新的是第 5 条
        Assert.Equal(new string('3', 2000), trimmed[0].Content);
        Assert.Equal(new string('5', 2000), trimmed[^1].Content);
    }

    // ---- 工具结果截断：防多轮累计撑爆上下文 ----

    [Fact]
    public void TruncateResult_LongResult_AppendsNotice()
    {
        var longResult = new string('数', 3000); // 超过 2500 上限
        var truncated = AgentProtocol.TruncateResult(longResult);

        Assert.EndsWith("重查)", truncated);
        Assert.Contains("(结果过长已截断，原 3000 字", truncated);
        // 正文只保留 2500 字，截断标记前有换行分隔
        Assert.StartsWith(longResult[..2500] + "\n(结果过长已截断，原 3000 字", truncated);

        // 不超限的原样返回（含恰好 2500 的边界值）
        Assert.Equal("短结果", AgentProtocol.TruncateResult("短结果"));
        Assert.Equal(longResult[..2500], AgentProtocol.TruncateResult(longResult[..2500]));
    }

    // calc_coverage 读 DerivedStore 缓存：同参数第二次调用应命中，结果完全一致
    [Fact]
    public void CalcCoverage_CacheHit_SecondCallSame()
    {
        var ctrl = NewController();
        var args = JsonSerializer.SerializeToElement(new { attackerNo = 25, moveNos = new[] { 85 } });

        var first = ctrl.ExecuteTool("calc_coverage", args);
        var second = ctrl.ExecuteTool("calc_coverage", args);

        Assert.NotEmpty(first);
        Assert.Equal(first, second); // 第二次走缓存命中，逐字相同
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
