using System.Net;
using System.Text;
using System.Text.Json;
using PokemonDex.Core.Ai;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using PokemonDex.Core.Store;
using PokemonDex.Core.Tests.Helpers;
using Xunit;

namespace PokemonDex.Core.Tests;

/// <summary>StepFun（OpenAI 兼容）云端提供者测试：全程 FakeHttp，无真实网络。</summary>
public class OpenAiProviderTests
{
    private static readonly string SseBody = """
        data: {"choices":[{"delta":{"reasoning_content":"思考"}}]}

        data: {"choices":[{"delta":{"content":"你好"}}]}

        data: {"choices":[{"delta":{"content":"！"}}]}

        data: [DONE]

        """;

    [Fact]
    public void NoKey_IsUnavailable()
    {
        var p = new OpenAiCompatibleProvider(apiKey: null, http: new HttpClient(new FakeHttpMessageHandler()));
        Assert.False(p.IsAvailableAsync().GetAwaiter().GetResult());
    }

    [Fact]
    public void WithKey_IsAvailable_AndBearerHeaderSent()
    {
        string? auth = null;
        var handler = new FakeHttpMessageHandler
        {
            Responder = req =>
            {
                auth = req.Headers.Authorization?.ToString();
                return FakeHttpMessageHandler.Json("""{"choices":[{"message":{"content":"hi"}}]}""");
            }
        };
        var p = new OpenAiCompatibleProvider("sk-test", http: new HttpClient(handler));
        Assert.True(p.IsAvailableAsync().GetAwaiter().GetResult());

        var reply = p.ChatAsync(new[] { new ChatMessage("user", "hi") }).GetAwaiter().GetResult();
        Assert.True(reply.Success);
        Assert.Equal("hi", reply.Content);
        Assert.Equal("Bearer", auth?[..6]);
        Assert.Contains("sk-test", auth);
    }

    [Fact]
    public void ChatStream_ParsesContentAndReasoning()
    {
        var handler = new FakeHttpMessageHandler
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(SseBody, Encoding.UTF8, "text/event-stream")
            }
        };
        var p = new OpenAiCompatibleProvider("sk-test", http: new HttpClient(handler));

        var chunks = new List<ChatChunk>();
        foreach (var c in p.ChatStreamAsync(new[] { new ChatMessage("user", "hi") }).ToBlockingEnumerable())
            chunks.Add(c);

        Assert.Contains(chunks, c => c.Thinking == "思考");
        Assert.Equal("你好！", string.Concat(chunks.Select(c => c.Content)));
        Assert.True(chunks[^1].Done);
    }

    [Fact]
    public void ChatStream_ErrorResponse_SurfacesMessage()
    {
        var handler = new FakeHttpMessageHandler
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
            { Content = new StringContent("""{"error":"bad key"}""", Encoding.UTF8, "application/json") }
        };
        var p = new OpenAiCompatibleProvider("sk-bad", http: new HttpClient(handler));

        var last = p.ChatStreamAsync(new[] { new ChatMessage("user", "hi") }).ToBlockingEnumerable().Last();
        Assert.True(last.Done);
        Assert.Contains("401", last.Content);
    }

    [Fact]
    public void ChatAsync_ToolMessage_SentAsUserWithPrefix()
    {
        // 云端接口要求 tool 消息带 tool_call_id；本实现降级为 user + 前缀
        string? body = null;
        var handler = new FakeHttpMessageHandler
        {
            Responder = req =>
            {
                body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                return FakeHttpMessageHandler.Json("""{"choices":[{"message":{"content":"ok"}}]}""");
            }
        };
        var p = new OpenAiCompatibleProvider("sk-test", http: new HttpClient(handler));
        var reply = p.ChatAsync(new[]
        {
            new ChatMessage("user", "问题"),
            new ChatMessage("tool", "查询结果"),
        }).GetAwaiter().GetResult();

        Assert.True(reply.Success);
        Assert.NotNull(body);
        using var doc = JsonDocument.Parse(body!);
        var msgs = doc.RootElement.GetProperty("messages");
        Assert.Equal(2, msgs.GetArrayLength());
        Assert.Equal("user", msgs[1].GetProperty("role").GetString());
        var content1 = msgs[1].GetProperty("content").GetString();
        Assert.NotNull(content1);
        Assert.Contains("[工具结果]", content1);
        Assert.Contains("查询结果", content1);
    }

    [Fact]
    public void GetModels_FallsBackToConfiguredModel()
    {
        // /models 失败 → 回退配置的模型名，前端仍可下拉选择
        var handler = new FakeHttpMessageHandler { Responder = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized) };
        var p = new OpenAiCompatibleProvider("sk-test", model: "step-3.7-flash", http: new HttpClient(handler));
        var models = p.GetModelsAsync().GetAwaiter().GetResult();
        Assert.Single(models);
        Assert.Equal("step-3.7-flash", models[0].Name);
    }

    [Fact]
    public void GetModels_ParsesOpenAiList()
    {
        var handler = new FakeHttpMessageHandler
        {
            Responder = _ => FakeHttpMessageHandler.Json("""{"data":[{"id":"step-3.7-flash"},{"id":"step-2-16k"}]}""")
        };
        var p = new OpenAiCompatibleProvider("sk-test", http: new HttpClient(handler));
        var models = p.GetModelsAsync().GetAwaiter().GetResult();
        Assert.Equal(2, models.Count);
        Assert.Equal("step-3.7-flash", models[0].Name);
    }
}

/// <summary>按 app_settings 读取云端配置：带 Bearer、配置变化即时生效、无 Key 时优雅降级。</summary>
public class ConfiguredAssistantProviderTests : IDisposable
{
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Fact]
    public void WithKey_GoesToCloudWithBearer()
    {
        string? url = null;
        string? auth = null;
        var handler = new FakeHttpMessageHandler
        {
            Responder = req =>
            {
                url = req.RequestUri!.ToString();
                auth = req.Headers.Authorization?.ToString();
                return FakeHttpMessageHandler.Json("""{"choices":[{"message":{"content":"cloud"}}]}""");
            }
        };
        var settings = new SqliteUserStore(_env.ConnectionString);
        settings.SetSetting("ai_api_key", "sk-cloud");
        var p = new ConfiguredAssistantProvider(settings, new HttpClient(handler));

        var reply = p.ChatAsync(new[] { new ChatMessage("user", "hi") }).GetAwaiter().GetResult();
        Assert.True(reply.Success);
        Assert.Contains("chat/completions", url);
        Assert.Contains("sk-cloud", auth);
    }

    [Fact]
    public void KeyChangedLater_TakesEffectWithoutRestart()
    {
        var urls = new List<string>();
        var handler = new FakeHttpMessageHandler
        {
            Responder = req =>
            {
                urls.Add(req.RequestUri!.ToString());
                return FakeHttpMessageHandler.Json("""{"data":[{"id":"m1"}]}""");
            }
        };
        var settings = new SqliteUserStore(_env.ConnectionString);
        var p = new ConfiguredAssistantProvider(settings, new HttpClient(handler));

        // 初始无 Key → 不发请求
        Assert.Empty(p.GetModelsAsync().GetAwaiter().GetResult());
        Assert.Empty(urls);

        // 运行中配置 Key → 立即生效（无需重建提供者）
        settings.SetSetting("ai_api_key", "sk-later");
        var models = p.GetModelsAsync().GetAwaiter().GetResult();
        Assert.Single(models);
        Assert.Contains("/models", urls[0]);
    }

    [Fact]
    public void NoCloudKey_GracefulHint()
    {
        var settings = new SqliteUserStore(_env.ConnectionString);
        var handler = new FakeHttpMessageHandler { ThrowOnSend = true };
        var p = new ConfiguredAssistantProvider(settings, new HttpClient(handler));

        var chunks = p.ChatStreamAsync(new[] { new ChatMessage("user", "hi") }).ToBlockingEnumerable().ToList();
        Assert.True(chunks[^1].Done);
        Assert.Contains("API Key", chunks[^1].Content);
    }
}

/// <summary>派生数据存储：相克矩阵重算 + 打击面缓存。</summary>
public class DerivedStoreTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly DerivedStore _store;

    public DerivedStoreTests()
    {
        new DataImporter(_env.DataRoot, _env.ConnectionString).ImportAsync().GetAwaiter().GetResult();
        _store = new DerivedStore(_env.ConnectionString);
    }

    public void Dispose() => _env.Dispose();

    // 迷你相性表：火克草(2)、火打水减半(0.5)、水克火(2)
    private const string MiniChart = """
        {"zh":{"fire":"火","water":"水","electric":"电","grass":"草"},
         "chart":{"fire":{"grass":2,"fire":0.5,"water":0.5},"water":{"fire":2},"electric":{"ground":0},"grass":{}}}
        """;

    [Fact]
    public void FillTypeEffectiveness_ComputesMatrixAtomically()
    {
        var rows = _store.FillTypeEffectiveness(MiniChart);
        Assert.Equal(7 * 4, rows); // 7 只 × 4 属性

        using var conn = new Microsoft.Data.Sqlite.SqliteConnection(_env.ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        // 妙蛙种子(草,毒)受火攻 → 草×2；小火龙(火)受水攻 → ×2；小火龙(火)受火攻 → ×0.5（同系抵抗）
        cmd.CommandText = "SELECT damage FROM type_effectiveness WHERE national_no=1 AND attacking_type='火'";
        Assert.Equal(2.0, Convert.ToDouble(cmd.ExecuteScalar()));
        cmd.CommandText = "SELECT damage FROM type_effectiveness WHERE national_no=4 AND attacking_type='水'";
        Assert.Equal(2.0, Convert.ToDouble(cmd.ExecuteScalar()));
        cmd.CommandText = "SELECT damage FROM type_effectiveness WHERE national_no=4 AND attacking_type='火'";
        Assert.Equal(0.5, Convert.ToDouble(cmd.ExecuteScalar()));
    }

    [Fact]
    public void CoverageCache_SetGetClear()
    {
        var key = DerivedStore.CoverageKey("ai", 25, "85", 50);
        Assert.Null(_store.GetCoverage(key));

        _store.SetCoverage(key, "结果A");
        Assert.Equal("结果A", _store.GetCoverage(key));
        _store.SetCoverage(key, "结果B");  // 覆盖写
        Assert.Equal("结果B", _store.GetCoverage(key));

        Assert.Equal(1, _store.ClearCoverage());
        Assert.Null(_store.GetCoverage(key));
    }
}
