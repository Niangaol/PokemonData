using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PokemonDex.Core.Ai;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using PokemonDex.Core.Reference;
using PokemonDex.Web.Agents;

namespace PokemonDex.Web.Controllers;

/// <summary>
/// Agent 对话接口：历史持久化、模型列表、可用状态，以及流式 Agent 端点。
///
/// 本类只负责 HTTP 与 SSE 编解码；Agent 循环在 <see cref="AgentRunner"/>，
/// 工具实现与错误处理在 <see cref="PokemonToolset"/>，工具声明在 <see cref="AgentToolRegistry"/>。
/// </summary>
[ApiController]
[Route("api/chat")]
public class ChatController : ControllerBase
{
    private readonly IAssistantProvider _assistant;
    private readonly AgentRunner _runner;
    private readonly AgentToolRegistry _registry;
    private readonly string _connectionString;
    private readonly ILogger<ChatController> _logger;

    public ChatController(IAssistantProvider assistant, PokemonDex.Core.Store.DerivedStore? derived = null,
        ILogger<ChatController>? logger = null, ReferenceCatalog? reference = null)
    {
        _assistant = assistant;
        _connectionString = PokedexPaths.GetConnectionString();
        _logger = logger ?? NullLogger<ChatController>.Instance;
        var toolset = new PokemonToolset(_connectionString, derived, reference);
        _registry = new AgentToolRegistry(toolset);
        _runner = new AgentRunner(assistant, _registry, _logger);
    }

    /// <summary>工具执行入口（供集成测试直接调用）。</summary>
    internal string ExecuteTool(string? name, JsonElement args) => _registry.Execute(name, args);

    // ---- 历史持久化 ----

    [HttpGet("history")]
    public ActionResult<IReadOnlyList<ChatMessage>> GetHistory()
    {
        var result = new List<ChatMessage>();
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT role, content, thinking FROM chat_messages ORDER BY id";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var msg = new ChatMessage(reader.GetString(0), reader.GetString(1));
            if (!reader.IsDBNull(2)) msg.Thinking = reader.GetString(2);
            result.Add(msg);
        }
        return Ok(result);
    }

    [HttpPost("history")]
    public ActionResult SaveHistory([FromBody] HistoryRequest req)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        using (var clear = conn.CreateCommand())
        {
            clear.Transaction = tx;
            clear.CommandText = "DELETE FROM chat_messages";
            clear.ExecuteNonQuery();
        }
        var now = DateTime.UtcNow.ToString("o");
        foreach (var m in req?.Messages ?? new List<ChatMessage>())
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = "INSERT INTO chat_messages (role, content, thinking, created_at) VALUES (@r,@c,@th,@t)";
            ins.Parameters.AddWithValue("@r", m.Role ?? "user");
            ins.Parameters.AddWithValue("@c", m.Content ?? "");
            ins.Parameters.AddWithValue("@th", (object?)m.Thinking ?? DBNull.Value);
            ins.Parameters.AddWithValue("@t", now);
            ins.ExecuteNonQuery();
        }
        tx.Commit();
        return Ok(new { saved = req?.Messages?.Count ?? 0 });
    }

    [HttpDelete("history")]
    public ActionResult ClearHistory()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM chat_messages";
        cmd.ExecuteNonQuery();
        return Ok();
    }

    [HttpGet("models")]
    public async Task<ActionResult<IReadOnlyList<OllamaModel>>> GetModels() => Ok(await _assistant.GetModelsAsync());

    [HttpGet("status")]
    public async Task<ActionResult> GetStatus() => Ok(new { available = await _assistant.IsAvailableAsync() });

    /// <summary>可用工具清单（前端可用于展示能力，也便于排查工具注册）。</summary>
    [HttpGet("tools")]
    public ActionResult GetTools() => Ok(AgentToolRegistry.Definitions.Select(d => new { d.Name, d.Description }));

    // ---- Agent 流式端点 ----

    [HttpPost("stream")]
    public async Task Stream([FromBody] ChatRequest req)
    {
        Response.Headers.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        var ct = HttpContext.RequestAborted;
        var done = false;
        var msgs = req?.Messages ?? new List<ChatMessage>();
        if (msgs.Count == 0)
        {
            // 空会话（前端未带上消息/绑定失败）时，空上下文会让模型对着系统提示幻觉提问，
            // 这里直接友好返回，不再把只有 system 的会话发给模型。
            await Sse(new { type = "content", text = "没有收到消息内容，请重试。" });
            await Sse(new { type = "done" });
            return;
        }
        try
        {
            await foreach (var ev in _runner.RunAsync(msgs, req?.Model, ct))
            {
                await Sse(new
                {
                    type = ev.Type,
                    text = ev.Text,
                    name = ev.Name,
                    args = ev.Args,
                    ok = ev.Ok,
                    preview = ev.Preview,
                });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Agent 对话处理出错");
            if (!ct.IsCancellationRequested)
            {
                var hint = ex is HttpRequestException
                    ? "AI 服务连接失败，请检查「设置 → AI 助手」的接口地址与网络后重试。"
                    : "处理出错：" + ex.Message;
                await Sse(new { type = "content", text = "\n[错误] " + hint });
            }
        }
        finally
        {
            if (!done)
            {
                try { await Sse(new { type = "done" }); } catch { /* 客户端已断开 */ }
            }
        }
    }

    private async Task Sse(object obj)
    {
        await Response.WriteAsync("data: " + JsonSerializer.Serialize(obj) + "\n\n", HttpContext.RequestAborted);
        await Response.Body.FlushAsync(HttpContext.RequestAborted);
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        AppDbContext.EnsureCreatedSafe(conn);
        return conn;
    }

    public class HistoryRequest { public List<ChatMessage>? Messages { get; set; } }
    public class ChatRequest { public string? Model { get; set; } public List<ChatMessage>? Messages { get; set; } }
}
